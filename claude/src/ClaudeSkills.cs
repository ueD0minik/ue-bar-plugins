// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UeBar.Plugins.Claude;

/// <summary>Where a skill comes from (only shown in the settings).</summary>
internal enum SkillSource
{
    /// <summary>The user's own folder <c>~/.claude/skills/&lt;name&gt;</c>.</summary>
    Local,

    /// <summary>Synchronized by Claude Code from claude.ai: <c>~/.claude/skills/synced/&lt;account&gt;/&lt;name&gt;</c>.</summary>
    ClaudeAi,

    /// <summary>A skill of a plugin synchronized from claude.ai: <c>~/.claude/plugins/synced/&lt;account&gt;/&lt;plugin&gt;/skills/&lt;name&gt;</c>.</summary>
    ClaudeAiPlugin,
}

/// <summary>One skill: its ID in the settings, name and description (from the head of SKILL.md), source and folder.</summary>
internal sealed record ClaudeSkill(string Id, string Name, string Description, SkillSource Source, string Folder)
{
    /// <summary>Name of the plugin for <see cref="SkillSource.ClaudeAiPlugin"/>.</summary>
    public string? Plugin { get; init; }
}

/// <summary>
/// 1.4.0 (P3-5): the skills Claude Code knows on this PC, and loading only the ticked ones for a call. Reading the list
/// reads only the head of every SKILL.md (name, description) – never the rest, and nothing is copied or stored. Only for
/// a call are the ticked skill folders copied into the call's temporary folder as project skills; Claude Code then runs
/// with the project as the only settings source, so none of the user's settings, hooks, MCP servers, plugins, CLAUDE.md
/// or other skills are loaded (<see cref="ClaudeCodeBackend"/>). The user's own Claude Code settings are never changed.
/// </summary>
internal static class ClaudeSkills
{
    /// <summary>The longest head of a SKILL.md that is read.</summary>
    private const int MaxHeadBytes = 16 * 1024;

    /// <summary>A skill folder larger than this is not copied for a call.</summary>
    public const long MaxSkillBytes = 20L * 1024 * 1024;

    /// <summary>Claude Code's folder: <c>CLAUDE_CONFIG_DIR</c>, otherwise <c>%USERPROFILE%\.claude</c>.</summary>
    public static string ConfigRoot(Func<string, string?>? environment = null)
    {
        var configured = (environment ?? Environment.GetEnvironmentVariable)("CLAUDE_CONFIG_DIR");
        return !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim()
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
    }

    /// <summary>All skills under <paramref name="root"/>: local first, then claude.ai, then plugins of claude.ai.</summary>
    public static IReadOnlyList<ClaudeSkill> Discover(string root)
    {
        var found = new List<ClaudeSkill>();
        var skills = Path.Combine(root, "skills");
        foreach (var folder in Folders(skills).Where(f => !string.Equals(Path.GetFileName(f), "synced", StringComparison.OrdinalIgnoreCase)))
        {
            Add(found, folder, SkillSource.Local, "local/" + Path.GetFileName(folder), null);
        }

        foreach (var account in Folders(Path.Combine(skills, "synced")))
        {
            foreach (var folder in Folders(account))
            {
                Add(found, folder, SkillSource.ClaudeAi, "claudeai/" + Path.GetFileName(folder), null);
            }
        }

        foreach (var account in Folders(Path.Combine(root, "plugins", "synced")))
        {
            foreach (var plugin in Folders(account))
            {
                var pluginName = PluginName(plugin);
                foreach (var folder in Folders(Path.Combine(plugin, "skills")))
                {
                    Add(found, folder, SkillSource.ClaudeAiPlugin, $"plugin/{pluginName}/{Path.GetFileName(folder)}", pluginName);
                }
            }
        }

        return found;
    }

    private static void Add(List<ClaudeSkill> found, string folder, SkillSource source, string id, string? plugin)
    {
        var file = Path.Combine(folder, "SKILL.md");
        if (!File.Exists(file))
        {
            return;
        }

        var (name, description) = ReadHead(file);
        var cleanId = CleanId(id);
        if (found.Any(s => string.Equals(s.Id, cleanId, StringComparison.OrdinalIgnoreCase)))
        {
            return; // a second account with the same skill – the first one counts
        }

        found.Add(new ClaudeSkill(cleanId, name ?? Path.GetFileName(folder), description ?? "", source, folder) { Plugin = plugin });
    }

    /// <summary>IDs go into a comma list of the settings: letters, digits and <c>/ . _ -</c> only.</summary>
    internal static string CleanId(string id)
    {
        var text = new StringBuilder(id.Length);
        foreach (var c in id)
        {
            text.Append(char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-' ? c : '_');
        }

        return text.ToString();
    }

    /// <summary>Name and description from the YAML head of a SKILL.md – the rest of the file is not read.</summary>
    internal static (string? Name, string? Description) ReadHead(string file)
    {
        string head;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buffer = new byte[MaxHeadBytes];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            head = Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, null);
        }

        return ParseHead(head);
    }

    internal static (string? Name, string? Description) ParseHead(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != "---")
        {
            return (null, null);
        }

        string? name = null, description = null;
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Trim() == "---")
            {
                break;
            }

            if (Value(line, "name") is { } n)
            {
                name = n;
            }
            else if (Value(line, "description") is { } d)
            {
                // A block scalar (">" or "|"): the indented lines below are the text.
                if (d is ">" or "|" or ">-" or "|-" or ">+" or "|+")
                {
                    var parts = new List<string>();
                    while (i + 1 < lines.Length && lines[i + 1].StartsWith(' ') && lines[i + 1].Trim() != "---")
                    {
                        parts.Add(lines[++i].Trim());
                    }

                    d = string.Join(' ', parts.Where(p => p.Length > 0));
                }

                description = d;
            }
        }

        return (name, description);
    }

    private static string? Value(string line, string key)
    {
        if (!line.StartsWith(key + ":", StringComparison.Ordinal))
        {
            return null;
        }

        var value = line[(key.Length + 1)..].Trim();
        if (value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\''))
        {
            value = value[1..^1];
        }

        return value;
    }

    /// <summary>The name in <c>.claude-plugin/plugin.json</c> – only the name; otherwise the folder name.</summary>
    private static string PluginName(string pluginFolder)
    {
        var fallback = Path.GetFileName(pluginFolder);
        var file = Path.Combine(pluginFolder, ".claude-plugin", "plugin.json");
        try
        {
            if (File.Exists(file) && new FileInfo(file).Length < 256 * 1024
                && JsonNode.Parse(File.ReadAllText(file)) is JsonObject json && json["name"] is JsonValue v && v.TryGetValue<string>(out var name) && name.Length > 0)
            {
                return name;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // the folder name then
        }

        return fallback;
    }

    private static IEnumerable<string> Folders(string path)
    {
        try
        {
            return Directory.Exists(path) ? Directory.EnumerateDirectories(path).Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // ------------------------------------------------------------------ a call

    /// <summary>The skill IDs ticked in the settings, in the order of the list; unknown IDs are left out.</summary>
    public static IReadOnlyList<ClaudeSkill> Chosen(IReadOnlyList<ClaudeSkill> all, IReadOnlyCollection<string> ids) =>
        [.. all.Where(s => ids.Contains(s.Id, StringComparer.OrdinalIgnoreCase))];

    /// <summary>
    /// Copies the skills into <c>&lt;work&gt;/.claude/skills/&lt;name&gt;</c> (only for this call; the folder is deleted
    /// afterwards). Returns the names Claude Code knows them by; a skill whose name is taken already, or that is too large,
    /// is skipped.
    /// </summary>
    public static IReadOnlyList<string> CopyTo(string work, IEnumerable<ClaudeSkill> skills, Action<string>? log = null)
    {
        var names = new List<string>();
        var target = Path.Combine(work, ".claude", "skills");
        foreach (var skill in skills)
        {
            var name = SkillFolderName(skill.Name);
            if (name.Length == 0 || names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                log?.Invoke($"Skill skipped (name taken): {name}");
                continue;
            }

            try
            {
                if (Size(skill.Folder) > MaxSkillBytes)
                {
                    log?.Invoke($"Skill skipped (larger than {MaxSkillBytes / 1024 / 1024} MB): {name}");
                    continue;
                }

                CopyFolder(skill.Folder, Path.Combine(target, name));
                names.Add(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log?.Invoke($"Skill skipped ({ex.GetType().Name}): {name}");
            }
        }

        return names;
    }

    /// <summary>The folder name is the skill's name for Claude Code: letters, digits and '-'.</summary>
    internal static string SkillFolderName(string name)
    {
        var text = new StringBuilder();
        foreach (var c in name.Trim())
        {
            text.Append(char.IsAsciiLetterOrDigit(c) ? c : c is '-' or '_' or ' ' or '.' ? '-' : '\0');
        }

        return text.ToString().Replace("\0", "", StringComparison.Ordinal).Trim('-');
    }

    private static long Size(string folder) =>
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Sum(f => new FileInfo(f).Length);

    /// <summary>Files and sub folders; links (reparse points) are not followed.</summary>
    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        var skip = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(from, "*", skip))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var dir in Directory.EnumerateDirectories(from, "*", skip))
        {
            CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }
}
