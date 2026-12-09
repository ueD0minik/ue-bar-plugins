// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

/// <summary>What the quick status of Claude Code says – never a token, an e-mail address or an account name.</summary>
internal sealed record ClaudeCodeStatus(bool Installed, string? Version, bool LoggedIn, string? AuthMethod, string? Subscription, string? ProjectsDirectory)
{
    public static ClaudeCodeStatus Missing { get; } = new(false, null, false, null, null, null);

    /// <summary>The check itself failed (e.g. timed out) – reason for people.</summary>
    public string? Problem { get; init; }
}

/// <summary>Where Claude Code is and how to start it (an .exe directly, the npm .cmd through cmd.exe).</summary>
internal sealed class ClaudeCodeLocator
{
    /// <summary>Tests: a fake Claude Code instead of searching.</summary>
    public string? Override { get; init; }

    public string? Find()
    {
        if (Override is { Length: > 0 } fixedPath)
        {
            return File.Exists(fixedPath) ? fixedPath : null;
        }

        var candidates = new List<string>();
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            candidates.Add(Path.Combine(dir, "claude.exe"));
            candidates.Add(Path.Combine(dir, "claude.cmd"));
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        candidates.Add(Path.Combine(home, ".local", "bin", "claude.exe"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd"));
        foreach (var path in candidates)
        {
            try
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                // a broken PATH entry
            }
        }

        return null;
    }
}

/// <summary>
/// Way A (P3-1): the user's own, unchanged Claude Code with their subscription. ue Bar never sees, stores or reads a
/// Claude.ai token – it only starts <c>claude -p</c> and reads the answer. Every call runs
/// <list type="bullet">
/// <item>without tools (<c>--tools ""</c>: no Bash, no files, no web), without MCP servers (<c>--strict-mcp-config</c>)
/// and without customizations of the user (<c>--safe-mode</c>: no CLAUDE.md, hooks, skills, plugins),</item>
/// <item>in a new, empty temporary folder (no project context), deleted right afterwards,</item>
/// <item>without session files (<c>--no-session-persistence</c>); should a transcript still appear for that folder,
/// it is deleted – only the one of this call, the user's own sessions are never touched,</item>
/// <item>with the image as content of the message (stream-json input) – no image file.</item>
/// </list>
/// With tools (1.3.0, P3-4) the frame stays as narrow, with one own tool source: no built-in tools, only the MCP server
/// of ue Bar for this call (<see cref="McpToolServer"/>, <c>--strict-mcp-config --mcp-config</c>), only its tools allowed
/// without a prompt (<c>--allowedTools mcp__uebar</c>, the app asks the user itself). <c>--safe-mode</c> would switch off
/// every MCP server too, so <c>--setting-sources ""</c> takes its place: no settings, CLAUDE.md, hooks, skills or plugins
/// of the user are loaded.
/// </summary>
internal sealed class ClaudeCodeBackend(ClaudeCodeLocator locator, Func<ClaudeCodeStatus?> lastStatus) : IClaudeBackend
{
    /// <summary>Prefix of the temporary working folders – the start of the plugin removes leftovers.</summary>
    public const string WorkFolderPrefix = "ueBar-claude-";

    public static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(20);

    public ClaudeWay Way => ClaudeWay.ClaudeCode;

    /// <summary>Tests: more environment variables for the process.</summary>
    public IReadOnlyDictionary<string, string>? ExtraEnvironment { get; init; }

    /// <summary>Tests: where the temporary working folders go (default: the user's temp folder).</summary>
    public string? TempRoot { get; init; }

    /// <summary>Arguments of the last call (tests check the rights frame).</summary>
    internal IReadOnlyList<string>? LastArguments { get; private set; }

    /// <summary>Tool calls through the MCP server in the last call (tests).</summary>
    internal int LastToolCalls { get; private set; }

    /// <summary>"Is it installed, is the user logged in?" – <c>claude --version</c> and <c>claude auth status --json</c>, no token files.</summary>
    public async Task<ClaudeCodeStatus> DetectAsync(CancellationToken cancellationToken)
    {
        if (locator.Find() is not { } exe)
        {
            return ClaudeCodeStatus.Missing;
        }

        try
        {
            var version = await RunToEndAsync(exe, ["--version"], null, cancellationToken).ConfigureAwait(false);
            var auth = await RunToEndAsync(exe, ["auth", "status", "--json"], null, cancellationToken).ConfigureAwait(false);
            string? method = null, subscription = null, projects = null;
            var loggedIn = false;
            try
            {
                if (JsonNode.Parse(auth.Output) is JsonObject json)
                {
                    loggedIn = json["loggedIn"]?.GetValueKind() == JsonValueKind.True;
                    method = json["authMethod"]?.GetValue<string>();
                    subscription = json["subscriptionType"]?.GetValue<string>();
                    projects = json["projectsDirectory"]?.GetValue<string>();
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                // older Claude Code without JSON – then we know nothing about the login
            }

            var versionText = version.Output.Trim().Split(' ', 2)[0];
            return new ClaudeCodeStatus(true, versionText.Length > 0 ? versionText : null, loggedIn, method, subscription, projects);
        }
        catch (Exception ex) when (ex is TimeoutException or System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return new ClaudeCodeStatus(true, null, false, null, null, null) { Problem = ex.Message };
        }
    }

    /// <summary>Name of the MCP configuration in the temporary working folder.</summary>
    public const string McpConfigFile = "uebar-mcp.json";

    /// <summary>How long Claude Code waits for one tool (the user may first have to answer the question in the chat).</summary>
    public static readonly TimeSpan ToolTimeout = TimeSpan.FromMinutes(5);

    /// <summary>The command line of a call with tools (1.3.0): only the MCP server of ue Bar, only its tools.</summary>
    public static IReadOnlyList<string> ArgumentsWithTools(string model, string system, string mcpConfig) =>
    [
        "-p",
        "--input-format", "stream-json",
        "--output-format", "stream-json",
        "--verbose",
        "--include-partial-messages",
        "--no-session-persistence",
        "--tools", "",
        "--strict-mcp-config",
        "--mcp-config", mcpConfig,
        "--allowedTools", "mcp__" + McpToolServer.ServerName,
        "--setting-sources", "",
        "--disable-slash-commands",
        "--model", model,
        "--system-prompt", system,
    ];

    /// <summary>The command line of one call – fixed and narrow; only the model changes.</summary>
    public static IReadOnlyList<string> Arguments(string model, string system) =>
    [
        "-p",
        "--input-format", "stream-json",
        "--output-format", "stream-json",
        "--verbose",
        "--include-partial-messages",
        "--no-session-persistence",
        "--tools", "",
        "--strict-mcp-config",
        "--safe-mode",
        "--disable-slash-commands",
        "--model", model,
        "--system-prompt", system,
    ];

    public async Task RunAsync(ClaudeRequest request, Action<string> onText, CancellationToken cancellationToken)
    {
        if (locator.Find() is not { } exe)
        {
            throw new ClaudeException(ClaudeErrorKind.NotInstalled, T["Error_NotInstalled"]);
        }

        if (lastStatus() is { Installed: true, LoggedIn: false, Problem: null })
        {
            throw new ClaudeException(ClaudeErrorKind.NotLoggedIn, T["Error_NotLoggedIn"]);
        }

        var work = Path.Combine(TempRoot ?? Path.GetTempPath(), WorkFolderPrefix + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(work);
        McpToolServer? server = null;
        try
        {
            IReadOnlyList<string> arguments;
            Dictionary<string, string>? environment = null;
            if (request.HasTools)
            {
                // The server lives exactly as long as this call; its address and one-time token go into a file of the
                // temporary folder (a cmd.exe line would lose the quotes of inline JSON).
                server = McpToolServer.Start(request.Tools!, cancellationToken);
                var config = Path.Combine(work, McpConfigFile);
                await File.WriteAllTextAsync(config, server.ConfigJson(), cancellationToken).ConfigureAwait(false);
                arguments = ArgumentsWithTools(request.Model, OneLine(request.System), config);
                var ms = ((long)ToolTimeout.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                environment = new() { ["MCP_TOOL_TIMEOUT"] = ms, ["MCP_TIMEOUT"] = "30000" };
            }
            else
            {
                arguments = Arguments(request.Model, OneLine(request.System));
            }

            LastArguments = arguments;
            var input = Input(request);
            var parser = new StreamParser(onText);
            var result = await RunAsync(exe, arguments, work, input, parser.OnLine, cancellationToken, environment).ConfigureAwait(false);
            parser.Finish(result.ExitCode, result.Error);
            LastToolCalls = server?.Calls ?? 0;
        }
        finally
        {
            if (server is not null)
            {
                await server.DisposeAsync().ConfigureAwait(false);
            }

            Cleanup(work, lastStatus()?.ProjectsDirectory);
        }
    }

    /// <summary>Images in one message to Claude Code (the API allows more; a chat rarely has that many).</summary>
    internal const int MaxImages = 20;

    /// <summary>The whole conversation as one message: Claude Code takes no earlier answers as input, so they travel as text.</summary>
    internal static string Input(ClaudeRequest request)
    {
        var content = new JsonArray();
        var last = request.Messages.LastOrDefault(m => m.FromUser);

        // Claude Code has no earlier messages: every image of the conversation goes with this one (1.1.0: several,
        // oldest first, at most MaxImages – the newest are kept), the earlier text says where they belonged.
        var images = request.Messages.Where(m => m.FromUser).SelectMany(m => m.Images).Where(i => i is { Length: > 0 }).ToList();
        foreach (var png in images.Skip(Math.Max(0, images.Count - MaxImages)))
        {
            content.Add(new JsonObject
            {
                ["type"] = "image",
                ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/png", ["data"] = Convert.ToBase64String(png) },
            });
        }

        var text = new StringBuilder();
        var earlier = request.Messages.Take(Math.Max(0, request.Messages.Count - 1)).ToList();
        if (earlier.Count > 0)
        {
            text.AppendLine("<conversation_so_far>");
            foreach (var message in earlier)
            {
                var attached = message.Images.Count > 0 ? $" ({message.Images.Count} image(s) of the ones above)" : "";
                text.Append(message.FromUser ? "[User] " : "[Assistant] ").Append(message.Text).AppendLine(attached);
            }

            text.AppendLine("</conversation_so_far>").AppendLine();
        }

        text.Append(last?.Text ?? "");
        content.Add(new JsonObject { ["type"] = "text", ["text"] = text.ToString() });
        var line = new JsonObject
        {
            ["type"] = "user",
            ["message"] = new JsonObject { ["role"] = "user", ["content"] = content },
        };
        return line.ToJsonString() + "\n";
    }

    /// <summary>The temporary folder, and a transcript that Claude Code might have written for exactly that folder.</summary>
    internal static void Cleanup(string work, string? projectsDirectory)
    {
        TryDelete(work);
        if (projectsDirectory is { Length: > 0 } projects)
        {
            TryDelete(Path.Combine(projects, ProjectFolderName(work)));
        }
    }

    /// <summary>Claude Code names a project's folder after its path with every other character as '-'.</summary>
    internal static string ProjectFolderName(string path) =>
        string.Concat(Path.GetFullPath(path).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-'));

    /// <summary>Leftovers of earlier calls (e.g. after a crash) in the temp folder.</summary>
    public static int CleanupLeftovers(string? tempRoot = null)
    {
        var removed = 0;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(tempRoot ?? Path.GetTempPath(), WorkFolderPrefix + "*"))
            {
                if (TryDelete(dir))
                {
                    removed++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // temp folder not readable – nothing to do
        }

        return removed;
    }

    private static bool TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // in use – the next start tries again
        }

        return false;
    }

    /// <summary>The system prompt goes on the command line: one line, no characters cmd.exe would read.</summary>
    internal static string OneLine(string text) =>
        string.Join(' ', string.Concat(text.Where(c => c is not ('"' or '%' or '^' or '&' or '|' or '<' or '>' or '!')))
            .Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

    // ------------------------------------------------------------------ processes

    private sealed record Ended(int ExitCode, string Output, string Error);

    private async Task<Ended> RunToEndAsync(string exe, IReadOnlyList<string> arguments, string? work, CancellationToken cancellationToken)
    {
        var output = new StringBuilder();
        using var timeout = new CancellationTokenSource(StatusTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var ended = await RunAsync(exe, arguments, work, null, line => output.AppendLine(line), linked.Token).ConfigureAwait(false);
            return ended with { Output = output.ToString() };
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(T["Error_StatusTimeout"]);
        }
    }

    private async Task<Ended> RunAsync(string exe, IReadOnlyList<string> arguments, string? work, string? input, Action<string> onLine, CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = StartInfo(exe, arguments);
        start.WorkingDirectory = work ?? Path.GetTempPath();
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        foreach (var (key, value) in (environment ?? new Dictionary<string, string>()).Concat(ExtraEnvironment ?? new Dictionary<string, string>()))
        {
            start.Environment[key] = value;
        }

        using var process = new Process { StartInfo = start };
        process.Start();
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None); // read along, so a full pipe never blocks the process

        using var kill = cancellationToken.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // already gone
            }
        });

        try
        {
            var stdin = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false));
            if (input is not null)
            {
                await stdin.WriteAsync(input.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            await stdin.FlushAsync(cancellationToken).ConfigureAwait(false);
            stdin.Close(); // end of input: one turn
        }
        catch (IOException)
        {
            // the process ended before reading – its output says why
        }

        while (await process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            onLine(line);
        }

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        var error = await errors.ConfigureAwait(false);
        return new Ended(process.ExitCode, "", error.Length > 4000 ? error[..4000] : error);
    }

    private static ProcessStartInfo StartInfo(string exe, IReadOnlyList<string> arguments)
    {
        if (!exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) && !exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
        {
            var direct = new ProcessStartInfo(exe);
            foreach (var argument in arguments)
            {
                direct.ArgumentList.Add(argument);
            }

            return direct;
        }

        // npm installs claude.cmd – it needs cmd.exe. /s keeps the quotes as they are; /d skips AutoRun.
        var line = new StringBuilder().Append('"').Append(exe).Append('"');
        foreach (var argument in arguments)
        {
            line.Append(' ').Append('"').Append(argument.Replace("\"", "", StringComparison.Ordinal)).Append('"');
        }

        var viaCmd = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            Arguments = $"/d /s /c \"{line}\"",
        };
        return viaCmd;
    }

    /// <summary>
    /// Reads the stream-json output: text pieces (partial messages), the full answer if no pieces came, the result line
    /// and limit events. Errors become <see cref="ClaudeException"/> with an understandable message.
    /// </summary>
    internal sealed class StreamParser(Action<string> onText)
    {
        private bool _gotText;
        private bool _gotDelta;
        private bool _newMessage;
        private bool _limit;
        private DateTimeOffset? _resetsAt;
        private string? _resultError;
        private bool _result;

        public void OnLine(string line)
        {
            if (line.Length == 0 || line[0] != '{')
            {
                return;
            }

            JsonObject? json;
            try
            {
                json = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException)
            {
                return;
            }

            switch (json?["type"]?.GetValue<string>())
            {
                case "stream_event":
                    if (json["event"] is not JsonObject e)
                    {
                        break;
                    }

                    if (AnthropicApi.Str(e["type"]) == "message_start")
                    {
                        _newMessage = true; // 1.3.0: after a tool, the answer goes on in a new message – a new paragraph
                    }
                    else if (AnthropicApi.Str(e["type"]) == "content_block_delta" && e["delta"] is JsonObject d
                        && AnthropicApi.Str(d["type"]) == "text_delta" && AnthropicApi.Str(d["text"]) is { Length: > 0 } piece)
                    {
                        Emit(piece);
                        _gotDelta = true;
                    }

                    break;
                case "assistant" when !_gotDelta && json["message"] is JsonObject message && message["content"] is JsonArray blocks:
                    _newMessage = true;
                    foreach (var block in blocks.OfType<JsonObject>().Where(b => b["type"]?.GetValue<string>() == "text"))
                    {
                        if (block["text"]?.GetValue<string>() is { Length: > 0 } whole)
                        {
                            Emit(whole);
                        }
                    }

                    break;
                case "rate_limit_event" when json["rate_limit_info"] is JsonObject info:
                    if (info["status"]?.GetValue<string>() == "rejected")
                    {
                        _limit = true;
                    }

                    if (info["resetsAt"] is JsonValue reset && reset.TryGetValue<long>(out var seconds))
                    {
                        _resetsAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
                    }

                    break;
                case "result":
                    _result = true;
                    if (json["is_error"]?.GetValueKind() == JsonValueKind.True)
                    {
                        _resultError = json["result"]?.GetValue<string>() ?? json["subtype"]?.GetValue<string>() ?? "error";
                    }

                    break;
            }
        }

        private void Emit(string piece)
        {
            if (_newMessage && _gotText)
            {
                onText("\n\n");
            }

            _newMessage = false;
            _gotText = true;
            onText(piece);
        }

        public void Finish(int exitCode, string error)
        {
            var text = (_resultError ?? "") + " " + error;
            if (_limit || text.Contains("limit", StringComparison.OrdinalIgnoreCase) && (text.Contains("usage", StringComparison.OrdinalIgnoreCase) || text.Contains("rate", StringComparison.OrdinalIgnoreCase)))
            {
                throw new ClaudeException(ClaudeErrorKind.Limit, _resetsAt is { } at
                    ? T.Format("Error_LimitUntil", at.ToLocalTime().ToString("t", T.Culture))
                    : T["Error_Limit"]);
            }

            if (text.Contains("unknown option", StringComparison.OrdinalIgnoreCase) || text.Contains("unknown argument", StringComparison.OrdinalIgnoreCase))
            {
                throw new ClaudeException(ClaudeErrorKind.TooOld, T["Error_TooOld"]);
            }

            if (text.Contains("login", StringComparison.OrdinalIgnoreCase) || text.Contains("authenticat", StringComparison.OrdinalIgnoreCase) || text.Contains("/login", StringComparison.Ordinal))
            {
                throw new ClaudeException(ClaudeErrorKind.NotLoggedIn, T["Error_NotLoggedIn"]);
            }

            if (_resultError is not null || (exitCode != 0 && !_gotText))
            {
                var detail = (_resultError ?? error).Trim();
                throw new ClaudeException(ClaudeErrorKind.Other, T.Format("Error_ClaudeCode", detail.Length > 200 ? detail[..200] + "…" : detail.Length == 0 ? $"exit {exitCode}" : detail));
            }

            if (!_gotText && !_result)
            {
                throw new ClaudeException(ClaudeErrorKind.Other, T.Format("Error_ClaudeCode", $"exit {exitCode}"));
            }
        }
    }
}
