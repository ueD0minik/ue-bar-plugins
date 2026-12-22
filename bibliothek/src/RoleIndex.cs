// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

namespace UeBar.Plugins.Bibliothek;

/// <summary>One text file of a role in the index; <see cref="Size"/> and <see cref="Changed"/> say whether it is still the same.</summary>
internal sealed record IndexedFile(string Name, long Size, long Changed, int Lines, IReadOnlyList<Section> Sections, IReadOnlyList<Chunk> Chunks, FileProblem Problem)
{
    public bool Is(LibraryFile file) => Name == file.Name && Size == file.Size && Changed == file.Changed;
}

/// <summary>A place the search found.</summary>
internal sealed record Hit(IndexedFile File, Section Section, Chunk Chunk, double Score);

/// <summary>
/// The search index of one role: its files with sections and pieces. Search = BM25 over the pieces; a word also finds
/// compounds with it (Rückstellung → Garantierückstellung) and its parts, with less weight.
/// </summary>
internal sealed class RoleIndex(IReadOnlyList<IndexedFile> files)
{
    private const double K1 = 1.2;
    private const double B = 0.75;
    private const double CompoundWeight = 0.5;
    private const double PartWeight = 0.3;

    /// <summary>At most this many different words of a question (a long marked text: the rarest ones).</summary>
    private const int MaxTerms = 30;

    private readonly Lock _lock = new();
    private Dictionary<string, List<(int File, int Chunk, int Count)>>? _postings;
    private double _averageLength;
    private int _chunkCount;

    public IReadOnlyList<IndexedFile> Files { get; } = files;

    public int SectionCount => Files.Sum(f => f.Sections.Count);

    public int ProblemCount => Files.Count(f => f.Problem != FileProblem.None);

    /// <summary>
    /// The best pieces for the words, at most one per section; <paramref name="weak"/> are words of the question before
    /// (a follow-up like "and an example?") and count less.
    /// </summary>
    public IReadOnlyList<Hit> Search(string query, int most, string? weak = null)
    {
        var postings = Postings();
        if (_chunkCount == 0)
        {
            return [];
        }

        var wanted = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var stem in Words.Stems(query))
        {
            wanted[stem] = 1;
        }

        foreach (var stem in Words.Stems(weak ?? ""))
        {
            wanted.TryAdd(stem, 0.4);
        }

        var scores = new Dictionary<(int File, int Chunk), double>();
        var terms = wanted.Select(w => (Weight: w.Value, Found: Matches(postings, w.Key))).Where(t => t.Found.Count > 0)
            .OrderBy(t => t.Found.Count).Take(MaxTerms);
        foreach (var (weight, found) in terms)
        {
            var idf = Math.Log(1 + ((_chunkCount - found.Count + 0.5) / (found.Count + 0.5)));
            foreach (var (place, count) in found)
            {
                var length = Files[place.File].Chunks[place.Chunk].Length;
                var part = count * (K1 + 1) / (count + (K1 * (1 - B + (B * length / _averageLength))));
                scores[place] = scores.GetValueOrDefault(place) + (weight * idf * part);
            }
        }

        var hits = new List<Hit>();
        foreach (var (place, score) in scores.OrderByDescending(s => s.Value).ThenBy(s => s.Key))
        {
            var file = Files[place.File];
            var chunk = file.Chunks[place.Chunk];
            var section = file.Sections[chunk.Section];
            if (hits.Any(h => ReferenceEquals(h.File, file) && ReferenceEquals(h.Section, section)))
            {
                continue;
            }

            hits.Add(new Hit(file, section, chunk, score));
            if (hits.Count == most)
            {
                break;
            }
        }

        return hits;
    }

    private static Dictionary<(int File, int Chunk), double> Matches(Dictionary<string, List<(int File, int Chunk, int Count)>> postings, string stem)
    {
        var found = new Dictionary<(int, int), double>();
        void Add(string term, double weight)
        {
            foreach (var (file, chunk, count) in postings[term])
            {
                found[(file, chunk)] = found.GetValueOrDefault((file, chunk)) + (weight * count);
            }
        }

        if (postings.ContainsKey(stem))
        {
            Add(stem, 1);
        }

        if (stem.Length >= 5 && !stem.Any(char.IsDigit))
        {
            foreach (var term in postings.Keys)
            {
                if (term.Length > stem.Length && term.Contains(stem, StringComparison.Ordinal))
                {
                    Add(term, CompoundWeight);
                }
                else if (term.Length >= 6 && term.Length < stem.Length && stem.Contains(term, StringComparison.Ordinal))
                {
                    Add(term, PartWeight);
                }
            }
        }

        return found;
    }

    private Dictionary<string, List<(int File, int Chunk, int Count)>> Postings()
    {
        lock (_lock)
        {
            if (_postings is { } known)
            {
                return known;
            }

            var postings = new Dictionary<string, List<(int File, int Chunk, int Count)>>(StringComparer.Ordinal);
            var total = 0L;
            for (var f = 0; f < Files.Count; f++)
            {
                for (var c = 0; c < Files[f].Chunks.Count; c++)
                {
                    _chunkCount++;
                    total += Files[f].Chunks[c].Length;
                    foreach (var (term, count) in Files[f].Chunks[c].Terms)
                    {
                        if (!postings.TryGetValue(term, out var list))
                        {
                            postings[term] = list = [];
                        }

                        list.Add((f, c, count));
                    }
                }
            }

            _averageLength = _chunkCount == 0 ? 1 : (double)total / _chunkCount;
            return _postings = postings;
        }
    }

    // ------------------------------------------------------------------ building

    /// <summary>The index for these files; files that did not change are taken over from <paramref name="before"/>.</summary>
    public static RoleIndex Build(IReadOnlyList<LibraryFile> files, RoleIndex? before, CancellationToken cancellationToken)
    {
        var known = before?.Files.ToDictionary(f => f.Name, StringComparer.Ordinal) ?? [];
        var result = new List<IndexedFile>();
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A file that could not be opened is tried again each time.
            result.Add(known.TryGetValue(file.Name, out var same) && same.Is(file) && same.Problem != FileProblem.Unreadable ? same : Read(file));
        }

        return new RoleIndex(result);
    }

    private static IndexedFile Read(LibraryFile file)
    {
        var (lines, problem) = TextFile.Read(file.Path);
        if (problem != FileProblem.None)
        {
            return new IndexedFile(file.Name, file.Size, file.Changed, 0, [], [], problem);
        }

        var sections = Outline.Sections(lines);
        return new IndexedFile(file.Name, file.Size, file.Changed, lines.Count, Outline.WithKeywords(lines, sections), Outline.Chunks(lines, sections), FileProblem.None);
    }
}
