// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

namespace UeBar.Plugins.Bibliothek.Tests;

/// <summary>What the assistant gets: table of contents, search, reading with limits, extracts.</summary>
public sealed class ContentsTests : IDisposable
{
    private readonly DemoLibrary _library = new();

    public void Dispose() => _library.Dispose();

    [Fact]
    public async Task Table_of_contents_is_generated_with_lines_and_keywords()
    {
        var (role, index) = await _library.IndexAsync();
        var table = Contents.Table(role, index, null);
        Assert.Contains("kapitel-1.md (15 lines)\n", table, StringComparison.Ordinal);
        Assert.Contains("  2.2 Schädlinge 8-12: Blattläuse", table, StringComparison.Ordinal);
        Assert.DoesNotContain("kapitel-1.md", Contents.Table(role, index, "kapitel-2"), StringComparison.Ordinal);
        Assert.StartsWith("No file", Contents.Table(role, index, "../../geheim.txt"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Own_table_of_contents_wins_also_when_files_are_newer()
    {
        var own = Path.Combine(_library.Role(), "inhaltsverzeichnis.txt");
        File.WriteAllText(own, "kapitel-1: alles über das Gießen");
        File.SetLastWriteTimeUtc(own, DateTime.UtcNow.AddDays(-3));
        var store = _library.Store();
        var role = store.Find("garten")!;
        Assert.True(role.OwnContentsOlder);
        Assert.Equal(2, role.Files.Count); // it is no material itself
        var table = Contents.Table(role, await store.IndexAsync(role, default), null);
        Assert.StartsWith("kapitel-1: alles über das Gießen", table, StringComparison.Ordinal);
        Assert.Contains("Not in this table: kapitel-2.txt", table, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_large_table_of_contents_is_shortened_instead_of_cut()
    {
        var folder = _library.Role();
        for (var i = 1; i <= 12; i++)
        {
            File.WriteAllText(
                Path.Combine(folder, $"buch-{i}.txt"),
                string.Join("\n\n", Enumerable.Range(1, 40).Select(n => $"{i}.{n} Thema Nummer {n}\n\nInhalt über Zwiebelgewächse und Lauchzwiebeln.")));
        }

        var store = _library.Store();
        var role = store.Find("garten")!;
        var table = Contents.Table(role, await store.IndexAsync(role, default), null);
        Assert.InRange(table.Length, 200, Contents.MaxRead + 100);
        Assert.All(Enumerable.Range(1, 12), i => Assert.Contains($"buch-{i}.txt", table, StringComparison.Ordinal));
        Assert.Contains("Shortened", table, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Obstbäume", "2.1 Obstbäume schneiden")]
    [InlineData("OBSTBAUM", "2.1 Obstbäume schneiden")]
    [InlineData("obstbaeume", "2.1 Obstbäume schneiden")]
    [InlineData("Wie giesst man richtig?", "1.1 Gießen")]
    [InlineData("Was passiert bei Überdüngung?", "1.2 Düngen")]
    [InlineData("Ueberduengungen", "1.2 Düngen")]
    [InlineData("Blattlaus", "2.2 Schädlinge")]
    [InlineData("Äpfel lagern", "LAGERUNG DER ERNTE")]
    [InlineData("Winterschnittes", "2.1 Obstbäume schneiden")]
    [InlineData("Schere", "2.1 Obstbäume schneiden")]
    public async Task Search_understands_umlauts_case_and_endings(string question, string expected)
    {
        var (_, index) = await _library.IndexAsync();
        Assert.Equal(expected, index.Search(question, 3)[0].Section.Label);
    }

    [Fact]
    public async Task Rare_words_count_more_and_a_section_appears_once()
    {
        var (_, index) = await _library.IndexAsync();
        var hits = index.Search("Wurzeln und Staunässe", 5);
        Assert.Equal("1.1 Gießen", hits[0].Section.Label);
        Assert.Equal("1.2 Düngen", hits[1].Section.Label);
        Assert.True(hits[0].Score > hits[1].Score);
        Assert.Equal(hits.Count, hits.Select(h => h.Section).Distinct().Count());
        Assert.Empty(index.Search("danke, das ist es", 3));
        Assert.Empty(index.Search("", 3));
    }

    [Fact]
    public async Task Results_name_file_section_lines_and_a_short_excerpt()
    {
        var (role, index) = await _library.IndexAsync();
        Assert.Equal(
            "kapitel-2.txt, 2.2 Schädlinge, lines 8-11\n  Blattläuse sitzen auf jungen Trieben. Marienkäfer fressen Blattläuse.",
            Contents.Search(role, index, "Marienkäfer"));
        Assert.StartsWith("Nothing found", Contents.Search(role, index, "Raumschiff"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reading_takes_a_section_with_what_is_below_it_or_lines()
    {
        var (role, index) = await _library.IndexAsync();
        string Read(string file, string? section, int? from = null, int? to = null) => Contents.Read(role, index, file, section, from, to);

        Assert.StartsWith("kapitel-1.md, 1.1 Gießen, lines 7-", Read("kapitel-1", "1.1"), StringComparison.Ordinal);
        Assert.DoesNotContain("Dünger", Read("kapitel-1", "1.1"), StringComparison.Ordinal);
        Assert.Contains("Überdüngung", Read("kapitel-1", "1"), StringComparison.Ordinal);
        Assert.Contains("Marienkäfer", Read("KAPITEL-2.TXT", "schädlinge"), StringComparison.Ordinal);
        Assert.Contains("Marienkäfer", Read("kapitel-2", "2.2 Schädlinge im Garten"), StringComparison.Ordinal);
        Assert.Equal("kapitel-2.txt, lines 5-5\nDer Winterschnitt regt das Wachstum an, der Sommerschnitt bremst es.", Read("kapitel-2", null, 5, 5));
        Assert.Contains("Sections: 2 Bäume", Read("kapitel-2", "9.9"), StringComparison.Ordinal);
        Assert.Contains("only 15 lines", Read("kapitel-1", null, 900), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("..\\..\\geheim.txt")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("rolle.txt")]
    public async Task Reading_never_leaves_the_material(string file)
    {
        File.WriteAllText(Path.Combine(_library.Host, "geheim.txt"), "geheim");
        var (role, index) = await _library.IndexAsync();
        Assert.StartsWith("No file", Contents.Read(role, index, file, null, null, null), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Long_reading_is_cut_with_the_line_to_go_on_and_loses_nothing()
    {
        var all = Enumerable.Range(1, 300).Select(i => $"Zeile {i} mit einem Satz über Gemüse und Kräuter im Beet.").ToList();
        File.WriteAllLines(Path.Combine(_library.Role(), "lang.txt"), all);
        var store = _library.Store();
        var role = store.Find("garten")!;
        var index = await store.IndexAsync(role, default);
        var got = new List<string>();
        int? from = null;
        do
        {
            var text = Contents.Read(role, index, "lang", null, from, null);
            Assert.InRange(text.Length, 1, Contents.MaxRead);
            var lines = text.Split('\n');
            got.AddRange(lines.Where(l => l.StartsWith("Zeile", StringComparison.Ordinal)));
            from = lines[^1].StartsWith("(gekürzt – weiter ab Zeile ", StringComparison.Ordinal) ? got.Count + 1 : null;
            Assert.True(from is null || lines[^1].Contains($"von_zeile={from}", StringComparison.Ordinal));
        }
        while (from is not null);
        Assert.Equal(all, got);
    }

    [Fact]
    public async Task Extracts_are_the_best_three_places_and_a_follow_up_knows_the_question_before()
    {
        var (role, index) = await _library.IndexAsync();
        var material = Contents.Material(role, index, "Welcher Schnitt regt bei Obstbäumen das Wachstum an?", null)!;
        Assert.StartsWith("[kapitel-2.txt, 2.1 Obstbäume schneiden, lines ", material, StringComparison.Ordinal);
        Assert.Contains("Der Winterschnitt regt", material, StringComparison.Ordinal);
        Assert.InRange(material.Split("\n[").Length, 1, 3);
        Assert.Null(Contents.Material(role, index, "Danke!", null));
        Assert.Contains("Winterschnitt", Contents.Material(role, index, "Und ein Beispiel?", "Was macht der Winterschnitt?")!, StringComparison.Ordinal);
    }
}
