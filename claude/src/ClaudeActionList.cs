// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Globalization;
using UeBar.Sdk;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

/// <summary>A built-in action: what it works with, how it looks, its default instruction.</summary>
internal sealed record BuiltInAction(string Id, string LabelKey, string HintKey, string Icon, ContentKinds Kinds, string Instruction)
{
    public bool AsksQuestion { get; init; }

    public bool ReplacesContent { get; init; }

    public string Label => T[LabelKey];
}

/// <summary>
/// One action as the user set it (1.2.0, settings "Actions"): a built-in one (maybe renamed, another instruction, off)
/// or an own one. <see cref="Id"/> is what ue Bar sees (an own action: "custom:" + entry ID).
/// </summary>
internal sealed record ActionSetting(string Id, string EntryId, bool BuiltIn, bool Enabled, string? Name, string? Instruction, ContentKinds Kinds)
{
    /// <summary>1.5.0: the role this action answers in: a key, <see cref="ClaudeRoles.None"/> or <see cref="ClaudeRoles.Automatic"/>.</summary>
    public string Role { get; init; } = ClaudeRoles.Automatic;

    /// <summary>The fixed role's key; null = none set.</summary>
    public string? RoleKey => Role is ClaudeRoles.Automatic or ClaudeRoles.None ? null : Role;

    /// <summary>Answers in the role chosen in the chat.</summary>
    public bool UsesChosenRole => Role == ClaudeRoles.Automatic && BuiltIn && ClaudeRoles.UsesChosenRole(Id);
}

/// <summary>
/// The list of actions (1.2.0): one ordered list for all places – the core shows the same list in the same order after a
/// screenshot, in the Win+V history, in the pin menu and as quick actions in the chat. Stored as the list field
/// "actions"; its default value holds the built-in actions, so the settings can reset each one.
/// </summary>
internal static class ClaudeActionList
{
    public const string Key = "actions";

    /// <summary>Before 1.2.0: own actions …</summary>
    public const string LegacyCustomKey = "customActions";

    /// <summary>… and the renamed built-in actions of 1.1.0 (read once, until the new list is saved).</summary>
    public const string LegacyBuiltInKey = "builtinActions";

    /// <summary>The built-in actions in their default order: the answers first (text, then image), then the others.</summary>
    public static IReadOnlyList<BuiltInAction> Standard { get; } =
    [
        new(ClaudeActions.TextAnswer, "Action_TextAnswer", "Action_TextAnswer_Hint", "U+E897", ContentKinds.Text, Prompts.TextAnswerInstruction),
        new(ClaudeActions.ImageAnswer, "Action_ImageAnswer", "Action_ImageAnswer_Hint", "U+E897", ContentKinds.Image, Prompts.ImageAnswerInstruction),
        new(ClaudeActions.Ask, "Action_Ask", "Action_Ask_Hint", "U+E8BD", ContentKinds.Text | ContentKinds.Image | ContentKinds.Files, "Answer the question below about the following content.") { AsksQuestion = true },
        new(ClaudeActions.Summarize, "Action_Summarize", "Action_Summarize_Hint", "U+E8A4", ContentKinds.Text | ContentKinds.Image, "Summarize the following content briefly – the key points as a short list."),
        new(ClaudeActions.Explain, "Action_Explain", "Action_Explain_Hint", "U+E82F", ContentKinds.Text | ContentKinds.Image, "Explain the following content simply and clearly, as for a student."),
        new(ClaudeActions.Translate, "Action_Translate", "Action_Translate_Hint", "U+E8C1", ContentKinds.Text,
            "Translate the following text. German → English; any other language → German. Reply with the translation only – no quotes, no explanations, keep line breaks and formatting.") { ReplacesContent = true },
        new(ClaudeActions.Correct, "Action_Correct", "Action_Correct_Hint", "U+E8FB", ContentKinds.Text,
            "Correct spelling, grammar and punctuation of the following text. Keep its wording, tone, language, line breaks and formatting; change as little as possible. Reply with the corrected text only – no quotes, no explanations, no Markdown that was not there.") { ReplacesContent = true },
        new(ClaudeActions.ImageText, "Action_ImageText", "Action_ImageText_Hint", "U+E8D2", ContentKinds.Image, "Read the text in the image and write it out, keeping its structure. Then answer the question below about it.") { AsksQuestion = true },
    ];

    public static BuiltInAction? Find(string id) => Standard.FirstOrDefault(b => b.Id == id);

    /// <summary>Reads the settings: the stored list (or, never saved yet, the defaults with the old own actions), then every built-in action it lacks.</summary>
    public static IReadOnlyList<ActionSetting> From(ModuleSettingValues values)
    {
        var stored = values.GetString(Key) is { Length: > 0 };
        var entries = stored ? values.GetList(Key) : DefaultEntries(values);
        var result = new List<ActionSetting>();
        foreach (var entry in entries)
        {
            if (entry.GetValueOrDefault("id") is not { Length: > 0 } id || result.Any(r => r.EntryId == id))
            {
                continue;
            }

            var enabled = !string.Equals(entry.GetValueOrDefault("enabled"), "false", StringComparison.OrdinalIgnoreCase);
            var name = entry.GetValueOrDefault("name")?.Trim();
            var instruction = entry.GetValueOrDefault("instruction")?.Trim();
            var role = entry.GetValueOrDefault("role")?.Trim() ?? ClaudeRoles.Automatic;
            if (Find(id) is { } builtIn)
            {
                // A name or instruction that is the default (in any language) means "not changed" – it follows the UI language.
                result.Add(new ActionSetting(builtIn.Id, id, true, enabled,
                    string.IsNullOrEmpty(name) || IsDefaultLabel(builtIn, name) ? null : name,
                    string.IsNullOrEmpty(instruction) || instruction == builtIn.Instruction ? null : instruction,
                    builtIn.Kinds) { Role = role });
            }
            else if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(instruction))
            {
                result.Add(new ActionSetting("custom:" + id, id, false, enabled, name, instruction, KindOf(entry.GetValueOrDefault("kind"))) { Role = role });
            }
        }

        foreach (var builtIn in Standard.Where(b => result.All(r => r.EntryId != b.Id)))
        {
            result.Add(new ActionSetting(builtIn.Id, builtIn.Id, true, true, null, null, builtIn.Kinds));
        }

        return result;
    }

    /// <summary>The default value of the list field: the built-in actions (and, while the new list was never saved, the own actions of before).</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> DefaultEntries(ModuleSettingValues? legacy = null)
    {
        var entries = new List<IReadOnlyDictionary<string, string>>();
        var renamed = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var old in legacy?.GetList(LegacyBuiltInKey) ?? [])
        {
            if (old.GetValueOrDefault("action") is { } action)
            {
                renamed[action] = old;
            }
        }

        foreach (var builtIn in Standard)
        {
            var old = renamed.GetValueOrDefault(builtIn.Id);
            entries.Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["id"] = builtIn.Id,
                ["builtin"] = "true",
                ["enabled"] = "true",
                ["name"] = old?.GetValueOrDefault("name") is { Length: > 0 } n ? n : builtIn.Label,
                ["instruction"] = old?.GetValueOrDefault("instruction") is { Length: > 0 } i ? i : builtIn.Instruction,
            });
        }

        foreach (var own in legacy?.GetList(LegacyCustomKey) ?? [])
        {
            var name = own.GetValueOrDefault("name")?.Trim();
            var instruction = own.GetValueOrDefault("instruction")?.Trim();
            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(instruction))
            {
                entries.Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["id"] = own.GetValueOrDefault("id") is { Length: > 0 } id ? id : name,
                    ["enabled"] = "true",
                    ["name"] = name,
                    ["instruction"] = instruction,
                    ["kind"] = own.GetValueOrDefault("kind") ?? "text",
                });
            }
        }

        return entries;
    }

    /// <summary>The built-in entries only – what "Reset to default" goes back to (with the old renames of 1.1.0 while the list was never saved).</summary>
    public static string DefaultValue(ModuleSettingValues values) =>
        ModuleSettingValues.FormatList([.. DefaultEntries(values.GetString(Key) is { Length: > 0 } ? null : values)]);

    /// <summary>What ue Bar offers: the enabled actions in the user's order, then the chat (never in the list).</summary>
    public static IReadOnlyList<ContentActionInfo> Infos(IReadOnlyList<ActionSetting> actions)
    {
        var result = new List<ContentActionInfo>();
        foreach (var action in actions.Where(a => a.Enabled))
        {
            if (action.BuiltIn && Find(action.Id) is { } builtIn)
            {
                result.Add(new ContentActionInfo(builtIn.Id, action.Name ?? builtIn.Label, builtIn.Kinds)
                {
                    Icon = builtIn.Icon,
                    Description = T[builtIn.HintKey],
                    AsksQuestion = builtIn.AsksQuestion,
                    ReplacesContent = builtIn.ReplacesContent,
                    UsesRole = action.UsesChosenRole,
                    RoleKey = action.RoleKey,
                });
            }
            else if (!action.BuiltIn)
            {
                result.Add(new ContentActionInfo(action.Id, action.Name ?? action.Id, action.Kinds) { Icon = "U+E945", Description = T["Action_Custom_Hint"], RoleKey = action.RoleKey });
            }
        }

        result.Add(new ContentActionInfo(ClaudeActions.Chat, T["Action_Chat"], ContentKinds.None) { Icon = ClaudeModule.ClaudeIcon, AsksQuestion = true, IsChat = true, UsesRole = true });
        return result;
    }

    /// <summary>The instruction of an action: the user's, otherwise the built-in default ("" for the chat).</summary>
    public static string Instruction(string actionId, IReadOnlyList<ActionSetting> actions) =>
        actions.FirstOrDefault(a => a.Id == actionId)?.Instruction is { Length: > 0 } own ? own
        : Find(actionId)?.Instruction ?? "";

    /// <summary>Rows of the settings list: name, built-in or own, the kinds, off.</summary>
    public static IReadOnlyList<SettingListRow> Rows(IReadOnlyList<IReadOnlyDictionary<string, string>> entries, IReadOnlyList<AssistantRoleEntry>? roles = null)
    {
        var rows = new List<SettingListRow>();
        foreach (var entry in entries)
        {
            if (entry.GetValueOrDefault("id") is not { Length: > 0 } id)
            {
                continue;
            }

            var builtIn = Find(id);
            var name = entry.GetValueOrDefault("name") is { Length: > 0 } n ? n : builtIn?.Label ?? T["Settings_ActionNew"];
            var kinds = builtIn?.Kinds ?? KindOf(entry.GetValueOrDefault("kind"));
            var detail = $"{T[builtIn is null ? "Settings_ActionOwn" : "Settings_ActionStandard"]} · {KindText(kinds)}";
            if (entry.GetValueOrDefault("role") is { Length: > 0 } role && role != ClaudeRoles.None)
            {
                detail += " · " + T.Format("Settings_ActionRoleRow", roles?.FirstOrDefault(r => r.Key == role)?.Role.Name ?? role[(role.IndexOf('/', StringComparison.Ordinal) + 1)..]);
            }

            if (string.Equals(entry.GetValueOrDefault("enabled"), "false", StringComparison.OrdinalIgnoreCase))
            {
                detail += " · " + T["Settings_ActionOff"];
            }

            rows.Add(new SettingListRow(name, detail, builtIn?.Icon ?? "U+E945", EntryId: id));
        }

        return rows;
    }

    private static string KindText(ContentKinds kinds) => string.Join(", ", new[]
    {
        (kinds & ContentKinds.Text) != 0 ? T["Settings_KindText"] : null,
        (kinds & ContentKinds.Image) != 0 ? T["Settings_KindImage"] : null,
        (kinds & ContentKinds.Files) != 0 ? T["Settings_KindFiles"] : null,
    }.Where(k => k is not null));

    private static ContentKinds KindOf(string? kind) => kind switch
    {
        "image" => ContentKinds.Image,
        "both" => ContentKinds.Text | ContentKinds.Image,
        _ => ContentKinds.Text,
    };

    private static bool IsDefaultLabel(BuiltInAction action, string name) =>
        new[] { "de", "en" }.Any(c => string.Equals(T.Get(action.LabelKey, CultureInfo.GetCultureInfo(c)), name, StringComparison.Ordinal))
        || string.Equals(action.Label, name, StringComparison.Ordinal);
}
