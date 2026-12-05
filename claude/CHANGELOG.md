# Changelog – Claude plugin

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
