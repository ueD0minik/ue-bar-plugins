// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Globalization;
using UeBar.Sdk;
using static UeBar.Plugins.Claude.ClaudeText;

namespace UeBar.Plugins.Claude;

internal static class ClaudeText
{
    /// <summary>Set from <see cref="IUiLanguageInfo"/> on start; null = current UI culture.</summary>
    public static CultureInfo? Culture { get; set; }

    public static TextCatalog T { get; } = TextCatalog.For(typeof(ClaudeText).Assembly, "UeBar.Plugins.Claude", () => Culture);
}

/// <summary>Which way the plugin may use (setting "way").</summary>
internal enum WayChoice
{
    /// <summary>Claude Code if it is installed and logged in, otherwise the API key.</summary>
    Auto,
    ClaudeCodeOnly,
    ApiOnly,
}

/// <summary>The plugin's settings (read on every change – ILiveModuleSettings).</summary>
internal sealed record ClaudeOptions(
    WayChoice Way,
    string ChatModel,
    string QuickModel,
    string? CustomModel,
    bool RememberKey,
    string? ApiKey,
    TimeSpan IdleTimeout,
    IReadOnlyList<ActionSetting> Actions)
{
    /// <summary>1.2.0: the default value of the list "Actions" (built-in actions; while it was never saved also the old own actions).</summary>
    public string ActionsDefault { get; init; } = "";

    /// <summary>1.4.0: IDs of the ticked skills (<see cref="ClaudeSkill.Id"/>) – default none.</summary>
    public IReadOnlyList<string> Skills { get; init; } = [];

    public const string SkillsKey = "skills";

    public const string WayKey = "way";
    public const string ChatModelKey = "modelChat";
    public const string QuickModelKey = "modelQuick";
    public const string CustomModelKey = "customModel";
    public const string RememberKeyKey = "rememberKey";
    public const string ApiKeyKey = "apiKey";
    public const string IdleKey = "idleMinutes";
    public const string ActionsKey = ClaudeActionList.Key;
    public const string Automatic = "auto";
    public const string Custom = "custom";

    public static ClaudeOptions Default { get; } = From(ModuleSettingValues.Empty);

    public static ClaudeOptions From(ModuleSettingValues values)
    {
        var way = values.GetString(WayKey)?.Trim().ToLowerInvariant() switch
        {
            "claudecode" => WayChoice.ClaudeCodeOnly,
            "api" => WayChoice.ApiOnly,
            _ => WayChoice.Auto,
        };
        var minutes = Math.Clamp(values.GetNumber(IdleKey, 15), 1, 240);
        return new ClaudeOptions(
            way,
            values.GetString(ChatModelKey) is { Length: > 0 } chat ? chat : Automatic,
            values.GetString(QuickModelKey) is { Length: > 0 } quick ? quick : Automatic,
            values.GetString(CustomModelKey)?.Trim() is { Length: > 0 } custom ? custom : null,
            values.GetBool(RememberKeyKey),
            values.GetString(ApiKeyKey)?.Trim() is { Length: > 0 } key ? key : null,
            TimeSpan.FromMinutes(minutes),
            ClaudeActionList.From(values))
        {
            ActionsDefault = ClaudeActionList.DefaultValue(values),
            Skills = (values.GetString(SkillsKey) ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        };
    }

    /// <summary>The model for chat and questions (<paramref name="quick"/> = short actions) on this way.</summary>
    public string ModelFor(ClaudeWay way, bool quick)
    {
        var chosen = quick ? QuickModel : ChatModel;
        return chosen switch
        {
            Automatic => quick ? ClaudeModels.DefaultQuick(way) : ClaudeModels.DefaultChat(way),
            Custom => CustomModel ?? (quick ? ClaudeModels.DefaultQuick(way) : ClaudeModels.DefaultChat(way)),
            _ => chosen,
        };
    }

    /// <summary>The fields of the settings page; <paramref name="apiModels"/> = what the API offers (with a key), <paramref name="status"/> = line about Claude Code.</summary>
    public static IReadOnlyList<SettingField> Fields(IReadOnlyList<ClaudeModel> apiModels, string status, bool claudeCodeInstalled, string? actionsDefault = null, IReadOnlyList<ClaudeSkill>? skills = null, IReadOnlyList<SettingChoice>? roles = null)
    {
        var models = new List<SettingChoice> { new(Automatic, T["Settings_ModelAuto"]) };
        foreach (var model in ClaudeModels.Known.Concat(apiModels).DistinctBy(m => m.Id, StringComparer.OrdinalIgnoreCase))
        {
            models.Add(new SettingChoice(model.Id, model.Label));
        }

        models.Add(new SettingChoice(Custom, T["Settings_ModelCustom"]));
        return
        [
            new(WayKey, T["Settings_Way"], SettingFieldKind.Choice, "auto", T["Settings_Way_Hint"],
            [
                new("auto", T["Settings_WayAuto"]),
                new("claudecode", T["Settings_WayClaudeCode"]),
                new("api", T["Settings_WayApi"]),
            ]),

            new("claudeCodeStatus", T["Settings_ClaudeCode"], SettingFieldKind.Info, Description: status),
            new("openClaudeCode", "", SettingFieldKind.Button, Description: claudeCodeInstalled ? T["Settings_Login_Hint"] : T["Settings_Install_Hint"])
            {
                ButtonText = claudeCodeInstalled ? T["Settings_OpenClaudeCode"] : T["Settings_InstallGuide"],
                ShowWhen = "way=auto|claudecode",
            },
            new("checkClaudeCode", "", SettingFieldKind.Button) { ButtonText = T["Settings_CheckStatus"], ShowWhen = "way=auto|claudecode" },

            new(ApiKeyKey, T["Settings_ApiKey"], SettingFieldKind.Password, Description: T["Settings_ApiKey_Hint"])
            {
                StoreWhen = RememberKeyKey + "=true",
                ShowWhen = "way=auto|api",
                Placeholder = "sk-ant-…",
            },
            new(RememberKeyKey, T["Settings_RememberKey"], SettingFieldKind.Toggle, "false", T["Settings_RememberKey_Hint"]) { ShowWhen = "way=auto|api" },
            new("checkApi", "", SettingFieldKind.Button, Description: T["Settings_CheckApi_Hint"]) { ButtonText = T["Settings_CheckApi"], ShowWhen = "way=auto|api" },

            new(ChatModelKey, T["Settings_ModelChat"], SettingFieldKind.Choice, Automatic, T["Settings_ModelChat_Hint"], models),
            new(QuickModelKey, T["Settings_ModelQuick"], SettingFieldKind.Choice, Automatic, T["Settings_ModelQuick_Hint"], models),
            new(CustomModelKey, T["Settings_CustomModel"], SettingFieldKind.Text, Description: T["Settings_CustomModel_Hint"]) { Placeholder = "claude-…" },

            new(IdleKey, T["Settings_Idle"], SettingFieldKind.Number, "15", T["Settings_Idle_Hint"], Min: 1, Max: 240),
            // 1.2.0: every action in one list – on/off, name, instruction, order (drag), reset, own actions.
            new(ActionsKey, T["Settings_Actions"], SettingFieldKind.List, actionsDefault, T["Settings_Actions_Hint"])
            {
                AddText = T["Settings_ActionsAdd"],
                ItemFields =
                [
                    new("builtin", "", SettingFieldKind.Info, "false", T["Settings_ActionBuiltIn_Hint"]) { ShowWhen = "builtin=true" },
                    new("enabled", T["Settings_ActionEnabled"], SettingFieldKind.Toggle, "true", T["Settings_ActionEnabled_Hint"]),
                    new("name", T["Settings_ActionName"], SettingFieldKind.Text) { Placeholder = T["Settings_ActionName_Example"] },
                    new("instruction", T["Settings_ActionInstruction"], SettingFieldKind.Text) { Placeholder = T["Settings_ActionInstruction_Example"] },
                    new("kind", T["Settings_ActionKind"], SettingFieldKind.Choice, "text", Choices:
                    [
                        new("text", T["Settings_KindText"]),
                        new("image", T["Settings_KindImage"]),
                        new("both", T["Settings_KindBoth"]),
                    ])
                    {
                        ShowWhen = "builtin=false",
                    },
                    new("role", T["Settings_ActionRole"], SettingFieldKind.Choice, ClaudeRoles.Automatic, T["Settings_ActionRole_Hint"],
                    [
                        new(ClaudeRoles.Automatic, T["Settings_RoleAuto"]),
                        new(ClaudeRoles.None, T["Settings_RoleNone"]),
                        .. roles ?? [],
                    ]),
                ],
            },
            .. SkillFields(skills ?? []),
            new("privacyInfo", T["Settings_Privacy"], SettingFieldKind.Info, Description: T["Settings_Privacy_Hint"]),
        ];
    }

    /// <summary>1.4.0 (P3-5): "Skills" – the list of Claude Code (way A only), each with a switch; default none.</summary>
    private static IEnumerable<SettingField> SkillFields(IReadOnlyList<ClaudeSkill> skills)
    {
        yield return new("skillsInfo", T["Settings_Skills"], SettingFieldKind.Info, Description: T["Settings_Skills_Hint"]) { ShowWhen = "way=auto|claudecode" };
        if (skills.Count > 0)
        {
            yield return new(SkillsKey, T["Settings_SkillsChoose"], SettingFieldKind.MultiChoice, "", T["Settings_SkillsChoose_Hint"],
                [.. skills.Select(s => new SettingChoice(s.Id, SkillLabel(s)))])
            {
                ShowWhen = "way=auto|claudecode",
            };
        }
        else
        {
            yield return new("skillsNone", "", SettingFieldKind.Info, Description: T["Settings_SkillsNone"]) { ShowWhen = "way=auto|claudecode" };
        }

        yield return new("refreshSkills", "", SettingFieldKind.Button) { ButtonText = T["Settings_SkillsRefresh"], ShowWhen = "way=auto|claudecode" };
        yield return new("skillsApi", T["Settings_Skills"], SettingFieldKind.Info, Description: T["Settings_SkillsApi"]) { ShowWhen = "way=api" };
    }

    internal static string SkillLabel(ClaudeSkill skill)
    {
        var source = skill.Source switch
        {
            SkillSource.ClaudeAi => T["Skills_ClaudeAi"],
            SkillSource.ClaudeAiPlugin => T.Format("Skills_Plugin", skill.Plugin ?? "?"),
            _ => T["Skills_Local"],
        };
        var description = skill.Description.Length > 160 ? skill.Description[..157] + "…" : skill.Description;
        return description.Length > 0 ? $"{skill.Name} ({source}) – {description}" : $"{skill.Name} ({source})";
    }
}
