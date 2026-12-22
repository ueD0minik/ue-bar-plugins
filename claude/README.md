# Claude plugin for ue Bar

Claude in [ue Bar](https://github.com/ueD0minik/ue-bar): ask about a screenshot, summarize a clipboard entry, correct
the text you just marked in Word – and paste the answer straight back. Chat with `Win + Alt + C`, in its own tab in the
bar, with the tile or `c <question>` in the quick search – with images. Nothing is stored.

[Deutsch](README.de.md) · needs **ue Bar 1.13.0** or newer (plugin 1.5.0; for ue Bar 1.11 and 1.12 use plugin 1.4.0, for 1.10 plugin 1.2.0, for 1.7–1.9 plugin 1.0.2)

![The answer window: a question about marked text and a follow-up](images/answer-window.jpg)

## What it does

| Where | How |
|---|---|
| After a screenshot (`Win + Alt + S`) | **Actions …** (`Ctrl + K`) on the bar → e.g. *Ask Claude …* |
| Clipboard history (`Win + V`) | select an entry, `Ctrl + K` → e.g. *Summarize* |
| A pin | right-click → **Actions** |
| Chat | `Win + Alt + C` – marked text comes along; type, or click a quick action (e.g. *Correct* → **Paste**) |
| Chat in the bar | edit mode → **New tab** → **Claude**, or **Add tile** → search "Claude" in any tab (4x1: field, 4x3: the chat) |
| Chat, other ways | the tile "Claude", or `c <question>` in the quick search |

Actions: **Answer the question** (first for text) and **Answer the question in the image** (first for images) – only
the answers, as short as possible · **Ask Claude …** (content plus your own question) · **Summarize** · **Explain** · **Translate** (DE ↔ EN,
recognized automatically) · **Correct** (spelling and grammar, ready to paste) · **Text from image + question** · and
your own actions. **Settings → Actions:** one list of all actions – name and instruction to edit, show/hide, the order
by dragging (the same everywhere), "Reset to default", "Add own action".

The answer appears in the chat window of ue Bar: Markdown, images (`Ctrl + V`, drag and drop, or the paper clip – file
or screen area; several per message), quick actions for what you attached, and for every answer **Copy**
(`Ctrl + Shift + C`), **Pin**, **Paste** into the window the content came from, a field for follow-ups (`Enter` sends,
`Shift + Enter` is a new line), a switcher for the model of this one question, **New chat**. Answers come
in the language of your question (German if unclear).

## Tools of ue Bar (1.3.0)

In the chat and in "Ask …", "Explain", "Summarize" and "Text from image + question" Claude can use what ue Bar offers:
"How full is my battery?", "Pin 'page 42' for me", "Look at my pin and sum it up", "Turn on the light in my room".

- **Reading** (battery, Wi-Fi, media, timers, pins, Home Assistant devices …) runs without a question. **Controlling**
  asks right in the chat: **Run** / **Reject**, with "Always allow this action". Done steps show with **Undo** where
  possible.
- **Settings → Plugins → Claude → Tools:** every tool by plugin with Off / Ask / Always allow, "Tools completely off",
  "Read the clipboard history" (off by default).
- Never: installing plugins, security settings, keys, deleting files, messages to others, quitting ue Bar. While a
  picture, a pin or other content is in the conversation, every control action asks – text in a screenshot is never an
  instruction. At most 10 control actions per message.
- **How, with Claude Code:** for each call the plugin starts a small MCP server inside ue Bar – only on `127.0.0.1`, a
  random port, a new random key, gone when the answer is there – and gives Claude Code only this one server and only its
  tools. **With the API key:** the tool use of the API. Nothing runs while you do not send.

## Time, planned actions and screenshots (1.4.0, ue Bar 1.12.0)

- **Claude knows the time:** every request carries date, time and time zone of your PC ("Now it is Friday, 11 December
  2026, 14:32 (Europe/Vienna) …"), so "in 10 minutes" or "at 6 pm" mean something. This part works with ue Bar 1.11.0
  too.
- **Wait:** for short sequences – "turn the Wi-Fi on and off again after 5 seconds" – Claude pauses inside its answer
  (at most 60 s); the chat shows "⏳ 5 s".
- **Planned actions:** "turn the light on and off again in 2 minutes", "my monitor off at 18:00" (at most 24 h ahead).
  You get **one** question for the whole plan with every step and its time ("Plan: light on – now, light off – in
  2 min"). After that it runs without asking again – even when the chat is closed.
  - **Where they are:** each planned step is a timer of the Timer plugin, named like "Light off (Claude)", with the time
    left – in the timer tile and the timer list.
  - **Cancel:** **Stop** on that timer. Switching the tool off in Settings → Tools also stops it from running.
  - Afterwards a short notification ("Light off – done (planned by Claude)"), errors likewise. At most 10 planned
    actions at a time. **Closing ue Bar drops them** (nothing is saved); the next start says so once.
  - Needs the Timer plugin to be on.
- **Screenshots by Claude:** "take a screenshot of my screen and pin it", "screenshot of the active window – what does it
  say?". A monitor (the one with the mouse, or "monitor 2"), the active window, a window by title or a region – without
  you picking. It **asks first** (you can choose "Always allow" for it). ue Bar is never on the picture; "Hide from
  screen captures" stays on.
- **Image IDs:** every image in the conversation – Claude's screenshots and the images you attach – gets an ID like
  `img1`, only in memory and only for this conversation. So "pin that", "copy it", "save it" (to your screenshot folder,
  only when you say so) and "what does it say" (Windows OCR) work on any of them. Pin, copy and save ask like every
  control action. A new chat forgets the IDs.

## Expert roles (1.5.0)

Another plugin can offer roles, e.g. the [Library plugin](../bibliothek/README.md): a folder with your own text files
becomes "my accounting teacher". Without such a plugin nothing changes here.

- **Choose:** at the top of the chat (window, tab, tile) **Role: none ▾**. The role holds for the conversation; "New chat"
  keeps it.
- **Quick search:** `c <short name> <question>`, e.g. `c acc What is FIFO?`. `c <question>` keeps working as before.
- **Actions:** *Answer the question* (text and image) and *Explain* use the chosen role; *Ask Claude …* shows the
  selector. Summarize, translate and correct work without it. Under **Settings → Actions → Role** every action can have
  "No role" or a **fixed role** – e.g. an own action "Accounting: journal entry" that always uses it.
- **What Claude gets:** the instruction of the role, the places of the material that fit the question, and the tools to
  look up more. They only read, do not ask, and are there only with a role. "Tools completely off" switches them off too.
- Works with Claude Code and with an API key. Ticked skills keep working next to a role – with Claude Code.

## Skills (1.4.0, Claude Code only)

Your own skills (`.claude\skills`) and the skills and plugins Claude Code syncs from claude.ai can be used here too –
**only the ones you tick** under Settings → Plugins → Claude → **Skills** (default: none; **Refresh list** reads them
again). ue Bar reads only their names and descriptions for the list. For a call it copies just the ticked skill folders
into the call's temporary folder and lets Claude Code load only those: **hooks, MCP servers, plugins, CLAUDE.md, your
other skills and Claude Code's built-in skills stay off**, and Claude may only read the files of the ticked skills.
Skills give knowledge and instructions – **programs or scripts of a skill do not run here**. Your normal Claude Code
settings are not changed. With an API key (way B) there are no skills.

## Two ways to Claude

**A – your Claude subscription through Claude Code (recommended).** The plugin starts your own, unchanged
[Claude Code](https://code.claude.com/docs/en/setup) (`claude -p`) and reads its answer. ue Bar never sees, stores or
reads a Claude.ai token – Anthropic's rules do not allow other apps to offer their own Claude.ai login or to keep its
credentials, and this plugin does not.

- **Log in:** Settings → Plugins → Claude → **Open Claude Code**. A terminal opens with `claude auth login`; the login
  runs completely in Anthropic's own flow in the browser. Then **Check again**.
- **Not installed?** The settings link to the official installation guide. The plugin does not install Claude Code.
- Every call runs with a fixed, narrow frame: **no tools of Claude Code** (no shell, no files, no web), **no MCP
  servers** except the one of ue Bar for this call (see *Tools of ue Bar*), **no customizations** (no settings,
  CLAUDE.md, hooks, skills, plugins – `--safe-mode`, with tools `--setting-sources ""`), in a new **empty temporary
  folder**. Your own
  Claude Code sessions and settings are not touched.
- Your subscription limits apply. When one is reached, the window says so (and from when it is available again).

**B – an Anthropic API key.** For PCs without Claude Code. Enter the key in the settings. **"Remember on this PC"** is
off by default: the key then lives only in memory until ue Bar ends – nothing on the disk. On: stored encrypted with
Windows DPAPI. **Check API** tells whether the API is reachable from this network (school networks often block it) and
whether the key works.

**Automatic** (default) takes Claude Code when it is installed and logged in, otherwise the key. You can also choose
"Only Claude Code" or "Only API key".

## Models, limits and costs

| Field | With Claude Code (subscription) | With the API (paid per use) |
|---|---|---|
| Model for chat and questions | **Opus 5.5** | **Sonnet 5.5** |
| Model for short actions (summarize, translate, correct …) | **Sonnet 5.5** | **Haiku 5.5** |

Opus uses up subscription limits faster and costs more through the API. With a key the list shows the models the API
offers; "Own model" takes any model name.

## Nothing is stored

- The conversation lives only in the chat window or the chat tab (images too – memory only). It is gone when you close
  the window, on **New chat**, and after a
  time without use (default 15 minutes, settable).
- No history. The log names action, way, model, duration and errors – never content, never the key.
- Claude Code writes **no session files** for these calls (`--no-session-persistence`); should one still appear for the
  call's temporary folder, it is deleted right away. Images go as content of the message – there is no image file.
  The copies of ticked skills live only in that temporary folder and go with it; the settings keep only which skills are
  ticked.
- **Honestly:** locally nothing is kept. What Anthropic keeps on its servers follows your account or API terms and the
  privacy settings of your Claude account.

## At school

- Use your **own** API key in its **own workspace** with a **spending limit** (console.anthropic.com), leave "Remember
  on this PC" off, and revoke the key when you no longer need it.
- **Portable, without installing:** next to `ueBar-<version>-portable.exe` (from the
  [ue Bar release](https://github.com/ueD0minik/ue-bar/releases)) make a folder `plugins\` and put
  `ueBar-plugin-claude-<version>.zip` into it **as it is** (plug and play, ue Bar 1.9.0 or newer) – or unzip it there,
  which gives `plugins\claude\`. On a stick or in the school OneDrive, then start the exe. Nothing is installed, no admin
  rights, a write-protected stick works. ue Bar asks once per PC and user whether to allow the plugin (a school profile
  that is deleted at logoff means it asks again).

## Install

[Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) → `ueBar-plugin-claude-<version>.zip` → in ue Bar
**Settings → Plugins → Add plugin …** → allow → **Restart now**.

## License

GPL-3.0-or-later. Not an official product of Anthropic.
