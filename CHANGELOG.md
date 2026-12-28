# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions: [Semantic Versioning](https://semver.org/).

## [1.0.0] - unreleased

First version.

- Finds 517 games with EAX in Steam, GOG, Epic, Ubisoft Connect, the registry and usual folders
- Sets up reAL or OpenAL Soft with backup and restore
- Options of both projects, for all games or a single one
- Turns on EAX in the settings file of games where the entry is known, and puts it back
- Shows whether the last run of a game really used EAX
- Sound profiles that set both projects at once: headphones, two speakers, 5.1, 7.1
- For single games on request: dgVoodoo 2, dinputto8, Xidi, D3DRM.dll, the 3dfx start screen, and the mark that lets a 32-bit game use 4 GB
- DxWnd for single games, only after asking and without its own program (experimental)
- Downloads Microsoft's Visual C++ runtime for Xidi, checks its signature and starts its setup
- Main options of dgVoodoo 2, Xidi and DxWnd per game, among them the virtual graphics card
- Downloads a project, in its current version, only once it is set up for a game; nothing is bundled
- Update check once a day for the projects in use and for WiReWrap itself, which can replace and restart itself
- Offers to undo the last change if a game ends right after its start
- Report for bug reports, without folders, user name or computer name
- “Remove” also deletes the settings files made by WiReWrap, if wanted
- Asks before every version of DxWnd it downloads, and points out folders in which DxWnd cannot work
- Searches, downloads and changes run in the background, with their progress shown where they belong
- Warnings, notices and new versions stand out by colour and a sign, in the light and the dark design
- English, German, French and Spanish
