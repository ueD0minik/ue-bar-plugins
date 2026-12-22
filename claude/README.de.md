# Claude-Plugin für die ue Bar

Claude in der [ue Bar](https://github.com/ueD0minik/ue-bar): zu einem Screenshot fragen, einen Eintrag der Zwischenablage
zusammenfassen, den gerade in Word markierten Text korrigieren – und die Antwort direkt wieder einfügen. Chatten mit `Win + Alt + C`,
im eigenen Tab in der Bar, mit der Kachel oder `c <Frage>` in der Schnellsuche – mit Bildern. Nichts wird gespeichert.

[English](README.md) · braucht **ue Bar 1.13.0** oder neuer (Plugin 1.5.0; für ue Bar 1.11 und 1.12 Plugin 1.4.0, für 1.10 Plugin 1.2.0, für 1.7–1.9 Plugin 1.0.2)

![Das Antwortfenster: eine Frage zu markiertem Text und eine Nachfrage](images/answer-window.jpg)

## Was es kann

| Wo | Wie |
|---|---|
| Nach einem Screenshot (`Win + Alt + S`) | **Aktionen …** (`Strg + K`) in der Leiste → z. B. *Claude fragen …* |
| Zwischenablage-Verlauf (`Win + V`) | Eintrag wählen, `Strg + K` → z. B. *Zusammenfassen* |
| Ein Pin | Rechtsklick → **Aktionen** |
| Chat | `Win + Alt + C` – markierter Text kommt mit; tippen oder eine Schnell-Aktion klicken (z. B. *Korrigieren* → **Einfügen**) |
| Chat in der Bar | Bearbeiten → **Neuer Tab** → **Claude**, oder **Kachel hinzufügen** → „Claude“ suchen, in jedem Tab (4x1: Feld, 4x3: der Chat) |
| Chat, weitere Wege | die Kachel „Claude“ oder `c <Frage>` in der Schnellsuche |

Aktionen: **Frage beantworten** (bei Text ganz oben) und **Frage im Bild beantworten** (bei Bildern ganz oben) – nur
die Antworten, so kurz wie möglich · **Claude fragen …** (Inhalt plus eigene Frage) · **Zusammenfassen** · **Erklären** · **Übersetzen** (DE ↔ EN,
automatisch erkannt) · **Korrigieren** (Rechtschreibung und Grammatik, direkt einfügbar) · **Text aus Bild + Frage** ·
und eigene Aktionen. **Einstellungen → Aktionen:** eine Liste aller Aktionen – Name und Anweisung direkt ändern,
an/aus, Reihenfolge per Ziehen (überall dieselbe), „Auf Standard zurücksetzen“, „Eigene Aktion hinzufügen“.

Die Antwort erscheint im Chatfenster der ue Bar: Markdown, Bilder (`Strg + V`, hineinziehen oder die Büroklammer –
Datei oder Bildschirmbereich; mehrere pro Nachricht), Schnell-Aktionen für das Angehängte und für jede Antwort
**Kopieren** (`Strg + Umschalt + C`), **Anpinnen**, **Einfügen** in das Fenster, aus dem der Inhalt kam, ein Feld zum
Nachfragen (`Enter` sendet, `Umschalt + Enter` macht eine neue Zeile), ein Umschalter für das Modell dieser einen
Frage, **Neuer Chat**. Geantwortet wird in der Sprache der Frage (im Zweifel Deutsch).

## Werkzeuge der ue Bar (1.3.0)

Im Chat und bei „Claude fragen …“, „Erklären“, „Zusammenfassen“ und „Text aus Bild + Frage“ kann Claude nutzen, was die
ue Bar anbietet: „Wie ist mein Akkustand?“, „Pinn mir ‚Seite 42‘ an“, „Schau dir meinen Pin an und fass ihn zusammen“,
„Mach das Licht in meinem Zimmer an“.

- **Lesen** (Akku, WLAN, Medien, Timer, Pins, Home-Assistant-Geräte …) läuft ohne Nachfrage. **Steuern** fragt direkt
  im Chat: **Ausführen** / **Ablehnen**, mit „Für diese Aktion immer erlauben“. Erledigte Schritte stehen im Chat, wo
  möglich mit **Rückgängig**.
- **Einstellungen → Plugins → Claude → Werkzeuge:** alle Werkzeuge nach Plugin mit Aus / Nachfragen / Immer erlauben,
  „Werkzeuge ganz aus“, „Zwischenablage-Verlauf lesen“ (standardmäßig aus).
- Nie: Plugins installieren, Sicherheitseinstellungen, Schlüssel, Dateien löschen, Nachrichten an andere, die ue Bar
  beenden. Solange ein Bild, ein Pin oder anderer Inhalt im Gespräch ist, fragt jede Steuer-Aktion – Text in einem
  Screenshot ist nie eine Anweisung. Höchstens 10 Steuer-Aktionen pro Nachricht.
- **Wie, mit Claude Code:** Für jeden Aufruf startet das Plugin einen kleinen MCP-Server in der ue Bar – nur auf
  `127.0.0.1`, zufälliger Port, neuer Zufallsschlüssel, weg, sobald die Antwort da ist – und gibt Claude Code nur diesen
  einen Server und nur dessen Werkzeuge. **Mit API-Schlüssel:** das Tool-Use der API. Nichts läuft, solange du nichts
  sendest.

## Uhrzeit, geplante Aktionen und Screenshots (1.4.0, ue Bar 1.12.0)

- **Claude kennt die Uhrzeit:** Jede Anfrage enthält Datum, Uhrzeit und Zeitzone deines PCs („Now it is Friday,
  11 December 2026, 14:32 (Europe/Vienna) …“), damit „in 10 Minuten“ oder „um 18 Uhr“ etwas bedeuten. Das geht auch mit
  ue Bar 1.11.0.
- **Warten:** Für kurze Folgen – „Mach das WLAN an und nach 5 Sekunden wieder aus“ – pausiert Claude in seiner Antwort
  (höchstens 60 s); im Chat steht „⏳ 5 s“.
- **Geplante Aktionen:** „Mach das Licht an und in 2 Minuten wieder aus“, „um 18 Uhr meinen Monitor aus“ (höchstens
  24 h im Voraus). Du bekommst **eine** Frage für den ganzen Plan mit allen Schritten und Zeiten („Plan: Licht an –
  jetzt, Licht aus – in 2 min“). Danach läuft es ohne erneute Frage – auch wenn der Chat inzwischen zu ist.
  - **Wo sie stehen:** Jeder geplante Schritt ist ein Timer des Timer-Plugins mit einem Namen wie „Licht aus (Claude)“
    und der Restzeit – in der Timer-Kachel und der Timer-Liste.
  - **Abbrechen:** **Abbrechen** bei diesem Timer. Schaltest du das Werkzeug unter Einstellungen → Werkzeuge aus, läuft
    es ebenfalls nicht.
  - Danach eine kurze Meldung („Licht aus – erledigt (von Claude geplant)“), Fehler ebenso. Höchstens 10 geplante
    Aktionen gleichzeitig. **Beim Beenden der ue Bar verfallen sie** (nichts wird gespeichert); der nächste Start sagt
    es einmal.
  - Braucht das eingeschaltete Timer-Plugin.
- **Screenshots durch Claude:** „Mach einen Screenshot von meinem Bildschirm und pinn ihn an“, „Screenshot vom aktiven
  Fenster – was steht drauf?“. Ein Monitor (der mit der Maus, oder „Monitor 2“), das aktive Fenster, ein Fenster nach
  Titel oder ein Bereich – ohne dass du auswählst. Es **fragt vorher** („Immer erlauben“ ist wählbar). Die ue Bar ist nie
  auf dem Bild; „Vor Bildschirmaufnahmen verbergen“ bleibt an.
- **Bild-IDs:** Jedes Bild im Gespräch – Claudes Screenshots und deine angehängten Bilder – bekommt eine ID wie `img1`,
  nur im Arbeitsspeicher und nur für dieses Gespräch. Damit gehen „pinn das an“, „kopier es“, „speicher es“ (in deinen
  Screenshot-Ordner, nur wenn du es sagst) und „was steht da“ (Windows-OCR) mit jedem davon. Anpinnen, Kopieren und
  Speichern fragen wie jede Steuer-Aktion. Ein neuer Chat vergisst die IDs.

## Experten-Rollen (1.5.0)

Ein anderes Plugin kann Rollen anbieten, z. B. die [Bibliothek](../bibliothek/README.de.md): Ein Ordner mit deinen
eigenen Textdateien wird zu „mein Lehrer für Unternehmensrechnung“. Ohne so ein Plugin ändert sich hier nichts.

- **Wählen:** oben im Chat (Fenster, Tab, Kachel) **Rolle: keine ▾**. Die Rolle gilt für das Gespräch, „Neuer Chat“
  behält sie.
- **Schnellsuche:** `c <Kurzname> <Frage>`, z. B. `c unco Was ist FIFO?`. `c <Frage>` geht weiter wie bisher.
- **Aktionen:** *Frage beantworten* (Text und Bild) und *Erklären* nutzen die gewählte Rolle, *Claude fragen …* zeigt die
  Auswahl. Zusammenfassen, Übersetzen und Korrigieren laufen ohne. Unter **Einstellungen → Aktionen → Rolle** kann jede
  Aktion „Keine Rolle“ oder eine **feste Rolle** haben – z. B. eine eigene Aktion „UNCO: Buchungssatz“, die sie immer
  nutzt.
- **Was Claude bekommt:** die Anweisung der Rolle, die zur Frage passenden Stellen aus dem Stoff und die Werkzeuge zum
  Nachschlagen. Die lesen nur, fragen nicht nach und sind nur mit Rolle da. „Werkzeuge ganz aus“ schaltet auch sie ab.
- Geht mit Claude Code und mit API-Schlüssel. Angehakte Skills funktionieren daneben weiter – mit Claude Code.

## Skills (1.4.0, nur Claude Code)

Deine eigenen Skills (`.claude\skills`) und die Skills und Plugins, die Claude Code von claude.ai synchronisiert, lassen
sich auch hier nutzen – **nur die, die du anhakst**, unter Einstellungen → Plugins → Claude → **Skills** (Standard: keiner;
**Liste aktualisieren** liest neu). Für die Liste liest die ue Bar nur Namen und Beschreibungen. Für einen Aufruf kopiert
sie nur die angehakten Skill-Ordner in den Temp-Ordner des Aufrufs und lässt Claude Code nur diese laden: **Hooks,
MCP-Server, Plugins, CLAUDE.md, deine übrigen Skills und die eingebauten Skills von Claude Code bleiben aus**, und Claude
darf nur die Dateien der angehakten Skills lesen. Skills liefern Wissen und Anleitungen – **Programme oder Skripte aus
Skills laufen hier nicht**. Deine normalen Claude-Code-Einstellungen bleiben unverändert. Mit API-Schlüssel (Weg B) gibt
es keine Skills.

## Zwei Wege zu Claude

**A – dein Claude-Abo über Claude Code (empfohlen).** Das Plugin startet dein eigenes, unverändertes
[Claude Code](https://code.claude.com/docs/en/setup) (`claude -p`) und liest seine Antwort. Die ue Bar sieht, speichert
und liest **nie** ein Claude.ai-Token – Anthropics Regeln erlauben anderen Apps keinen eigenen Claude.ai-Login und kein
Aufbewahren dieser Zugangsdaten, und dieses Plugin tut das auch nicht.

- **Anmelden:** Einstellungen → Plugins → Claude → **Claude Code öffnen**. Ein Terminal öffnet sich mit
  `claude auth login`; die Anmeldung läuft komplett über Anthropics eigenen Ablauf im Browser. Danach **Erneut prüfen**.
- **Nicht installiert?** Die Einstellungen verlinken die offizielle Installationsanleitung. Das Plugin installiert
  Claude Code nicht selbst.
- Jeder Aufruf läuft in einem festen, schmalen Rahmen: **keine Werkzeuge von Claude Code** (keine Shell, keine
  Dateien, kein Web), **keine MCP-Server** außer dem der ue Bar für diesen Aufruf (siehe *Werkzeuge der ue Bar*),
  **keine Anpassungen** (keine Einstellungen, CLAUDE.md, Hooks, Skills, Plugins – `--safe-mode`, mit Werkzeugen
  `--setting-sources ""`), in einem neuen, **leeren Temp-Ordner**. Deine eigenen Claude-Code-Sitzungen und -Einstellungen bleiben unberührt.
- Es gelten die Limits deines Abos. Ist eines erreicht, sagt das Fenster das (und ab wann es wieder geht).

**B – ein Anthropic-API-Schlüssel.** Für PCs ohne Claude Code. Den Schlüssel in den Einstellungen eingeben. **„Auf diesem
PC merken“** ist standardmäßig aus: Dann lebt der Schlüssel nur im Arbeitsspeicher, bis die ue Bar endet – nichts auf der
Platte. An: verschlüsselt mit Windows-DPAPI gespeichert. **API prüfen** sagt, ob die API aus diesem Netz erreichbar ist
(Schulnetze sperren sie oft) und ob der Schlüssel funktioniert.

**Automatisch** (Standard) nimmt Claude Code, wenn es installiert und angemeldet ist, sonst den Schlüssel. Wählbar sind
auch „Nur Claude Code“ und „Nur API-Schlüssel“.

## Modelle, Limits und Kosten

| Feld | Mit Claude Code (Abo) | Mit der API (kostet pro Nutzung) |
|---|---|---|
| Modell für Chat und Fragen | **Opus 5.5** | **Sonnet 5.5** |
| Modell für Kurz-Aktionen (Zusammenfassen, Übersetzen, Korrigieren …) | **Sonnet 5.5** | **Haiku 5.5** |

Opus verbraucht Abo-Limits schneller bzw. kostet über die API mehr. Mit Schlüssel zeigt die Liste die Modelle, die die
API anbietet; „Eigenes Modell“ nimmt jeden Modellnamen.

## Nichts wird gespeichert

- Das Gespräch lebt nur im Chatfenster bzw. im Chat-Tab (auch Bilder – nur im Arbeitsspeicher). Es ist weg, wenn du das
  Fenster schließt, bei **Neuer Chat** und nach einer
  Zeit ohne Nutzung (Standard 15 Minuten, einstellbar).
- Kein Verlauf. Das Log nennt Aktion, Weg, Modell, Dauer und Fehler – nie Inhalte, nie den Schlüssel.
- Claude Code schreibt für diese Aufrufe **keine Sitzungsdateien** (`--no-session-persistence`); sollte für den
  Temp-Ordner des Aufrufs doch eine entstehen, wird sie sofort gelöscht. Bilder gehen als Inhalt der Nachricht mit – es
  gibt keine Bilddatei. Die Kopien angehakter Skills liegen nur in diesem Temp-Ordner und verschwinden mit ihm; in den
  Einstellungen steht nur, welche Skills angehakt sind.
- **Ehrlich:** Lokal wird nichts aufbewahrt. Was Anthropic auf seinen Servern aufbewahrt, richtet sich nach deinen
  Konto- bzw. API-Bedingungen und den Datenschutz-Einstellungen deines Claude-Kontos.

## In der Schule

- Einen **eigenen** API-Schlüssel in einem **eigenen Workspace** mit **Ausgabenlimit** anlegen (console.anthropic.com),
  „Auf diesem PC merken“ aus lassen und den Schlüssel widerrufen, wenn du ihn nicht mehr brauchst.
- **Portabel, ohne Installation:** neben `ueBar-<version>-portable.exe` (aus dem
  [ue-Bar-Release](https://github.com/ueD0minik/ue-bar/releases)) einen Ordner `plugins\` anlegen und
  `ueBar-plugin-claude-<version>.zip` **so wie sie ist** hineinlegen (Plug and Play, ab ue Bar 1.9.0) – oder dort
  entpacken, das ergibt `plugins\claude\`. Auf einem Stick oder im Schul-OneDrive, dann die exe starten. Nichts wird
  installiert, keine Admin-Rechte, ein schreibgeschützter Stick geht. Die ue Bar fragt einmal pro PC und Benutzer, ob das
  Plugin geladen werden darf (wird ein Schul-Profil beim Abmelden gelöscht, fragt sie eben wieder).

## Installieren

[Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) → `ueBar-plugin-claude-<version>.zip` → in der ue Bar
**Einstellungen → Plugins → Plugin hinzufügen …** → erlauben → **Jetzt neu starten**.

## Lizenz

GPL-3.0-or-later. Kein offizielles Produkt von Anthropic.
