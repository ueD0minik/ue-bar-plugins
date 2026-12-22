// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;

namespace UeBar.Plugins.Bibliothek;

/// <summary>
/// What <c>rolle.txt</c> says: <c>Name:</c>, <c>Beschreibung:</c>, <c>Kurz:</c> and <c>Anweisung:</c> with free text after it
/// (also in English: Name, Description, Short, Instructions). Everything is optional.
/// </summary>
internal sealed record RoleFile(string? Name, string? Description, string? ShortName, string? Instructions)
{
    public const string FileName = "rolle.txt";

    public const int MaxInstructions = 8_000;

    public static RoleFile Empty { get; } = new(null, null, null, null);

    public static RoleFile Parse(IReadOnlyList<string> lines)
    {
        string? name = null, description = null, shortName = null;
        StringBuilder? instructions = null;
        var anyKey = false;
        foreach (var line in lines)
        {
            if (instructions is not null)
            {
                instructions.Append(line).Append('\n');
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            var key = colon < 0 ? "" : line[..colon].Trim().ToLowerInvariant();
            var value = colon < 0 ? "" : line[(colon + 1)..].Trim();
            switch (key)
            {
                case "name":
                    (name, anyKey) = (value, true);
                    break;
                case "beschreibung" or "description":
                    (description, anyKey) = (value, true);
                    break;
                case "kurz" or "kurzname" or "short":
                    (shortName, anyKey) = (value, true);
                    break;
                case "anweisung" or "anweisungen" or "instruction" or "instructions":
                    anyKey = true;
                    instructions = new StringBuilder(value).Append(value.Length > 0 ? "\n" : "");
                    break;
            }
        }

        // A file without any of the keys is just the instruction.
        var text = anyKey ? instructions?.ToString() : string.Join('\n', lines);
        text = text?.Trim();
        return new RoleFile(NullIfEmpty(name), NullIfEmpty(description), OneWord(shortName),
            string.IsNullOrEmpty(text) ? null : text.Length > MaxInstructions ? text[..MaxInstructions] : text);
    }

    /// <summary>A short name is typed as one word.</summary>
    internal static string? OneWord(string? text) =>
        NullIfEmpty(text) is { } t ? string.Join('-', t.Split([' ', '\t', ':'], StringSplitOptions.RemoveEmptyEntries)) : null;

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
