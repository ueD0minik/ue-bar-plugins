// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;
using UeBar.Sdk;

namespace UeBar.Plugins.Bibliothek.Tests;

/// <summary>Reading: text files, rolle.txt, headings.</summary>
public sealed class ReadingTests
{
    [Fact]
    public void Text_files_are_read_as_utf8_ansi_and_utf16()
    {
        const string Text = "Übergröße: Fußnägel – 5 €";
        Assert.Equal(Text, TextFile.Decode(Encoding.UTF8.GetBytes(Text)));
        Assert.Equal(Text, TextFile.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Text)]));
        Assert.Equal(Text, TextFile.Decode(CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(Text)));
        Assert.Equal(Text, TextFile.Decode([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Text)]));
        Assert.Null(TextFile.Decode([0x50, 0x4B, 3, 4, 0, 0, 0, 8, 0, 1, 2]));
    }

    [Fact]
    public void A_paragraph_in_one_long_line_loses_nothing()
    {
        var text = string.Concat(Enumerable.Repeat("Das ist ein ganzer Satz mit einigen Wörtern. ", 100)).TrimEnd();
        var lines = TextFile.Lines(text);
        Assert.True(lines.Count > 3);
        Assert.All(lines, l => Assert.True(l.Length <= TextFile.MaxLine));
        Assert.All(lines, l => Assert.EndsWith(".", l, StringComparison.Ordinal));
        Assert.Equal(text, string.Join(' ', lines));
    }

    [Fact]
    public void Role_file_is_read_and_everything_in_it_is_optional()
    {
        var role = RoleFile.Parse(DemoLibrary.RoleText.ReplaceLineEndings("\n").Split('\n'));
        Assert.Equal("Demo-Gärtnerei", role.Name);
        Assert.Equal("Pflanzen und Pflege (erfunden)", role.Description);
        Assert.Equal("gärtner", role.ShortName);
        Assert.Equal("Du bist Gärtner.\nAntworte in ganzen Sätzen.", role.Instructions);

        Assert.Equal(RoleFile.Empty, RoleFile.Parse([]));
        Assert.Equal("Nur eine Anweisung.", RoleFile.Parse(["Nur eine Anweisung."]).Instructions);
        Assert.Equal("zwei-worte", RoleFile.Parse(["Kurz: zwei worte"]).ShortName);
        Assert.Null(RoleFile.Parse(["Name: Nur Name"]).Instructions);
        Assert.Equal("sofort", RoleFile.Parse(["ANWEISUNG: sofort"]).Instructions);
    }

    [Fact]
    public void Headings_with_hash_numbers_and_capitals_are_found()
    {
        var first = Outline.Sections(DemoLibrary.Lines(DemoLibrary.Chapter1));
        Assert.Equal(["Vorwort zu diesem erfundenen Text.", "1 Grundlagen", "1.1 Gießen", "1.2 Düngen"], first.Select(s => s.Label));
        Assert.Equal([1, 3, 7, 12], first.Select(s => s.Start));
        Assert.Equal([2, 6, 11, 15], first.Select(s => s.End));

        var second = Outline.Sections(DemoLibrary.Lines(DemoLibrary.Chapter2));
        Assert.Equal(["2 Bäume", "2.1 Obstbäume schneiden", "2.2 Schädlinge", "LAGERUNG DER ERNTE"], second.Select(s => s.Label));
        Assert.Equal([1, 2, 2, 1], second.Select(s => s.Level));
    }

    [Theory]
    [InlineData("1. Erstens das hier machen\n2. Zweitens das hier")] // a list
    [InlineData("Im Jahr\n1995 Wurde das Haus gebaut und dann\nverkauft")]
    [InlineData("\nABC 123\n")]
    [InlineData("3.2 Bäume ........ 17\n3.3 Sträucher ........ 19")] // a printed table of contents
    [InlineData("```\n# comment\n```\nText")]
    public void Other_lines_are_no_headings(string text) => Assert.Single(Outline.Sections(text.Split('\n')));

    [Fact]
    public void A_file_without_headings_gets_parts()
    {
        var lines = Enumerable.Range(1, 400).SelectMany(i => new[] { $"das ist absatz {i} mit etwas text und noch mehr text darin.", "" }).ToList();
        var sections = Outline.Sections(lines);
        Assert.InRange(sections.Count, 3, 6);
        Assert.Equal(1, sections[0].Start);
        Assert.Equal(lines.Count, sections[^1].End);
        Assert.All(sections.Zip(sections.Skip(1)), p => Assert.Equal(p.First.End + 1, p.Second.Start));
    }

    [Fact]
    public void Chapters_sort_like_people_do() =>
        Assert.Equal(["kapitel-1", "kapitel-2", "kapitel-10", "kapitel-10a"], new[] { "kapitel-10a", "kapitel-10", "kapitel-2", "kapitel-1" }.Order(Comparer<string>.Create(NaturalOrder.Compare)));
}

/// <summary>Finding roles and the index in the cache.</summary>
public sealed class StoreTests : IDisposable
{
    private readonly DemoLibrary _library = new();

    public void Dispose() => _library.Dispose();

    [Fact]
    public void Standard_folder_is_next_to_a_portable_exe_and_in_the_user_folder_when_installed()
    {
        Assert.Equal(_library.Standard, LibraryFolders.Of(new FakeContext(_library), []).Standard);
        Assert.Equal(Path.Combine(_library.User, "bibliothek"), LibraryFolders.Of(new FakeContext(_library, portable: false), []).Standard);
        Assert.Equal(Path.Combine(_library.Local, "bibliothek-cache"), LibraryFolders.Of(new FakeContext(_library), []).CacheRoot);
    }

    [Fact]
    public void Roles_come_from_all_folders_and_a_missing_folder_is_no_error()
    {
        Assert.Empty(_library.Store().Roles());
        Assert.False(Directory.Exists(_library.Standard)); // looking creates nothing

        _library.Role("garten");
        _library.Role("ohne einstellungen", settings: false);
        Directory.CreateDirectory(Path.Combine(_library.Standard, "Neuer Ordner"));
        var more = Path.Combine(_library.Root, "cloud");
        Directory.CreateDirectory(Path.Combine(more, "garten"));
        File.WriteAllText(Path.Combine(more, "garten", "a.txt"), "Text");
        File.WriteAllBytes(Path.Combine(more, "garten", "a.pdf"), [1]);
        var single = Directory.CreateDirectory(Path.Combine(_library.Root, "einzeln")).FullName;
        File.WriteAllText(Path.Combine(single, "rolle.txt"), "Name: Einzelne");

        var roles = _library.Store(more, single, Path.Combine(_library.Root, "gibt es nicht")).Roles();
        Assert.Equal(["garten", "ohne einstellungen", "garten-2", "einzeln"], roles.Select(r => r.Id));
        Assert.Equal(["Demo-Gärtnerei", "ohne einstellungen", "garten", "Einzelne"], roles.Select(r => r.Name));
        Assert.Equal(["gärtner", "ohne-einstellungen", "garten", "einzeln"], roles.Select(r => r.ShortName));
        Assert.Equal(["kapitel-1.md", "kapitel-2.txt"], roles[0].Files.Select(f => f.Name));
        Assert.Equal(1, roles[2].OtherFiles);
    }

    [Fact]
    public async Task Index_is_in_the_cache_and_built_again_only_for_changed_files()
    {
        var store = _library.Store();
        var (role, index) = await _library.IndexAsync(store);
        var before = Directory.GetFiles(_library.Standard, "*", SearchOption.AllDirectories);
        Assert.Equal(1, store.Builds);
        Assert.Same(index, await store.IndexAsync(store.Find("garten")!, default));

        // The next start takes it from the cache.
        var next = _library.Store();
        Assert.NotNull(next.Current(next.Find("garten")!));
        var loaded = await next.IndexAsync(next.Find("garten")!, default);
        Assert.Equal(0, next.Builds);
        Assert.Equal(index.Search("Blattläuse", 1)[0].Section.Label, loaded.Search("Blattläuse", 1)[0].Section.Label);

        File.WriteAllText(Path.Combine(role.Folder, "kapitel-2.txt"), "2.9 Pilze\n\nPilze mögen es feucht.\n");
        var changed = next.Find("garten")!;
        Assert.Null(next.Current(changed));
        var updated = await next.IndexAsync(changed, default);
        Assert.Equal(1, next.Builds);
        Assert.Same(loaded.Files[0], updated.Files[0]); // the other file was not read again
        Assert.Equal("2.9 Pilze", updated.Search("Pilz", 1)[0].Section.Label);
        Assert.Empty(updated.Search("Blattläuse", 1));

        // Nothing was written next to the material.
        Assert.Equal(before, Directory.GetFiles(_library.Standard, "*", SearchOption.AllDirectories));
        Assert.StartsWith(_library.Local, next.CacheOf(changed), StringComparison.Ordinal);
        Assert.Contains("2.9 Pilze", File.ReadAllText(Path.Combine(next.CacheOf(changed), "inhaltsverzeichnis.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Write_protected_files_and_a_damaged_cache_work()
    {
        var folder = _library.Role();
        foreach (var file in Directory.GetFiles(folder))
        {
            File.SetAttributes(file, FileAttributes.ReadOnly);
        }

        var store = _library.Store();
        var role = store.Find("garten")!;
        Assert.NotEmpty((await store.IndexAsync(role, default)).Search("Dünger", 1));

        File.WriteAllText(Path.Combine(store.CacheOf(role), "index.json"), "{ broken");
        var next = _library.Store();
        Assert.NotEmpty((await next.IndexAsync(next.Find("garten")!, default)).Search("Dünger", 1));
        Assert.Equal(1, next.Builds);

        // Even without a place for the cache.
        var none = new LibraryStore(() => new LibraryFolders(_library.Standard, [], Path.Combine(folder, "rolle.txt", "cache")));
        Assert.NotEmpty((await none.IndexAsync(none.Find("garten")!, default)).Search("Dünger", 1));
    }

    [Fact]
    public async Task Unreadable_files_are_named_and_the_others_work()
    {
        var folder = _library.Role();
        File.WriteAllBytes(Path.Combine(folder, "bild.txt"), [1, 2, 0, 0, 3]);
        var store = _library.Store();
        var role = store.Find("garten")!;
        using (File.Open(Path.Combine(folder, "kapitel-2.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var locked = await store.IndexAsync(role, default);
            Assert.Equal([FileProblem.NotText, FileProblem.None, FileProblem.Unreadable], locked.Files.Select(f => f.Problem));
        }

        var index = await store.IndexAsync(role, default); // free again: read again
        Assert.Equal([FileProblem.NotText, FileProblem.None, FileProblem.None], index.Files.Select(f => f.Problem));
        Assert.Contains("can not be read", Contents.Read(role, index, "bild.txt", null, null, null), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Old_cache_of_roles_that_are_gone_is_removed()
    {
        var store = _library.Store();
        var (role, _) = await _library.IndexAsync(store);
        var gone = Directory.CreateDirectory(Path.Combine(store.Folders.CacheRoot, "weg-123")).FullName;
        Assert.Equal(0, store.CleanUp(DateTime.UtcNow));
        Assert.Equal(1, store.CleanUp(DateTime.UtcNow.AddDays(100)));
        Assert.False(Directory.Exists(gone));
        Assert.True(Directory.Exists(store.CacheOf(role)));
    }
}
