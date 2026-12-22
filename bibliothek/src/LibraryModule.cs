// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using UeBar.Sdk;
using static UeBar.Plugins.Bibliothek.LibraryText;

namespace UeBar.Plugins.Bibliothek;

/// <summary>Texts of the plugin (German and English) in the language of ue Bar.</summary>
internal static class LibraryText
{
    /// <summary>Set from <see cref="IUiLanguageInfo"/> on start; null = current UI culture.</summary>
    public static CultureInfo? Culture { get; set; }

    public static TextCatalog T { get; } = TextCatalog.For(typeof(LibraryText).Assembly, "UeBar.Plugins.Bibliothek", () => Culture);
}

/// <summary>
/// Plugin "bibliothek" (P4-1): expert roles with the user's own material. A role is a folder with text files; the chat of
/// an assistant plugin lets the user choose it (<see cref="IAssistantRoleProvider"/>), and the assistant looks things up with
/// three reading tools. Everything runs on this PC without any AI: table of contents, search index, extracts. The log has
/// numbers only – never names of roles or files, questions or material.
/// </summary>
public sealed class LibraryModule : IModule, IAssistantRoleProvider, ILiveModuleSettings, IModuleSettingsActions, ISettingListPresenter, IModuleDiagnostics
{
    public const string ModuleId = "bibliothek";
    public const string LibraryIcon = "U+E8F1";
    public const string RoleIcon = "U+E7BE";

    private const string RoleArgument = "rolle";
    private const string ExtractsKey = "treffer";
    private const string SourcesKey = "quellen";
    private const string FoldersKey = "ordner";

    /// <summary>How long the settings page waits for the folders (a slow stick) before it shows "is being read".</summary>
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(1.5);

    private readonly Lock _lock = new();
    private readonly Func<string, bool> _openFolder;
    private readonly LibraryStore _store;
    private IModuleContext? _context;
    private LibraryFolders _folders = new("", [], "");
    private IReadOnlyList<string> _more = [];
    private bool _extracts = true;
    private bool _sources = true;
    private Task<IReadOnlyList<RoleState>>? _reading;
    private IReadOnlyList<RoleState> _states = [];
    private int _questions;
    private int _calls;

    public LibraryModule()
        : this(null)
    {
    }

    internal LibraryModule(Func<string, bool>? openFolder)
    {
        _openFolder = openFolder ?? OpenInExplorer;
        _store = new LibraryStore(() => Folders);
    }

    public string Id => ModuleId;

    public string DisplayName => T["Name"];

    public string Icon => LibraryIcon;

    public ModuleStatus Status { get; private set; } = ModuleStatus.Stopped;

    public event EventHandler<ModuleStatus>? StatusChanged;

    public IReadOnlyList<ITileType> TileTypes => [];

    internal LibraryStore Store => _store;

    private LibraryFolders Folders
    {
        get
        {
            lock (_lock)
            {
                return _folders;
            }
        }
    }

    // ------------------------------------------------------------------ lifecycle

    public Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        _context = context;
        if (context is IUiLanguageInfo language)
        {
            Culture = language.UiCulture;
            language.UiCultureChanged += (_, culture) => Culture = culture;
        }

        UpdateFolders();
        PublishTools(context.Bus);

        // The folders are read only when someone needs them (the list of roles, a question, the settings page).
        context.RunBackground("Clean up the cache", _ =>
        {
            var removed = _store.CleanUp(DateTime.UtcNow);
            if (removed > 0)
            {
                context.Log.Info($"Removed {removed} old cache folders");
            }

            return Task.CompletedTask;
        });
        SetStatus(ModuleStatus.Connected);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _context = null;
        SetStatus(ModuleStatus.Stopped);
        return Task.CompletedTask;
    }

    private void SetStatus(ModuleStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

    private void UpdateFolders()
    {
        if (_context is IHostFolders host)
        {
            lock (_lock)
            {
                _folders = LibraryFolders.Of(host, _more);
            }
        }
    }

    // ------------------------------------------------------------------ roles

    public Task<IReadOnlyList<AssistantRole>> GetRolesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssistantRole>>([.. _store.Roles().Select(r => new AssistantRole(r.Id, r.Name)
        {
            Description = r.Settings.Description ?? T.Format("Role_Files", r.Files.Count),
            ShortName = r.ShortName,
            Icon = RoleIcon,
        })]);

    public async Task<AssistantRoleContext?> PrepareRoleAsync(AssistantRoleTurn turn, CancellationToken cancellationToken)
    {
        if (_store.Find(turn.RoleId) is not { } role)
        {
            return null;
        }

        Interlocked.Increment(ref _questions);
        string? material = null;
        if (role.Files.Count > 0)
        {
            var index = await IndexAsync(role, cancellationToken).ConfigureAwait(false);
            if (_extracts)
            {
                var question = string.Join('\n', new[] { turn.Question, turn.Text is { Length: > 4_000 } text ? text[..4_000] : turn.Text }.Where(t => !string.IsNullOrWhiteSpace(t)));
                material = Contents.Material(role, index, question, turn.PreviousQuestion);
            }
        }

        return new AssistantRoleContext(RoleInstructions.Text(role, _sources))
        {
            ToolInstructions = role.Files.Count > 0 ? RoleInstructions.Tools : null,
            Material = material,
        };
    }

    private async Task<RoleIndex> IndexAsync(LibraryRole role, CancellationToken cancellationToken, bool rebuild = false)
    {
        var clock = Stopwatch.StartNew();
        var before = _store.Builds;
        var index = await _store.IndexAsync(role, cancellationToken, rebuild).ConfigureAwait(false);
        if (_store.Builds != before)
        {
            _context?.Log.Info($"Index built: {index.Files.Count} files, {index.SectionCount} sections, {index.ProblemCount} files not readable, {clock.ElapsedMilliseconds} ms");
        }

        return index;
    }

    // ------------------------------------------------------------------ tools

    private void PublishTools(IModuleBus bus)
    {
        bus.PublishDescribedAction("bibliothek.inhalt", (call, ct) => ToolAsync(call, (role, index) => Contents.Table(role, index, Text(call, "datei")), ct),
            Tool("Table of contents of the user's material: files, sections with line ranges, keywords.",
                new AgentToolParameter("datei", AgentParameterType.String, "Only this file") { MaxLength = 200 }) with
            {
                Label = "Table of contents",
                LabelDe = "Inhaltsverzeichnis",
                DescribeCall = _ => T["Step_Contents"],
            });
        bus.PublishDescribedAction("bibliothek.suchen", (call, ct) => ToolAsync(call, (role, index) => Contents.Search(role, index, Text(call, "begriffe") ?? ""), ct),
            Tool("Search the user's material: best places with file, section, lines and a short excerpt.",
                new AgentToolParameter("begriffe", AgentParameterType.String, "Search words in the language of the material, best several technical terms") { Required = true, MaxLength = 300 }) with
            {
                Label = "Search the material",
                LabelDe = "Stoff durchsuchen",
                DescribeCall = args => T.Format("Step_Search", args?["begriffe"]?.ToString() ?? ""),
            });
        bus.PublishDescribedAction("bibliothek.lesen", (call, ct) => ToolAsync(call, (role, index) => Contents.Read(role, index, Text(call, "datei") ?? "", Text(call, "abschnitt"), Number(call, "von_zeile"), Number(call, "bis_zeile")), ct),
            Tool($"Read one place of the user's material (at most {Contents.MaxRead} characters): a section, or lines.",
                new AgentToolParameter("datei", AgentParameterType.String, "File name") { Required = true, MaxLength = 200 },
                new AgentToolParameter("abschnitt", AgentParameterType.String, "Section number or title, e.g. 3.2") { MaxLength = 200 },
                new AgentToolParameter("von_zeile", AgentParameterType.Integer, "First line (instead of a section)") { Minimum = 1 },
                new AgentToolParameter("bis_zeile", AgentParameterType.Integer, "Last line") { Minimum = 1 }) with
            {
                Label = "Read a section",
                LabelDe = "Abschnitt lesen",
                DescribeCall = args => T.Format("Step_Read", string.Join(' ', new[] { args?["datei"]?.ToString(), args?["abschnitt"]?.ToString() ?? args?["von_zeile"]?.ToString() }.Where(p => !string.IsNullOrWhiteSpace(p)))),
            });
    }

    private static BusActionDescription Tool(string summary, params AgentToolParameter[] parameters) => new(summary, AgentToolKind.Read)
    {
        Parameters = parameters,
        RoleParameter = RoleArgument,
        ReturnsContent = true,
        TurnCharLimit = Contents.MaxTurn,
    };

    private async Task<JsonNode?> ToolAsync(BusCall call, Func<LibraryRole, RoleIndex, string> run, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        if (Text(call, RoleArgument) is not { } id || _store.Find(id) is not { } role)
        {
            return "The folder of this role is not there right now.";
        }

        return run(role, await IndexAsync(role, cancellationToken).ConfigureAwait(false));
    }

    private static string? Text(BusCall call, string name) =>
        call.Arguments?[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static int? Number(BusCall call, string name) =>
        call.Arguments?[name] is JsonValue value ? value.TryGetValue<int>(out var number) ? number : value.TryGetValue<double>(out var real) ? (int)real : null : null;

    // ------------------------------------------------------------------ settings

    /// <summary>A role with the state of its index for the settings page.</summary>
    internal sealed record RoleState(LibraryRole Role, RoleIndex? Index);

    public IReadOnlyList<SettingField> SettingFields => Fields(States(out var ready), ready);

    /// <summary>
    /// The roles for the page, their indexes built on the way. Asked for on a background thread it waits a moment for
    /// them; on another one (the app's start) it shows what is known and reads nothing.
    /// </summary>
    private IReadOnlyList<RoleState> States(out bool ready)
    {
        ready = true;
        if (_context is not { } context || !Thread.CurrentThread.IsThreadPoolThread)
        {
            return _states;
        }

        Task<IReadOnlyList<RoleState>> reading;
        lock (_lock)
        {
            if (_reading is not { IsCompleted: false })
            {
                var done = new TaskCompletionSource<IReadOnlyList<RoleState>>(TaskCreationOptions.RunContinuationsAsynchronously);
                _reading = done.Task;
                context.RunBackground("Read the library", async ct =>
                {
                    var states = new List<RoleState>();
                    try
                    {
                        foreach (var role in _store.Roles())
                        {
                            states.Add(new RoleState(role, role.Files.Count == 0 ? null : await IndexAsync(role, ct).ConfigureAwait(false)));
                        }
                    }
                    finally
                    {
                        _states = states;
                        done.TrySetResult(states);
                    }
                });
            }

            reading = _reading;
        }

        if (reading.Wait(PageWait))
        {
            return reading.Result;
        }

        // Slow folder or a lot of material: the roles without the state of their index.
        ready = false;
        return _states;
    }

    private List<SettingField> Fields(IReadOnlyList<RoleState> states, bool ready)
    {
        var fields = new List<SettingField>
        {
            new("info", T["Settings_Roles"], SettingFieldKind.Info, Description: T.Format("Settings_Roles_Hint", Folders.Standard)),
        };
        if (!ready)
        {
            fields.Add(new("reading", "", SettingFieldKind.Info, Description: T["Settings_Reading"]));
        }
        else if (states.Count == 0)
        {
            fields.Add(new("none", "", SettingFieldKind.Info, Description: T["Settings_NoRoles"]));
        }

        fields.AddRange(states.Select(s => new SettingField("role:" + s.Role.Id, s.Role.Name, SettingFieldKind.Info, Description: Describe(s))));
        fields.AddRange(
        [
            new("refresh", "", SettingFieldKind.Button) { ButtonText = T["Settings_Refresh"] },
            new("openFolder", "", SettingFieldKind.Button) { ButtonText = T["Settings_OpenFolder"] },
            new("rebuild", "", SettingFieldKind.Button, Description: T["Settings_Rebuild_Hint"]) { ButtonText = T["Settings_Rebuild"] },
            new("openCache", "", SettingFieldKind.Button, Description: T["Settings_OpenCache_Hint"]) { ButtonText = T["Settings_OpenCache"] },
            new(FoldersKey, T["Settings_Folders"], SettingFieldKind.List, Description: T["Settings_Folders_Hint"])
            {
                AddText = T["Settings_Folders_Add"],
                ItemFields = [new("pfad", T["Settings_Folder"], SettingFieldKind.Folder)],
            },
            new(ExtractsKey, T["Settings_Extracts"], SettingFieldKind.Toggle, "true", T["Settings_Extracts_Hint"]),
            new(SourcesKey, T["Settings_Sources"], SettingFieldKind.Toggle, "true", T["Settings_Sources_Hint"]),
            new("privacy", T["Settings_Privacy"], SettingFieldKind.Info, Description: T["Settings_Privacy_Hint"]),
        ]);
        return fields;
    }

    /// <summary>Folder, files, size, state of the index, and what is wrong with a file.</summary>
    private static string Describe(RoleState state)
    {
        var (role, index) = state;
        var lines = new List<string>
        {
            string.Join(" · ", new[]
            {
                role.Files.Count == 1 ? T["Role_OneFile"] : T.Format("Role_Files", role.Files.Count),
                Size(role.Size),
                role.ShortName is { } name ? T.Format("Role_Short", name) : null,
            }.Where(p => p is not null)),
            role.Folder,
        };
        if (role.Files.Count == 0)
        {
            lines.Add(T["Role_NoFiles"]);
        }
        else if (index is not null)
        {
            lines.Add(T.Format("Role_Index", index.SectionCount));
        }

        if (role.OwnContents is not null)
        {
            lines.Add(T[role.OwnContentsOlder ? "Role_OwnContentsOlder" : "Role_OwnContents"]);
        }

        if (role.OtherFiles > 0)
        {
            lines.Add(T.Format("Role_OtherFiles", role.OtherFiles));
        }

        foreach (var file in (index?.Files ?? []).Where(f => f.Problem != FileProblem.None).Take(5))
        {
            lines.Add(T.Format("Problem_" + file.Problem, file.Name));
        }

        return string.Join('\n', lines);
    }

    internal static string Size(long bytes) => bytes < 1024 * 1024
        ? $"{Math.Max(bytes > 0 ? 1 : 0, bytes / 1024)} KB"
        : (bytes / 1024.0 / 1024.0).ToString("0.0", Culture ?? CultureInfo.CurrentUICulture) + " MB";

    public Task ApplySettingsAsync(ModuleSettingValues values, CancellationToken cancellationToken)
    {
        _extracts = values.GetBool(ExtractsKey, true);
        _sources = values.GetBool(SourcesKey, true);
        lock (_lock)
        {
            _more = [.. values.GetList(FoldersKey).Select(f => f.GetValueOrDefault("pfad")?.Trim()).OfType<string>().Where(p => p.Length > 0 && Path.IsPathFullyQualified(p))];
        }

        UpdateFolders();
        return Task.CompletedTask;
    }

    /// <summary>The further folders with their path as the title (called on the UI thread: nothing is read here).</summary>
    public IReadOnlyList<SettingListRow> GetListRows(string fieldKey, IReadOnlyList<IReadOnlyDictionary<string, string>> entries)
    {
        if (fieldKey != FoldersKey)
        {
            return [];
        }

        var states = _states;
        return [.. entries.Where(e => e.GetValueOrDefault("id") is { Length: > 0 }).Select(e =>
        {
            var path = e.GetValueOrDefault("pfad") ?? "";
            var roles = states.Count(s => path.Length > 0 && (s.Role.Folder.Equals(path, StringComparison.OrdinalIgnoreCase) || path.Equals(Path.GetDirectoryName(s.Role.Folder), StringComparison.OrdinalIgnoreCase)));
            return new SettingListRow(path.Length > 0 ? path : T["Settings_Folder_New"], path.Length == 0 ? null : T.Format("Settings_Folder_Roles", roles), "U+E8B7", EntryId: e["id"]);
        })];
    }

    public async Task<string?> RunSettingsActionAsync(string key, CancellationToken cancellationToken)
    {
        switch (key)
        {
            case "refresh":
                return T.Format("Settings_Found", _store.Roles().Count);

            case "openFolder":
                var folder = Folders.Standard;
                try
                {
                    Directory.CreateDirectory(folder); // only here, because the user asked for it
                }
                catch (Exception ex) when (LibraryStore.IsFileError(ex))
                {
                    return T.Format("Settings_FolderFailed", folder);
                }

                return _openFolder(folder) ? null : T.Format("Settings_FolderFailed", folder);

            case "openCache":
                var cache = Folders.CacheRoot;
                return Directory.Exists(cache) && _openFolder(cache) ? null : T["Settings_NoCache"];

            case "rebuild":
                // Large material may take longer than a settings button waits: it goes on in the background.
                if (_context is not { } context)
                {
                    return null;
                }

                var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                context.RunBackground("Rebuild the index", async ct =>
                {
                    int roles = 0, files = 0, problems = 0;
                    foreach (var role in _store.Roles().Where(r => r.Files.Count > 0))
                    {
                        var index = await IndexAsync(role, ct, rebuild: true).ConfigureAwait(false);
                        (roles, files, problems) = (roles + 1, files + index.Files.Count, problems + index.ProblemCount);
                    }

                    done.TrySetResult(T.Format(problems == 0 ? "Settings_Rebuilt" : "Settings_RebuiltProblems", roles, files, problems));
                });
                var finished = await Task.WhenAny(done.Task, Task.Delay(PageWait, cancellationToken)).ConfigureAwait(false);
                return finished == done.Task ? await done.Task.ConfigureAwait(false) : T["Settings_Rebuilding"];

            default:
                return null;
        }
    }

    private static bool OpenInExplorer(string folder)
    {
        try
        {
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ diagnostics

    public IReadOnlyList<string> GetDiagnostics() =>
    [
        $"Library folders: {Folders.All.Count()} · questions with a role {_questions} · tool calls {_calls} · indexes built {_store.Builds}",
        $"Extracts sent along: {(_extracts ? "on" : "off")} · sources: {(_sources ? "on" : "off")}",
    ];
}

/// <summary>What the AI is told about a role: the user's own instruction and the rules for the material.</summary>
internal static class RoleInstructions
{
    /// <summary>Without a rolle.txt.</summary>
    private const string Neutral = "You are an expert for this subject. Answer precisely and clearly.";

    private const string Rules =
        "The user has their own material for this role; it is the authority. When it covers the question, base the answer on it and use its terms, methods and account numbers. "
        + "When it does not, say so in a few words and answer from general knowledge.";

    private const string Sources =
        "If you used the material, end with one short line in the language of the answer: \"Quelle: <file without ending>, Abschnitt <section>\" "
        + "(English: \"Source: …\"; several: separated by \";\"). Name only places you were really given. No such line when you used none.";

    private const string NoSources = "Do not name files or sections as sources unless the user asks.";

    /// <summary>The order the tools are used in – the point of the plugin: look up first, then read only what fits.</summary>
    public const string Tools =
        "To save tokens: if the extracts in <material> answer the question, answer at once without tools. Otherwise first bibliothek_suchen with several technical terms "
        + "(or bibliothek_inhalt for an overview), then bibliothek_lesen only for the matching sections – never whole files. "
        + "Small talk and questions outside the subject need no tools.";

    public static string Text(LibraryRole role, bool sources)
    {
        var text = role.Settings.Instructions ?? Neutral;
        return role.Files.Count == 0 ? text : $"{text}\n\n{Rules} {(sources ? Sources : NoSources)}";
    }
}
