// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Globalization;
using System.Text;

namespace UeBar.Plugins.Bibliothek;

/// <summary>
/// The texts of the three tools and of the extracts sent along – short, because every character costs tokens. Notes about
/// limits are part of the result (for the AI).
/// </summary>
internal static class Contents
{
    /// <summary>One table of contents or one reading: at most this many characters.</summary>
    public const int MaxRead = 6_000;

    /// <summary>All material of one answer (ue Bar counts all calls and the extracts).</summary>
    public const int MaxTurn = 30_000;

    /// <summary>The extracts sent with a question.</summary>
    public const int Extracts = 3;

    private const int MaxExtract = 2_300;
    private const int SearchHits = 6;
    private const int ExcerptChars = 220;

    internal enum Detail
    {
        Full,
        FewWords,
        Titles,
        TopTitles,
        Files,
    }

    // ------------------------------------------------------------------ inhalt

    /// <summary>The own table of contents if there is one (files it does not mention are added), otherwise the generated one – as much as fits.</summary>
    public static string Table(LibraryRole role, RoleIndex index, string? file)
    {
        if (file is { Length: > 0 })
        {
            return FindFile(index, file) is { } one ? Fit(new RoleIndex([one]), null) : UnknownFile(index, file);
        }

        if (role.OwnContents is { } own && TextFile.Read(own.Path) is { Problem: FileProblem.None, Lines: { Count: > 0 } lines })
        {
            var text = string.Join('\n', lines);
            var missing = index.Files.Where(f => f.Problem == FileProblem.None && !text.Contains(Path.GetFileNameWithoutExtension(f.Name), StringComparison.OrdinalIgnoreCase)).Select(f => f.Name).ToList();
            var more = missing.Count == 0 ? "" : "\n(Not in this table: " + Clip(string.Join(", ", missing), 1_000) + ")";
            return text.Length + more.Length <= MaxRead ? text + more : Lines(own.Name, "", lines, 1, lines.Count, MaxRead - more.Length) + more;
        }

        return index.Files.Count == 0 ? "This role has no text files yet." : Fit(index, "bibliothek_inhalt with datei shows one file in full.");
    }

    private static string Fit(RoleIndex index, string? hint)
    {
        foreach (var detail in Enum.GetValues<Detail>())
        {
            var text = Generated(index, detail);
            if (text.Length <= MaxRead)
            {
                return detail == Detail.Full || hint is null ? text : $"{text}\n(Shortened. {hint})";
            }
        }

        return Generated(index, Detail.Files)[..MaxRead] + "…\n(Shortened. Use bibliothek_suchen.)";
    }

    /// <summary>"kapitel-03.txt (412 lines)" and per section "  3.2 Rückstellungen 120-188: Garantie, Dotierung".</summary>
    internal static string Generated(RoleIndex index, Detail detail)
    {
        var text = new StringBuilder();
        foreach (var file in index.Files.Where(f => f.Problem == FileProblem.None))
        {
            text.Append(file.Name).Append(CultureInfo.InvariantCulture, $" ({file.Lines} lines)\n");
            if (detail == Detail.Files)
            {
                continue;
            }

            var top = detail == Detail.TopTitles && file.Sections.Count > 0 ? file.Sections.Min(s => s.Level) : int.MaxValue;
            foreach (var section in file.Sections.Where(s => s.Level <= top))
            {
                text.Append("  ").Append(section.Label).Append(CultureInfo.InvariantCulture, $" {section.Start}-{section.End}");
                var words = detail switch { Detail.Full => 6, Detail.FewWords => 2, _ => 0 };
                if (words > 0 && section.Keywords.Count > 0)
                {
                    text.Append(": ").AppendJoin(", ", section.Keywords.Take(words));
                }

                text.Append('\n');
            }
        }

        return text.ToString().TrimEnd();
    }

    // ------------------------------------------------------------------ suchen

    public static string Search(LibraryRole role, RoleIndex index, string words)
    {
        var hits = index.Search(words, SearchHits);
        if (hits.Count == 0)
        {
            return "Nothing found. Try other words (synonyms, the noun) or look at bibliothek_inhalt.";
        }

        var text = new StringBuilder();
        var stems = Words.Stems(words).ToHashSet(StringComparer.Ordinal);
        foreach (var hit in hits)
        {
            text.Append(Place(hit)).Append("\n  ").Append(Excerpt(LinesOf(role, hit.File), hit.Chunk, stems)).Append('\n');
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>"kapitel-03.txt, 3.2 Rückstellungen, lines 120-150".</summary>
    private static string Place(Hit hit) =>
        string.Create(CultureInfo.InvariantCulture, $"{hit.File.Name}, {hit.Section.Label}, lines {hit.Chunk.Start}-{hit.Chunk.End}");

    /// <summary>The line of the piece with most of the words – not its heading, which stands above it anyway.</summary>
    private static string Excerpt(IReadOnlyList<string> lines, Chunk chunk, HashSet<string> stems)
    {
        var best = "";
        var most = -1;
        for (var i = chunk.Start; i <= Math.Min(chunk.End, lines.Count); i++)
        {
            var line = lines[i - 1].Trim();
            if (line.Length == 0 || (i == chunk.Start && chunk.End > chunk.Start && line.Length < 60))
            {
                continue;
            }

            var found = Words.Stems(line).Distinct().Count(s => stems.Contains(s) || stems.Any(q => q.Length >= 5 && s.Contains(q, StringComparison.Ordinal)));
            if (found > most)
            {
                (best, most) = (line, found);
            }
        }

        return Clip(best, ExcerptChars);
    }

    // ------------------------------------------------------------------ lesen

    public static string Read(LibraryRole role, RoleIndex index, string file, string? section, int? from, int? to)
    {
        if (role.OwnContents is { } own && file.Trim().Equals(LibraryStore.ContentsName, StringComparison.OrdinalIgnoreCase))
        {
            var contents = TextFile.Read(own.Path).Lines;
            return Lines(own.Name, "", contents, from ?? 1, to ?? contents.Count, MaxRead);
        }

        if (FindFile(index, file) is not { } found)
        {
            return UnknownFile(index, file);
        }

        if (found.Problem != FileProblem.None)
        {
            return $"{found.Name} can not be read as text.";
        }

        var lines = LinesOf(role, found);
        if (section is { Length: > 0 } && from is null && to is null)
        {
            return FindSection(found, section) is { } range
                ? Lines(found.Name, ", " + range.Label, lines, range.Start, range.End, MaxRead)
                : $"No section \"{Clip(section, 60)}\" in {found.Name}. Sections: {Clip(string.Join("; ", found.Sections.Select(s => s.Label)), 1_500)}";
        }

        var start = from ?? 1;
        return start > lines.Count ? $"{found.Name} has only {lines.Count} lines." : Lines(found.Name, "", lines, start, to ?? lines.Count, MaxRead);
    }

    /// <summary>The section with everything below it (3 → 3.1, 3.2 …): by number, title or part of it.</summary>
    internal static Section? FindSection(IndexedFile file, string wanted)
    {
        var text = wanted.Trim().TrimStart('#', '§').Trim();
        var number = text.TrimEnd('.', ')');
        Func<Section, bool>[] ways =
        [
            s => string.Equals(s.Number, number, StringComparison.OrdinalIgnoreCase),
            s => s.Label.Equals(text, StringComparison.OrdinalIgnoreCase) || s.Title.Equals(text, StringComparison.OrdinalIgnoreCase),
            s => text.Length >= 3 && s.Label.Contains(text, StringComparison.OrdinalIgnoreCase),
            s => s.Number is { } n && text.StartsWith(n + " ", StringComparison.Ordinal), // the number with a title of its own
        ];
        var at = ways.Select(way => file.Sections.ToList().FindIndex(s => way(s))).FirstOrDefault(i => i >= 0, -1);
        if (at < 0)
        {
            return null;
        }

        var section = file.Sections[at];
        var end = section.End;
        for (var i = at + 1; i < file.Sections.Count && IsBelow(file.Sections[i], section); i++)
        {
            end = file.Sections[i].End;
        }

        return section with { End = end };
    }

    private static bool IsBelow(Section section, Section parent) =>
        section.Number is not null && parent.Number is not null
            ? section.Number.StartsWith(parent.Number + ".", StringComparison.Ordinal)
            : section.Level > parent.Level;

    private static string Lines(string file, string section, IReadOnlyList<string> lines, int from, int to, int limit)
    {
        const int Reserve = 160; // for the head and the note
        from = Math.Clamp(from, 1, Math.Max(1, lines.Count));
        to = Math.Clamp(to, from, Math.Max(from, lines.Count));
        var most = limit - Reserve - section.Length - file.Length;
        var body = new StringBuilder();
        var last = from - 1;
        while (last < to && last < lines.Count && (body.Length == 0 || body.Length + lines[last].Length + 1 <= most))
        {
            body.Append(lines[last]).Append('\n');
            last++;
        }

        var head = string.Create(CultureInfo.InvariantCulture, $"{file}{section}, lines {from}-{last}\n");
        var note = last < to ? string.Create(CultureInfo.InvariantCulture, $"(gekürzt – weiter ab Zeile {last + 1}: von_zeile={last + 1}, bis_zeile={to})") : "";
        return (head + body + note).TrimEnd();
    }

    // ------------------------------------------------------------------ extracts sent along

    /// <summary>The best places for a question with their text; null = nothing fits (e.g. "thanks").</summary>
    public static string? Material(LibraryRole role, RoleIndex index, string question, string? before)
    {
        // A short follow-up says little alone.
        var weak = Words.Stems(question).Distinct().Count() < 5 ? before : null;
        var hits = index.Search(question, Extracts, weak);
        if (hits.Count == 0)
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (var hit in hits.Where(h => h.Score >= hits[0].Score * 0.35))
        {
            var body = string.Join('\n', LinesOf(role, hit.File).Skip(hit.Chunk.Start - 1).Take(hit.Chunk.End - hit.Chunk.Start + 1)).Trim();
            text.Append('[').Append(Place(hit)).Append("]\n").Append(Clip(body, MaxExtract)).Append("\n\n");
        }

        return text.ToString().TrimEnd();
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Only files of the index – a name can never lead out of the role's folder.</summary>
    internal static IndexedFile? FindFile(RoleIndex index, string name)
    {
        var wanted = name.Trim().Replace('\\', '/');
        return index.Files.FirstOrDefault(f => f.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? index.Files.FirstOrDefault(f => Path.ChangeExtension(f.Name, null).Equals(wanted, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f.Name).Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? (index.Files.Where(f => wanted.Length >= 2 && f.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).Take(2).ToList() is [var single] ? single : null);
    }

    private static string UnknownFile(RoleIndex index, string name) =>
        $"No file \"{Clip(name, 60)}\". Files: {Clip(string.Join(", ", index.Files.Select(f => f.Name)), 1_500)}";

    private static IReadOnlyList<string> LinesOf(LibraryRole role, IndexedFile file) =>
        role.Files.FirstOrDefault(f => f.Name == file.Name) is { } found ? TextFile.Read(found.Path).Lines : [];

    private static string Clip(string text, int most) => text.Length <= most ? text : text[..most] + "…";
}
