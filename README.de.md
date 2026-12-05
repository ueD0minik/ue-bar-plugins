# ue Bar – weitere Plugins

Weitere Plugins für die [ue Bar](https://github.com/ueD0minik/ue-bar), das ausfahrbare Dashboard am oberen
Bildschirmrand für Windows. Sie sind nicht im Installer der ue Bar – jedes Plugin hat eine eigene Version, ein eigenes
Changelog und eigene Releases (Tags wie `claude-v1.0.0`).

[English](README.md)

| Plugin | Was es kann | Neueste |
|---|---|---|
| [Claude](claude/README.de.md) | Claude in der Bar: Chat, `c <Frage>`, Aktionen für Screenshots, Zwischenablage-Verlauf, Pins und markierten Text (fragen, zusammenfassen, erklären, übersetzen, korrigieren). Mit deinem Claude-Abo über Claude Code oder einem API-Schlüssel. Nichts wird gespeichert. | [Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) |

## Plugin installieren

1. `ueBar-plugin-<name>-<version>.zip` aus den [Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) laden.
2. In der ue Bar: **Einstellungen → Plugins → Plugin hinzufügen …**, die ZIP wählen. Die ue Bar zeigt, von wem es ist,
   mit einer deutlichen Warnung – erlauben, dann **Jetzt neu starten**.

**Portabel, ohne Installation:** Die portable `ueBar-<version>-portable.exe` lädt zusätzlich Plugins aus einem Ordner
`plugins\` neben sich. Die Plugin-ZIP nach `plugins\<name>\` neben die exe entpacken – oder gleich die fertige
`ueBar-<ue Bar version>-portable-<name>-<version>.zip` aus dem Release nehmen – und die exe starten. Geht vom USB-Stick oder aus dem
Schul-OneDrive, ohne Admin-Rechte, auch schreibgeschützt. Die ue Bar fragt trotzdem einmal pro PC und Benutzer, ob das
Plugin geladen werden darf.

**Welche ZIP?** Jedes Release hat zwei:

| Datei | Wofür |
|---|---|
| `ueBar-plugin-<name>-<version>.zip` | nur das Plugin – in eine installierte oder portable ue Bar hinzufügen (Einstellungen → Plugins → Plugin hinzufügen …) |
| `ueBar-<ue-Bar-Version>-portable-<name>-<version>.zip` | die neueste portable ue Bar (`ueBar-portable.exe`) mit dem Plugin daneben in `plugins\<name>\` – entpacken und starten, z. B. in der Schule |

Die portable in der zweiten ZIP ist das neueste ue-Bar-Release zum Zeitpunkt des Pakets (beide Versionen stehen im
Namen); gepackt wird nur, wenn sie die Plugin-Schnittstelle bietet, die das Plugin braucht. Nach einem neuen
ue-Bar-Release lässt sich das Paket ohne neue Plugin-Version neu bauen (Workflow „Rebuild package“).

Jedes Plugin braucht die in seiner README genannte Version der ue Bar (Schnittstellen-Version in `plugin.json`).

## Bauen

Voraussetzungen: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) unter Windows und die
[GitHub CLI](https://cli.github.com/) (`gh`) für das SDK-Paket.

```powershell
powershell -File build/get-sdk.ps1     # UeBar.Sdk-Paket aus dem ue-bar-Release nach packages/
dotnet build
dotnet test
powershell -File build/pack.ps1 -Plugin claude     # dist/ueBar-plugin-claude-<version>.zip
```

Das SDK kommt als NuGet-Paket aus den [ue-bar-Releases](https://github.com/ueD0minik/ue-bar/releases) – es wird nie in
dieses Repo kopiert. Wie ein Plugin gebaut wird: [Ein Plugin schreiben](https://github.com/ueD0minik/ue-bar/blob/main/docs/WRITING-A-PLUGIN.md) (Englisch).

## Lizenz

GPL-3.0-or-later – siehe [LICENSE](LICENSE). Copyright (C) 2026 Dominik Poschinger.

Die ue Bar und diese Plugins sind keine offiziellen Produkte von Anthropic. „Claude“ und „Claude Code“ sind Namen von
Produkten von Anthropic; das Claude-Plugin arbeitet nur mit ihnen zusammen.
