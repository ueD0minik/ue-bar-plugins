// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UeBar.Sdk;

namespace UeBar.Plugins.Bibliothek;

/// <summary>A text file of a role; <see cref="Name"/> is relative to the role's folder, with "/".</summary>
internal sealed record LibraryFile(string Name, string Path, long Size, long Changed);

/// <summary>A role found in a library folder.</summary>
internal sealed record LibraryRole(string Id, string Folder, RoleFile Settings, IReadOnlyList<LibraryFile> Files, LibraryFile? OwnContents, int OtherFiles)
{
    public string FolderName => Path.GetFileName(Folder);

    public string Name => Settings.Name ?? FolderName;

    public string? ShortName => Settings.ShortName ?? RoleFile.OneWord(FolderName);

    public long Size => Files.Sum(f => f.Size);

    /// <summary>The own table of contents is older than a file.</summary>
    public bool OwnContentsOlder => OwnContents is { } own && Files.Any(f => f.Changed > own.Changed);
}

/// <summary>Where the roles are: the standard folder and the user's further ones.</summary>
internal sealed record LibraryFolders(string Standard, IReadOnlyList<string> More, string CacheRoot)
{
    public const string FolderName = "bibliothek";
    public const string CacheName = "bibliothek-cache";

    /// <summary>Portable: next to the exe. Installed: in ue Bar's folder of the user. The cache is always on this PC.</summary>
    public static LibraryFolders Of(IHostFolders host, IReadOnlyList<string> more) => new(
        Path.Combine(host.PortableDirectory ?? host.UserDirectory, FolderName),
        more,
        Path.Combine(host.LocalDirectory, CacheName));

    public IEnumerable<string> All => More.Prepend(Standard).Distinct(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The library: finds the roles (only when asked – nothing watches the folders), keeps an index per role in the cache
/// folder of this PC and builds anew only what changed. Never writes into a library folder (a write-protected stick works).
/// </summary>
internal sealed class LibraryStore(Func<LibraryFolders> folders)
{
    public const string ContentsName = "inhaltsverzeichnis.txt";
    private const string IndexName = "index.json";
    private const int CacheVersion = 1;
    private const int MaxFiles = 500;

    private static readonly TimeSpan UnusedCache = TimeSpan.FromDays(90);

    private readonly SemaphoreSlim _building = new(1, 1);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, WeakReference<RoleIndex>> _loaded = new(StringComparer.OrdinalIgnoreCase);

    public LibraryFolders Folders => folders();

    /// <summary>How often an index was built (tests: not again without a change).</summary>
    internal int Builds { get; private set; }

    // ------------------------------------------------------------------ finding

    public IReadOnlyList<LibraryRole> Roles()
    {
        var roles = new List<LibraryRole>();
        foreach (var role in Folders.All.SelectMany(RoleFolders).Select(TryRead).OfType<LibraryRole>())
        {
            // The same folder name in another library folder: the first keeps the name.
            var id = role.Id;
            for (var n = 2; roles.Any(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)); n++)
            {
                id = $"{role.Id}-{n}";
            }

            roles.Add(role with { Id = id });
        }

        return roles;
    }

    public LibraryRole? Find(string roleId) => Roles().FirstOrDefault(r => string.Equals(r.Id, roleId, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<string> RoleFolders(string root)
    {
        try
        {
            if (!Directory.Exists(root))
            {
                return [];
            }

            // A further folder may be a role itself (it has a rolle.txt).
            if (File.Exists(Path.Combine(root, RoleFile.FileName)))
            {
                return [Path.TrimEndingDirectorySeparator(root)];
            }

            return [.. Directory.EnumerateDirectories(root, "*", new EnumerationOptions { IgnoreInaccessible = true })
                .Where(d => Path.GetFileName(d)[0] is not ('.' or '_'))
                .OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return [];
        }
    }

    private static LibraryRole? TryRead(string folder)
    {
        try
        {
            var files = new List<LibraryFile>();
            LibraryFile? contents = null;
            LibraryFile? settings = null;
            var others = 0;
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            foreach (var info in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                var name = Path.GetRelativePath(folder, info.FullName).Replace('\\', '/');
                var file = new LibraryFile(name, info.FullName, info.Length, info.LastWriteTimeUtc.Ticks);
                if (name.Equals(RoleFile.FileName, StringComparison.OrdinalIgnoreCase))
                {
                    settings = file;
                }
                else if (name.Equals(ContentsName, StringComparison.OrdinalIgnoreCase))
                {
                    contents = file;
                }
                else if (info.Extension.ToLowerInvariant() is not (".txt" or ".md"))
                {
                    others++;
                }
                else if (files.Count < MaxFiles)
                {
                    files.Add(file);
                }
            }

            // An empty folder is no role (e.g. "New folder").
            if (files.Count + others == 0 && settings is null)
            {
                return null;
            }

            files.Sort((a, b) => NaturalOrder.Compare(a.Name, b.Name));
            var role = settings is null ? RoleFile.Empty : RoleFile.Parse(TextFile.Read(settings.Path).Lines);
            return new LibraryRole(Path.GetFileName(folder), folder, role, files, contents, others);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ index

    /// <summary>The index of the role as its files are now: from memory, from the cache, or built (only what changed).</summary>
    public async Task<RoleIndex> IndexAsync(LibraryRole role, CancellationToken cancellationToken, bool rebuild = false)
    {
        await _building.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var before = rebuild ? null : Known(role);
            if (before is not null && Fits(before, role))
            {
                return before;
            }

            var index = RoleIndex.Build(role.Files, before, cancellationToken);
            Builds++;
            Save(role, index);
            Keep(role, index);
            return index;
        }
        finally
        {
            _building.Release();
        }
    }

    /// <summary>The index if there is one that fits the files as they are (for the settings page; builds nothing).</summary>
    public RoleIndex? Current(LibraryRole role) => Known(role) is { } index && Fits(index, role) ? index : null;

    private static bool Fits(RoleIndex index, LibraryRole role) =>
        index.Files.Count == role.Files.Count && index.Files.Zip(role.Files).All(p => p.First.Is(p.Second) && p.First.Problem != FileProblem.Unreadable);

    private RoleIndex? Known(LibraryRole role)
    {
        lock (_lock)
        {
            if (_loaded.TryGetValue(role.Folder, out var weak) && weak.TryGetTarget(out var index))
            {
                return index;
            }
        }

        if (Load(role) is not { } loaded)
        {
            return null;
        }

        Keep(role, loaded);
        return loaded;
    }

    /// <summary>Only a weak reference: the memory is free again when nobody asks (reading the cache takes milliseconds).</summary>
    private void Keep(LibraryRole role, RoleIndex index)
    {
        lock (_lock)
        {
            _loaded[role.Folder] = new WeakReference<RoleIndex>(index);
        }
    }

    /// <summary>The role's folder in the cache: its name (for people) and a short hash of its path.</summary>
    public string CacheOf(LibraryRole role)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(role.Folder.ToLowerInvariant())))[..10];
        return Path.Combine(Folders.CacheRoot, $"{role.FolderName}-{hash}");
    }

    private sealed record Stored(int Version, IReadOnlyList<IndexedFile> Files);

    private RoleIndex? Load(LibraryRole role)
    {
        try
        {
            var path = Path.Combine(CacheOf(role), IndexName);
            if (!File.Exists(path))
            {
                return null;
            }

            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<Stored>(stream) is { Version: CacheVersion, Files: { } files } ? new RoleIndex(files) : null;
        }
        catch (Exception ex) when (IsFileError(ex) || ex is JsonException or NotSupportedException)
        {
            return null; // damaged: built anew
        }
    }

    private void Save(LibraryRole role, RoleIndex index)
    {
        try
        {
            var folder = Directory.CreateDirectory(CacheOf(role)).FullName;
            var temp = Path.Combine(folder, IndexName + ".tmp");
            using (var stream = File.Create(temp))
            {
                JsonSerializer.Serialize(stream, new Stored(CacheVersion, index.Files));
            }

            File.Move(temp, Path.Combine(folder, IndexName), overwrite: true);
            File.WriteAllText(Path.Combine(folder, ContentsName), Contents.Generated(index, Contents.Detail.Full).ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            // no cache (e.g. a full disk): the index stays in memory while it is used
        }
    }

    /// <summary>Removes cache folders that were not written for a long time and whose role is not there now.</summary>
    public int CleanUp(DateTime utcNow)
    {
        try
        {
            var root = Folders.CacheRoot;
            if (!Directory.Exists(root))
            {
                return 0;
            }

            var old = Directory.GetDirectories(root).Where(d => utcNow - Directory.GetLastWriteTimeUtc(d) > UnusedCache).ToList();
            if (old.Count == 0)
            {
                return 0;
            }

            var used = Roles().Select(CacheOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
            old.RemoveAll(used.Contains);
            old.ForEach(d => Directory.Delete(d, recursive: true));
            return old.Count;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return 0;
        }
    }

    internal static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException;
}

/// <summary>"kapitel-2" before "kapitel-10".</summary>
internal static class NaturalOrder
{
    public static int Compare(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                var x = Number(a, ref i);
                var y = Number(b, ref j);
                var numbers = x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y);
                if (numbers != 0)
                {
                    return numbers;
                }

                continue;
            }

            var letters = char.ToUpperInvariant(a[i++]).CompareTo(char.ToUpperInvariant(b[j++]));
            if (letters != 0)
            {
                return letters;
            }
        }

        var rest = (a.Length - i).CompareTo(b.Length - j);
        return rest != 0 ? rest : string.CompareOrdinal(a, b);
    }

    private static string Number(string text, ref int at)
    {
        var start = at;
        while (at < text.Length && char.IsAsciiDigit(text[at]))
        {
            at++;
        }

        return text[start..at].TrimStart('0');
    }
}
