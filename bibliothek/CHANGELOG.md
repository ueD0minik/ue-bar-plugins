# Changelog – Library plugin

## 1.0.0

First version. Needs ue Bar 1.13.0 or newer (plugin interface 1.12) and an assistant plugin with roles, e.g. the Claude
plugin 1.5.0.

- **Roles with your own material:** every folder with `.txt`/`.md` files in the library folder is a role – next to the
  portable exe in `bibliothek\` (a write-protected stick works), installed in `%APPDATA%\ueBar\bibliothek\`, plus further
  folders of your choice. An optional `rolle.txt` sets name, description, short name and instruction.
- **Search on this PC, without any AI:** headings are found (`#`, numbered, "Chapter 3", capitals), a table of contents
  with lines and keywords is generated, a search index understands German (umlauts, endings, compounds) and English. Both
  are in the cache of this PC and renewed only for changed files. Your own `inhaltsverzeichnis.txt` always wins.
- **Three reading tools for the assistant**, only while a role is chosen: table of contents, search, read a section (at
  most about 6,000 characters each, about 30,000 per answer) – with Claude Code and with an API key.
- **Send matches automatically** (default on): the 3 best places go along with each question, which saves rounds and
  tokens. **Name the source** (default on).
- **Settings:** roles with files, size, index and problems, refresh, open the folder, rebuild the index, further folders.
- The log has numbers only – no names, no questions, no material.
