# ue Bar plugins

More plugins for [ue Bar](https://github.com/ueD0minik/ue-bar), the slide-out dashboard at the top edge of the
screen for Windows. They are not part of the ue Bar installer – each plugin has its own version, its own changelog and
its own releases (tags like `claude-v1.0.0`).

[Deutsch](README.de.md)

| Plugin | What it does | Latest |
|---|---|---|
| [Claude](claude/README.md) | Claude in the bar: chat with images (`Win + Alt + C`, own tab), `c <question>`, actions for screenshots, the clipboard history, pins and marked text (ask, summarize, explain, translate, correct), tools of ue Bar with your OK (1.3.0), a sense of time, planned actions, own screenshots and selectable skills (1.4.0), expert roles (1.5.0). With your Claude subscription through Claude Code, or an API key. Nothing is stored. | [releases](https://github.com/ueD0minik/ue-bar-plugins/releases) |
| [Library](bibliothek/README.md) (`bibliothek`) | Expert roles with your own material: text files in a folder, the role chosen in the chat of Claude, answers from your material with the source. Searched on your PC, only the matching places are sent – fewer tokens. | [releases](https://github.com/ueD0minik/ue-bar-plugins/releases) |

## Install a plugin

Each release has `ueBar-plugin-<name>-<version>.zip` (the plugin in one folder named after its ID) and `SHA256SUMS`.

**Portable ue Bar** (`ueBar-<version>-portable.exe` from the [ue Bar releases](https://github.com/ueD0minik/ue-bar/releases),
e.g. on a USB stick or a school share) – make a folder `plugins\` next to the exe, then either:

1. **put the ZIP into `plugins\` as it is** (recommended, plug and play, ue Bar 1.9.0 or newer), or
2. unzip the ZIP in `plugins\` – that gives the folder `plugins\<name>\`.

Start the exe. ue Bar asks once per PC and user whether to allow the plugin. Nothing is installed, no admin rights, a
write-protected stick works: a ZIP is unpacked into `%LOCALAPPDATA%\ueBar\plugin-cache\` on the PC, used from there and
cleaned up automatically when the ZIP is gone or replaced.

**Installed ue Bar:** **Settings → Plugins → Add plugin …**, pick the ZIP, allow it, **Restart now**. This also works
with the portable ue Bar, but then the plugin is copied into the user profile of that PC (`%APPDATA%\ueBar\plugins`).

Each plugin needs the ue Bar version named in its README (the plugin interface version in `plugin.json`).

### Check the download

`SHA256SUMS` lists the SHA-256 of every file of the release. In PowerShell:

```powershell
Get-FileHash .\ueBar-plugin-claude-1.5.0.zip -Algorithm SHA256
```

The hash must match the line for that file in `SHA256SUMS` (upper/lower case does not matter).

## Building

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows and the
[GitHub CLI](https://cli.github.com/) (`gh`) for the SDK package.

```powershell
powershell -File build/get-sdk.ps1     # UeBar.Sdk package from the ue-bar release into packages/
dotnet build
dotnet test
powershell -File build/pack.ps1 -Plugin claude     # dist/ueBar-plugin-claude-<version>.zip + dist/SHA256SUMS
```

The SDK comes as a NuGet package from the [ue-bar releases](https://github.com/ueD0minik/ue-bar/releases) – it is never
copied into this repository. How a plugin is built: [writing a plugin](https://github.com/ueD0minik/ue-bar/blob/main/docs/WRITING-A-PLUGIN.md).

Layout: one folder per plugin (`<name>/src`, `<name>/tests`, `<name>/README.md`, `<name>/README.de.md`,
`<name>/CHANGELOG.md`, `<name>/images/`).

## License

GPL-3.0-or-later – see [LICENSE](LICENSE). Copyright (C) 2026 Dominik Poschinger.

ue Bar and these plugins are not official products of Anthropic. "Claude" and "Claude Code" are names of Anthropic's
products; the Claude plugin only works with them.
