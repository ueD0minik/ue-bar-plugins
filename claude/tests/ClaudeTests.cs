// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Net;
using System.Text.Json.Nodes;
using UeBar.Sdk;

namespace UeBar.Plugins.Claude.Tests;

/// <summary>Way A: the user's own Claude Code – detection, the narrow rights frame, no session files, no image files.</summary>
public sealed class ClaudeCodeTests
{
    [Fact]
    public async Task Detects_installed_and_logged_in_without_reading_account_details()
    {
        using var fake = new FakeClaudeCode();
        var status = await fake.Backend(() => null).DetectAsync(default);
        Assert.Equal((true, "9.9.9", true, "claude.ai", "pro"), (status.Installed, status.Version, status.LoggedIn, status.AuthMethod, status.Subscription));
        Assert.DoesNotContain("example.org", status.ToString(), StringComparison.Ordinal); // the e-mail address is never kept
    }

    [Fact]
    public async Task Detects_not_logged_in_and_not_installed()
    {
        using var loggedOut = new FakeClaudeCode(loggedIn: false);
        Assert.Equal((true, false), await Detect(loggedOut));

        using var missing = new FakeClaudeCode(installed: false);
        Assert.Equal((false, false), await Detect(missing));

        static async Task<(bool, bool)> Detect(FakeClaudeCode fake)
        {
            var status = await fake.Backend(() => null).DetectAsync(default);
            return (status.Installed, status.LoggedIn);
        }
    }

    [Fact]
    public async Task A_call_has_no_tools_no_mcp_no_customizations_no_sessions_and_runs_in_an_empty_folder()
    {
        using var fake = new FakeClaudeCode();
        var backend = fake.Backend(() => null);
        var text = new List<string>();
        await backend.RunAsync(new ClaudeRequest(ClaudeModels.Sonnet, Prompts.System, [new ClaudeMessage(true, "Hallo")]), text.Add, default);

        Assert.Equal(["Hallo ", "Welt"], text);
        var args = fake.Arguments;
        foreach (var flag in new[] { "-p", "--tools \"\"", "--strict-mcp-config", "--safe-mode", "--no-session-persistence", "--disable-slash-commands", "--input-format \"stream-json\"", $"--model \"{ClaudeModels.Sonnet}\"" })
        {
            Assert.Contains(flag.Replace("\"", "", StringComparison.Ordinal), args.Replace("\"", "", StringComparison.Ordinal), StringComparison.Ordinal);
        }

        Assert.DoesNotContain("dangerously", args, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("allowedTools", args, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("--add-dir", args, StringComparison.Ordinal);
        Assert.Contains(ClaudeCodeBackend.WorkFolderPrefix, fake.WorkingFolder, StringComparison.Ordinal);
        Assert.StartsWith(fake.Temp, fake.WorkingFolder, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.GetFileSystemEntries(fake.Temp)); // the working folder is gone afterwards
    }

    [Fact]
    public async Task No_session_transcript_stays_even_if_claude_code_wrote_one()
    {
        using var fake = new FakeClaudeCode { WritesTranscript = true };
        var status = await fake.Backend(() => null).DetectAsync(default);
        var backend = fake.Backend(() => status);
        Directory.CreateDirectory(Path.Combine(fake.Projects, "C--Users-me-my-project"));
        File.WriteAllText(Path.Combine(fake.Projects, "C--Users-me-my-project", "own.jsonl"), "{}"); // the user's own session

        await backend.RunAsync(new ClaudeRequest(ClaudeModels.Haiku, Prompts.System, [new ClaudeMessage(true, "x")]), _ => { }, default);

        Assert.Equal(["C--Users-me-my-project"], Directory.GetDirectories(fake.Projects).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(fake.Projects, "C--Users-me-my-project", "own.jsonl")));
    }

    [Fact]
    public async Task An_image_goes_as_content_of_the_message_not_as_a_file()
    {
        using var fake = new FakeClaudeCode();
        var png = new byte[] { 137, 80, 78, 71, 1, 2, 3 };
        await fake.Backend(() => null).RunAsync(new ClaudeRequest(ClaudeModels.Opus, Prompts.System, [new ClaudeMessage(true, "Was steht da?") { Images = [png] }]), _ => { }, default);

        var line = JsonNode.Parse(fake.Input.Trim())!;
        var blocks = line["message"]!["content"]!.AsArray();
        Assert.Equal("image", blocks[0]!["type"]!.GetValue<string>());
        Assert.Equal(Convert.ToBase64String(png), blocks[0]!["source"]!["data"]!.GetValue<string>());
        Assert.Empty(Directory.GetFileSystemEntries(fake.Temp));
        Assert.Empty(Directory.GetFiles(fake.Root, "*.png", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Limit_and_errors_become_understandable_messages()
    {
        using var fake = new FakeClaudeCode();
        fake.Answer([], error: "Claude AI usage limit reached", limit: true);
        var error = await Assert.ThrowsAsync<ClaudeException>(() => fake.Backend(() => null).RunAsync(new ClaudeRequest(ClaudeModels.Opus, "s", [new ClaudeMessage(true, "x")]), _ => { }, default));
        Assert.Equal(ClaudeErrorKind.Limit, error.Kind);
        Assert.Contains("Limit", error.Message, StringComparison.Ordinal);

        fake.Answer([], error: "Invalid API key · Please run /login");
        error = await Assert.ThrowsAsync<ClaudeException>(() => fake.Backend(() => null).RunAsync(new ClaudeRequest(ClaudeModels.Opus, "s", [new ClaudeMessage(true, "x")]), _ => { }, default));
        Assert.Equal(ClaudeErrorKind.NotLoggedIn, error.Kind);

        using var missing = new FakeClaudeCode(installed: false);
        error = await Assert.ThrowsAsync<ClaudeException>(() => missing.Backend(() => null).RunAsync(new ClaudeRequest(ClaudeModels.Opus, "s", [new ClaudeMessage(true, "x")]), _ => { }, default));
        Assert.Equal(ClaudeErrorKind.NotInstalled, error.Kind);
    }

    [Fact]
    public void Leftover_working_folders_are_removed_at_start()
    {
        using var fake = new FakeClaudeCode();
        Directory.CreateDirectory(Path.Combine(fake.Temp, ClaudeCodeBackend.WorkFolderPrefix + "old"));
        Directory.CreateDirectory(Path.Combine(fake.Temp, "someone-else"));
        Assert.Equal(1, ClaudeCodeBackend.CleanupLeftovers(fake.Temp));
        Assert.Equal(["someone-else"], Directory.GetDirectories(fake.Temp).Select(Path.GetFileName));
    }

    [Fact]
    public void The_system_prompt_is_one_safe_line_and_the_project_folder_name_matches_claude_code()
    {
        Assert.Equal("a b c", ClaudeCodeBackend.OneLine("a\r\nb \"c\"%"));
        Assert.Equal("C--Temp-ueBar-claude-ab12", ClaudeCodeBackend.ProjectFolderName(@"C:\Temp\ueBar-claude-ab12"));
    }
}

/// <summary>Way B: the Anthropic API with a fake server.</summary>
public sealed class ApiTests
{
    [Fact]
    public async Task Streams_the_answer_and_sends_key_version_model_and_the_conversation()
    {
        var server = new FakeAnthropic();
        var api = new AnthropicApi(server) { Key = "sk-ant-test" };
        var pieces = new List<string>();
        await api.RunAsync(new ClaudeRequest(ClaudeModels.Haiku, "sys", [new ClaudeMessage(true, "Erste"), new ClaudeMessage(false, "Antwort"), new ClaudeMessage(true, "Zweite") { Images = [[1, 2]] }]), pieces.Add, default);

        Assert.Equal(["Hallo ", "API"], pieces);
        var (request, body) = Assert.Single(server.Requests);
        Assert.Equal("sk-ant-test", request.Headers.GetValues("x-api-key").Single());
        Assert.Equal(AnthropicApi.Version, request.Headers.GetValues("anthropic-version").Single());
        var json = JsonNode.Parse(body)!;
        Assert.Equal((ClaudeModels.Haiku, true, "sys"), (json["model"]!.GetValue<string>(), json["stream"]!.GetValue<bool>(), json["system"]!.GetValue<string>()));
        Assert.Equal(["user", "assistant", "user"], json["messages"]!.AsArray().Select(m => m!["role"]!.GetValue<string>()));
        Assert.Equal("image", json["messages"]![2]!["content"]![0]!["type"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(401, "InvalidKey")]
    [InlineData(429, "Limit")]
    [InlineData(529, "Overloaded")]
    public async Task Errors_are_told_apart(int code, string expected)
    {
        var status = (HttpStatusCode)code;
        var kind = Enum.Parse<ClaudeErrorKind>(expected);
        var api = new AnthropicApi(new FakeAnthropic { Status = status }) { Key = "sk-ant-wrong" };
        var error = await Assert.ThrowsAsync<ClaudeException>(() => api.RunAsync(new ClaudeRequest(ClaudeModels.Haiku, "s", [new ClaudeMessage(true, "x")]), _ => { }, default));
        Assert.Equal(kind, error.Kind);
        Assert.DoesNotContain("sk-ant", error.Message, StringComparison.Ordinal); // the key never appears in an error
    }

    [Fact]
    public async Task A_blocked_network_and_a_missing_key_are_said_plainly()
    {
        var offline = new AnthropicApi(new FakeAnthropic { Offline = true }) { Key = "sk-ant-x" };
        Assert.Equal(ClaudeErrorKind.Network, (await Assert.ThrowsAsync<ClaudeException>(() => offline.RunAsync(new ClaudeRequest("m", "s", [new ClaudeMessage(true, "x")]), _ => { }, default))).Kind);
        var (reachable, detail) = await offline.CheckAsync(default);
        Assert.False(reachable);
        Assert.Contains("Schulnetz", detail.Replace("Schul- und Firmennetze", "Schulnetz", StringComparison.Ordinal), StringComparison.Ordinal);

        var noKey = new AnthropicApi(new FakeAnthropic());
        Assert.Equal(ClaudeErrorKind.NoKey, (await Assert.ThrowsAsync<ClaudeException>(() => noKey.RunAsync(new ClaudeRequest("m", "s", [new ClaudeMessage(true, "x")]), _ => { }, default))).Kind);
        Assert.True((await new AnthropicApi(new FakeAnthropic { Status = HttpStatusCode.Unauthorized }).CheckAsync(default)).Reachable);
    }

    [Fact]
    public async Task The_model_list_comes_from_the_api()
    {
        var api = new AnthropicApi(new FakeAnthropic()) { Key = "sk-ant-x" };
        Assert.Equal(["claude-opus-5-5", "claude-next-6"], (await api.ListModelsAsync(default)).Select(m => m.Id));
    }
}

/// <summary>The plugin as ue Bar sees it: settings, actions, models, chat, the log.</summary>
public sealed class ModuleTests
{
    [Fact]
    public async Task Tools_are_asked_for_only_while_sending_and_only_for_actions_that_use_them()
    {
        var (module, _, _, server) = await StartAsync(claudeCode: false, key: "sk-ant-x");
        var tools = new AgentToolsTests.FakeTools();

        var translate = new AgentToolsTests.CountingResponse { Tools = tools };
        await module.RunContentActionAsync(new ContentActionRequest("translate", ContentItem.FromText("Hallo")), translate, default);
        Assert.Equal(0, translate.AgentToolsAsked);
        Assert.Null(JsonNode.Parse(server.Requests[^1].Body)!["tools"]);

        var chat = new AgentToolsTests.CountingResponse { Tools = tools };
        await module.RunContentActionAsync(new ContentActionRequest("chat", ContentItem.Empty) { Question = "Wie ist mein Akkustand?" }, chat, default);
        Assert.Equal(1, chat.AgentToolsAsked);
        Assert.Equal(2, JsonNode.Parse(server.Requests[^1].Body)!["tools"]!.AsArray().Count);
    }

    private static async Task<(ClaudeModule Module, FakeContext Context, FakeClaudeCode Fake, FakeAnthropic Server)> StartAsync(bool claudeCode = true, bool loggedIn = true, string? key = null, string way = "auto", Dictionary<string, string>? more = null)
    {
        var fake = new FakeClaudeCode(installed: claudeCode, loggedIn: loggedIn);
        var server = new FakeAnthropic();
        var locator = new ClaudeCodeLocator { Override = fake.Exe };
        ClaudeModule? module = null;
        var backend = new ClaudeCodeBackend(locator, () => module!.ClaudeCodeState) { ExtraEnvironment = fake.Environment, TempRoot = fake.Temp };
        module = new ClaudeModule(locator, new AnthropicApi(server), backend, (_, _) => true);
        var values = new Dictionary<string, string> { ["way"] = way };
        if (key is not null)
        {
            values["apiKey"] = key;
        }

        foreach (var (k, v) in more ?? [])
        {
            values[k] = v;
        }

        await module.ApplySettingsAsync(new ModuleSettingValues(values), default);
        var context = new FakeContext();
        await module.StartAsync(context, default);
        await context.IdleAsync();
        return (module, context, fake, server);
    }

    [Fact]
    public void Plugin_json_fits_the_module()
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")))!;
        Assert.Equal(ClaudeModule.ModuleId, json["id"]!.GetValue<string>());
        Assert.Equal("1.10", json["sdkVersion"]!.GetValue<string>()); // 1.3.0: tools of ue Bar (1.1.0: chat, several images, tab template)
        Assert.Equal("UeBar.Plugins.Claude.dll", json["entryAssembly"]!.GetValue<string>());
    }

    [Fact]
    public async Task Actions_for_text_and_images_and_the_chat_only_for_itself()
    {
        var (module, _, fake, _) = await StartAsync(more: new() { ["customActions"] = """[{"id":"1","name":"Stichpunkte","instruction":"Mach drei Stichpunkte","kind":"text"}]""" });
        using var _fake = fake;
        var actions = module.ContentActions;
        // 1.2.0: one list – the answers first (text, image), own actions after the built-in ones, the chat last.
        Assert.Equal(["textanswer", "imageanswer", "ask", "summarize", "explain", "translate", "correct", "imagetext", "custom:1", "chat"], actions.Select(a => a.Id));
        Assert.Equal(ContentKinds.None, actions.Single(a => a.Id == "chat").Kinds); // never offered at other places
        Assert.True(actions.Single(a => a.Id == "chat").IsChat); // 1.1.0: Win+Alt+C and the tab open it
        Assert.True(actions.Single(a => a.Id == "correct").ReplacesContent);
        Assert.True(actions.Single(a => a.Id == "ask").AsksQuestion);
        Assert.Contains(actions, a => a.Id == "imagetext" && a.Kinds == ContentKinds.Image);
        Assert.Equal("Stichpunkte", actions.Single(a => a.Id == "custom:1").Label);
    }

    [Fact]
    public async Task Subscription_uses_opus_for_questions_and_sonnet_for_short_actions_api_sonnet_and_haiku()
    {
        var (module, _, fake, _) = await StartAsync();
        using var _fake = fake;
        Assert.Equal(ClaudeWay.ClaudeCode, module.WayNow());
        Assert.Equal((ClaudeModels.Opus, ClaudeModels.Sonnet), (module.Options.ModelFor(ClaudeWay.ClaudeCode, false), module.Options.ModelFor(ClaudeWay.ClaudeCode, true)));
        Assert.Equal((ClaudeModels.Sonnet, ClaudeModels.Haiku), (module.Options.ModelFor(ClaudeWay.Api, false), module.Options.ModelFor(ClaudeWay.Api, true)));

        var response = new FakeResponse();
        await module.RunContentActionAsync(new ContentActionRequest("summarize", ContentItem.FromText("Ein langer Text")), response, default);
        Assert.Contains($"--model {ClaudeModels.Sonnet}", fake.Arguments.Replace("\"", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(ClaudeModels.Sonnet, response.Selected);
        Assert.Equal(["Opus 5.5", "Sonnet 5.5", "Haiku 5.5"], response.Options.Select(o => o.Label));
        Assert.Equal("Hallo Welt", response.Text.ToString());

        // The switcher in the window: another model for this one question.
        await module.RunContentActionAsync(new ContentActionRequest("summarize", ContentItem.FromText("x")) { OptionId = ClaudeModels.Haiku }, new FakeResponse(), default);
        Assert.Contains($"--model {ClaudeModels.Haiku}", fake.Arguments.Replace("\"", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Models_from_the_settings_and_an_own_model_name()
    {
        var (module, _, fake, server) = await StartAsync(claudeCode: false, key: "sk-ant-x", more: new() { ["modelChat"] = "custom", ["customModel"] = "claude-next-6", ["modelQuick"] = ClaudeModels.Opus });
        using var _fake = fake;
        Assert.Equal(ClaudeWay.Api, module.WayNow());
        var response = new FakeResponse();
        await module.RunContentActionAsync(new ContentActionRequest("ask", ContentItem.FromText("t")) { Question = "Warum?" }, response, default);
        Assert.Equal("claude-next-6", JsonNode.Parse(server.Requests.Last().Body)!["model"]!.GetValue<string>());
        Assert.Contains(response.Options, o => o.Id == "claude-next-6");
        Assert.Equal(ClaudeModels.Opus, module.Options.ModelFor(ClaudeWay.Api, quick: true));

        // With a key the model list of the API is offered in the settings.
        var choices = module.SettingFields.Single(f => f.Key == "modelChat").Choices!;
        Assert.Contains(choices, c => c.Value == "claude-next-6");
    }

    [Fact]
    public async Task Automatic_takes_claude_code_else_the_key_and_says_what_is_missing()
    {
        var (withKey, _, fake1, _) = await StartAsync(claudeCode: false, key: "sk-ant-x");
        using var _1 = fake1;
        Assert.Equal(ClaudeWay.Api, withKey.WayNow());

        var (nothing, _, fake2, _) = await StartAsync(claudeCode: true, loggedIn: false);
        using var _2 = fake2;
        Assert.Null(nothing.WayNow());
        Assert.Equal(ModuleState.Disconnected, nothing.Status.State);
        var error = await Assert.ThrowsAsync<ClaudeException>(() => nothing.RunContentActionAsync(new ContentActionRequest("explain", ContentItem.FromText("x")), new FakeResponse(), default));
        Assert.Contains("API-Schlüssel", error.Message, StringComparison.Ordinal);

        var (apiOnly, _, fake3, _) = await StartAsync(way: "api");
        using var _3 = fake3;
        Assert.Null(apiOnly.WayNow()); // Claude Code is there, but "API only" without a key
    }

    [Fact]
    public async Task The_api_key_is_kept_only_in_memory_unless_remember_is_on()
    {
        var (module, _, fake, _) = await StartAsync();
        using var _fake = fake;
        var key = module.SettingFields.Single(f => f.Key == "apiKey");
        Assert.Equal(SettingFieldKind.Password, key.Kind);
        Assert.Equal("rememberKey=true", key.StoreWhen);
        Assert.False(key.IsStored(k => k == "rememberKey" ? "false" : null));
        Assert.True(key.IsStored(k => k == "rememberKey" ? "true" : null));
        Assert.Equal("false", module.SettingFields.Single(f => f.Key == "rememberKey").DefaultValue);
    }

    [Fact]
    public async Task Translate_and_correct_give_a_clean_text_to_paste()
    {
        var (module, _, fake, _) = await StartAsync();
        using var _fake = fake;
        fake.Answer(["```\n", "Ein korrigierter Satz.", "\n```"]);
        var response = new FakeResponse();
        await module.RunContentActionAsync(new ContentActionRequest("correct", ContentItem.FromText("Ein korigirter Saz.")), response, default);
        Assert.Equal("Ein korrigierter Satz.", response.Result);
        Assert.Contains("Correct spelling", fake.Input, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Follow_ups_send_the_earlier_turns_and_the_content_once()
    {
        var (module, _, fake, _) = await StartAsync();
        using var _fake = fake;
        await module.RunContentActionAsync(new ContentActionRequest("ask", ContentItem.FromText("Folie 3")) { Question = "Und?", History = [new ContentTurn("Was steht da?", "Eine Liste.")] }, new FakeResponse(), default);
        var input = JsonNode.Parse(fake.Input.Trim())!["message"]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("[User]", input, StringComparison.Ordinal);
        Assert.Contains("Folie 3", input, StringComparison.Ordinal);
        Assert.Contains("[Assistant] Eine Liste.", input, StringComparison.Ordinal);
        Assert.EndsWith("Und?", input, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_log_has_kind_and_duration_but_never_content_or_the_key()
    {
        var (module, context, fake, _) = await StartAsync(key: "sk-ant-geheim", more: new() { ["customActions"] = """[{"id":"9","name":"Mein Tagebuch","instruction":"Privat","kind":"text"}]""" });
        using var _fake = fake;
        await module.RunContentActionAsync(new ContentActionRequest("summarize", ContentItem.FromText("Streng geheimer Inhalt")) { Question = "Geheime Frage" }, new FakeResponse(), default);
        await module.RunContentActionAsync(new ContentActionRequest("custom:9", ContentItem.FromText("Liebes Tagebuch")), new FakeResponse(), default);
        var log = string.Join("\n", context.Logs.Lines);
        foreach (var secret in new[] { "geheim", "Geheim", "Tagebuch", "Hallo Welt", "sk-ant", "example.org" })
        {
            Assert.DoesNotContain(secret, log, StringComparison.Ordinal);
        }

        Assert.Contains("Action summarize (ClaudeCode", log, StringComparison.Ordinal);
        Assert.Contains("Action custom (", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quick_command_and_tile_open_the_chat_in_the_answer_window()
    {
        var (module, context, fake, _) = await StartAsync();
        using var _fake = fake;
        Assert.Equal("c", Assert.Single(module.QuickCommands).Prefix);
        var result = await module.ExecuteQuickCommandAsync("c", "Hallo", default);
        Assert.True(result.Success);
        var (moduleId, action, content, start) = Assert.Single(context.Started);
        Assert.Equal((ClaudeModule.ModuleId, "chat", ContentOrigin.Chat, "Hallo"), (moduleId, action, start!.Origin, start.Question));
        Assert.True(content.IsEmpty);

        var tile = module.TileTypes[0].CreateTile(new TileConfig { Type = ChatTileType.TypeId });
        await tile.Handler!.HandleAsync(tile, new TileInteraction("chat", InteractionKind.Tap), default);
        Assert.Equal(2, context.Started.Count);
        Assert.Null(context.Started[1].Start!.Question);
    }

    [Fact]
    public async Task Idle_time_and_the_login_button()
    {
        var started = new List<(string, IReadOnlyList<string>)>();
        var fake = new FakeClaudeCode();
        using var _fake = fake;
        var locator = new ClaudeCodeLocator { Override = fake.Exe };
        ClaudeModule? module = null;
        module = new ClaudeModule(locator, new AnthropicApi(new FakeAnthropic()), new ClaudeCodeBackend(locator, () => module!.ClaudeCodeState) { ExtraEnvironment = fake.Environment, TempRoot = fake.Temp }, (t, a) =>
        {
            started.Add((t, a));
            return true;
        });
        await module.ApplySettingsAsync(new ModuleSettingValues(new Dictionary<string, string> { ["idleMinutes"] = "5" }), default);
        var context = new FakeContext();
        await module.StartAsync(context, default);
        await context.IdleAsync();

        Assert.Equal(TimeSpan.FromMinutes(5), module.ConversationIdleTimeout);
        Assert.Equal(TimeSpan.FromMinutes(15), ClaudeOptions.Default.IdleTimeout);
        await module.RunSettingsActionAsync("openClaudeCode", default);
        Assert.Equal((fake.Exe, "auth login"), (started[0].Item1, string.Join(' ', started[0].Item2)));
        Assert.Contains("9.9.9", await module.RunSettingsActionAsync("checkClaudeCode", default), StringComparison.Ordinal);
    }
}

/// <summary>1.1.0 (P3-3): "Answer the question in the image", adjusted built-in actions, the chat with several images and quick actions, the tab.</summary>
public sealed class ChatTests
{
    private static readonly byte[] Png1 = [137, 80, 78, 71, 1];
    private static readonly byte[] Png2 = [137, 80, 78, 71, 2];

    private static async Task<(ClaudeModule Module, FakeClaudeCode Fake, FakeAnthropic Server)> StartAsync(bool api = false, Dictionary<string, string>? more = null)
    {
        var fake = new FakeClaudeCode(installed: !api, loggedIn: true);
        var server = new FakeAnthropic();
        var locator = new ClaudeCodeLocator { Override = fake.Exe };
        ClaudeModule? module = null;
        var backend = new ClaudeCodeBackend(locator, () => module!.ClaudeCodeState) { ExtraEnvironment = fake.Environment, TempRoot = fake.Temp };
        module = new ClaudeModule(locator, new AnthropicApi(server), backend, (_, _) => true);
        var values = new Dictionary<string, string> { ["way"] = api ? "api" : "auto" };
        if (api)
        {
            values["apiKey"] = "sk-ant-test";
        }

        foreach (var (key, value) in more ?? [])
        {
            values[key] = value;
        }

        await module.ApplySettingsAsync(new ModuleSettingValues(values), default);
        var context = new FakeContext();
        await module.StartAsync(context, default);
        await context.IdleAsync();
        return (module, fake, server);
    }

    [Fact]
    public async Task Answer_the_question_in_the_image_is_first_for_images_short_and_with_its_instruction()
    {
        var (module, fake, _) = await StartAsync();
        using var _fake = fake;
        var first = module.ContentActions.First(a => (a.Kinds & ContentKinds.Image) != 0);
        Assert.Equal(("imageanswer", "Frage im Bild beantworten", ContentKinds.Image), (first.Id, first.Label, first.Kinds));
        Assert.True(ClaudeActions.IsQuick("imageanswer")); // the model for short actions

        await module.RunContentActionAsync(new ContentActionRequest("imageanswer", ContentItem.FromImage(Png1)), new FakeResponse(), default);
        Assert.Contains($"--model {ClaudeModels.Sonnet}", fake.Arguments.Replace("\"", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Output only the answers", fake.Input, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"image\"", fake.Input, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Built_in_actions_can_be_renamed_switched_off_reordered_and_get_another_instruction()
    {
        var list = """
            [{"id":"summarize","builtin":"true","enabled":"true","name":"Kurz","instruction":""},
             {"id":"imageanswer","builtin":"true","enabled":"true","name":"Quiz","instruction":"Antworte mit einem Wort."},
             {"id":"explain","builtin":"true","enabled":"false","name":"Erklären","instruction":""},
             {"id":"x1","enabled":"true","name":"Stichpunkte","instruction":"Drei Stichpunkte","kind":"both"},
             {"id":"chat","name":"nicht erlaubt"}]
            """;
        var (module, fake, server) = await StartAsync(api: true, more: new() { ["actions"] = list });
        using var _fake = fake;
        var actions = module.ContentActions;

        // The user's order, "explain" off, the built-in actions the list does not have at the end, the chat last.
        Assert.Equal(["summarize", "imageanswer", "custom:x1", "textanswer", "ask", "translate", "correct", "imagetext", "chat"], actions.Select(a => a.Id));
        Assert.Equal(("Kurz", "Quiz"), (actions[0].Label, actions[1].Label));
        Assert.Equal(ContentKinds.Text | ContentKinds.Image, actions[2].Kinds);
        Assert.NotEqual("nicht erlaubt", actions[^1].Label); // the chat is not in the list

        await module.RunContentActionAsync(new ContentActionRequest("imageanswer", ContentItem.FromImage(Png1)), new FakeResponse(), default);
        var text = JsonNode.Parse(server.Requests.Last().Body)!["messages"]![0]!["content"]![1]!["text"]!.GetValue<string>();
        Assert.StartsWith("Antworte mit einem Wort.", text, StringComparison.Ordinal);

        await module.RunContentActionAsync(new ContentActionRequest("summarize", ContentItem.FromText("abc")), new FakeResponse(), default);
        var summary = JsonNode.Parse(server.Requests.Last().Body)!["messages"]![0]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.StartsWith("Summarize the following content", summary, StringComparison.Ordinal); // empty = the default instruction
    }

    [Fact]
    public async Task The_settings_show_one_list_of_all_actions_with_the_built_in_ones_as_defaults()
    {
        var (module, fake, _) = await StartAsync();
        using var _fake = fake;
        var field = Assert.Single(module.SettingFields, f => f.Key == "actions");
        Assert.Equal(SettingFieldKind.List, field.Kind);
        Assert.DoesNotContain(module.SettingFields, f => f.Key is "customActions" or "builtinActions");
        var defaults = ModuleSettingValues.ParseList(field.DefaultValue);
        Assert.Equal(["textanswer", "imageanswer", "ask", "summarize", "explain", "translate", "correct", "imagetext"], defaults.Select(d => d["id"]));
        Assert.All(defaults, d => Assert.Equal(("true", "true"), (d["builtin"], d["enabled"])));
        Assert.Equal("Frage beantworten", defaults[0]["name"]);
        Assert.Contains("Output only the answers", defaults[0]["instruction"], StringComparison.Ordinal);
        Assert.Contains(field.ItemFields!, f => f.Key == "enabled" && f.Kind == SettingFieldKind.Toggle);
        Assert.Equal("builtin=false", field.ItemFields!.Single(f => f.Key == "kind").ShowWhen);

        var rows = module.GetListRows("actions", [.. defaults, new Dictionary<string, string> { ["id"] = "o", ["name"] = "Mein", ["kind"] = "image", ["enabled"] = "false" }]);
        Assert.Equal("Frage beantworten", rows[0].Title);
        Assert.Contains("Standard", rows[0].Detail, StringComparison.Ordinal);
        Assert.Equal(("Mein", "Eigene · Bild · aus"), (rows[^1].Title, rows[^1].Detail));
    }

    [Fact]
    public async Task Own_actions_and_renames_of_before_move_into_the_new_list()
    {
        var (module, fake, _) = await StartAsync(more: new()
        {
            ["customActions"] = """[{"id":"1","name":"Stichpunkte","instruction":"Mach drei Stichpunkte","kind":"text"}]""",
            ["builtinActions"] = """[{"action":"imageanswer","name":"Quiz"}]""",
        });
        using var _fake = fake;
        Assert.Equal("Quiz", module.ContentActions.Single(a => a.Id == "imageanswer").Label);
        Assert.Equal("Stichpunkte", module.ContentActions.Single(a => a.Id == "custom:1").Label);
        var defaults = ModuleSettingValues.ParseList(module.SettingFields.Single(f => f.Key == "actions").DefaultValue);
        Assert.Contains(defaults, d => d["id"] == "1" && d["name"] == "Stichpunkte"); // shown in the list until it is saved
    }

    [Fact]
    public async Task Answer_the_question_is_first_for_text_short_and_with_its_instruction()
    {
        var (module, fake, _) = await StartAsync();
        using var _fake = fake;
        var first = module.ContentActions.First(a => (a.Kinds & ContentKinds.Text) != 0);
        Assert.Equal(("textanswer", "Frage beantworten", ContentKinds.Text), (first.Id, first.Label, first.Kinds));
        Assert.True(ClaudeActions.IsQuick("textanswer"));

        await module.RunContentActionAsync(new ContentActionRequest("textanswer", ContentItem.FromText("Wie viel sind 2 m und 3 m?")), new FakeResponse(), default);
        Assert.Contains($"--model {ClaudeModels.Sonnet}", fake.Arguments.Replace("\"", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Output only the answers", fake.Input, StringComparison.Ordinal);
        Assert.Contains("Wie viel sind 2 m und 3 m?", fake.Input, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Claude_is_found_in_add_tile_and_its_tile_has_a_small_and_a_big_size()
    {
        var (module, fake, _) = await StartAsync();
        using var _fake = fake;
        var hit = Assert.Single(await module.SearchAsync("clau", 10, default));
        Assert.Equal("Claude", hit.Name);
        Assert.Single(await module.SearchAsync("", 10, default));
        Assert.Empty(await module.SearchAsync("lampe", 10, default));
        var suggestion = module.SuggestTile(hit)!;
        Assert.Equal(("claude.chat", new TileSize(4, 1)), (suggestion.Type, suggestion.Size));

        var type = module.TileTypes.Single(t => t.Id == "claude.chat");
        Assert.Equal([TileSize.Small, TileSize.Wide, new TileSize(4, 1), new TileSize(4, 3)], type.AllowedSizes);
        Assert.IsType<TapAction>(Assert.Single(type.CreateTile(new TileConfig { Size = TileSize.Small }).Elements));
        Assert.Equal("chat", Assert.IsType<ChatElement>(Assert.Single(type.CreateTile(new TileConfig { Size = new TileSize(4, 1) }).Elements)).ActionId);
        Assert.IsType<ChatElement>(Assert.Single(type.CreateTile(new TileConfig { Size = new TileSize(4, 3) }).Elements));
    }

    [Fact]
    public async Task Every_turn_brings_its_action_attachments_and_images_to_the_api()
    {
        var (module, fake, server) = await StartAsync(api: true);
        using var _fake = fake;
        var request = new ContentActionRequest("summarize", ContentItem.Empty)
        {
            History =
            [
                new ContentTurn("Hallo", "Hi") { ActionId = "chat" },
                new ContentTurn(null, "Zwei Bilder: Folie") { ActionId = "imageanswer", Attachments = ContentItem.FromImages([Png1, Png2]) },
            ],
            Attachments = ContentItem.FromText("Ein langer Absatz"),
        };
        await module.RunContentActionAsync(request, new FakeResponse(), default);

        var messages = JsonNode.Parse(server.Requests.Last().Body)!["messages"]!.AsArray();
        Assert.Equal(5, messages.Count);
        Assert.Equal("Hallo", messages[0]!["content"]![0]!["text"]!.GetValue<string>()); // the chat: no instruction
        var images = messages[2]!["content"]!.AsArray();
        Assert.Equal(["image", "image", "text"], images.Select(c => c!["type"]!.GetValue<string>()));
        Assert.Contains("The 2 images above", images[2]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Output only the answers", images[2]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        var last = messages[4]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.StartsWith("Summarize the following content", last, StringComparison.Ordinal);
        Assert.Contains("Ein langer Absatz", last, StringComparison.Ordinal);
    }

    [Fact]
    public void Claude_code_gets_every_image_of_the_conversation_with_the_one_message()
    {
        var request = new ClaudeRequest(ClaudeModels.Opus, Prompts.System,
        [
            new ClaudeMessage(true, "Erste") { Images = [Png1] },
            new ClaudeMessage(false, "Antwort"),
            new ClaudeMessage(true, "Zweite") { Images = [Png2, Png1] },
        ]);
        var input = JsonNode.Parse(ClaudeCodeBackend.Input(request))!["message"]!["content"]!.AsArray();
        Assert.Equal(["image", "image", "image", "text"], input.Select(c => c!["type"]!.GetValue<string>()));
        Assert.Contains("[User] Erste (1 image(s) of the ones above)", input[3]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tab_template_is_one_big_tile_with_the_cores_chat()
    {
        var (module, fake, _) = await StartAsync();
        using var _fake = fake;
        var template = Assert.Single(module.TabTemplates);
        Assert.Equal(("claude", "Claude", ClaudeModule.ClaudeIcon), (template.Id, template.Name, template.Icon));
        var config = Assert.Single(template.Tiles);
        Assert.Equal(("claude.chatpanel", new TileSize(6, 4)), (config.Type, config.Size));

        var type = module.TileTypes.Single(t => t.Id == config.Type);
        Assert.Contains(config.Size, type.AllowedSizes);
        var chat = Assert.Single(type.CreateTile(config).Elements.OfType<ChatElement>());
        Assert.Equal("chat", chat.ActionId);
    }
}
