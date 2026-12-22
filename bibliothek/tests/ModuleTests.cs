// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using UeBar.Sdk;

namespace UeBar.Plugins.Bibliothek.Tests;

/// <summary>The plugin as ue Bar uses it: roles for the chat, tools, settings, log.</summary>
public sealed class ModuleTests : IDisposable
{
    private readonly DemoLibrary _library = new();
    private readonly FakeContext _context;
    private readonly List<string> _opened = [];
    private readonly LibraryModule _module;

    public ModuleTests()
    {
        _context = new FakeContext(_library);
        _module = new LibraryModule(folder =>
        {
            _opened.Add(folder);
            return true;
        });
    }

    public void Dispose() => _library.Dispose();

    private Task StartAsync() => _module.StartAsync(_context, default);

    private static ModuleSettingValues Values(params (string Key, string Value)[] values) => new(values.ToDictionary(v => v.Key, v => v.Value));

    private Task<IReadOnlyList<SettingField>> FieldsAsync() => Task.Run(() => _module.SettingFields);

    private static string Source([CallerFilePath] string path = "") => Path.Combine(Path.GetDirectoryName(path)!, "..", "src");

    [Fact]
    public void Plugin_json_fits_the_module()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Source(), "plugin.json")));
        Assert.Equal(LibraryModule.ModuleId, json.RootElement.GetProperty("id").GetString());
        Assert.Equal("1.12", json.RootElement.GetProperty("sdkVersion").GetString());
        Assert.Equal(typeof(LibraryModule).Assembly.GetName().Name + ".dll", json.RootElement.GetProperty("entryAssembly").GetString());
    }

    [Fact]
    public async Task Roles_are_offered_with_name_short_name_and_instruction()
    {
        _library.Role();
        _library.Role("ohne", settings: false);
        await StartAsync();
        var roles = await _module.GetRolesAsync(default);
        Assert.Equal(("garten", "Demo-Gärtnerei", "gärtner", "Pflanzen und Pflege (erfunden)"), (roles[0].Id, roles[0].Name, roles[0].ShortName, roles[0].Description));
        Assert.Equal(("ohne", "ohne", "ohne", "2 Dateien"), (roles[1].Id, roles[1].Name, roles[1].ShortName, roles[1].Description));

        var garden = (await _module.PrepareRoleAsync(new AssistantRoleTurn("garten") { Question = "Wie gieße ich?" }, default))!;
        Assert.StartsWith("Du bist Gärtner.\nAntworte in ganzen Sätzen.", garden.Instructions, StringComparison.Ordinal);
        Assert.Contains("Quelle:", garden.Instructions, StringComparison.Ordinal);
        Assert.Contains("bibliothek_suchen", garden.ToolInstructions, StringComparison.Ordinal);

        // Without a rolle.txt a neutral instruction; a role that is gone is said to the chat.
        Assert.Contains("expert", (await _module.PrepareRoleAsync(new AssistantRoleTurn("ohne"), default))!.Instructions, StringComparison.Ordinal);
        Assert.Null(await _module.PrepareRoleAsync(new AssistantRoleTurn("weg"), default));
    }

    [Fact]
    public async Task Extracts_are_on_by_default_and_both_switches_work()
    {
        _library.Role();
        await StartAsync();
        var turn = new AssistantRoleTurn("garten") { Question = "Wann wird gegossen?" };
        Assert.Contains("am Morgen", (await _module.PrepareRoleAsync(turn, default))!.Material, StringComparison.Ordinal);

        await _module.ApplySettingsAsync(Values(("treffer", "false"), ("quellen", "false")), default);
        var without = (await _module.PrepareRoleAsync(turn, default))!;
        Assert.Null(without.Material);
        Assert.NotNull(without.ToolInstructions);
        Assert.DoesNotContain("Quelle:", without.Instructions, StringComparison.Ordinal);

        // A marked text ("Frage beantworten") is searched for too.
        await _module.ApplySettingsAsync(Values(), default);
        var marked = await _module.PrepareRoleAsync(new AssistantRoleTurn("garten") { Question = "Beantworte die Frage", Text = "Wer frisst Blattläuse?" }, default);
        Assert.Contains("Marienkäfer", marked!.Material, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tools_are_reading_only_belong_to_the_role_and_have_a_limit()
    {
        _library.Role();
        await StartAsync();
        Assert.Equal(["bibliothek.inhalt", "bibliothek.suchen", "bibliothek.lesen"], _context.Tools.Actions.Keys);
        Assert.All(_context.Tools.Actions.Values, a =>
        {
            Assert.Equal(AgentToolKind.Read, a.Description.Kind);
            Assert.Equal("rolle", a.Description.RoleParameter);
            Assert.Equal(30_000, a.Description.TurnCharLimit);
            Assert.True(a.Description.ReturnsContent);
            Assert.NotEmpty(a.Description.DescribeCall!(new JsonObject())!);
            Assert.DoesNotContain(a.Description.Parameters, p => p.Name == "rolle");
        });

        var bus = _context.Tools;
        Assert.Contains("1.2 Düngen", await bus.CallAsync("bibliothek.inhalt", "garten"), StringComparison.Ordinal);
        Assert.StartsWith("kapitel-1.md, 1.2 Düngen", await bus.CallAsync("bibliothek.suchen", "garten", ("begriffe", "Dünger")), StringComparison.Ordinal);
        Assert.Contains("Frühjahr", await bus.CallAsync("bibliothek.lesen", "garten", ("datei", "kapitel-1"), ("abschnitt", "1.2")), StringComparison.Ordinal);
        Assert.Contains("lines 9-10", await bus.CallAsync("bibliothek.lesen", "garten", ("datei", "kapitel-1"), ("von_zeile", 9), ("bis_zeile", 10)), StringComparison.Ordinal);
        Assert.Contains("not there", await bus.CallAsync("bibliothek.inhalt", null), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settings_show_the_roles_with_files_size_index_and_problems()
    {
        await StartAsync();
        Assert.Contains(await FieldsAsync(), f => f.Key == "none");

        var folder = _library.Role();
        File.WriteAllBytes(Path.Combine(folder, "bild.txt"), [1, 2, 0, 0, 3]);
        File.WriteAllBytes(Path.Combine(folder, "skript.pdf"), [1]);
        var fields = await FieldsAsync();
        var role = Assert.Single(fields, f => f.Key == "role:garten");
        Assert.Equal("Demo-Gärtnerei", role.Label);
        Assert.Contains("3 Dateien · 1 KB · Kurzname: gärtner", role.Description, StringComparison.Ordinal);
        Assert.Contains(folder, role.Description, StringComparison.Ordinal);
        Assert.Contains("Index aktuell, 8 Abschnitte", role.Description, StringComparison.Ordinal);
        Assert.Contains("bild.txt: Datei nicht als Text lesbar", role.Description, StringComparison.Ordinal);
        Assert.Contains("PDF, Word", role.Description, StringComparison.Ordinal);
        Assert.Equal(["refresh", "openFolder", "rebuild", "openCache"], fields.Where(f => f.Kind == SettingFieldKind.Button).Select(f => f.Key));
        Assert.Equal("true", fields.Single(f => f.Key == "treffer").DefaultValue);
    }

    [Fact]
    public async Task Settings_buttons_open_the_folder_and_rebuild_the_index()
    {
        await StartAsync();
        Assert.Null(await _module.RunSettingsActionAsync("openFolder", default));
        Assert.Equal([_library.Standard], _opened);
        Assert.True(Directory.Exists(_library.Standard));

        _library.Role();
        Assert.Equal("Rollen gefunden: 1", await _module.RunSettingsActionAsync("refresh", default));
        Assert.Equal("Fertig – Rollen: 1, Dateien: 2", await _module.RunSettingsActionAsync("rebuild", default));
        Assert.Equal("Fertig – Rollen: 1, Dateien: 2", await _module.RunSettingsActionAsync("rebuild", default));
        Assert.Equal(2, _module.Store.Builds);
        Assert.Null(await _module.RunSettingsActionAsync("openCache", default));
    }

    [Fact]
    public async Task Further_folders_are_used_at_once()
    {
        await StartAsync();
        var more = Path.Combine(_library.Root, "cloud");
        Directory.CreateDirectory(Path.Combine(more, "zwei"));
        File.WriteAllText(Path.Combine(more, "zwei", "a.txt"), "Text");
        var list = new JsonArray(new JsonObject { ["id"] = "a", ["pfad"] = more }, new JsonObject { ["id"] = "b", ["pfad"] = "relativ" }).ToJsonString();
        await _module.ApplySettingsAsync(Values(("ordner", list)), default);
        Assert.Equal(["zwei"], (await _module.GetRolesAsync(default)).Select(r => r.Id));

        await FieldsAsync();
        var row = Assert.Single(_module.GetListRows("ordner", [new Dictionary<string, string> { ["id"] = "a", ["pfad"] = more }]));
        Assert.Equal((more, "Rollen: 1", "a"), (row.Title, row.Detail, row.EntryId));
    }

    [Fact]
    public async Task Log_and_diagnostics_have_no_names_questions_or_material()
    {
        var folder = _library.Role();
        File.WriteAllBytes(Path.Combine(folder, "bild.txt"), [1, 2, 0, 0, 3]);
        await StartAsync();
        await FieldsAsync();
        await _module.PrepareRoleAsync(new AssistantRoleTurn("garten") { Question = "Ist der Quastenflosser ein Dünger?" }, default);
        Assert.Contains(DemoLibrary.Secret, await _context.Tools.CallAsync("bibliothek.lesen", "garten", ("datei", "kapitel-1")), StringComparison.Ordinal);
        await _context.Tools.CallAsync("bibliothek.suchen", "garten", ("begriffe", "Quastenflosser"));
        await _module.RunSettingsActionAsync("rebuild", default);

        var log = _context.Logs.All + string.Join('\n', _module.GetDiagnostics());
        Assert.Contains("Index built: 3 files", log, StringComparison.Ordinal);
        Assert.All(
            new[] { DemoLibrary.Secret, "garten", "Gärtner", "kapitel", "bild", "Dünger", _library.Root },
            secret => Assert.DoesNotContain(secret, log, StringComparison.OrdinalIgnoreCase));
    }
}
