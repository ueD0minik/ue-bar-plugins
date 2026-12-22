// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using UeBar.Sdk;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace UeBar.Plugins.Bibliothek.Tests;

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
        LibraryText.Culture = german;
    }
}

/// <summary>A library in a temporary folder with invented demo material (never anybody's real one).</summary>
internal sealed class DemoLibrary : IDisposable
{
    /// <summary>A word that is only in the material: must never be in the log.</summary>
    public const string Secret = "Quastenflosser";

    public const string RoleText = """
        Name: Demo-Gärtnerei
        Beschreibung: Pflanzen und Pflege (erfunden)
        Kurz: gärtner
        Anweisung:
        Du bist Gärtner.
        Antworte in ganzen Sätzen.
        """;

    public const string Chapter1 = """
        Vorwort zu diesem erfundenen Text.

        # 1 Grundlagen

        Pflanzen brauchen Licht, Wasser und Erde.

        ## 1.1 Gießen

        Gegossen wird am Morgen. Das Gießwasser soll zimmerwarm sein.
        Staunässe schadet den Wurzeln.

        ## 1.2 Düngen

        Der Dünger kommt im Frühjahr in die Erde. Eine Überdüngung verbrennt die Wurzeln.
        Der Quastenflosser ist kein Dünger.
        """;

    public const string Chapter2 = """
        2 Bäume

        2.1 Obstbäume schneiden

        Der Winterschnitt regt das Wachstum an, der Sommerschnitt bremst es.
        Obstbaumschnitte macht man mit einer scharfen Schere.

        2.2 Schädlinge

        Blattläuse sitzen auf jungen Trieben. Marienkäfer fressen Blattläuse.
        Rückstände von Spritzmitteln wäscht der Regen ab.

        LAGERUNG DER ERNTE

        Äpfel lagern kühl und dunkel, getrennt von Kartoffeln.
        """;

    public DemoLibrary()
    {
        Directory.CreateDirectory(Host);
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "uebar-library-" + Guid.NewGuid().ToString("N")[..8]);

    /// <summary>The folder of the "exe".</summary>
    public string Host => Path.Combine(Root, "stick");

    public string User => Path.Combine(Root, "user");

    public string Local => Path.Combine(Root, "local");

    public string Standard => Path.Combine(Host, "bibliothek");

    public string Role(string name = "garten", bool settings = true)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Standard, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "kapitel-1.md"), Chapter1);
        File.WriteAllText(Path.Combine(folder, "kapitel-2.txt"), Chapter2);
        if (settings)
        {
            File.WriteAllText(Path.Combine(folder, "rolle.txt"), RoleText);
        }

        return folder;
    }

    public static IReadOnlyList<string> Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    public async Task<(LibraryRole Role, RoleIndex Index)> IndexAsync(LibraryStore? store = null)
    {
        Role();
        store ??= Store();
        var role = store.Find("garten")!;
        return (role, await store.IndexAsync(role, default));
    }

    public LibraryStore Store(params string[] more) => new(() => new LibraryFolders(Standard, more, Path.Combine(Local, LibraryFolders.CacheName)));

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}

/// <summary>ue Bar as the plugin sees it: bus with described actions, folders, log.</summary>
internal sealed class FakeContext(DemoLibrary library, bool portable = true) : IModuleContext, IHostFolders, IUiLanguageInfo
{
    public FakeBus Tools { get; } = new();

    public string ModuleId => LibraryModule.ModuleId;

    public IModuleBus Bus => Tools;

    public FakeLog Logs { get; } = new();

    public IModuleLogger Log => Logs;

    public CancellationToken Stopping => CancellationToken.None;

    public string DataDirectory => library.Root;

    public string? PortableDirectory => portable ? library.Host : null;

    public string UserDirectory => library.User;

    public string LocalDirectory => library.Local;

    public CultureInfo UiCulture => CultureInfo.GetCultureInfo("de-DE");

    public event EventHandler<CultureInfo>? UiCultureChanged { add { } remove { } }

    public void RunBackground(string name, Func<CancellationToken, Task> work) => _ = Task.Run(() => work(CancellationToken.None));

    public void ReportFault(Exception exception, string? operation = null) => throw exception;
}

internal sealed class FakeBus : IModuleBus, IDescribedBus
{
    public Dictionary<string, (BusActionHandler Handler, BusActionDescription Description)> Actions { get; } = [];

    /// <summary>Calls a tool the way ue Bar does: the role is filled in by the core.</summary>
    public async Task<string> CallAsync(string action, string? role, params (string Name, JsonNode Value)[] arguments)
    {
        var args = new JsonObject();
        foreach (var (name, value) in arguments)
        {
            args[name] = value;
        }

        if (role is not null)
        {
            args[Actions[action].Description.RoleParameter!] = role;
        }

        return (await Actions[action].Handler(new BusCall("claude", action, args), CancellationToken.None))!.GetValue<string>();
    }

    public BusResult PublishAction(string actionId, BusActionHandler handler, BusActionDescription description)
    {
        Actions.Add(actionId, (handler, description));
        return BusResult.Ok();
    }

    public string ModuleId => LibraryModule.ModuleId;

    public BusResult PublishAction(string actionId, BusActionHandler handler, string? description = null) => throw new NotSupportedException();

    public BusResult PublishEvent(string eventId, string? description = null) => throw new NotSupportedException();

    public BusResult RaiseEvent(string eventId, JsonNode? payload = null) => throw new NotSupportedException();

    public BusResult PublishValue(string valueId, JsonNode? initialValue = null, string? description = null) => throw new NotSupportedException();

    public BusResult SetValue(string valueId, JsonNode? value) => throw new NotSupportedException();

    public Task<BusResult> InvokeAsync(string actionId, JsonNode? arguments = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public BusSubscription SubscribeEvent(string eventId, Action<BusEvent> handler) => throw new NotSupportedException();

    public BusResult GetValue(string valueId) => throw new NotSupportedException();

    public BusSubscription SubscribeValue(string valueId, Action<BusValueChanged> handler) => throw new NotSupportedException();

    public IReadOnlyList<BusPublication> GetVisiblePublications() => [];

    public void RequestPermission(string providerModuleId, BusAccess access, string? reason = null) => throw new NotSupportedException();
}

internal sealed class FakeLog : IModuleLogger
{
    private readonly StringBuilder _text = new();

    public string All
    {
        get
        {
            lock (_text)
            {
                return _text.ToString();
            }
        }
    }

    public void Log(LogLevel level, string message, Exception? exception = null)
    {
        lock (_text)
        {
            _text.AppendLine($"[{level}] {message} {exception}");
        }
    }
}
