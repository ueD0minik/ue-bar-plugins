# Bibliothek – Plugin für die ue Bar

Experten-Rollen mit **deinem eigenen Stoff**: Du legst Textdateien in einen Ordner, wählst im Chat die Rolle – und der
Assistent (z. B. Claude) schlägt nur die passenden Stellen nach, antwortet mit den Begriffen und Kontonummern aus deinem
Stoff und nennt die Quelle.

[English](README.md) · braucht **ue Bar 1.13.0** oder neuer und ein Assistenten-Plugin mit Rollen, z. B. das
[Claude-Plugin](../claude/README.de.md) ab 1.5.0 (mit Claude-Abo **oder** API-Schlüssel)

![Der Chat mit gewählter Rolle: Antwort aus dem Stoff mit Quelle (Demo-Stoff)](images/chat-role.jpg)

## In drei Schritten

1. Neben der portablen exe einen Ordner `bibliothek\` anlegen, darin einen Ordner je Thema, z. B.
   `unternehmensrechnung\`. Bei der installierten ue Bar: **Einstellungen → Plugins → Bibliothek → Ordner öffnen**.
2. Textdateien (`.txt` oder `.md`) hineinlegen, dazu wenn du magst eine `rolle.txt`.
3. Im Chat oben **Rolle: keine ▾** → deine Rolle wählen und fragen.

```
ueBar-1.13.0-portable.exe
plugins\
  ueBar-plugin-claude-1.5.0.zip
  ueBar-plugin-bibliothek-1.0.0.zip
bibliothek\
  unternehmensrechnung\
    rolle.txt                  (freiwillig)
    inhaltsverzeichnis.txt     (freiwillig)
    kapitel-01.txt
    kapitel-02.txt
  bw\
    marketing.md
```

| ue Bar | Ordner |
|---|---|
| portabel | `bibliothek\` neben der exe – ein schreibgeschützter Stick geht |
| installiert | `%APPDATA%\ueBar\bibliothek\` |
| zusätzlich | **Weitere Bibliotheksordner** in den Einstellungen, z. B. in OneDrive |

Ordner, die mit `.` oder `_` beginnen, und leere Ordner sind keine Rollen. Unterordner in einer Rolle zählen mit.

## `rolle.txt` – Vorlage

```
Name: Unternehmensrechnung
Beschreibung: Buchungssätze, Bewertung, Abschluss
Kurz: unco
Anweisung:
Du bist mein Lehrer für Unternehmensrechnung.
Buchungssätze immer mit Kontonummern aus dem Stoff, Soll zuerst, dann Haben.
Erkläre den Rechenweg kurz.
```

Alles ist freiwillig. Fehlt die Datei, heißt die Rolle wie der Ordner und bekommt eine neutrale Anweisung. **Kurz** ist
der Kurzname für die Schnellsuche (ein Wort); ohne ihn gilt der Ordnername. Die Anweisung geht bis zum Ende der Datei.

## Benutzen

- **Im Chat** (Fenster, Tab, Kachel): oben die Rolle wählen. Sie gilt für das Gespräch, „Neuer Chat“ behält sie.
- **Schnellsuche:** `c unco Wie buche ich eine Garantierückstellung?`
- **Aktionen:** „Frage beantworten“ und „Erklären“ nutzen die gewählte Rolle. Beim Claude-Plugin kann eine Aktion auch
  eine feste Rolle haben (Einstellungen → Claude → Aktionen).
- Skills von Claude Code funktionieren daneben weiter – Rollen ersetzen sie nicht. Rollen gehen auch mit API-Schlüssel.

## Wie es Tokens spart

Der Stoff wird **auf deinem PC** durchsucht, ganz ohne KI: Überschriften finden, Abschnitte bilden, Suchindex aufbauen.

- **Treffer automatisch mitschicken** (Standard: an): Zu jeder Frage gehen die 3 besten Stellen gleich mit. Oft reicht
  das, und der Assistent antwortet sofort.
- Reicht es nicht, schlägt er selbst nach – zuerst Suche oder Inhaltsverzeichnis, dann nur die passenden Abschnitte:

| Werkzeug | Was es liefert |
|---|---|
| Inhaltsverzeichnis | Dateien, Abschnitte mit Zeilen, Stichwörter |
| Stoff durchsuchen | die besten Abschnitte mit Datei, Zeilen und kurzem Auszug |
| Abschnitt lesen | einen Abschnitt oder Zeilenbereich, höchstens etwa 6.000 Zeichen |

Höchstens etwa **30.000 Zeichen** Stoff je Antwort. Alle drei lesen nur, fragen nicht nach und sind nur da, wenn eine
Rolle gewählt ist. „Werkzeuge ganz aus“ beim Assistenten schaltet auch sie ab – die automatischen Treffer bleiben.

**Gemessen** mit einem kleinen Demo-Stoff, Opus 5.5 über Claude Code, eine typische Frage (alle Runden zusammen, davon
kommt ein großer Teil aus dem Zwischenspeicher des Anbieters):

| | Eingabe | Ausgabe | Dauer |
|---|---|---|---|
| ohne Rolle | rund 6.400 Tokens | 1.850 | 21 s |
| Rolle, Treffer an | rund 8.200 Tokens | 400 | 7 s |
| Rolle, Treffer aus (schlägt selbst nach) | rund 25.500 Tokens in 3 Runden | 750 | 10–13 s |

## Eigenes Inhaltsverzeichnis

Ohne dein Zutun erzeugt das Plugin eines: Überschriften mit `#`, nummerierte (`3.2 Rückstellungen`), „Kapitel 3“, Zeilen
in GROSSBUCHSTABEN – je Abschnitt mit Zeilen und den wichtigsten Fachwörtern. Es liegt nur im Zwischenspeicher auf dem
PC, nie neben der exe, und wird erneuert, wenn sich Dateien ändern.

Besser wird es mit einem eigenen: Eine `inhaltsverzeichnis.txt` im Ordner der Rolle hat **immer Vorrang**. Das Format ist
frei, zum Beispiel:

```
kapitel-03.txt – Rückstellungen
  3.1 Wozu Rückstellungen, Zeilen 1-40: Fremdkapital, ungewisse Höhe
  3.2 Garantierückstellung, Zeilen 41-95: Prozentsatz, Dotierung 7440/3040, Auflösung
```

Als Anfang taugt das erzeugte: **Einstellungen → Bibliothek → Erzeugte Inhaltsverzeichnisse zeigen**, die Datei in den
Ordner der Rolle kopieren und verbessern. Sind Dateien danach neuer, steht das in den Einstellungen – dann kurz prüfen,
ob die Zeilen noch stimmen. Dateien, die darin fehlen, nennt das Plugin dem Assistenten trotzdem.

## PDF und Word in Text umwandeln

Gelesen werden nur `.txt` und `.md` (UTF-8 und das ältere Windows-Format ANSI).

- **Word:** Datei → **Speichern unter** → Dateityp **Nur Text (*.txt)**, im nächsten Fenster **Unicode (UTF-8)** oder
  „Windows (Standard)“.
- **PDF mit Text:** in Word öffnen (wandelt es um) und wie oben speichern, oder in Adobe Reader **Als Text speichern**.
- **Eingescanntes PDF:** braucht zuerst eine Texterkennung (OCR), z. B. einzelne Seiten mit dem Screenshot-Plugin.
- Gut fürs Nachschlagen: **eine Datei je Kapitel** und Überschriften auf eigenen Zeilen mit Leerzeile davor.
- Bilder und Formeln gehen beim Umwandeln verloren; Tabellen kurz ansehen.

## Einstellungen

Liste der Rollen mit Ordner, Dateien, Größe, Zustand des Index und verständlichen Hinweisen („Datei nicht als Text
lesbar“) · **Liste aktualisieren** · **Ordner öffnen** · **Index neu aufbauen** · weitere Bibliotheksordner · Treffer
automatisch mitschicken · Quelle nennen.

## Dein Stoff bleibt privat

- Dateien, Index und Inhaltsverzeichnis bleiben auf deinem PC (Zwischenspeicher:
  `%LOCALAPPDATA%\ueBar\bibliothek-cache\`, dort stehen auch die Wörter deines Stoffs). Nichts davon kommt ins Layout,
  in den Sync oder ins Protokoll – dort stehen nur Zahlen.
- An den Assistenten gehen nur deine Frage, die Anweisung der Rolle und die Stellen, die für diese Frage gebraucht
  werden. Was der Anbieter damit macht, regeln dessen Bedingungen.
- **Urheberrecht:** Schulbücher und Skripten sind geschützt. Leg nur hinein, was du selbst nutzen darfst, nur für dich
  privat – und gib den Ordner nicht weiter und lade ihn nirgends öffentlich hoch.
- An fremden PCs (Schule): Der Index bleibt im Benutzerprofil. Wer das nicht will, löscht danach den Ordner
  `bibliothek-cache`.

## Installieren

[Releases](https://github.com/ueD0minik/ue-bar-plugins/releases) → `ueBar-plugin-bibliothek-<version>.zip`:

- **Portabel:** die ZIP, wie sie ist, in den Ordner `plugins\` neben der exe legen.
- **Installiert:** Einstellungen → Plugins → **Plugin hinzufügen …** → erlauben → **Jetzt neu starten**.

## Für Plugin-Entwickler

Rollen kommen über `IAssistantRoleProvider` (Schnittstelle 1.12) – jedes Plugin kann welche anbieten, jedes
Assistenten-Plugin kann sie nutzen. Siehe
[Ein Plugin schreiben](https://github.com/ueD0minik/ue-bar/blob/main/docs/WRITING-A-PLUGIN.md) (Englisch).

## Lizenz

GPL-3.0-or-later.
