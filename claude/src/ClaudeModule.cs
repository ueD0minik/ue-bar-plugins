// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Diagnostics;
using UeBar.Sdk;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

/// <summary>
/// Plugin "claude" (P3-1): Claude in ue Bar – content actions for screenshots, the clipboard history, pins and marked
/// text, a chat (tile, quick command <c>c &lt;question&gt;</c>). Way A: the user's own Claude Code with their subscription
/// (ue Bar never touches a Claude.ai token); way B: an Anthropic API key. Temporary: the conversation lives only in the
/// answer window of ue Bar; nothing is stored, and the log has kind, duration and errors only.
/// </summary>
public sealed class ClaudeModule : IModule, IAgentToolUser, ILiveModuleSettings, IModuleSettingsActions, IContentActionProvider, IQuickCommandProvider, IModuleDiagnostics, ITabTemplateProvider, IEntitySource, ISettingListPresenter
{
    public const string ModuleId = "claude";
    public const string ClaudeIcon = "U+E8BD";
    public const string InstallGuide = "https://code.claude.com/docs/en/setup";

    private readonly Lock _lock = new();
    private readonly ClaudeCodeBackend _claudeCode;
    private readonly AnthropicApi _api;
    private readonly Func<string, IReadOnlyList<string>, bool> _startTerminal;
    private IModuleContext? _context;
    private ClaudeOptions _options = ClaudeOptions.Default;
    private ClaudeCodeStatus? _status;
    private IReadOnlyList<ClaudeModel> _apiModels = [];
    private ModuleStatus _moduleStatus = ModuleStatus.Stopped;
    private int _calls;
    private int _errors;

    public ClaudeModule()
        : this(new ClaudeCodeLocator(), null, null, null)
    {
    }

    internal ClaudeModule(ClaudeCodeLocator locator, AnthropicApi? api, ClaudeCodeBackend? claudeCode, Func<string, IReadOnlyList<string>, bool>? startTerminal)
    {
        _claudeCode = claudeCode ?? new ClaudeCodeBackend(locator, () => _status);
        _api = api ?? new AnthropicApi();
        _startTerminal = startTerminal ?? StartTerminal;
        Locator = locator;
        TileTypes = [new ChatTileType(this), new ChatPanelTileType()];
    }

    internal ClaudeCodeLocator Locator { get; }

    public string Id => ModuleId;

    public string DisplayName => "Claude";

    public string Icon => ClaudeIcon;

    public ModuleStatus Status => _moduleStatus;

    public event EventHandler<ModuleStatus>? StatusChanged;

    public IReadOnlyList<ITileType> TileTypes { get; }

    internal ClaudeOptions Options
    {
        get
        {
            lock (_lock)
            {
                return _options;
            }
        }
    }

    internal ClaudeCodeStatus? ClaudeCodeState => _status;

    internal AnthropicApi Api => _api;

    internal ClaudeCodeBackend ClaudeCode => _claudeCode;

    // ------------------------------------------------------------------ lifecycle

    public Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        _context = context;
        if (context is IUiLanguageInfo language)
        {
            Culture = language.UiCulture;
            language.UiCultureChanged += (_, culture) => Culture = culture;
        }

        var removed = ClaudeCodeBackend.CleanupLeftovers(_claudeCode.TempRoot);
        if (removed > 0)
        {
            context.Log.Info($"Removed {removed} leftover temporary folders");
        }

        SetStatus(new ModuleStatus(ModuleState.Starting, T["Status_Checking"]));
        context.RunBackground("Check Claude Code", ct => RefreshAsync(ct));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _context = null;
        SetStatus(ModuleStatus.Stopped);
        return Task.CompletedTask;
    }

    /// <summary>Checks Claude Code (and with a key the API's model list) and updates the status.</summary>
    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var status = await _claudeCode.DetectAsync(cancellationToken).ConfigureAwait(false);
        _status = status;
        _context?.Log.Info($"Claude Code: {(status.Installed ? $"installed {status.Version}, {(status.LoggedIn ? $"logged in ({status.AuthMethod})" : "not logged in")}" : "not installed")}{(status.Problem is null ? "" : " – check failed")} ({clock.ElapsedMilliseconds} ms)");
        if (_api.HasKey)
        {
            try
            {
                _apiModels = await _api.ListModelsAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ClaudeException ex)
            {
                _context?.Log.Info($"API model list: {ex.Kind}");
            }
        }

        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var way = WayNow();
        SetStatus(way switch
        {
            ClaudeWay.ClaudeCode => new ModuleStatus(ModuleState.Connected, T["Status_ClaudeCode"]),
            ClaudeWay.Api => new ModuleStatus(ModuleState.Connected, T["Status_Api"]),
            _ => new ModuleStatus(ModuleState.Disconnected, NotReadyText()),
        });
    }

    private void SetStatus(ModuleStatus status)
    {
        _moduleStatus = status;
        StatusChanged?.Invoke(this, status);
    }

    // ------------------------------------------------------------------ which way

    /// <summary>The way to use now, or null (nothing usable).</summary>
    internal ClaudeWay? WayNow()
    {
        var options = Options;
        var claudeCodeReady = _status is { Installed: true, LoggedIn: true } || _status is { Installed: true, Problem: not null };
        return options.Way switch
        {
            WayChoice.ClaudeCodeOnly => _status is { Installed: true } ? ClaudeWay.ClaudeCode : null,
            WayChoice.ApiOnly => _api.HasKey ? ClaudeWay.Api : null,
            _ => claudeCodeReady ? ClaudeWay.ClaudeCode : _api.HasKey ? ClaudeWay.Api : _status is null ? ClaudeWay.ClaudeCode : null,
        };
    }

    private string NotReadyText() => Options.Way switch
    {
        WayChoice.ApiOnly => T["Error_NoKey"],
        WayChoice.ClaudeCodeOnly when _status is not { Installed: true } => T["Error_NotInstalled"],
        WayChoice.ClaudeCodeOnly => T["Error_NotLoggedIn"],
        _ when _status is { Installed: true, LoggedIn: false } => T["Error_NotLoggedInOrKey"],
        _ => T["Error_NothingReady"],
    };

    private IClaudeBackend Backend(ClaudeWay way) => way == ClaudeWay.Api ? _api : _claudeCode;

    // ------------------------------------------------------------------ settings

    public IReadOnlyList<SettingField> SettingFields =>
        ClaudeOptions.Fields(_apiModels, StatusLine(), _status is { Installed: true }, Options.ActionsDefault, Skills(refreshAfter: TimeSpan.FromSeconds(30)), RoleChoices());

    // ------------------------------------------------------------------ roles (1.5.0)

    private IReadOnlyList<AssistantRoleEntry> _roles = [];
    private DateTimeOffset _rolesRead = DateTimeOffset.MinValue;

    /// <summary>The roles other plugins offer – read again when older than 30 s (the user may have added a folder).</summary>
    internal async Task<IReadOnlyList<AssistantRoleEntry>> RolesAsync(CancellationToken cancellationToken)
    {
        if (_context is not IAssistantRoles source)
        {
            return [];
        }

        lock (_lock)
        {
            if (DateTimeOffset.UtcNow - _rolesRead < TimeSpan.FromSeconds(30))
            {
                return _roles;
            }
        }

        var found = await source.GetAssistantRolesAsync(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            _roles = found;
            _rolesRead = found.Count > 0 ? DateTimeOffset.UtcNow : DateTimeOffset.MinValue;
        }

        return found;
    }

    /// <summary>
    /// The roles for an action's setting. The page is asked for on a background thread and waits shortly for them; asked
    /// for on another thread (the app's start) the known ones are enough. A chosen role that is not there now stays in the list.
    /// </summary>
    private List<SettingChoice> RoleChoices()
    {
        IReadOnlyList<AssistantRoleEntry> roles;
        lock (_lock)
        {
            roles = _roles;
        }

        if (Thread.CurrentThread.IsThreadPoolThread)
        {
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1.2));
                var reading = RolesAsync(limit.Token);
                if (reading.Wait(TimeSpan.FromSeconds(1.2)))
                {
                    roles = reading.Result;
                }
            }
            catch (AggregateException)
            {
                // the known ones
            }
        }

        var choices = roles.Select(r => new SettingChoice(r.Key, r.Role.Name)).ToList();
        choices.AddRange(Options.Actions.Select(a => a.RoleKey).OfType<string>().Distinct()
            .Where(k => choices.All(c => c.Value != k))
            .Select(k => new SettingChoice(k, T.Format("Settings_RoleMissing", k[(k.IndexOf('/', StringComparison.Ordinal) + 1)..]))));
        return choices;
    }

    // ------------------------------------------------------------------ skills (1.4.0)

    private IReadOnlyList<ClaudeSkill> _skills = [];
    private DateTimeOffset _skillsRead = DateTimeOffset.MinValue;

    /// <summary>Tests: where Claude Code's folder is (default: <see cref="ClaudeSkills.ConfigRoot"/>).</summary>
    internal string? SkillRoot { get; init; }

    /// <summary>The skills of Claude Code – read again when the list is older than <paramref name="refreshAfter"/> (only heads of SKILL.md).</summary>
    internal IReadOnlyList<ClaudeSkill> Skills(TimeSpan refreshAfter)
    {
        lock (_lock)
        {
            if (DateTimeOffset.UtcNow - _skillsRead < refreshAfter)
            {
                return _skills;
            }
        }

        var found = ClaudeSkills.Discover(SkillRoot ?? ClaudeSkills.ConfigRoot());
        lock (_lock)
        {
            _skills = found;
            _skillsRead = DateTimeOffset.UtcNow;
        }

        return found;
    }

    private string StatusLine() => _status switch
    {
        null => T["Status_Checking"],
        { Installed: false } => T["Settings_NotInstalled"],
        { Problem: not null } => T["Settings_CheckFailed"],
        { LoggedIn: true } s => T.Format("Settings_LoggedIn", s.Version ?? "?", s.Subscription is { Length: > 0 } plan ? plan : s.AuthMethod ?? "?"),
        { } s => T.Format("Settings_NotLoggedIn", s.Version ?? "?"),
    };

    public Task ApplySettingsAsync(ModuleSettingValues values, CancellationToken cancellationToken)
    {
        var options = ClaudeOptions.From(values);
        var keyChanged = !string.Equals(options.ApiKey, _api.Key, StringComparison.Ordinal);
        lock (_lock)
        {
            _options = options;
        }

        _api.Key = options.ApiKey;
        if (keyChanged && _context is { } context)
        {
            _apiModels = [];
            if (_api.HasKey)
            {
                context.RunBackground("API models", async ct =>
                {
                    try
                    {
                        _apiModels = await _api.ListModelsAsync(ct).ConfigureAwait(false);
                    }
                    catch (ClaudeException ex)
                    {
                        context.Log.Info($"API model list: {ex.Kind}");
                    }
                });
            }
        }

        if (_context is not null)
        {
            UpdateStatus();
        }

        return Task.CompletedTask;
    }

    public async Task<string?> RunSettingsActionAsync(string key, CancellationToken cancellationToken)
    {
        switch (key)
        {
            case "openClaudeCode" when _status is { Installed: true } && Locator.Find() is { } exe:
                // The login runs completely in Anthropic's own flow in the terminal and the browser – ue Bar reads nothing.
                return _startTerminal(exe, ["auth", "login"]) ? T["Settings_TerminalOpened"] : T["Settings_TerminalFailed"];
            case "openClaudeCode":
                return _startTerminal(InstallGuide, []) ? T["Settings_GuideOpened"] : InstallGuide;
            case "checkClaudeCode":
                await RefreshAsync(cancellationToken).ConfigureAwait(false);
                return StatusLine();
            case "refreshSkills":
                var skills = Skills(TimeSpan.Zero);
                _context?.Log.Info($"Skills: {skills.Count} found ({skills.Count(s => s.Source == SkillSource.Local)} local, "
                    + $"{skills.Count(s => s.Source == SkillSource.ClaudeAi)} claude.ai, {skills.Count(s => s.Source == SkillSource.ClaudeAiPlugin)} plugins of claude.ai)");
                return T.Format("Settings_SkillsRefreshed", skills.Count);
            case "checkApi":
                var (reachable, detail) = await _api.CheckAsync(cancellationToken).ConfigureAwait(false);
                _context?.Log.Info($"API check: reachable {reachable}");
                return detail;
            default:
                return null;
        }
    }

    /// <summary>A new console with <c>claude auth login</c>, or the browser for a web page.</summary>
    private static bool StartTerminal(string target, IReadOnlyList<string> arguments)
    {
        try
        {
            if (target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
                return true;
            }

            var line = $"\"{target}\" {string.Join(' ', arguments)}";
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /k \"{line}\"")
            {
                UseShellExecute = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };
            Process.Start(start)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ content actions

    /// <summary>1.2.0: one list for all places (the user's order and choice), then the chat.</summary>
    public IReadOnlyList<ContentActionInfo> ContentActions => ClaudeActionList.Infos(Options.Actions);

    public IReadOnlyList<SettingListRow> GetListRows(string fieldKey, IReadOnlyList<IReadOnlyDictionary<string, string>> entries) =>
        fieldKey == ClaudeOptions.ActionsKey ? ClaudeActionList.Rows(entries, _roles) : [];

    public TimeSpan ConversationIdleTimeout => Options.IdleTimeout;

    public async Task RunContentActionAsync(ContentActionRequest request, IContentResponse response, CancellationToken cancellationToken)
    {
        var options = Options;
        if (WayNow() is not { } way)
        {
            throw new ClaudeException(ClaudeErrorKind.NoKey, NotReadyText());
        }

        var quick = ClaudeActions.IsQuick(request.ActionId);
        var model = request.OptionId is { Length: > 0 } chosen ? chosen : options.ModelFor(way, quick);
        var choices = ClaudeModels.Known
            .Concat(way == ClaudeWay.Api ? _apiModels : [])
            .Concat(options.CustomModel is { } custom ? [new ClaudeModel(custom, custom)] : [])
            .Append(new ClaudeModel(model, ClaudeModels.LabelOf(model, _apiModels)))
            .DistinctBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
            .Select(m => new ResponseOption(m.Id, m.Label))
            .ToList();
        response.SetOptions(choices, model);
        response.SetStatus(T.Format(way == ClaudeWay.Api ? "Status_AskingApi" : "Status_AskingClaudeCode", ClaudeModels.LabelOf(model, _apiModels)));

        // 1.3.0 (P3-4): the tools ue Bar allows – asked for only now, while sending; null when off or not offered.
        // 1.5.0 (P4-1): with a role also its own tools; an action without other tools gets just these.
        var roleTools = request.Role is null ? null : response.RoleTools;
        var tools = Prompts.UsesTools(request.ActionId) ? response.AgentTools : roleTools;
        // 1.4.0 (P3-5): the ticked skills – Claude Code only, in the actions that may use tools.
        var skills = way == ClaudeWay.ClaudeCode && Prompts.UsesTools(request.ActionId) && options.Skills.Count > 0
            ? ClaudeSkills.Chosen(Skills(TimeSpan.FromMinutes(5)), options.Skills)
            : [];
        var claudeRequest = Prompts.Build(request, model, options.Actions, tools, skills: skills, roleTools: roleTools is { Tools.Count: > 0 });
        var answer = new System.Text.StringBuilder();
        var clock = Stopwatch.StartNew();
        Interlocked.Increment(ref _calls);
        try
        {
            await Backend(way).RunAsync(claudeRequest, piece =>
            {
                answer.Append(piece);
                response.Append(piece);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (ClaudeException ex)
        {
            Interlocked.Increment(ref _errors);
            _context?.Log.Warn($"Action {LogName(request.ActionId)} ({way}, {model}): {ex.Kind} after {clock.Elapsed.TotalSeconds:0.0} s");
            if (ex.Kind is ClaudeErrorKind.NotLoggedIn or ClaudeErrorKind.NotInstalled && _context is { } context)
            {
                context.RunBackground("Check Claude Code", ct => RefreshAsync(ct));
            }

            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _context?.Log.Info($"Action {LogName(request.ActionId)} ({way}, {model}): stopped after {clock.Elapsed.TotalSeconds:0.0} s");
            throw;
        }

        _context?.Log.Info($"Action {LogName(request.ActionId)} ({way}, {model}, {request.Origin}, {request.History.Count} earlier turns, {(claudeRequest.HasTools ? $"{claudeRequest.Tools!.Tools.Count} tools" : "no tools")}{(request.Role is null ? "" : ", with a role")}): {answer.Length} chars in {clock.Elapsed.TotalSeconds:0.0} s");
        if (request.ActionId is ClaudeActions.Translate or ClaudeActions.Correct)
        {
            response.SetResultText(Prompts.ResultOf(answer.ToString()));
        }
    }

    /// <summary>The action for the log – an own action only as "custom" (its name could say something private).</summary>
    private static string LogName(string actionId) => actionId.StartsWith("custom:", StringComparison.Ordinal) ? "custom" : actionId;

    /// <summary>Opens the answer window as a chat (tile, quick command); <paramref name="question"/> is sent at once.</summary>
    internal async Task<bool> OpenChatAsync(string? question, CancellationToken cancellationToken, string? roleKey = null)
    {
        if (_context is not IContentActions actions)
        {
            return false;
        }

        return await actions.RunContentActionAsync(ModuleId, ClaudeActions.Chat, ContentItem.Empty, new ContentActionStart
        {
            Origin = ContentOrigin.Chat,
            Question = string.IsNullOrWhiteSpace(question) ? null : question.Trim(),
            RoleKey = roleKey,
        }, cancellationToken).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ tab (1.1.0)

    /// <summary>Tab template "Claude": one big tile with the core's chat (the same as the chat window).</summary>
    public IReadOnlyList<TabTemplate> TabTemplates =>
    [
        new("claude", T["Tab_Name"])
        {
            Icon = ClaudeIcon,
            Description = T["Tab_Description"],
            Tiles = [new TileConfig { Type = ChatPanelTileType.TypeId, Size = ChatPanelTileType.Default }],
        },
    ];

    // ------------------------------------------------------------------ search (1.2.0)

    public const string ChatEntity = "chat";

    private static readonly string[] SearchWords = ["claude", "chat", "ki", "ai", "assistent", "assistant", "fragen", "ask", "frage"];

    /// <summary>"Claude" for "Add tile" and the quick search (Enter opens the chat).</summary>
    public Task<IReadOnlyList<EntityInfo>> SearchAsync(string query, int maxResults, CancellationToken cancellationToken)
    {
        var text = query.Trim();
        var hit = text.Length == 0 || SearchWords.Any(w => w.StartsWith(text, StringComparison.OrdinalIgnoreCase) || text.Contains(w, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<EntityInfo> result = hit && maxResults > 0 ? [new EntityInfo(ChatEntity, T["Entity_Name"], ClaudeIcon, null, T["Entity_State"], DisplayName)] : [];
        return Task.FromResult(result);
    }

    public async Task ExecuteDefaultActionAsync(string entityId, CancellationToken cancellationToken) =>
        await OpenChatAsync(null, cancellationToken).ConfigureAwait(false);

    public TileConfig? SuggestTile(EntityInfo entity) => new() { Type = ChatTileType.TypeId, Size = ChatTileType.Compact };

    public event EventHandler<EntityInfo>? EntityChanged
    {
        add { }
        remove { }
    }

    // ------------------------------------------------------------------ quick command

    public IReadOnlyList<QuickCommandInfo> QuickCommands => [new("c", T["Quick_Description"], ClaudeIcon) { ArgumentOptional = true }];

    public async Task<QuickCommandResult> ExecuteQuickCommandAsync(string prefix, string argument, CancellationToken cancellationToken)
    {
        // 1.5.0: "c acc How do I …" – the first word may be a role's short name, for this conversation.
        var (role, question) = ClaudeRoles.Split(argument, string.IsNullOrWhiteSpace(argument) ? [] : await RolesAsync(cancellationToken).ConfigureAwait(false));
        var opened = await OpenChatAsync(question, cancellationToken, role?.Key).ConfigureAwait(false);
        return new QuickCommandResult(opened, opened ? T["Quick_Opened"] : T["Quick_Failed"]);
    }

    // ------------------------------------------------------------------ diagnostics

    public IReadOnlyList<string> GetDiagnostics() =>
    [
        $"Claude Code: {(_status is null ? "not checked" : _status.Installed ? $"{_status.Version}, logged in {_status.LoggedIn}" : "not installed")}",
        $"API key: {(_api.HasKey ? (Options.RememberKey ? "set, remembered" : "set, memory only") : "none")}",
        $"Way now: {WayNow()?.ToString() ?? "none"} · calls {_calls}, errors {_errors}",
    ];
}

/// <summary>
/// Tile "Claude" (1.2.0: in "Add tile", in every tab): 1x1 and 2x1 – a tap opens the chat window; 4x1 – a field and
/// "Open chat" (sending opens the answer in the chat window); 4x3 – the chat itself, the same one as in the tab "Claude".
/// </summary>
internal sealed class ChatTileType(ClaudeModule module) : ITileType
{
    public const string TypeId = "claude.chat";

    /// <summary>Small with a field (the default from "Add tile").</summary>
    public static readonly TileSize Compact = new(4, 1);

    /// <summary>Big: the chat with history and images, more compact than the tab.</summary>
    public static readonly TileSize Big = new(4, 3);

    public string Id => TypeId;

    public string DisplayName => T["Tile_Name"];

    public string Icon => ClaudeModule.ClaudeIcon;

    public IReadOnlyList<TileSize> AllowedSizes => [TileSize.Small, TileSize.Wide, Compact, Big];

    public TileSize DefaultSize => Compact;

    public IReadOnlyList<TileSlot> Slots => [];

    public TileModel CreateTile(TileConfig config)
    {
        var tile = new TileModel { Title = DisplayName, Icon = Icon };
        if (config.Size.Columns >= 3 || config.Size.Rows >= 2)
        {
            tile.Elements.Add(new ChatElement { Id = "chat", ActionId = ClaudeActions.Chat, Placeholder = T["Panel_Placeholder"] });
            return tile;
        }

        tile.StateText = config.Size == TileSize.Wide ? T["Tile_Hint"] : null;
        tile.Elements.Add(new TapAction { Id = "chat", Label = T["Tile_Open"] });
        tile.Handler = new DelegateInteractionHandler(async (_, _, ct) => await module.OpenChatAsync(null, ct).ConfigureAwait(false));
        return tile;
    }
}

/// <summary>
/// Tile "Claude chat" (1.1.0, tab template "Claude"): the core's chat inside the tile (<see cref="ChatElement"/>) –
/// history, input field, images and quick actions. The conversation lives in ue Bar's memory while it runs, is
/// forgotten after the idle time and never stored.
/// </summary>
internal sealed class ChatPanelTileType : ITileType
{
    public const string TypeId = "claude.chatpanel";

    /// <summary>As wide as the grid (too wide tiles are cut to it) and four rows high.</summary>
    public static readonly TileSize Default = new(6, 4);

    public string Id => TypeId;

    public string DisplayName => T["Panel_Name"];

    public string Icon => ClaudeModule.ClaudeIcon;

    public IReadOnlyList<TileSize> AllowedSizes => [new TileSize(6, 3), Default, new TileSize(6, 5), new TileSize(6, 6)];

    public TileSize DefaultSize => Default;

    public IReadOnlyList<TileSlot> Slots => [];

    public TileModel CreateTile(TileConfig config)
    {
        var tile = new TileModel { Title = "Claude", Icon = Icon };
        tile.Elements.Add(new ChatElement { Id = "chat", ActionId = ClaudeActions.Chat, Placeholder = T["Panel_Placeholder"] });
        return tile;
    }
}
