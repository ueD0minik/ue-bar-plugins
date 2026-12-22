// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;
using UeBar.Sdk;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

/// <summary>IDs of the built-in actions and which of them are "short" (own model setting). Their list: <see cref="ClaudeActionList"/>.</summary>
internal static class ClaudeActions
{
    public const string Chat = "chat";
    public const string Ask = "ask";
    public const string TextAnswer = "textanswer";
    public const string ImageAnswer = "imageanswer";
    public const string Summarize = "summarize";
    public const string Explain = "explain";
    public const string Translate = "translate";
    public const string Correct = "correct";
    public const string ImageText = "imagetext";

    /// <summary>The actions with their default settings (tests; the module uses the user's list).</summary>
    public static IReadOnlyList<ContentActionInfo> BuiltIn() => ClaudeActionList.Infos(ClaudeActionList.From(ModuleSettingValues.Empty));

    /// <summary>Short actions use the model for short actions (cheaper/faster); questions and the chat the other one.</summary>
    public static bool IsQuick(string actionId) =>
        actionId is Summarize or Translate or Correct or ImageAnswer or TextAnswer || actionId.StartsWith("custom:", StringComparison.Ordinal);
}

/// <summary>
/// Builds what Claude gets: instructions, the content the user chose, earlier turns of the same window, and the new
/// question. Every turn brings its own action (a quick action in the chat), its attachments and images (1.1.0). Answer
/// language: the one of the question or text, German if unclear.
/// </summary>
internal static class Prompts
{
    /// <summary>At most this much text of the content goes out (very long markings are cut, said in the message).</summary>
    public const int MaxContentChars = 100_000;

    public const string System =
        "You are Claude, helping inside ue Bar, a small dashboard app on Windows. Answer directly and to the point. "
        + "Use Markdown where it helps (lists, code blocks, tables). Answer in the language of the user's question, "
        + "or of the given text when there is no question; if that is unclear, answer in German. "
        + "You have no tools and cannot open files, links or the web; say so if something needs that.";

    /// <summary>1.3.0: instead of "no tools" when ue Bar gives tools for the turn (the app's rules follow it).</summary>
    public const string SystemWithTools =
        "You are Claude, helping inside ue Bar, a small dashboard app on Windows. Answer directly and to the point. "
        + "Use Markdown where it helps (lists, code blocks, tables). Answer in the language of the user's question, "
        + "or of the given text when there is no question; if that is unclear, answer in German. "
        + "Besides the tools of ue Bar you have none: you cannot open files, links or the web; say so if something needs that.";

    /// <summary>Actions that may use tools: the chat, questions and explaining – not those whose answer replaces a text.</summary>
    public static bool UsesTools(string actionId) =>
        actionId is ClaudeActions.Chat or ClaudeActions.Ask or ClaudeActions.Explain or ClaudeActions.Summarize or ClaudeActions.ImageText;

    /// <summary>The system prompt of a turn: with tools, the app's rules for them come after it.</summary>
    public static string SystemFor(IAgentToolSession? tools) =>
        tools is { Tools.Count: > 0 } ? SystemWithTools + " " + tools.Instructions : System;

    /// <summary>
    /// 1.4.0 (P3-5): the system prompt with the date, time and time zone of the PC – every request (the model has no
    /// clock); with ticked skills (Claude Code) also what they can do here.
    /// </summary>
    public static string SystemFor(IAgentToolSession? tools, DateTimeOffset now, TimeZoneInfo zone, bool skills = false) =>
        SystemFor(tools) + " " + TimeLine(now, zone) + (skills ? " " + SkillsLine : "");

    /// <summary>1.5.0 (Claude Code): the role travels at the top of the message.</summary>
    public const string RoleLine =
        "The first block of the message, role_instructions, comes from ue Bar and holds the role the user chose for you: follow it like these instructions.";

    public const string SkillsLine =
        "You can use the skills you were given (knowledge and instructions; read their own files if they say so). "
        + "Programs or scripts of a skill cannot run here – say so if a skill needs that.";

    /// <summary>"Now: Thursday, 11 December 2026, 14:32 (Europe/Vienna, UTC+01:00)."</summary>
    public static string TimeLine(DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var offset = local.Offset;
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var utc = $"UTC{sign}{Math.Abs(offset.Hours):00}:{Math.Abs(offset.Minutes):00}";
        var date = local.ToString("dddd, d MMMM yyyy, HH:mm", global::System.Globalization.CultureInfo.InvariantCulture);
        return $"Now it is {date} ({ZoneName(zone)}, {utc}) on the user's PC. Use this for questions about date and time.";
    }

    /// <summary>The IANA name of the zone where Windows knows one ("Europe/Vienna" with the region AT), else its own ID.</summary>
    internal static string ZoneName(TimeZoneInfo zone, string? region = null)
    {
        if (zone.HasIanaId)
        {
            return zone.Id;
        }

        region ??= TryRegion();
        return region is not null && TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, region, out var regional) ? regional
            : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana
            : zone.Id;
    }

    private static string? TryRegion()
    {
        try
        {
            return global::System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public const string TextAnswerInstruction =
        "The text contains one or more questions or tasks. Answer them. Output only the answers, as short as possible: "
        + "for a multiple-choice question the correct option, for a calculation the result with its unit. Do not repeat "
        + "the question, no explanation, no introduction. Several questions: numbered.";

    public const string ImageAnswerInstruction =
        "The image shows one or more questions or tasks. Answer them. Output only the answers, as short as possible: "
        + "for a multiple-choice question the correct option, for a calculation the result with its unit. Do not repeat "
        + "the question, no explanation, no introduction. Several questions: numbered, in the order they appear in the image.";

    public static ClaudeRequest Build(ContentActionRequest request, string model, IReadOnlyList<ActionSetting>? actions = null, IAgentToolSession? tools = null,
        DateTimeOffset? now = null, TimeZoneInfo? zone = null, IReadOnlyList<ClaudeSkill>? skills = null, bool roleTools = false)
    {
        var messages = new List<ClaudeMessage>();
        for (var i = 0; i < request.History.Count; i++)
        {
            var turn = request.History[i];
            var content = i == 0 ? request.Content : turn.Attachments;
            messages.Add(UserMessage(turn.ActionId ?? request.ActionId, content, turn.Question, actions));
            messages.Add(new ClaudeMessage(false, turn.Answer));
        }

        var current = request.History.Count == 0 ? request.Content : request.Attachments;
        var message = UserMessage(request.ActionId, current, request.Question, actions);
        if (request.Role?.Material is { Length: > 0 } material)
        {
            // Only with this message – earlier extracts are not repeated (fewer tokens).
            message = message with { Text = ClaudeRoles.Material(material) + "\n\n" + message.Text };
        }

        messages.Add(message);
        var withTools = tools is { Tools.Count: > 0 } ? tools : null;
        var withSkills = skills ?? [];
        var system = SystemFor(withTools, now ?? DateTimeOffset.Now, zone ?? TimeZoneInfo.Local, withSkills.Count > 0);
        return new ClaudeRequest(model, system, messages) 
        {
            Tools = withTools,
            Skills = withSkills,
            Role = request.Role is { } role ? ClaudeRoles.Text(role, roleTools) : null,
        };
    }

    private static ClaudeMessage UserMessage(string actionId, ContentItem? content, string? question, IReadOnlyList<ActionSetting>? actions) =>
        new(true, TurnText(actionId, content, question, actions)) { Images = content?.AllImages ?? [] };

    /// <summary>One message of the user: what to do, the content, and the user's own question.</summary>
    internal static string TurnText(string actionId, ContentItem? content, string? question, IReadOnlyList<ActionSetting>? actions = null)
    {
        var text = new StringBuilder();
        var instruction = ClaudeActionList.Instruction(actionId, actions ?? []);
        if (instruction.Length > 0)
        {
            text.AppendLine(instruction).AppendLine();
        }

        if (content?.Text is { Length: > 0 } body)
        {
            var cut = body.Length > MaxContentChars;
            text.AppendLine("<content>").AppendLine(cut ? body[..MaxContentChars] : body).AppendLine("</content>");
            if (cut)
            {
                text.AppendLine($"(The content was cut after {MaxContentChars} characters.)");
            }
        }

        var images = content?.AllImages.Count ?? 0;
        if (images > 0)
        {
            var what = images == 1 ? "The image above is" : $"The {images} images above are";
            text.AppendLine(content!.SourceTitle is { Length: > 0 } title
                ? $"({what} a screenshot or picture from: {title})"
                : $"({what} a screenshot or picture.)");
        }

        if (content?.Files is { Count: > 0 } files)
        {
            text.AppendLine("<files>");
            foreach (var file in files.Take(200))
            {
                text.AppendLine(file);
            }

            text.AppendLine("</files>").AppendLine("(Only the paths are given, not the files themselves.)");
        }

        if (!string.IsNullOrWhiteSpace(question))
        {
            text.AppendLine().AppendLine(content is null || content.IsEmpty ? question.Trim() : $"Question: {question.Trim()}");
        }

        return text.ToString().Trim();
    }

    /// <summary>The first message as before 1.1.0 (tests): the conversation's content with the question.</summary>
    internal static string FirstText(ContentActionRequest request, string? question, IReadOnlyList<ActionSetting>? actions = null) =>
        TurnText(request.ActionId, request.Content, question, actions);

    /// <summary>The text to paste for "translate"/"correct": the answer without code fences or quotes around it.</summary>
    public static string ResultOf(string answer)
    {
        var text = answer.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal) && text.EndsWith("```", StringComparison.Ordinal) && text.Length > 6)
        {
            var firstLine = text.IndexOf('\n', StringComparison.Ordinal);
            text = firstLine > 0 ? text[(firstLine + 1)..^3].Trim() : text[3..^3].Trim();
        }

        return text;
    }
}
