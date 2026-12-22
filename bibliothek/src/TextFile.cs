// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;

namespace UeBar.Plugins.Bibliothek;

/// <summary>Why a file can not be used.</summary>
internal enum FileProblem
{
    None,
    NotText,
    TooLarge,
    Unreadable,
}

/// <summary>
/// Reads a text file of the library: UTF-8 (with or without BOM), UTF-16 with BOM, otherwise ANSI (Windows-1252, what Word's
/// "Plain text" writes). A file with binary content is refused. A very long line (Word writes a paragraph as one line)
/// counts as several lines, so that nothing is ever cut away.
/// </summary>
internal static class TextFile
{
    public const long MaxBytes = 8 * 1024 * 1024;

    /// <summary>Longer lines are split at the end of a sentence or word.</summary>
    public const int MaxLine = 1_000;

    private static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    public static (IReadOnlyList<string> Lines, FileProblem Problem) Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxBytes)
            {
                return ([], FileProblem.TooLarge);
            }

            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return Decode(bytes) is { } text ? (Lines(text), FileProblem.None) : ([], FileProblem.NotText);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return ([], FileProblem.Unreadable);
        }
    }

    /// <summary>The text; null = not a text file.</summary>
    internal static string? Decode(byte[] bytes)
    {
        string text;
        if (bytes is [0xFF, 0xFE, ..])
        {
            text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }
        else if (bytes is [0xFE, 0xFF, ..])
        {
            text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }
        else
        {
            var start = bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
            try
            {
                text = Strict.GetString(bytes, start, bytes.Length - start);
            }
            catch (DecoderFallbackException)
            {
                text = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
            }
        }

        var control = text.Count(c => c < ' ' && c is not ('\r' or '\n' or '\t' or '\f' or '\v'));
        return text.Contains('\0', StringComparison.Ordinal) || control > 8 + (text.Length / 200) ? null : text;
    }

    internal static List<string> Lines(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            while (line.Length > MaxLine)
            {
                var cut = line.LastIndexOf(". ", MaxLine - 1, MaxLine / 2, StringComparison.Ordinal);
                cut = cut > 0 ? cut + 1 : line.LastIndexOf(' ', MaxLine - 1, MaxLine / 2);
                cut = cut > 0 ? cut : MaxLine;
                lines.Add(line[..cut].TrimEnd());
                line = line[cut..].TrimStart();
            }

            lines.Add(line);
        }

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }
}
