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

/// <summary>An own short action from the settings: name and instruction.</summary>
internal sealed record CustomAction(string Id, string Name, string Instruction, ContentKinds Kinds);

/// <summary>1.1.0: a built-in action renamed or with another instruction (settings "Adjust built-in actions"); null = as it is.</summary>
internal sealed record BuiltInOverride(string? Name, string? Instruction);

/// <summary>The plugin's settings (read on every change – ILiveModuleSettings).</summary>
internal sealed record ClaudeOptions(
    WayChoice Way,
    string ChatModel,
    string QuickModel,
    string? CustomModel,
    bool RememberKey,
    string? ApiKey,
    TimeSpan IdleTimeout,
    IReadOnlyList<CustomAction> CustomActions)
{
    /// <summary>1.1.0: built-in actions with another name or instruction, by action ID.</summary>
    public IReadOnlyDictionary<string, BuiltInOverride> BuiltInOverrides { get; init; } = new Dictionary<string, BuiltInOverride>();

    public const string WayKey = "way";
    public const string ChatModelKey = "modelChat";
    public const string QuickModelKey = "modelQuick";
    public const string CustomModelKey = "customModel";
    public const string RememberKeyKey = "rememberKey";
    public const string ApiKeyKey = "apiKey";
    public const string IdleKey = "idleMinutes";
    public const string ActionsKey = "customActions";
    public const string BuiltInKey = "builtinActions";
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
        var actions = new List<CustomAction>();
        foreach (var entry in values.GetList(ActionsKey))
        {
            var name = entry.GetValueOrDefault("name")?.Trim();
            var instruction = entry.GetValueOrDefault("instruction")?.Trim();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(instruction))
            {
                continue;
            }

            var kinds = entry.GetValueOrDefault("kind") switch
            {
                "image" => ContentKinds.Image,
                "both" => ContentKinds.Text | ContentKinds.Image,
                _ => ContentKinds.Text,
            };
            actions.Add(new CustomAction("custom:" + (entry.GetValueOrDefault("id") ?? name), name, instruction, kinds));
        }

        var overrides = new Dictionary<string, BuiltInOverride>(StringComparer.Ordinal);
        foreach (var entry in values.GetList(BuiltInKey))
        {
            var action = entry.GetValueOrDefault("action")?.Trim();
            var name = entry.GetValueOrDefault("name")?.Trim();
            var instruction = entry.GetValueOrDefault("instruction")?.Trim();
            if (action is not null && ClaudeActions.Adjustable.Contains(action) && (!string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(instruction)))
            {
                overrides[action] = new BuiltInOverride(string.IsNullOrEmpty(name) ? null : name, string.IsNullOrEmpty(instruction) ? null : instruction);
            }
        }

        return new ClaudeOptions(
            way,
            values.GetString(ChatModelKey) is { Length: > 0 } chat ? chat : Automatic,
            values.GetString(QuickModelKey) is { Length: > 0 } quick ? quick : Automatic,
            values.GetString(CustomModelKey)?.Trim() is { Length: > 0 } custom ? custom : null,
            values.GetBool(RememberKeyKey),
            values.GetString(ApiKeyKey)?.Trim() is { Length: > 0 } key ? key : null,
            TimeSpan.FromMinutes(minutes),
            actions)
        {
            BuiltInOverrides = overrides,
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
    public static IReadOnlyList<SettingField> Fields(IReadOnlyList<ClaudeModel> apiModels, string status, bool claudeCodeInstalled)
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
            new(ActionsKey, T["Settings_Actions"], SettingFieldKind.List, Description: T["Settings_Actions_Hint"])
            {
                AddText = T["Settings_ActionsAdd"],
                ItemFields =
                [
                    new("name", T["Settings_ActionName"], SettingFieldKind.Text) { Placeholder = T["Settings_ActionName_Example"] },
                    new("instruction", T["Settings_ActionInstruction"], SettingFieldKind.Text) { Placeholder = T["Settings_ActionInstruction_Example"] },
                    new("kind", T["Settings_ActionKind"], SettingFieldKind.Choice, "text", Choices:
                    [
                        new("text", T["Settings_KindText"]),
                        new("image", T["Settings_KindImage"]),
                        new("both", T["Settings_KindBoth"]),
                    ]),
                ],
            },
            new(BuiltInKey, T["Settings_BuiltIn"], SettingFieldKind.List, Description: T["Settings_BuiltIn_Hint"])
            {
                AddText = T["Settings_BuiltInAdd"],
                ItemFields =
                [
                    new("action", T["Settings_BuiltInAction"], SettingFieldKind.Choice, ClaudeActions.ImageAnswer, Choices:
                    [
                        .. ClaudeActions.BuiltIn().Where(a => ClaudeActions.Adjustable.Contains(a.Id)).Select(a => new SettingChoice(a.Id, a.Label)),
                    ]),
                    new("name", T["Settings_BuiltInName"], SettingFieldKind.Text) { Placeholder = T["Settings_BuiltInName_Example"] },
                    new("instruction", T["Settings_BuiltInInstruction"], SettingFieldKind.Text) { Placeholder = T["Settings_BuiltInInstruction_Example"] },
                ],
            },
            new("privacyInfo", T["Settings_Privacy"], SettingFieldKind.Info, Description: T["Settings_Privacy_Hint"]),
        ];
    }
}
