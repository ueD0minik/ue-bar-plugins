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

    /// <summary>Rounds of "Claude asks for tools → results back" in one turn (1.3.0), then the answer has to come.</summary>
    public const int MaxToolRounds = 12;

    public async Task RunAsync(ClaudeRequest request, Action<string> onText, CancellationToken cancellationToken)
    {
        var body = Body(request);
        var messages = (JsonArray)body["messages"]!;
        var gotText = false;
        for (var round = 0; ; round++)
        {
            if (round == MaxToolRounds && body.ContainsKey("tools"))
            {
                // Enough tools for one message: in the last round Claude may not use any, so the answer comes now.
                body["tool_choice"] = new JsonObject { ["type"] = "none" };
            }

            var turn = await StreamAsync(body, onText, gotText, cancellationToken).ConfigureAwait(false);
            gotText |= turn.GotText;
            if (turn.StopReason != "tool_use" || turn.ToolUses.Count == 0 || request.Tools is not { } tools || round >= MaxToolRounds)
            {
                break;
            }

            // Claude asked for tools: the app checks, asks the user and runs them; the results go back as the next message.
            messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = turn.Content });
            var results = new JsonArray();
            foreach (var use in turn.ToolUses)
            {
                var result = await tools.CallAsync(use.Name, use.Input, cancellationToken).ConfigureAwait(false);
                var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = result.Text.Length > 0 ? result.Text : "(no text)" } };
                foreach (var png in result.Images)
                {
                    content.Add(Image(png));
                }

                results.Add(new JsonObject
                {
                    ["type"] = "tool_result",
                    ["tool_use_id"] = use.Id,
                    ["content"] = content,
                    ["is_error"] = result.IsError,
                });
            }

            messages.Add(new JsonObject { ["role"] = "user", ["content"] = results });
        }

        if (!gotText)
        {
            throw new ClaudeException(ClaudeErrorKind.Other, T["Error_NoAnswer"]);
        }
    }

    /// <summary>A tool Claude asked for in a streamed message.</summary>
    internal sealed record ToolUse(string Id, string Name, JsonNode? Input);

    /// <summary>What one streamed message brought: whether text came, why it stopped, its blocks and tool uses.</summary>
    internal sealed record StreamedMessage(bool GotText, string? StopReason, JsonArray Content, IReadOnlyList<ToolUse> ToolUses);

    /// <summary>Sends one request and reads the stream: text pieces go out at once; tool uses are collected.</summary>
    private async Task<StreamedMessage> StreamAsync(JsonObject body, Action<string> onText, bool textBefore, CancellationToken cancellationToken)
    {
        using var message = Request(HttpMethod.Post, "v1/messages");
        message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await SendAsync(message, cancellationToken).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var blocks = new SortedDictionary<int, (JsonObject Block, StringBuilder Text, StringBuilder Json)>();
        string? stopReason = null;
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

            var index = data?["index"] is JsonValue i && i.TryGetValue<int>(out var n) ? n : 0;
            switch (data?["type"]?.GetValue<string>())
            {
                case "content_block_start" when data["content_block"] is JsonObject start:
                    blocks[index] = ((JsonObject)start.DeepClone(), new StringBuilder(), new StringBuilder());
                    break;
                case "content_block_delta":
                    var delta = data["delta"] as JsonObject;
                    switch (Str(delta?["type"]))
                    {
                        case "input_json_delta" when blocks.TryGetValue(index, out var tool):
                            tool.Json.Append(Str(delta!["partial_json"]));
                            break;
                        default:
                            var piece = Str(delta?["text"]);
                            if (!string.IsNullOrEmpty(piece))
                            {
                                if (!gotText && textBefore)
                                {
                                    onText("\n\n"); // the answer goes on after tools – a new paragraph
                                }

                                gotText = true;
                                onText(piece);
                                if (blocks.TryGetValue(index, out var text))
                                {
                                    text.Text.Append(piece);
                                }
                            }

                            break;
                    }

                    break;
                case "message_delta":
                    stopReason = Str(data["delta"]?["stop_reason"]) ?? stopReason;
                    break;
                case "error":
                    throw ErrorOf(data["error"]?["type"]?.GetValue<string>(), null);
                case "message_stop":
                    return Collect();
            }
        }

        return Collect();

        StreamedMessage Collect()
        {
            var content = new JsonArray();
            var uses = new List<ToolUse>();
            foreach (var (block, text, json) in blocks.Values)
            {
                switch (Str(block["type"]))
                {
                    case "text" when text.Length > 0:
                        content.Add(new JsonObject { ["type"] = "text", ["text"] = text.ToString() });
                        break;
                    case "tool_use":
                        JsonNode? input;
                        try
                        {
                            input = json.Length > 0 ? JsonNode.Parse(json.ToString()) : new JsonObject();
                        }
                        catch (JsonException)
                        {
                            input = new JsonObject();
                        }

                        var id = Str(block["id"]) ?? "";
                        var name = Str(block["name"]) ?? "";
                        content.Add(new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = input?.DeepClone() ?? new JsonObject() });
                        uses.Add(new ToolUse(id, name, input));
                        break;
                }
            }

            return new StreamedMessage(gotText, stopReason, content, uses);
        }
    }

    private static JsonObject Image(byte[] png) => new()
    {
        ["type"] = "image",
        ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/png", ["data"] = Convert.ToBase64String(png) },
    };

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

        var body = new JsonObject
        {
            ["model"] = request.Model,
            ["max_tokens"] = MaxTokens,
            ["system"] = request.Role is { } role ? request.System + "\n\n" + role : request.System,
            ["stream"] = true,
            ["messages"] = messages,
        };
        if (request.HasTools)
        {
            // 1.3.0: only the tools ue Bar allows for this turn, with their short descriptions.
            var tools = new JsonArray();
            foreach (var tool in request.Tools!.Tools)
            {
                tools.Add(new JsonObject { ["name"] = tool.Name, ["description"] = tool.Description, ["input_schema"] = tool.InputSchema.DeepClone() });
            }

            body["tools"] = tools;
        }

        return body;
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
