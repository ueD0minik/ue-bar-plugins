# ue Bar – weitere Plugins

Weitere Plugins für die [ue Bar](https://github.com/ueD0minik/ue-bar), das ausfahrbare Dashboard am oberen
Bildschirmrand für Windows. Sie sind nicht im Installer der ue Bar – jedes Plugin hat eine eigene Version, ein eigenes
Changelog und eigene Releases (Tags wie `claude-v1.0.0`).

[English](README.md)

| Plugin | Was es kann | Neueste |
|---|---|---|
| [Claude](claude/README.de.md) | Claude in der Bar: Chat mit Bildern (`Win + Alt + C`, eigener Tab), `c <Frage>`, Aktionen für Screenshots, Zwischenablage-Verlauf, Pins und markierten Text (fragen, zusammenfassen, erklären, übersetzen, korrigieren), Werkzeuge der ue Bar mit deiner Freigabe (1.3.0), Zeitgefühl, geplante Aktionen, eigene Screenshots und auswählbare Skills (1.4.0), Experten-Rollen (1.5.0). Mit deinem Claude-Abo über Claude Code oder einem API-Schlüssel. Nichts wird gespeichert. | [Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) |
| [Bibliothek](bibliothek/README.de.md) | Experten-Rollen mit deinem eigenen Stoff: Textdateien in einen Ordner, die Rolle im Chat von Claude wählen, Antworten aus deinem Stoff mit Quelle. Gesucht wird auf deinem PC, verschickt werden nur die passenden Stellen – weniger Tokens. | [Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) |

## Plugin installieren

Jedes Release hat `ueBar-plugin-<name>-<version>.zip` (das Plugin in einem Ordner mit seiner ID) und `SHA256SUMS`.

**Portable ue Bar** (`ueBar-<version>-portable.exe` aus den [ue-Bar-Releases](https://github.com/ueD0minik/ue-bar/releases),
z. B. auf einem USB-Stick oder im Schul-OneDrive) – neben der exe einen Ordner `plugins\` anlegen, dann entweder:

1. **die ZIP einfach in `plugins\` legen** (empfohlen, Plug and Play, ab ue Bar 1.9.0), oder
2. die ZIP in `plugins\` entpacken – das ergibt den Ordner `plugins\<name>\`.

Die exe starten. Die ue Bar fragt einmal pro PC und Benutzer, ob das Plugin geladen werden darf. Nichts wird
installiert, keine Admin-Rechte, ein schreibgeschützter Stick geht: Eine ZIP wird auf dem PC nach
`%LOCALAPPDATA%\ueBar\plugin-cache\` entpackt, von dort benutzt und automatisch aufgeräumt, wenn die ZIP weg ist oder
ersetzt wurde.

**Installierte ue Bar:** **Einstellungen → Plugins → Plugin hinzufügen …**, die ZIP wählen, erlauben, **Jetzt neu
starten**. Das geht auch mit der portablen ue Bar, dann landet das Plugin aber im Benutzerprofil dieses PCs
(`%APPDATA%\ueBar\plugins`).

Jedes Plugin braucht die in seiner README genannte Version der ue Bar (Schnittstellen-Version in `plugin.json`).

### Download prüfen

`SHA256SUMS` enthält die SHA-256-Prüfsumme jeder Datei des Releases. In PowerShell:

```powershell
Get-FileHash .\ueBar-plugin-claude-1.5.0.zip -Algorithm SHA256
```

Der Wert muss mit der Zeile für diese Datei in `SHA256SUMS` übereinstimmen (Groß-/Kleinschreibung egal).

## Bauen

Voraussetzungen: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) unter Windows und die
[GitHub CLI](https://cli.github.com/) (`gh`) für das SDK-Paket.

```powershell
powershell -File build/get-sdk.ps1     # UeBar.Sdk-Paket aus dem ue-bar-Release nach packages/
dotnet build
dotnet test
powershell -File build/pack.ps1 -Plugin claude     # dist/ueBar-plugin-claude-<version>.zip + dist/SHA256SUMS
```

Das SDK kommt als NuGet-Paket aus den [ue-bar-Releases](https://github.com/ueD0minik/ue-bar/releases) – es wird nie in
dieses Repo kopiert. Wie ein Plugin gebaut wird: [Ein Plugin schreiben](https://github.com/ueD0minik/ue-bar/blob/main/docs/WRITING-A-PLUGIN.md) (Englisch).

## Lizenz

GPL-3.0-or-later – siehe [LICENSE](LICENSE). Copyright (C) 2026 Dominik Poschinger.

Die ue Bar und diese Plugins sind keine offiziellen Produkte von Anthropic. „Claude“ und „Claude Code“ sind Namen von
Produkten von Anthropic; das Claude-Plugin arbeitet nur mit ihnen zusammen.
