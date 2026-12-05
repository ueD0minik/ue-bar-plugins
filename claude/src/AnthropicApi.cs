// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

/// <summary>
/// Way B (P3-1): the Anthropic API with the user's own key (e.g. for school, or a PC without Claude Code). Streams the
/// answer (server-sent events), lists the models, and tells understandable reasons: no network (school networks block
/// a lot), wrong key, limit or credit, overloaded. The key never goes into a log or an error text.
/// </summary>
internal sealed class AnthropicApi(HttpMessageHandler? handler = null, Uri? baseUrl = null) : IClaudeBackend
{
    public const string Version = "2023-06-01";

    public static readonly Uri DefaultBaseUrl = new("https://api.anthropic.com/");

    private readonly HttpClient _http = new(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }, disposeHandler: handler is null)
    {
        BaseAddress = baseUrl ?? DefaultBaseUrl,
        Timeout = Timeout.InfiniteTimeSpan, // a long answer streams for minutes; the core's time limit applies
    };

    /// <summary>The key in memory (from the settings; with "remember" off it is never on the disk).</summary>
    public string? Key { get; set; }

    public int MaxTokens { get; init; } = 4096;

    public ClaudeWay Way => ClaudeWay.Api;

    public bool HasKey => !string.IsNullOrWhiteSpace(Key);

    public async Task RunAsync(ClaudeRequest request, Action<string> onText, CancellationToken cancellationToken)
    {
        using var message = Request(HttpMethod.Post, "v1/messages");
        message.Content = new StringContent(Body(request).ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await SendAsync(message, cancellationToken).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var gotText = false;
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            JsonObject? data;
            try
            {
                data = JsonNode.Parse(line[5..].Trim()) as JsonObject;
            }
            catch (JsonException)
            {
                continue;
            }

            switch (data?["type"]?.GetValue<string>())
            {
                case "content_block_delta":
                    var piece = Str(data["delta"]?["text"]);
                    if (!string.IsNullOrEmpty(piece))
                    {
                        gotText = true;
                        onText(piece);
                    }

                    break;
                case "error":
                    throw ErrorOf(data["error"]?["type"]?.GetValue<string>(), null);
                case "message_stop":
                    return;
            }
        }

        if (!gotText)
        {
            throw new ClaudeException(ClaudeErrorKind.Other, T["Error_NoAnswer"]);
        }
    }

    /// <summary>The models the key may use (newest first, as the API lists them).</summary>
    public async Task<IReadOnlyList<ClaudeModel>> ListModelsAsync(CancellationToken cancellationToken)
    {
        using var message = Request(HttpMethod.Get, "v1/models?limit=50");
        using var response = await SendAsync(message, cancellationToken).ConfigureAwait(false);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return [.. (json?["data"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(m => (Id: m["id"]?.GetValue<string>(), Name: m["display_name"]?.GetValue<string>()))
            .Where(m => m.Id is { Length: > 0 })
            .Select(m => new ClaudeModel(m.Id!, m.Name ?? m.Id!))];
    }

    /// <summary>Is the API reachable from this network at all? Works without a key (then the answer is 401 – reachable).</summary>
    public async Task<(bool Reachable, string Detail)> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, "v1/models?limit=1");
            message.Headers.Add("anthropic-version", Version);
            if (HasKey)
            {
                message.Headers.Add("x-api-key", Key);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => (true, T["Api_Ok"]),
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => (true, HasKey ? T["Error_InvalidKey"] : T["Api_ReachableNoKey"]),
                _ => (true, T.Format("Api_Status", (int)response.StatusCode)),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return (false, T["Error_Network"]);
        }
    }

    internal static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal JsonObject Body(ClaudeRequest request)
    {
        var messages = new JsonArray();
        foreach (var message in request.Messages)
        {
            if (message.FromUser)
            {
                var content = new JsonArray();
                foreach (var png in message.Images.Where(i => i is { Length: > 0 }))
                {
                    content.Add(new JsonObject
                    {
                        ["type"] = "image",
                        ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/png", ["data"] = Convert.ToBase64String(png) },
                    });
                }

                content.Add(new JsonObject { ["type"] = "text", ["text"] = message.Text });
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = content });
            }
            else
            {
                messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = message.Text });
            }
        }

        return new JsonObject
        {
            ["model"] = request.Model,
            ["max_tokens"] = MaxTokens,
            ["system"] = request.System,
            ["stream"] = true,
            ["messages"] = messages,
        };
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        if (!HasKey)
        {
            throw new ClaudeException(ClaudeErrorKind.NoKey, T["Error_NoKey"]);
        }

        var message = new HttpRequestMessage(method, path);
        message.Headers.Add("x-api-key", Key);
        message.Headers.Add("anthropic-version", Version);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return message;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw new ClaudeException(ClaudeErrorKind.Network, T["Error_Network"]);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        string? type = null;
        try
        {
            type = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))?["error"]?["type"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // no JSON body
        }

        var status = response.StatusCode;
        response.Dispose();
        throw ErrorOf(type, status);
    }

    private static ClaudeException ErrorOf(string? type, HttpStatusCode? status) => (type, status) switch
    {
        ("authentication_error", _) or (_, HttpStatusCode.Unauthorized) => new(ClaudeErrorKind.InvalidKey, T["Error_InvalidKey"]),
        ("permission_error", _) or (_, HttpStatusCode.Forbidden) => new(ClaudeErrorKind.InvalidKey, T["Error_KeyNotAllowed"]),
        ("rate_limit_error", _) or (_, HttpStatusCode.TooManyRequests) => new(ClaudeErrorKind.Limit, T["Error_ApiLimit"]),
        ("overloaded_error", _) or (_, (HttpStatusCode)529) => new(ClaudeErrorKind.Overloaded, T["Error_Overloaded"]),
        ("request_too_large", _) or (_, HttpStatusCode.RequestEntityTooLarge) => new(ClaudeErrorKind.TooLarge, T["Error_TooLarge"]),
        ("not_found_error", _) or (_, HttpStatusCode.NotFound) => new(ClaudeErrorKind.Other, T["Error_Model"]),
        ("billing_error", _) or (_, HttpStatusCode.PaymentRequired) => new(ClaudeErrorKind.Limit, T["Error_Billing"]),
        _ => new(ClaudeErrorKind.Other, T.Format("Error_Api", status is { } s ? ((int)s).ToString(System.Globalization.CultureInfo.InvariantCulture) : type ?? "?")),
    };
}
