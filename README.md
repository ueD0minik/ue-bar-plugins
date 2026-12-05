# ue Bar plugins

More plugins for [ue Bar](https://github.com/ueD0minik/ue-bar), the slide-out dashboard at the top edge of the
screen for Windows. They are not part of the ue Bar installer – each plugin has its own version, its own changelog and
its own releases (tags like `claude-v1.0.0`).

[Deutsch](README.de.md)

| Plugin | What it does | Latest |
|---|---|---|
| [Claude](claude/README.md) | Claude in the bar: chat, `c <question>`, actions for screenshots, the clipboard history, pins and marked text (ask, summarize, explain, translate, correct). With your Claude subscription through Claude Code, or an API key. Nothing is stored. | [releases](https://github.com/ueD0minik/ue-bar-plugins/releases) |

## Install a plugin

1. Download `ueBar-plugin-<name>-<version>.zip` from the [releases](https://github.com/ueD0minik/ue-bar-plugins/releases).
2. In ue Bar: **Settings → Plugins → Add plugin …**, pick the ZIP. ue Bar shows who made it with a clear warning –
   allow it, then **Restart now**.

**Portable, without installing:** the portable `ueBar-<version>-portable.exe` also loads plugins from a folder
`plugins\` next to it. Unzip the plugin ZIP to `plugins\<name>\` next to the exe – or take the ready
`ueBar-<ue Bar version>-portable-<name>-<version>.zip` from the release – and start the exe. Works from a USB stick or a school share,
without admin rights, also write-protected. ue Bar still asks once per PC and user whether to allow the plugin.

**Which ZIP?** Each release has two:

| File | For |
|---|---|
| `ueBar-plugin-<name>-<version>.zip` | only the plugin – add it to an installed or portable ue Bar (Settings → Plugins → Add plugin …) |
| `ueBar-<ue Bar version>-portable-<name>-<version>.zip` | the newest portable ue Bar (`ueBar-portable.exe`) with the plugin next to it in `plugins\<name>\` – unzip and start, e.g. at school |

The portable in the second ZIP is the newest ue Bar release at the time the package was built (both versions are in the
name); it is only packed if it offers the plugin interface the plugin needs. After a new ue Bar release the package can
be rebuilt without a new plugin version (workflow "Rebuild package").

Each plugin needs the ue Bar version named in its README (the plugin interface version in `plugin.json`).

## Building

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows and the
[GitHub CLI](https://cli.github.com/) (`gh`) for the SDK package.

```powershell
powershell -File build/get-sdk.ps1     # UeBar.Sdk package from the ue-bar release into packages/
dotnet build
dotnet test
powershell -File build/pack.ps1 -Plugin claude     # dist/ueBar-plugin-claude-<version>.zip
```

The SDK comes as a NuGet package from the [ue-bar releases](https://github.com/ueD0minik/ue-bar/releases) – it is never
copied into this repository. How a plugin is built: [writing a plugin](https://github.com/ueD0minik/ue-bar/blob/main/docs/WRITING-A-PLUGIN.md).

Layout: one folder per plugin (`<name>/src`, `<name>/tests`, `<name>/README.md`, `<name>/README.de.md`,
`<name>/CHANGELOG.md`, `<name>/images/`).

## License

GPL-3.0-or-later – see [LICENSE](LICENSE). Copyright (C) 2026 Dominik Poschinger.

ue Bar and these plugins are not official products of Anthropic. "Claude" and "Claude Code" are names of Anthropic's
products; the Claude plugin only works with them.
