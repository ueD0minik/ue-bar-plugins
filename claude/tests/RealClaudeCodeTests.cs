// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

namespace UeBar.Plugins.Claude.Tests;

/// <summary>
/// Manual test with the real, installed Claude Code (uses the subscription a little): runs only with
/// <c>UEBAR_REAL_CLAUDE=1</c>, never in the CI. Checks the real answer, that no session transcript appears and that the
/// temporary folder is gone.
/// </summary>
[Trait("Category", "Manual")]
public sealed class RealClaudeCodeTests
{
    [Fact]
    public async Task A_real_call_answers_and_leaves_nothing_behind()
    {
        if (Environment.GetEnvironmentVariable("UEBAR_REAL_CLAUDE") != "1")
        {
            return;
        }

        var locator = new ClaudeCodeLocator();
        ClaudeCodeStatus? status = null;
        var backend = new ClaudeCodeBackend(locator, () => status);
        status = await backend.DetectAsync(default);
        Assert.True(status is { Installed: true, LoggedIn: true }, "Claude Code must be installed and logged in");
        var projects = status!.ProjectsDirectory!;
        var before = Directory.GetFiles(projects, "*", SearchOption.AllDirectories).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var started = DateTime.UtcNow;

        var text = new System.Text.StringBuilder();
        await backend.RunAsync(new ClaudeRequest(ClaudeModels.Haiku, Prompts.System, [new ClaudeMessage(true, "Antworte nur mit dem Wort: Testantwort")]), p => text.Append(p), default);

        Assert.Contains("Testantwort", text.ToString(), StringComparison.OrdinalIgnoreCase);
        var added = Directory.GetFiles(projects, "*", SearchOption.AllDirectories)
            .Where(f => !before.Contains(f) && File.GetCreationTimeUtc(f) >= started && f.Contains(ClaudeCodeBackend.WorkFolderPrefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Empty(added);
        Assert.Empty(Directory.GetDirectories(Path.GetTempPath(), ClaudeCodeBackend.WorkFolderPrefix + "*"));
    }
}
