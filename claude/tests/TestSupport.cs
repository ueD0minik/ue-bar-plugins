// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using UeBar.Sdk;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace UeBar.Plugins.Claude.Tests;

internal static class TestCulture
{
#pragma warning disable CA2255 // module initializer in a test assembly is intended
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void PinGerman()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.DefaultThreadCurrentUICulture = german;
        CultureInfo.CurrentUICulture = german;
        ClaudeText.Culture = german;
    }
}

/// <summary>
/// A fake Claude Code (a .cmd, as npm installs it): answers <c>--version</c> and <c>auth status</c> from files, records
/// its arguments, working folder and input, prints a prepared answer – and writes a session transcript for its folder
/// when the flag file says so (as a Claude Code would without <c>--no-session-persistence</c>).
/// </summary>
internal sealed class FakeClaudeCode : IDisposable
{
    public FakeClaudeCode(bool installed = true, bool loggedIn = true)
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Temp);
        Directory.CreateDirectory(Projects);
        if (installed)
        {
            File.WriteAllText(Exe, Script);
        }

        LoggedIn = loggedIn;
        Answer(["Hallo ", "Welt"]);
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "uebar-fakeclaude-" + Guid.NewGuid().ToString("N")[..8]);

    public string Exe => Path.Combine(Root, "claude.cmd");

    /// <summary>Where the plugin's temporary working folders go in the tests.</summary>
    public string Temp => Path.Combine(Root, "temp");

    public string Projects => Path.Combine(Root, "projects");

    public bool LoggedIn
    {
        set => File.WriteAllText(Path.Combine(Root, "auth.json"), new JsonObject
        {
            ["loggedIn"] = value,
            ["authMethod"] = value ? "claude.ai" : "none",
            ["subscriptionType"] = value ? "pro" : null,
            ["projectsDirectory"] = Projects,
            ["email"] = "someone@example.org", // must never reach the plugin's status or log
        }.ToJsonString());
    }

    /// <summary>Behave like a Claude Code that writes session files (the plugin must remove them).</summary>
    public bool WritesTranscript
    {
        set
        {
            var flag = Path.Combine(Root, "transcript.flag");
            if (value)
            {
                File.WriteAllText(flag, "1");
            }
            else
            {
                File.Delete(flag);
            }
        }
    }

    public string Arguments => File.Exists(Path.Combine(Root, "args.txt")) ? File.ReadAllText(Path.Combine(Root, "args.txt")) : "";

    public string WorkingFolder => File.Exists(Path.Combine(Root, "cwd.txt")) ? File.ReadAllText(Path.Combine(Root, "cwd.txt")).Trim() : "";

    public string Input => File.Exists(Path.Combine(Root, "stdin.txt")) ? File.ReadAllText(Path.Combine(Root, "stdin.txt")) : "";

    public string ProcessEnvironment => File.Exists(Path.Combine(Root, "env.txt")) ? File.ReadAllText(Path.Combine(Root, "env.txt")) : "";

    /// <summary>What the fake got from the MCP server of the plugin (status and JSON answer per line).</summary>
    public string McpAnswers => File.Exists(Path.Combine(Root, "mcp.txt")) ? File.ReadAllText(Path.Combine(Root, "mcp.txt")) : "";

    /// <summary>1.3.0: behave like Claude Code with an MCP server – initialize, list the tools, call one, try a wrong token.</summary>
    public void CallsTool(string tool, string argumentsJson) =>
        File.WriteAllText(
            Path.Combine(Root, "mcp.ps1"),
            McpScript.Replace("TOOL_NAME", tool, StringComparison.Ordinal).Replace("TOOL_ARGS", argumentsJson.Replace("'", "''", StringComparison.Ordinal), StringComparison.Ordinal),
            new UTF8Encoding(false));

    private const string McpScript = """
        param($config, $dir)
        $ErrorActionPreference = 'Stop'
        $c = Get-Content -Raw $config | ConvertFrom-Json
        $s = $c.mcpServers.uebar
        $h = @{ Authorization = $s.headers.Authorization }
        $out = Join-Path $dir 'mcp.txt'
        function Rpc($body) {
          $r = Invoke-WebRequest -UseBasicParsing -Method Post -Uri $s.url -Headers $h -ContentType 'application/json' -Body $body
          Add-Content -Path $out -Value ([string]$r.StatusCode + ' ' + $r.Content) -Encoding UTF8
        }
        Rpc '{"jsonrpc":"2.0","id":0,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"fake","version":"1"}}}'
        Rpc '{"jsonrpc":"2.0","method":"notifications/initialized"}'
        Rpc '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
        Rpc ('{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"TOOL_NAME","arguments":' + 'TOOL_ARGS' + '}}')
        try {
          Invoke-WebRequest -UseBasicParsing -Method Post -Uri $s.url -Headers @{ Authorization = 'Bearer wrong' } -ContentType 'application/json' -Body '{"jsonrpc":"2.0","id":3,"method":"tools/list"}' | Out-Null
          Add-Content -Path $out -Value 'wrong token accepted' -Encoding UTF8
        } catch { Add-Content -Path $out -Value 'wrong token refused' -Encoding UTF8 }
        """;

    public IReadOnlyDictionary<string, string> Environment => new Dictionary<string, string> { ["FAKE_DIR"] = Root };

    /// <summary>The stream-json lines of the next answer: text pieces, then a result.</summary>
    public void Answer(IEnumerable<string> pieces, string? error = null, bool limit = false)
    {
        var lines = new List<string>
        {
            """{"type":"system","subtype":"init","tools":[],"mcp_servers":[]}""",
        };
        foreach (var piece in pieces)
        {
            lines.Add(new JsonObject
            {
                ["type"] = "stream_event",
                ["event"] = new JsonObject { ["type"] = "content_block_delta", ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = piece } },
            }.ToJsonString());
        }

        if (limit)
        {
            lines.Add("""{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":1796036400}}""");
        }

        lines.Add(error is null
            ? """{"type":"result","subtype":"success","is_error":false,"result":"ok"}"""
            : new JsonObject { ["type"] = "result", ["subtype"] = "error", ["is_error"] = true, ["result"] = error }.ToJsonString());
        File.WriteAllLines(Path.Combine(Root, "out.jsonl"), lines, new UTF8Encoding(false));
    }

    public ClaudeCodeBackend Backend(Func<ClaudeCodeStatus?> status) =>
        new(new ClaudeCodeLocator { Override = Exe }, status) { ExtraEnvironment = Environment, TempRoot = Temp };

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private const string Script = """
        @echo off
        setlocal
        if "%~1"=="--version" (
          echo 9.9.9 ^(Claude Code^)
          exit /b 0
        )
        if "%~1"=="auth" (
          type "%FAKE_DIR%\auth.json"
          exit /b 0
        )
        echo %*> "%FAKE_DIR%\args.txt"
        cd > "%FAKE_DIR%\cwd.txt"
        set > "%FAKE_DIR%\env.txt"
        findstr "^" > "%FAKE_DIR%\stdin.txt"
        if exist "%FAKE_DIR%\mcp.ps1" (
          powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%FAKE_DIR%\mcp.ps1" "%CD%\uebar-mcp.json" "%FAKE_DIR%"
        )
        if exist "%FAKE_DIR%\transcript.flag" (
          set "p=%CD::=-%"
          call set "p=%%p:\=-%%"
          call set "p=%%p:.=-%%"
          call set "p=%%p:_=-%%"
          call set "p=%%p: =-%%"
          call mkdir "%FAKE_DIR%\projects\%%p%%"
          call echo {} > "%FAKE_DIR%\projects\%%p%%\session.jsonl"
        )
        type "%FAKE_DIR%\out.jsonl"
        exit /b 0
        """;
}

/// <summary>The Anthropic API as a fake HTTP handler: records the requests, answers with prepared status and events.</summary>
internal sealed class FakeAnthropic : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    public bool Offline { get; set; }

    public string Stream { get; set; } = Events("Hallo ", "API");

    /// <summary>1.3.0: answers one after the other (tool rounds); when empty, <see cref="Stream"/>.</summary>
    public Queue<string> Streams { get; } = new();

    /// <summary>A streamed message that asks for one tool (maybe text first, then the tool use with its input in two pieces).</summary>
    public static string ToolUse(string id, string name, string inputJson, string? textBefore = null)
    {
        var text = new StringBuilder("event: message_start\ndata: {\"type\":\"message_start\"}\n\n");
        var index = 0;
        if (textBefore is not null)
        {
            Data(text, new JsonObject { ["type"] = "content_block_start", ["index"] = 0, ["content_block"] = new JsonObject { ["type"] = "text", ["text"] = "" } });
            Data(text, new JsonObject { ["type"] = "content_block_delta", ["index"] = 0, ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = textBefore } });
            Data(text, new JsonObject { ["type"] = "content_block_stop", ["index"] = 0 });
            index = 1;
        }

        Data(text, new JsonObject { ["type"] = "content_block_start", ["index"] = index, ["content_block"] = new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = new JsonObject() } });
        var half = inputJson.Length / 2;
        foreach (var part in new[] { inputJson[..half], inputJson[half..] })
        {
            Data(text, new JsonObject { ["type"] = "content_block_delta", ["index"] = index, ["delta"] = new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = part } });
        }

        Data(text, new JsonObject { ["type"] = "content_block_stop", ["index"] = index });
        Data(text, new JsonObject { ["type"] = "message_delta", ["delta"] = new JsonObject { ["stop_reason"] = "tool_use" } });
        Data(text, new JsonObject { ["type"] = "message_stop" });
        return text.ToString();

        static void Data(StringBuilder text, JsonObject data) => text.Append("data: ").Append(data.ToJsonString()).Append("\n\n");
    }

    public string Models { get; set; } = """{"data":[{"id":"claude-opus-5-5","display_name":"Opus 5.5"},{"id":"claude-next-6","display_name":"Next 6"}]}""";

    public static string Events(params string[] pieces)
    {
        var text = new StringBuilder("event: message_start\ndata: {\"type\":\"message_start\"}\n\n");
        foreach (var piece in pieces)
        {
            text.Append("event: content_block_delta\ndata: ")
                .Append(new JsonObject { ["type"] = "content_block_delta", ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = piece } }.ToJsonString())
                .Append("\n\n");
        }

        return text.Append("event: message_stop\ndata: {\"type\":\"message_stop\"}\n\n").ToString();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (Requests)
        {
            Requests.Add((request, body));
        }

        if (Offline)
        {
            throw new HttpRequestException("no route");
        }

        if (Status != HttpStatusCode.OK)
        {
            return new HttpResponseMessage(Status) { Content = new StringContent("""{"type":"error","error":{"type":"x"}}""") };
        }

        var models = request.RequestUri!.AbsolutePath.EndsWith("/v1/models", StringComparison.Ordinal);
        string content;
        lock (Requests)
        {
            content = models ? Models : Streams.Count > 0 ? Streams.Dequeue() : Stream;
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "text/event-stream") };
    }
}

/// <summary>The core's side for the plugin: context with log, background work and the content actions.</summary>
internal sealed class FakeContext : IModuleContext, IContentActions, IUiLanguageInfo, IAssistantRoles
{
    /// <summary>1.5.0: what other plugins offer.</summary>
    public IReadOnlyList<AssistantRoleEntry> Roles { get; set; } = [];

    public Task<IReadOnlyList<AssistantRoleEntry>> GetAssistantRolesAsync(CancellationToken cancellationToken) => Task.FromResult(Roles);

    public string ModuleId => ClaudeModule.ModuleId;

    public IModuleBus Bus => throw new NotSupportedException();

    public FakeLog Logs { get; } = new();

    public IModuleLogger Log => Logs;

    public CancellationToken Stopping => CancellationToken.None;

    public string DataDirectory => Path.GetTempPath();

    public List<Task> Background { get; } = [];

    public List<(string Module, string Action, ContentItem Content, ContentActionStart? Start)> Started { get; } = [];

    public CultureInfo UiCulture => CultureInfo.GetCultureInfo("de-DE");

    public event EventHandler<CultureInfo>? UiCultureChanged { add { } remove { } }

    public void RunBackground(string name, Func<CancellationToken, Task> work)
    {
        lock (Background)
        {
            Background.Add(work(CancellationToken.None));
        }
    }

    public async Task IdleAsync()
    {
        Task[] running;
        lock (Background)
        {
            running = [.. Background];
        }

        await Task.WhenAll(running);
    }

    public void ReportFault(Exception exception, string? operation = null) => throw exception;

    public IReadOnlyList<ContentActionEntry> GetContentActions(ContentKinds kinds) => [];

    public Task<bool> RunContentActionAsync(string moduleId, string actionId, ContentItem content, ContentActionStart? start, CancellationToken cancellationToken)
    {
        Started.Add((moduleId, actionId, content, start));
        return Task.FromResult(true);
    }

    public Task<bool> ChooseContentActionAsync(ContentItem content, ContentActionStart? start, CancellationToken cancellationToken) => Task.FromResult(false);
}

internal sealed class FakeLog : IModuleLogger
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_lines)
            {
                return [.. _lines];
            }
        }
    }

    public void Log(LogLevel level, string message, Exception? exception = null)
    {
        lock (_lines)
        {
            _lines.Add($"[{level}] {message} {exception?.Message}");
        }
    }
}

/// <summary>The answer window as the provider sees it.</summary>
internal sealed class FakeResponse : IContentResponse
{
    public IAgentToolSession? AgentTools { get; init; }

    public IAgentToolSession? RoleTools { get; init; }

    public StringBuilder Text { get; } = new();

    public string? Status { get; private set; }

    public IReadOnlyList<ResponseOption> Options { get; private set; } = [];

    public string? Selected { get; private set; }

    public string? Result { get; private set; }

    public void Append(string markdown) => Text.Append(markdown);

    public void SetText(string markdown)
    {
        Text.Clear();
        Text.Append(markdown);
    }

    public void SetStatus(string? text) => Status = text;

    public void SetOptions(IReadOnlyList<ResponseOption> options, string? selectedId)
    {
        Options = options;
        Selected = selectedId;
    }

    public void SetResultText(string? text) => Result = text;
}
