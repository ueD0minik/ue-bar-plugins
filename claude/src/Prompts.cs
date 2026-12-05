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
    public const string ImageAnswer = "imageanswer";
    public const string Summarize = "summarize";
    public const string Explain = "explain";
    public const string Translate = "translate";
    public const string Correct = "correct";
    public const string ImageText = "imagetext";

    /// <summary>The built-in actions that can be renamed or get another instruction in the settings (1.1.0).</summary>
    public static IReadOnlyList<string> Adjustable { get; } = [ImageAnswer, Ask, Summarize, Explain, Translate, Correct, ImageText];

    public static IReadOnlyList<ContentActionInfo> BuiltIn(IReadOnlyDictionary<string, BuiltInOverride>? overrides = null)
    {
        string Name(string id, string text) => overrides is not null && overrides.TryGetValue(id, out var own) && own.Name is { Length: > 0 } name ? name : T[text];
        return
        [
            // 1.1.0: first for images – the answers to a question or task in the picture, nothing else.
            new(ImageAnswer, Name(ImageAnswer, "Action_ImageAnswer"), ContentKinds.Image) { Icon = "U+E897", Description = T["Action_ImageAnswer_Hint"] },
            new(Ask, Name(Ask, "Action_Ask"), ContentKinds.Text | ContentKinds.Image | ContentKinds.Files) { Icon = "U+E8BD", AsksQuestion = true, Description = T["Action_Ask_Hint"] },
            new(Summarize, Name(Summarize, "Action_Summarize"), ContentKinds.Text | ContentKinds.Image) { Icon = "U+E8A4", Description = T["Action_Summarize_Hint"] },
            new(Explain, Name(Explain, "Action_Explain"), ContentKinds.Text | ContentKinds.Image) { Icon = "U+E82F", Description = T["Action_Explain_Hint"] },
            new(Translate, Name(Translate, "Action_Translate"), ContentKinds.Text) { Icon = "U+E8C1", ReplacesContent = true, Description = T["Action_Translate_Hint"] },
            new(Correct, Name(Correct, "Action_Correct"), ContentKinds.Text) { Icon = "U+E8FB", ReplacesContent = true, Description = T["Action_Correct_Hint"] },
            new(ImageText, Name(ImageText, "Action_ImageText"), ContentKinds.Image) { Icon = "U+E8D2", AsksQuestion = true, Description = T["Action_ImageText_Hint"] },

            // The chat (Win+Alt+C, tile, tab, quick command): no content kind, so other places never offer it.
            new(Chat, T["Action_Chat"], ContentKinds.None) { Icon = "U+E8BD", AsksQuestion = true, IsChat = true },
        ];
    }

    /// <summary>Short actions use the model for short actions (cheaper/faster); questions and the chat the other one.</summary>
    public static bool IsQuick(string actionId) =>
        actionId is Summarize or Translate or Correct or ImageAnswer || actionId.StartsWith("custom:", StringComparison.Ordinal);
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

    public const string ImageAnswerInstruction =
        "The image shows one or more questions or tasks. Answer them. Output only the answers, as short as possible: "
        + "for a multiple-choice question the correct option, for a calculation the result with its unit. Do not repeat "
        + "the question, no explanation, no introduction. Several questions: numbered, in the order they appear in the image.";

    public static ClaudeRequest Build(ContentActionRequest request, string model, IReadOnlyList<CustomAction> custom, IReadOnlyDictionary<string, BuiltInOverride>? overrides = null)
    {
        var messages = new List<ClaudeMessage>();
        for (var i = 0; i < request.History.Count; i++)
        {
            var turn = request.History[i];
            var content = i == 0 ? request.Content : turn.Attachments;
            messages.Add(UserMessage(turn.ActionId ?? request.ActionId, content, turn.Question, custom, overrides));
            messages.Add(new ClaudeMessage(false, turn.Answer));
        }

        var current = request.History.Count == 0 ? request.Content : request.Attachments;
        messages.Add(UserMessage(request.ActionId, current, request.Question, custom, overrides));
        return new ClaudeRequest(model, System, messages);
    }

    private static ClaudeMessage UserMessage(string actionId, ContentItem? content, string? question, IReadOnlyList<CustomAction> custom, IReadOnlyDictionary<string, BuiltInOverride>? overrides) =>
        new(true, TurnText(actionId, content, question, custom, overrides)) { Images = content?.AllImages ?? [] };

    /// <summary>One message of the user: what to do, the content, and the user's own question.</summary>
    internal static string TurnText(string actionId, ContentItem? content, string? question, IReadOnlyList<CustomAction> custom, IReadOnlyDictionary<string, BuiltInOverride>? overrides = null)
    {
        var text = new StringBuilder();
        var instruction = Instruction(actionId, custom, overrides);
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
    internal static string FirstText(ContentActionRequest request, string? question, IReadOnlyList<CustomAction> custom) =>
        TurnText(request.ActionId, request.Content, question, custom);

    internal static string Instruction(string actionId, IReadOnlyList<CustomAction> custom, IReadOnlyDictionary<string, BuiltInOverride>? overrides = null)
    {
        if (overrides is not null && overrides.TryGetValue(actionId, out var own) && own.Instruction is { Length: > 0 } adjusted)
        {
            return adjusted;
        }

        return actionId switch
        {
            ClaudeActions.ImageAnswer => ImageAnswerInstruction,
            ClaudeActions.Summarize => "Summarize the following content briefly – the key points as a short list.",
            ClaudeActions.Explain => "Explain the following content simply and clearly, as for a student.",
            ClaudeActions.Translate => "Translate the following text. German → English; any other language → German. "
                + "Reply with the translation only – no quotes, no explanations, keep line breaks and formatting.",
            ClaudeActions.Correct => "Correct spelling, grammar and punctuation of the following text. Keep its wording, tone, "
                + "language, line breaks and formatting; change as little as possible. Reply with the corrected text only – "
                + "no quotes, no explanations, no Markdown that was not there.",
            ClaudeActions.ImageText => "Read the text in the image and write it out, keeping its structure. Then answer the question below about it.",
            ClaudeActions.Ask => "Answer the question below about the following content.",
            _ when custom.FirstOrDefault(c => c.Id == actionId) is { } custom1 => custom1.Instruction,
            _ => "",
        };
    }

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
