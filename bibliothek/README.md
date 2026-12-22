# Library plugin for ue Bar

Expert roles with **your own material**: put text files into a folder, choose the role in the chat – and the assistant
(e.g. Claude) looks up only the matching passages, answers with the terms and account numbers of your material and names
the source.

[Deutsch](README.de.md) · needs **ue Bar 1.13.0** or newer and an assistant plugin with roles, e.g. the
[Claude plugin](../claude/README.md) 1.5.0 or newer (with a Claude subscription **or** an API key)

![The chat with a chosen role: an answer from the material with its source (demo material)](images/chat-role.jpg)

The plugin's ID and folder names are German: `bibliothek` = library, `rolle.txt` = role, `inhaltsverzeichnis.txt` = table
of contents.

## Three steps

1. Next to the portable exe make a folder `bibliothek\` with one folder per subject, e.g. `accounting\`. With the
   installed ue Bar: **Settings → Plugins → Library → Open folder**.
2. Put text files (`.txt` or `.md`) into it, and a `rolle.txt` if you like.
3. At the top of the chat: **Role: none ▾** → choose your role and ask.

```
ueBar-1.13.0-portable.exe
plugins\
  ueBar-plugin-claude-1.5.0.zip
  ueBar-plugin-bibliothek-1.0.0.zip
bibliothek\
  accounting\
    rolle.txt                  (optional)
    inhaltsverzeichnis.txt     (optional)
    chapter-01.txt
    chapter-02.txt
  marketing\
    basics.md
```

| ue Bar | Folder |
|---|---|
| portable | `bibliothek\` next to the exe – a write-protected stick works |
| installed | `%APPDATA%\ueBar\bibliothek\` |
| in addition | **Further library folders** in the settings, e.g. in OneDrive |

Folders that start with `.` or `_` and empty folders are no roles. Subfolders of a role count.

## `rolle.txt` – template

```
Name: Accounting
Description: Journal entries, valuation, annual accounts
Short: acc
Instructions:
You are my accounting teacher.
Journal entries always with the account numbers of the material, debit first, then credit.
Explain the calculation briefly.
```

The German keys (`Name`, `Beschreibung`, `Kurz`, `Anweisung`) work as well. Everything is optional: without the file the
role is named after its folder and gets a neutral instruction. **Short** is the short name for the quick search (one
word); without it the folder name is used. The instructions go on to the end of the file.

## Using it

- **In the chat** (window, tab, tile): choose the role at the top. It holds for the conversation; "New chat" keeps it.
- **Quick search:** `c acc How do I book a warranty provision?`
- **Actions:** "Answer the question" and "Explain" use the chosen role. With the Claude plugin an action can also have a
  fixed role (Settings → Claude → Actions).
- Skills of Claude Code keep working next to it – roles do not replace them. Roles work with an API key too.

## How it saves tokens

The material is searched **on your PC**, without any AI: find headings, make sections, build a search index.

- **Send matches automatically** (default: on): the 3 best places go along with each question. Often that is enough and
  the assistant answers at once.
- If it is not, the assistant looks things up itself – first the search or the table of contents, then only the matching
  sections:

| Tool | What it gives |
|---|---|
| Table of contents | files, sections with lines, keywords |
| Search the material | the best sections with file, lines and a short excerpt |
| Read a section | one section or range of lines, at most about 6,000 characters |

At most about **30,000 characters** of material per answer. All three only read, do not ask, and exist only while a role
is chosen. "Tools completely off" of the assistant switches them off too – the automatic matches stay.

**Measured** with a small demo material, Opus 5.5 through Claude Code, one typical question (all rounds together; a large
part comes from the provider's cache):

| | Input | Output | Time |
|---|---|---|---|
| without a role | about 6,400 tokens | 1,850 | 21 s |
| role, matches on | about 8,200 tokens | 400 | 7 s |
| role, matches off (looks up itself) | about 25,500 tokens in 3 rounds | 750 | 10–13 s |

## Your own table of contents

The plugin makes one by itself: headings with `#`, numbered ones (`3.2 Provisions`), "Chapter 3", lines in CAPITALS – per
section with its lines and the most telling terms. It is only in the cache on the PC, never next to the exe, and is
renewed when files change.

Your own is better: an `inhaltsverzeichnis.txt` in the folder of the role **always wins**. The format is free, for example:

```
chapter-03.txt – Provisions
  3.1 Why provisions, lines 1-40: liabilities, uncertain amount
  3.2 Warranty provision, lines 41-95: rate, allocation, release
```

The generated one is a good start: **Settings → Library → Show generated tables of contents**, copy the file into the
folder of the role and improve it. When files are newer than it, the settings say so – then check whether the lines still
fit. Files that are missing in it are named to the assistant anyway.

## Turning PDF and Word into text

Only `.txt` and `.md` are read (UTF-8 and the older Windows format ANSI).

- **Word:** File → **Save as** → type **Plain text (*.txt)**, in the next window **Unicode (UTF-8)** or "Windows
  (default)".
- **PDF with text:** open it in Word (it converts it) and save as above, or **Save as text** in Adobe Reader.
- **Scanned PDF:** needs text recognition (OCR) first, e.g. single pages with the Screenshot plugin.
- Good for looking things up: **one file per chapter**, and headings on lines of their own with an empty line before.
- Images and formulas get lost; have a quick look at tables.

## Settings

List of the roles with folder, files, size, state of the index and clear notes ("file can not be read as text") ·
**Refresh list** · **Open folder** · **Rebuild index** · further library folders · send matches automatically · name the
source.

## Your material stays private

- Files, index and table of contents stay on your PC (cache: `%LOCALAPPDATA%\ueBar\bibliothek-cache\`, it also holds the
  words of your material). Nothing of it goes into the layout, the sync or the log – the log has numbers only.
- The assistant gets only your question, the instruction of the role and the places needed for this question. What the
  provider does with them follows its terms.
- **Copyright:** school books and course material are protected. Put in only what you may use yourself, for your private
  use – do not pass the folder on or upload it anywhere public.
- On other people's PCs (school): the index stays in the user profile. If you do not want that, delete the folder
  `bibliothek-cache` afterwards.

## Install

[Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) → `ueBar-plugin-bibliothek-<version>.zip`:

- **Portable:** put the ZIP as it is into the folder `plugins\` next to the exe.
- **Installed:** Settings → Plugins → **Add plugin …** → allow → **Restart now**.

## For plugin developers

Roles come through `IAssistantRoleProvider` (interface 1.12) – every plugin can offer some, every assistant plugin can use
them. See [writing a plugin](https://github.com/ueD0minik/ue-bar/blob/main/docs/WRITING-A-PLUGIN.md).

## License

GPL-3.0-or-later.
