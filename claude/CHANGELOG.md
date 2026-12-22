# Changelog – Claude plugin

## 1.5.0

Needs ue Bar 1.13.0 or newer (plugin interface 1.12).

- **Expert roles:** other plugins can offer roles – e.g. the new [Library plugin](../bibliothek/README.md) with your own
  material. Choose one at the top of the chat ("Role: none ▾"); it holds for the conversation, "New chat" keeps it. Claude
  gets the instruction of the role, the matching places of your material and – only then – the tools to look things up.
  Works with Claude Code **and** with an API key; ticked skills keep working next to it.
- **Quick search:** `c <short name> <question>` asks with that role, e.g. `c acc What is FIFO?`.
- **Actions:** "Answer the question" and "Explain" use the chosen role; every action can have a fixed role
  (Settings → Claude → Actions → Role).
- **Skills:** "Refresh list" shows the new list at once, without leaving the page (with ue Bar 1.13.0).

## 1.4.0

Runs with ue Bar 1.11.0 or newer (plugin interface 1.10); waiting, planned actions, screenshots without picking and image
IDs come from **ue Bar 1.12.0**.

- **A sense of time:** every request carries date, time and time zone of the PC, so "in 10 minutes" and "at 6 pm" work.
- **Wait and plan** (tools of ue Bar 1.12.0): short pauses inside an answer (up to 60 s, "⏳ 5 s") and actions planned
  for later – one question for the whole plan, each planned step a timer "… (Claude)" with **Stop** in the timer tile, a
  notification when it ran. Planned actions expire when ue Bar ends.
- **Screenshots by Claude** without picking (monitor, active window, window by title, region; asks first) and **image
  IDs** for every image of the conversation – also the ones you attach – to pin, copy, save or read them.
- **Skills (Claude Code only):** Settings → Claude → **Skills** lists your own skills and the ones Claude Code syncs from
  claude.ai (names and descriptions only), each with a checkbox – default none, **Refresh list**. Only the ticked skills
  are loaded, copied into the call's temporary folder; hooks, MCP servers, plugins, CLAUDE.md, the other skills and
  Claude Code's built-in skills stay off, and Claude may read only the files of the ticked skills. Scripts of skills do
  not run. Your Claude Code settings are not changed. Way B (API): no skills, with a note in the settings.
- Claude Code: CLAUDE.md files and the auto memory are switched off for every call as well.

## 1.3.0

Needs ue Bar 1.11.0 or newer (plugin interface 1.10).

- **Claude can use ue Bar – with your OK.** In the chat, "Ask …", "Explain", "Summarize" and "Text from image + question"
  Claude gets the tools ue Bar allows: read the battery, Wi-Fi, media, timers, pins, Home Assistant devices …; pin a
  text, start a timer, switch a light, set the volume … Controlling asks in the chat (**Run** / **Reject**, "Always allow
  this action"), every step shows with **Undo** where possible. Which tools, and how: Settings → Plugins → Claude →
  **Tools**. Translate, Correct and the short answers run without tools.
- **With Claude Code:** the plugin starts a small MCP server inside ue Bar only for the one call – local
  (`127.0.0.1`, random port), with a new random key per call, gone when the answer is there. Claude Code gets only this
  server (`--strict-mcp-config`), no built-in tools (`--tools ""`) and only the tools of ue Bar allowed
  (`--allowedTools mcp__uebar`); instead of `--safe-mode`, which would switch off every MCP server, `--setting-sources ""`
  keeps your settings, CLAUDE.md, hooks, skills and plugins out. Without tools the call is the same as before.
- **With the API key:** tool use of the Messages API, at most 12 rounds per message.
- Text before and after a tool call is kept apart by a paragraph.

## 1.2.0

Needs ue Bar 1.10.0 or newer (plugin interface 1.9); with 1.10.1 the small and the big tile share the chat with the tab
and Ctrl+V takes pictures.

- **Tile "Claude" in "Add tile"** (search "Claude"), in any tab: 4x1 – a field and "Open chat" (sending opens the answer
  in the chat window), 4x3 – the chat itself, the same conversation as in the tab "Claude"; 1x1/2x1 – a tap opens the
  chat. Enter on "Claude" in the quick search opens the chat. The tab template stays.
- **New action "Answer the question"** for text – first for text, only the answers, as short as possible (numbered when
  there are several), with the model for short actions. "Answer the question in the image" stays first for pictures.
- **One list of actions** (settings → Actions): every action with name and instruction to edit right there, a switch to
  show or hide it, the order by dragging – the same list in the same order everywhere (screenshot, Win+V, pins, the
  chat) –, "Reset to default" for built-in actions and "Add own action". Own actions of before are taken over; the
  separate list "Adjust built-in actions" of 1.1.0 is gone (its renames are taken over until the new list is saved).

## 1.1.0

Needs ue Bar 1.10.0 or newer (plugin interface 1.9).

- **A real chat:** `Win + Alt + C` opens the Claude chat (marked text comes along as an attachment), several images per
  message (pasted, dragged in, from a file or a screen area), quick actions as buttons, Copy/Pin/Paste for every answer.
  Every turn brings its own action and images – with the API the images stay in their messages, Claude Code gets every
  image of the conversation with its one message (at most 20, the newest).
- **New action "Answer the question in the image"** – first for images, only the answers, as short as possible
  (numbered when there are several), with the model for short actions.
- **Adjust built-in actions** (settings): another name or another instruction for any built-in action.
- **Tab "Claude":** in edit mode "New tab → Claude" – one big tile with the chat right in the bar (tile type
  `claude.chatpanel`). Temporary like the window: forgotten after the idle time, never stored.

## 1.0.2

- The ZIP now contains one folder `claude\` (unzipped into `plugins\` it gives `plugins\claude\`; with ue Bar 1.9.0 or
  newer the ZIP can also stay packed in `plugins\` next to the portable exe). No package with the portable exe any more –
  it is in the ue Bar release. Each release has a `SHA256SUMS`. The plugin itself is unchanged.

## 1.0.1

- Package with ue Bar 1.8.1: the ZIP "portable + Claude" now contains the newest portable ue Bar (1.8.1) and is named
  after both versions (`ueBar-1.8.1-portable-claude-1.0.1.zip`). The plugin itself is unchanged.

## 1.0.0

First version. Needs ue Bar 1.7.0 or newer (plugin interface 1.8).

- **Two ways to Claude:** your own, unchanged **Claude Code** with your Claude subscription (the plugin never sees,
  stores or reads a Claude.ai token), or an **Anthropic API key** (for PCs without Claude Code, e.g. at school).
  Automatic: Claude Code if it is installed and logged in, otherwise the key.
- **Content actions** in ue Bar: *Ask Claude …*, *Summarize*, *Explain*, *Translate (DE ↔ EN)*, *Correct* (ready to
  paste), *Text from image + question* – after a screenshot, in the `Win + V` history (`Ctrl + K`), in the menu of a
  pin and for marked text (`Win + Alt + C`). Own short actions with name and instruction in the settings.
- **Chat:** tile "Claude" and the quick command `c <question>`; answers with Markdown in the answer window of ue Bar,
  follow-ups, copy, pin, paste.
- **Models:** "Model for chat and questions" (default Opus 5.5 with Claude Code, Sonnet 5.5 with the API) and "Model for
  short actions" (Sonnet 5.5 / Haiku 5.5); with a key the list comes from the API, plus an own model name. A switcher in
  the answer window changes the model for one question.
- **Temporary:** nothing is stored – no history, no content in the log, no session files of Claude Code for these
  calls (`--no-session-persistence`, a transcript for the call's folder would be deleted), images as message content
  (no file). The API key lives only in memory unless "Remember on this PC" is on.
- Each call of Claude Code: no tools, no MCP servers, no customizations (`--safe-mode`), an empty temporary folder.
