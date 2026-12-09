// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using UeBar.Sdk;

namespace UeBar.Plugins.Claude;

/// <summary>
/// Way A with tools (1.3.0, P3-4): a tiny MCP server (Streamable HTTP, JSON answers only) that offers Claude Code exactly
/// the tools ue Bar allowed for this turn – and nothing else. It lives only for one call of Claude Code:
/// <list type="bullet">
/// <item>only on 127.0.0.1, on a port the system picks, with a random bearer token that exists only for this call;</item>
/// <item>requests with another Host or with an Origin header (a web page) are refused – no DNS rebinding, no browser;</item>
/// <item>every tool call goes to <see cref="IAgentToolSession.CallAsync"/>: the app checks, asks the user and runs it.</item>
/// </list>
/// No timer, no thread of its own: the accept loop and the connections are tasks of the running call.
/// </summary>
internal sealed class McpToolServer : IAsyncDisposable
{
    public const string ServerName = "uebar";

    /// <summary>Protocol versions this server understands (the client's is taken if it is one of them).</summary>
    private static readonly string[] Versions = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];

    private const int MaxHeaderBytes = 16 * 1024;
    private const int MaxBodyBytes = 1024 * 1024;

    private readonly IAgentToolSession _session;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop;
    private readonly Task _accepting;
    private readonly List<Task> _connections = [];
    private readonly Lock _lock = new();
    private readonly byte[] _token;

    private McpToolServer(IAgentToolSession session, CancellationToken cancellationToken)
    {
        _session = session;
        _token = Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant());
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = AcceptAsync(_stop.Token);
    }

    public int Port { get; }

    public string Url => $"http://127.0.0.1:{Port}/mcp";

    public string Token => Encoding.ASCII.GetString(_token);

    /// <summary>Tool calls so far (tests, log).</summary>
    public int Calls { get; private set; }

    public static McpToolServer Start(IAgentToolSession session, CancellationToken cancellationToken) => new(session, cancellationToken);

    /// <summary>The file for <c>--mcp-config</c>: only this server.</summary>
    public string ConfigJson() => new JsonObject
    {
        ["mcpServers"] = new JsonObject
        {
            [ServerName] = new JsonObject
            {
                ["type"] = "http",
                ["url"] = Url,
                ["headers"] = new JsonObject { ["Authorization"] = "Bearer " + Token },
            },
        },
    }.ToJsonString();

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        Task[] running;
        lock (_lock)
        {
            running = [_accepting, .. _connections];
        }

        try
        {
            await Task.WhenAll(running).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or SocketException or IOException or ObjectDisposedException)
        {
            // the connections end with the cancellation
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            lock (_lock)
            {
                _connections.RemoveAll(t => t.IsCompleted);
                _connections.Add(ServeAsync(client, cancellationToken));
            }
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var _ = client;
        try
        {
            var stream = client.GetStream();
            var reader = new HttpReader(stream);
            while (!cancellationToken.IsCancellationRequested)
            {
                var request = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (request is null)
                {
                    return;
                }

                var (status, body) = await HandleAsync(request, cancellationToken).ConfigureAwait(false);
                await WriteAsync(stream, status, body, cancellationToken).ConfigureAwait(false);
                if (status is 400 or 401 or 403 or 413)
                {
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
            // the call ended or the client went away
        }
    }

    internal async Task<(int Status, string? Body)> HandleAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.TooLarge)
        {
            return (413, null);
        }

        if (request.Headers.ContainsKey("origin"))
        {
            return (403, null); // a web page – never
        }

        if (!request.Headers.TryGetValue("host", out var host) || !(host == $"127.0.0.1:{Port}" || host == $"localhost:{Port}"))
        {
            return (403, null);
        }

        if (!Authorized(request.Headers.GetValueOrDefault("authorization")))
        {
            return (401, null);
        }

        if (request.Method != "POST" || request.Path.Split('?')[0] != "/mcp")
        {
            return (405, null); // no event stream: answers come as JSON
        }

        JsonObject? message;
        try
        {
            message = JsonNode.Parse(request.Body) as JsonObject;
        }
        catch (JsonException)
        {
            message = null;
        }

        if (message is null)
        {
            return (400, Error(null, -32700, "Parse error"));
        }

        var id = message["id"]?.DeepClone();
        var method = message["method"] is JsonValue m && m.TryGetValue<string>(out var name) ? name : null;
        if (id is null)
        {
            return (202, null); // a notification (initialized, cancelled) or a response – nothing to answer
        }

        JsonObject? result = method switch
        {
            "initialize" => Initialize(message["params"] as JsonObject),
            "ping" => [],
            "tools/list" => ToolList(),
            "tools/call" => await CallAsync(message["params"] as JsonObject, cancellationToken).ConfigureAwait(false),
            _ => null,
        };
        return result is null
            ? (200, Error(id, -32601, "Method not found"))
            : (200, new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString());
    }

    private bool Authorized(string? header)
    {
        const string prefix = "Bearer ";
        if (header is null || !header.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(header[prefix.Length..].Trim()), _token);
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var asked = parameters?["protocolVersion"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
        return new JsonObject
        {
            ["protocolVersion"] = asked is not null && Versions.Contains(asked) ? asked : Versions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = "1.3.0" },
        };
    }

    private JsonObject ToolList()
    {
        var tools = new JsonArray();
        foreach (var tool in _session.Tools)
        {
            tools.Add(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["inputSchema"] = tool.InputSchema.DeepClone(),
            });
        }

        return new JsonObject { ["tools"] = tools };
    }

    private async Task<JsonObject> CallAsync(JsonObject? parameters, CancellationToken cancellationToken)
    {
        var name = parameters?["name"] is JsonValue n && n.TryGetValue<string>(out var text) ? text : "";
        Calls++;
        var result = await _session.CallAsync(name, parameters?["arguments"]?.DeepClone(), cancellationToken).ConfigureAwait(false);
        var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = result.Text } };
        foreach (var png in result.Images)
        {
            content.Add(new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(png), ["mimeType"] = "image/png" });
        }

        return new JsonObject { ["content"] = content, ["isError"] = result.IsError };
    }

    private static string Error(JsonNode? id, int code, string message) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString();

    private static async Task WriteAsync(Stream stream, int status, string? body, CancellationToken cancellationToken)
    {
        var bytes = body is null ? [] : Encoding.UTF8.GetBytes(body);
        var reason = status switch
        {
            200 => "OK",
            202 => "Accepted",
            400 => "Bad Request",
            401 => "Unauthorized",
            403 => "Forbidden",
            405 => "Method Not Allowed",
            413 => "Payload Too Large",
            _ => "Error",
        };
        var head = new StringBuilder()
            .Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n")
            .Append("Content-Length: ").Append(bytes.Length).Append("\r\n")
            .Append(bytes.Length > 0 ? "Content-Type: application/json\r\n" : "")
            .Append(status == 405 ? "Allow: POST\r\n" : "")
            .Append("Cache-Control: no-store\r\n")
            .Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), cancellationToken).ConfigureAwait(false);
        if (bytes.Length > 0)
        {
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>One HTTP request: method, path, headers (lower case), the body as text.</summary>
    internal sealed record HttpRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers, string Body)
    {
        public bool TooLarge { get; init; }
    }

    /// <summary>Reads HTTP/1.1 requests with Content-Length from a connection (keep-alive: one after the other).</summary>
    internal sealed class HttpReader(Stream stream)
    {
        private readonly byte[] _buffer = new byte[8192];
        private readonly MemoryStream _pending = new();

        public async Task<HttpRequest?> ReadAsync(CancellationToken cancellationToken)
        {
            int end;
            while ((end = HeaderEnd()) < 0)
            {
                if (_pending.Length > MaxHeaderBytes)
                {
                    return new HttpRequest("", "", new Dictionary<string, string>(), "") { TooLarge = true };
                }

                var read = await stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return null;
                }

                _pending.Write(_buffer, 0, read);
            }

            var all = _pending.ToArray();
            var lines = Encoding.ASCII.GetString(all, 0, end).Split("\r\n");
            var first = lines[0].Split(' ');
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.Skip(1))
            {
                var colon = line.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    headers[line[..colon].Trim().ToLowerInvariant()] = line[(colon + 1)..].Trim();
                }
            }

            var length = headers.TryGetValue("content-length", out var text) && int.TryParse(text, out var n) ? n : 0;
            var chunked = headers.TryGetValue("transfer-encoding", out var encoding) && encoding.Contains("chunked", StringComparison.OrdinalIgnoreCase);
            if (length > MaxBodyBytes || length < 0 || chunked)
            {
                return new HttpRequest("", "", headers, "") { TooLarge = true };
            }

            var start = end + 4;
            while (all.Length - start < length)
            {
                var read = await stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return null;
                }

                _pending.Write(_buffer, 0, read);
                all = _pending.ToArray();
            }

            var body = Encoding.UTF8.GetString(all, start, length);
            _pending.SetLength(0);
            _pending.Write(all, start + length, all.Length - start - length);
            return new HttpRequest(first[0].ToUpperInvariant(), first.Length > 1 ? first[1] : "/", headers, body);
        }

        private int HeaderEnd()
        {
            var data = _pending.GetBuffer().AsSpan(0, (int)_pending.Length);
            return data.IndexOf("\r\n\r\n"u8);
        }
    }
}
