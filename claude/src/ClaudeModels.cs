// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

namespace UeBar.Plugins.Claude;

/// <summary>A model to choose: the name Anthropic uses and a name for people.</summary>
internal sealed record ClaudeModel(string Id, string Label);

/// <summary>
/// The models in one place (P3-1). Update this list when Anthropic releases new ones; with an API key the list comes
/// from the API itself, and the settings have a field for an own model name.
/// </summary>
internal static class ClaudeModels
{
    public const string Opus = "claude-opus-5-5";
    public const string Sonnet = "claude-sonnet-5-5";
    public const string Haiku = "claude-haiku-5-5";

    public static IReadOnlyList<ClaudeModel> Known { get; } =
    [
        new(Opus, "Opus 5.5"),
        new(Sonnet, "Sonnet 5.5"),
        new(Haiku, "Haiku 5.5"),
    ];

    /// <summary>Default for chat and questions: Opus with the subscription (no extra cost), Sonnet with the API (paid per use).</summary>
    public static string DefaultChat(ClaudeWay way) => way == ClaudeWay.Api ? Sonnet : Opus;

    /// <summary>Default for short actions (summarize, translate, correct …): Sonnet with the subscription, Haiku with the API.</summary>
    public static string DefaultQuick(ClaudeWay way) => way == ClaudeWay.Api ? Haiku : Sonnet;

    /// <summary>"Opus 5.5" for a known ID, otherwise the ID itself.</summary>
    public static string LabelOf(string id, IReadOnlyList<ClaudeModel>? more = null) =>
        Known.Concat(more ?? []).FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase))?.Label ?? id;
}

/// <summary>How Claude is reached.</summary>
internal enum ClaudeWay
{
    /// <summary>Way A: the user's own, unchanged Claude Code with their subscription.</summary>
    ClaudeCode,

    /// <summary>Way B: an Anthropic API key.</summary>
    Api,
}
