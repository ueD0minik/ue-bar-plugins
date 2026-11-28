// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;
using UeBar.Sdk;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

/// <summary>The built-in actions (P3-1): IDs, names, which content, and whether they are "short" (own model setting).</summary>
internal static class ClaudeActions
{
    public const string Chat = "chat";
    public const string Ask = "ask";
    public const string Summarize = "summarize";
    public const string Explain = "explain";
    public const string Translate = "translate";
    public const string Correct = "correct";
    public const string ImageText = "imagetext";

    public static IReadOnlyList<ContentActionInfo> BuiltIn() =>
    [
        new(Ask, T["Action_Ask"], ContentKinds.Text | ContentKinds.Image | ContentKinds.Files) { Icon = "U+E8BD", AsksQuestion = true, Description = T["Action_Ask_Hint"] },
        new(Summarize, T["Action_Summarize"], ContentKinds.Text | ContentKinds.Image) { Icon = "U+E8A4", Description = T["Action_Summarize_Hint"] },
        new(Explain, T["Action_Explain"], ContentKinds.Text | ContentKinds.Image) { Icon = "U+E82F", Description = T["Action_Explain_Hint"] },
        new(Translate, T["Action_Translate"], ContentKinds.Text) { Icon = "U+E8C1", ReplacesContent = true, Description = T["Action_Translate_Hint"] },
        new(Correct, T["Action_Correct"], ContentKinds.Text) { Icon = "U+E8FB", ReplacesContent = true, Description = T["Action_Correct_Hint"] },
        new(ImageText, T["Action_ImageText"], ContentKinds.Image) { Icon = "U+E8D2", AsksQuestion = true, Description = T["Action_ImageText_Hint"] },

        // Own chat (quick command, tile): no content kind, so other places never offer it.
        new(Chat, T["Action_Chat"], ContentKinds.None) { Icon = "U+E8BD", AsksQuestion = true },
    ];

    /// <summary>Short actions use the model for short actions (cheaper/faster); questions and the chat the other one.</summary>
    public static bool IsQuick(string actionId) =>
        actionId is Summarize or Translate or Correct || actionId.StartsWith("custom:", StringComparison.Ordinal);
}

/// <summary>
/// Builds what Claude gets: instructions, the content the user chose, earlier turns of the same window, and the new
/// question. Answer language: the one of the question or text, German if unclear.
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

    public static ClaudeRequest Build(ContentActionRequest request, string model, IReadOnlyList<CustomAction> custom)
    {
        var messages = new List<ClaudeMessage>();
        var first = true;
        foreach (var turn in request.History)
        {
            messages.Add(new ClaudeMessage(true, first ? FirstText(request, turn.Question, custom) : turn.Question ?? ""));
            messages.Add(new ClaudeMessage(false, turn.Answer));
            first = false;
        }

        var text = first ? FirstText(request, request.Question, custom) : request.Question ?? "";
        messages.Add(new ClaudeMessage(true, text) { ImagePng = first ? request.Content.ImagePng : null });

        // The image belongs to the first message: with history it stays there (the API keeps it in the conversation;
        // Claude Code gets the image again with the last message, because it has no earlier messages).
        if (!first && request.Content.ImagePng is { Length: > 0 } png)
        {
            messages[0] = messages[0] with { ImagePng = png };
        }

        return new ClaudeRequest(model, System, messages);
    }

    /// <summary>The first message: what to do, the content, and the user's own question.</summary>
    internal static string FirstText(ContentActionRequest request, string? question, IReadOnlyList<CustomAction> custom)
    {
        var text = new StringBuilder();
        var instruction = Instruction(request.ActionId, custom);
        if (instruction.Length > 0)
        {
            text.AppendLine(instruction).AppendLine();
        }

        if (request.Content.Text is { Length: > 0 } content)
        {
            var cut = content.Length > MaxContentChars;
            text.AppendLine("<content>").AppendLine(cut ? content[..MaxContentChars] : content).AppendLine("</content>");
            if (cut)
            {
                text.AppendLine($"(The content was cut after {MaxContentChars} characters.)");
            }
        }

        if (request.Content.ImagePng is { Length: > 0 })
        {
            text.AppendLine(request.Content.SourceTitle is { Length: > 0 } title
                ? $"(The image above is a screenshot or picture from: {title})"
                : "(The image above is a screenshot or picture.)");
        }

        if (request.Content.Files is { Count: > 0 } files)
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
            text.AppendLine().AppendLine(request.Content.IsEmpty ? question.Trim() : $"Question: {question.Trim()}");
        }

        return text.ToString().Trim();
    }

    internal static string Instruction(string actionId, IReadOnlyList<CustomAction> custom) => actionId switch
    {
        ClaudeActions.Summarize => "Summarize the following content briefly – the key points as a short list.",
        ClaudeActions.Explain => "Explain the following content simply and clearly, as for a student.",
        ClaudeActions.Translate => "Translate the following text. German → English; any other language → German. "
            + "Reply with the translation only – no quotes, no explanations, keep line breaks and formatting.",
        ClaudeActions.Correct => "Correct spelling, grammar and punctuation of the following text. Keep its wording, tone, "
            + "language, line breaks and formatting; change as little as possible. Reply with the corrected text only – "
            + "no quotes, no explanations, no Markdown that was not there.",
        ClaudeActions.ImageText => "Read the text in the image and write it out, keeping its structure. Then answer the question below about it.",
        ClaudeActions.Ask => "Answer the question below about the following content.",
        _ when custom.FirstOrDefault(c => c.Id == actionId) is { } own => own.Instruction,
        _ => "",
    };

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
