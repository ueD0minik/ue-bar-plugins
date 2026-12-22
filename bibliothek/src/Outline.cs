// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text.RegularExpressions;

namespace UeBar.Plugins.Bibliothek;

/// <summary>A section of a file: from its heading to the line before the next one (lines count from 1).</summary>
internal sealed record Section(string? Number, string Title, int Level, int Start, int End)
{
    /// <summary>The words that say most about the section (for the table of contents).</summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>"3.2 Rückstellungen" or just the title.</summary>
    public string Label => Number is null ? Title : Title.Length == 0 ? Number : $"{Number} {Title}";
}

/// <summary>A piece of a section the search finds, about a paragraph or two.</summary>
internal sealed record Chunk(int Section, int Start, int End, int Length, IReadOnlyDictionary<string, int> Terms);

/// <summary>Finds headings without any AI: <c>#</c>, numbers like <c>3.2</c>, "Kapitel 3", lines in capitals, underlined lines.</summary>
internal static partial class Outline
{
    private const int ChunkChars = 1_500;
    private const int HardChunkChars = 2_300;

    /// <summary>A file without headings gets parts of about this size.</summary>
    private const int PartChars = 6_000;

    [GeneratedRegex(@"^\s{0,3}(#{1,6})\s+(.+?)\s*#*$")]
    private static partial Regex Hash();

    [GeneratedRegex(@"^\s*(?:§\s*)?(\d{1,3}(?:\.\d{1,3}){0,5})[.)]?\s+(\p{L}.*)$")]
    private static partial Regex Numbered();

    [GeneratedRegex(@"^\s*(Kapitel|Abschnitt|Teil|Lektion|Thema|Chapter|Section|Part|Unit)\s+(\d{1,3}(?:\.\d{1,3})*|[IVX]{1,5})\b\s*[:.–-]?\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Named();

    [GeneratedRegex(@"\.{4,}|(\s\.){3,}|…{2,}|\t\s*\d+\s*$|\s{3,}\d+\s*$")]
    private static partial Regex Leader();

    [GeneratedRegex(@"^\s*(={3,}|-{3,})\s*$")]
    private static partial Regex Underline();

    public static List<Section> Sections(IReadOnlyList<string> lines)
    {
        var heads = new List<(int Line, string? Number, string Title, int Level)>();
        var fenced = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }

            if (!fenced && Heading(lines, i) is { } head)
            {
                heads.Add((i + 1, head.Number, head.Title, head.Level));
            }
        }

        var sections = new List<Section>();
        if (heads.Count == 0)
        {
            return Parts(lines);
        }

        if (heads[0].Line > 1 && lines.Take(heads[0].Line - 1).Any(l => l.Trim().Length > 0))
        {
            sections.Add(new Section(null, FirstWords(lines, 1, heads[0].Line - 1), 1, 1, heads[0].Line - 1));
        }

        for (var h = 0; h < heads.Count; h++)
        {
            var end = h + 1 < heads.Count ? heads[h + 1].Line - 1 : lines.Count;
            sections.Add(new Section(heads[h].Number, heads[h].Title, heads[h].Level, heads[h].Line, end));
        }

        return sections;
    }

    private static (string? Number, string Title, int Level)? Heading(IReadOnlyList<string> lines, int i)
    {
        var line = lines[i];
        var text = line.Trim();
        if (text.Length is < 2 or > 120 || Leader().IsMatch(line))
        {
            return null;
        }

        if (Hash().Match(line) is { Success: true } hash)
        {
            var title = hash.Groups[2].Value.Trim().Trim('*', '_').Trim();
            return Numbered().Match(title) is { Success: true } inner
                ? (inner.Groups[1].Value, inner.Groups[2].Value.Trim(), hash.Groups[1].Length)
                : (null, title, hash.Groups[1].Length);
        }

        var before = i == 0 || lines[i - 1].Trim().Length == 0;
        var after = i + 1 >= lines.Count || lines[i + 1].Trim().Length == 0;
        var sentence = text[^1] is '.' or ',' or ';' or '!' or '?';
        if (Named().Match(text) is { Success: true } named && before && !sentence && text.Length <= 100)
        {
            return (named.Groups[2].Value, named.Groups[3].Value.Trim().Length > 0 ? named.Groups[3].Value.Trim() : named.Groups[1].Value + " " + named.Groups[2].Value, 1);
        }

        if (Numbered().Match(text) is { Success: true } numbered && !sentence && char.IsUpper(numbered.Groups[2].Value[0]) && text.Length <= 100)
        {
            var number = numbered.Groups[1].Value;
            var level = number.Count(c => c == '.') + 1;

            // "3 Rückstellungen" alone in its paragraph is a heading, "1. Erstens" in a list is not.
            if (level > 1 ? before || after : before && after)
            {
                return (number, numbered.Groups[2].Value.Trim(), level);
            }
        }

        if (before && !sentence && text.Length <= 80 && text.Count(char.IsLetter) >= 4 && !text.Any(char.IsLower) && text.Split(' ').Any(w => w.Count(char.IsLetter) >= 4)
            && text.Count(char.IsDigit) <= text.Count(char.IsLetter) / 2)
        {
            return (null, text, 1);
        }

        if (before && !sentence && i + 1 < lines.Count && text.Length <= 100 && Underline().Match(lines[i + 1]) is { Success: true } under && text.Any(char.IsLetter))
        {
            return (null, text, under.Groups[1].Value[0] == '=' ? 1 : 2);
        }

        return null;
    }

    private static List<Section> Parts(IReadOnlyList<string> lines)
    {
        var parts = new List<Section>();
        var start = 1;
        var size = 0;
        for (var i = 1; i <= lines.Count; i++)
        {
            size += lines[i - 1].Length + 1;
            if (i == lines.Count || size >= PartChars && lines[i - 1].Length == 0 || size >= PartChars * 3 / 2)
            {
                if (lines.Skip(start - 1).Take(i - start + 1).Any(l => l.Trim().Length > 0))
                {
                    parts.Add(new Section(null, FirstWords(lines, start, i), 1, start, i));
                }

                (start, size) = (i + 1, 0);
            }
        }

        return parts;
    }

    private static string FirstWords(IReadOnlyList<string> lines, int start, int end)
    {
        var line = lines.Skip(start - 1).Take(end - start + 1).First(l => l.Trim().Length > 0).Trim();
        return line.Length <= 60 ? line : line[..(line.LastIndexOf(' ', 57, 40) is var cut and > 0 ? cut : 57)] + "…";
    }

    /// <summary>The pieces for the search; the headings above a piece count as its words too.</summary>
    public static List<Chunk> Chunks(IReadOnlyList<string> lines, IReadOnlyList<Section> sections)
    {
        var chunks = new List<Chunk>();
        for (var s = 0; s < sections.Count; s++)
        {
            var section = sections[s];
            var parents = new List<string>();
            var level = section.Level;
            for (var p = s - 1; p >= 0 && level > 1; p--)
            {
                if (sections[p].Level < level)
                {
                    parents.Add(sections[p].Title);
                    level = sections[p].Level;
                }
            }

            var start = section.Start;
            var size = 0;
            for (var i = section.Start; i <= section.End; i++)
            {
                size += lines[i - 1].Length + 1;
                var last = i == section.End;
                if (!last && !(size >= ChunkChars && lines[i - 1].Length == 0) && size < HardChunkChars)
                {
                    continue;
                }

                var body = string.Join('\n', lines.Skip(start - 1).Take(i - start + 1));
                var isHead = start == section.Start && i == section.Start && section.Number is not null | section.Title == lines[i - 1].Trim().TrimStart('#', ' ');
                if (body.Trim().Length > 0 && !(isHead && sections.Count > 1))
                {
                    var terms = new Dictionary<string, int>(StringComparer.Ordinal);
                    Count(terms, body, 1);
                    var length = terms.Values.Sum();
                    Count(terms, section.Title, 2);
                    foreach (var parent in parents)
                    {
                        Count(terms, parent, 1);
                    }

                    var end = i;
                    while (end > start && lines[end - 1].Length == 0)
                    {
                        end--;
                    }

                    chunks.Add(new Chunk(s, start, end, Math.Max(1, length), terms));
                }

                (start, size) = (i + 1, 0);
            }
        }

        return chunks;
    }

    private static void Count(Dictionary<string, int> terms, string text, int weight)
    {
        foreach (var stem in Words.Stems(text))
        {
            terms[stem] = terms.GetValueOrDefault(stem) + weight;
        }
    }

    /// <summary>Per section the words that appear often here and rarely in the other sections of the file.</summary>
    public static List<Section> WithKeywords(IReadOnlyList<string> lines, List<Section> sections, int most = 6)
    {
        var counted = sections.Select(s =>
        {
            var words = new Dictionary<string, (int Count, Dictionary<string, int> Forms)>(StringComparer.Ordinal);
            foreach (var (word, stem) in lines.Skip(s.Start - 1).Take(s.End - s.Start + 1).SelectMany(Words.Of))
            {
                // German nouns start with a capital; other words only when they are long.
                if (word.Any(char.IsDigit) || word.Length < (char.IsUpper(word[0]) ? 4 : 9))
                {
                    continue;
                }

                var entry = words.TryGetValue(stem, out var known) ? known : (0, new Dictionary<string, int>(StringComparer.Ordinal));
                entry.Item2[word] = entry.Item2.GetValueOrDefault(word) + 1;
                words[stem] = (entry.Item1 + 1, entry.Item2);
            }

            return words;
        }).ToList();

        var inSections = counted.SelectMany(c => c.Keys).CountBy(k => k).ToDictionary(StringComparer.Ordinal);
        return [.. sections.Select((s, i) =>
        {
            var title = Words.Stems(s.Title).ToHashSet(StringComparer.Ordinal);
            return s with
            {
                Keywords = [.. counted[i].Where(w => !title.Contains(w.Key))
                    .Select(w => (Word: w.Value.Forms.OrderByDescending(f => f.Value).ThenBy(f => f.Key.Length).First().Key,
                        Score: w.Value.Count * Math.Log(1 + ((double)sections.Count / inSections[w.Key]))))
                    .OrderByDescending(w => w.Score).ThenBy(w => w.Word, StringComparer.Ordinal)
                    .Take(most).Select(w => w.Word)],
            };
        })];
    }
}
