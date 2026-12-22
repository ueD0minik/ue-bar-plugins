// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

namespace UeBar.Plugins.Claude;

/// <summary>One message of a conversation: from the user (text, maybe images) or an earlier answer.</summary>
internal sealed record ClaudeMessage(bool FromUser, string Text)
{
    /// <summary>Images of this message as PNG (1.1.0: several).</summary>
    public IReadOnlyList<byte[]> Images { get; init; } = [];
}

/// <summary>What is sent: model, instructions and the conversation (memory only).</summary>
internal sealed record ClaudeRequest(string Model, string System, IReadOnlyList<ClaudeMessage> Messages)
{
    /// <summary>1.3.0: the tools ue Bar allows for this turn (null or empty: none).</summary>
    public UeBar.Sdk.IAgentToolSession? Tools { get; init; }

    public bool HasTools => Tools is { Tools.Count: > 0 };

    /// <summary>1.4.0: the skills ticked in the settings (Claude Code only; empty: none).</summary>
    public IReadOnlyList<ClaudeSkill> Skills { get; init; } = [];

    /// <summary>1.5.0: what Claude is told about the chosen role (null: none) – instructions, after <see cref="System"/>.</summary>
    public string? Role { get; init; }
}

/// <summary>Why a call did not work – each kind has its own, understandable message.</summary>
internal enum ClaudeErrorKind
{
    NotInstalled,
    NotLoggedIn,
    Limit,
    Network,
    InvalidKey,
    NoKey,
    TooOld,
    TooLarge,
    Overloaded,
    Other,
}

/// <summary>A call failed; <see cref="Exception.Message"/> is meant for the user (no content in it).</summary>
internal sealed class ClaudeException(ClaudeErrorKind kind, string message) : Exception(message)
{
    public ClaudeErrorKind Kind { get; } = kind;
}

/// <summary>A way to Claude (<see cref="ClaudeWay"/>): sends a request and streams the answer as text pieces.</summary>
internal interface IClaudeBackend
{
    ClaudeWay Way { get; }

    Task RunAsync(ClaudeRequest request, Action<string> onText, CancellationToken cancellationToken);
}
