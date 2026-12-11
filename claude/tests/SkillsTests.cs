// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text.Json.Nodes;
using UeBar.Sdk;

namespace UeBar.Plugins.Claude.Tests;

/// <summary>1.4.0 (P3-5): the list of skills, loading only the ticked ones, the frame of the call, the time in the system prompt.</summary>
public sealed class SkillsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "uebar-skills-test-" + Guid.NewGuid().ToString("N")[..8]);

    public SkillsTests()
    {
        // A fake Claude Code folder – never the user's real one.
        Skill(Path.Combine(_root, "skills", "own-notes"), "own-notes", "My own notes skill.");
        Skill(Path.Combine(_root, "skills", "synced", "account-1", "docx"), "docx", "Word documents.");
        Skill(Path.Combine(_root, "skills", "synced", "account-1", "no-head"), null, null);
        var plugin = Path.Combine(_root, "plugins", "synced", "account-1", "0f3c-plugin");
        Directory.CreateDirectory(Path.Combine(plugin, ".claude-plugin"));
        File.WriteAllText(Path.Combine(plugin, ".claude-plugin", "plugin.json"), """{ "name": "data", "hooks": "x" }""");
        Skill(Path.Combine(plugin, "skills", "analyze"), "analyze", "Answer data questions.");
        Directory.CreateDirectory(Path.Combine(_root, "skills", "empty-folder"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static void Skill(string folder, string? name, string? description, string body = "Body text that is never read for the list.")
    {
        Directory.CreateDirectory(folder);
        var head = name is null ? "" : $"---\nname: {name}\ndescription: {description}\n---\n";
        File.WriteAllText(Path.Combine(folder, "SKILL.md"), head + body);
    }

    [Fact]
    public void The_list_has_own_skills_claude_ai_skills_and_plugin_skills()
    {
        var skills = ClaudeSkills.Discover(_root);

        Assert.Equal(["local/own-notes", "claudeai/docx", "claudeai/no-head", "plugin/data/analyze"], skills.Select(s => s.Id));
        Assert.Equal([SkillSource.Local, SkillSource.ClaudeAi, SkillSource.ClaudeAi, SkillSource.ClaudeAiPlugin], skills.Select(s => s.Source));
        Assert.Equal("Word documents.", skills[1].Description);
        Assert.Equal("no-head", skills[2].Name); // no head: the folder name
        Assert.Equal("data", skills[3].Plugin);
        Assert.DoesNotContain(skills, s => s.Description.Contains("Body", StringComparison.Ordinal));
    }

    [Fact]
    public void The_head_is_read_with_quotes_and_block_text()
    {
        Assert.Equal(("pdf", "Read PDFs"), ClaudeSkills.ParseHead("---\nname: \"pdf\"\ndescription: 'Read PDFs'\n---\nrest"));
        Assert.Equal(("x", "first line second line"), ClaudeSkills.ParseHead("---\nname: x\ndescription: >\n  first line\n  second line\nlicense: MIT\n---\n"));
        Assert.Equal((null, null), ClaudeSkills.ParseHead("# no head\nname: x"));
    }

    [Fact]
    public void The_list_refreshes()
    {
        var module = new ClaudeModule(new ClaudeCodeLocator(), null, null, null) { SkillRoot = _root };
        Assert.Equal(4, module.Skills(TimeSpan.Zero).Count);

        Skill(Path.Combine(_root, "skills", "new-one"), "new-one", "Added later.");
        Assert.Equal(4, module.Skills(TimeSpan.FromMinutes(5)).Count); // cached
        Assert.Equal(5, module.Skills(TimeSpan.Zero).Count); // "Refresh list"
    }

    [Fact]
    public async Task The_settings_list_every_skill_with_a_switch_default_none_and_say_what_skills_do()
    {
        var module = new ClaudeModule(new ClaudeCodeLocator(), null, null, null) { SkillRoot = _root };
        var fields = module.SettingFields;

        var list = fields.Single(f => f.Key == ClaudeOptions.SkillsKey);
        Assert.Equal(SettingFieldKind.MultiChoice, list.Kind);
        Assert.Equal("", list.DefaultValue);
        Assert.Equal(4, list.Choices!.Count);
        Assert.Contains("analyze", list.Choices[3].Label, StringComparison.Ordinal);
        Assert.Contains(fields, f => f.Key == "refreshSkills" && f.Kind == SettingFieldKind.Button);
        Assert.Contains(fields, f => f.Key == "skillsApi" && f.ShowWhen == "way=api");
        Assert.Equal([], ClaudeOptions.Default.Skills);

        var refreshed = await module.RunSettingsActionAsync("refreshSkills", default);
        Assert.Contains("4", refreshed, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_ticked_skills_are_copied_into_the_call()
    {
        var all = ClaudeSkills.Discover(_root);
        var chosen = ClaudeSkills.Chosen(all, ["plugin/data/analyze", "local/own-notes", "local/gone"]);
        var work = Path.Combine(_root, "work");

        var names = ClaudeSkills.CopyTo(work, chosen);

        Assert.Equal(["own-notes", "analyze"], names);
        Assert.Equal(["analyze", "own-notes"], Directory.GetDirectories(Path.Combine(work, ".claude", "skills")).Select(Path.GetFileName).Order());
        Assert.False(File.Exists(Path.Combine(work, ".claude", "skills", "analyze", "plugin.json"))); // the skill, not its plugin
    }

    [Fact]
    public void A_call_with_skills_loads_the_project_only_without_hooks_shell_or_other_tools()
    {
        var arguments = ClaudeCodeBackend.ArgumentsWithSkills("m", "system", "settings.json", ["docx"], mcpConfig: null);
        var settings = JsonNode.Parse(ClaudeCodeBackend.SkillSettings(["docx"]))!;
        var environment = ClaudeCodeBackend.CallEnvironment(skills: true);

        Assert.Equal("project", After(arguments, "--setting-sources"));
        Assert.Equal("Skill,Read", After(arguments, "--tools"));
        Assert.Equal("dontAsk", After(arguments, "--permission-mode"));
        Assert.Equal("Skill(docx),Read(./.claude/skills/**)", After(arguments, "--allowedTools"));
        Assert.Contains("--strict-mcp-config", arguments);
        Assert.DoesNotContain("--mcp-config", arguments);
        Assert.Equal("settings.json", After(arguments, "--settings"));
        Assert.True(settings["disableAllHooks"]!.GetValue<bool>());
        Assert.True(settings["disableSkillShellExecution"]!.GetValue<bool>());
        Assert.Equal("off", settings["skillOverrides"]!["design"]!.GetValue<string>());
        Assert.Equal("1", environment["CLAUDE_CODE_DISABLE_BUNDLED_SKILLS"]);
        Assert.Equal("1", environment["CLAUDE_CODE_DISABLE_CLAUDE_MDS"]);
        Assert.Equal("1", environment["CLAUDE_CODE_DISABLE_AUTO_MEMORY"]);

        var withTools = ClaudeCodeBackend.ArgumentsWithSkills("m", "system", "settings.json", ["docx"], mcpConfig: "mcp.json");
        Assert.Equal("mcp.json", After(withTools, "--mcp-config"));
        Assert.EndsWith(",mcp__" + McpToolServer.ServerName, After(withTools, "--allowedTools"), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_skills_the_frame_stays_as_before()
    {
        Assert.Contains("--safe-mode", ClaudeCodeBackend.Arguments("m", "s"));
        Assert.Contains("--disable-slash-commands", ClaudeCodeBackend.Arguments("m", "s"));
        Assert.Equal("", After(ClaudeCodeBackend.ArgumentsWithTools("m", "s", "c.json"), "--setting-sources"));
        Assert.False(ClaudeCodeBackend.CallEnvironment(skills: false).ContainsKey("CLAUDE_CODE_DISABLE_BUNDLED_SKILLS"));
    }

    [Fact]
    public void Only_actions_with_tools_get_skills_and_only_on_way_a()
    {
        var request = new ContentActionRequest(ClaudeActions.Chat, ContentItem.Empty) { Question = "Frage" };
        var skills = ClaudeSkills.Discover(_root).Take(1).ToList();

        var built = Prompts.Build(request, "m", skills: skills);

        Assert.Single(built.Skills);
        Assert.Contains(Prompts.SkillsLine, built.System, StringComparison.Ordinal);
        Assert.DoesNotContain(Prompts.SkillsLine, Prompts.Build(request, "m").System, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_request_has_date_time_and_time_zone_in_the_system_prompt()
    {
        var vienna = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        var now = new DateTimeOffset(2026, 12, 11, 13, 32, 0, TimeSpan.Zero);

        var line = Prompts.TimeLine(now, vienna);

        Assert.Contains("Friday, 11 December 2026, 14:32", line, StringComparison.Ordinal);
        Assert.Contains("UTC+01:00", line, StringComparison.Ordinal);
        Assert.Equal("Europe/Vienna", Prompts.ZoneName(vienna, "AT"));
        var request = new ContentActionRequest(ClaudeActions.Chat, ContentItem.Empty) { Question = "Wie spät ist es?" };
        Assert.Contains("14:32", Prompts.Build(request, "m", now: now, zone: vienna).System, StringComparison.Ordinal);
        Assert.Contains("Now it is", Prompts.Build(request, "m").System, StringComparison.Ordinal);
    }

    private static string After(IReadOnlyList<string> arguments, string option) => arguments[arguments.ToList().IndexOf(option) + 1];
}
