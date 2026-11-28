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
        findstr "^" > "%FAKE_DIR%\stdin.txt"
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

        var content = request.RequestUri!.AbsolutePath.EndsWith("/v1/models", StringComparison.Ordinal) ? Models : Stream;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "text/event-stream") };
    }
}

/// <summary>The core's side for the plugin: context with log, background work and the content actions.</summary>
internal sealed class FakeContext : IModuleContext, IContentActions, IUiLanguageInfo
{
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
