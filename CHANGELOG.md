# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions: [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.0.0-beta.4] - 2027-01-02

- “Does something bother you about the game?” under “Set up”: choose what is wrong, and WiReWrap suggests one remedy after the other. What does not help is taken back.
- “Last run” also tells whether DXVK, DDrawCompat, Special K and other wrappers with a log were loaded, and when DXVK lacks a graphics card with Vulkan
- Reads from the event log of Windows in which file a game crashed. If that file belongs to a wrapper, WiReWrap names it and offers to untick it. Nothing is sent.
- Names the version of Gothic 1 and 2 it finds, and links to Union where the “report version” is missing that GD3D11 and LegacyAltRenderer need
- Sets up Unreal Engine 1 Renderers for Unreal, Unreal Tournament, Deus Ex and a few other games, and takes them out again. It picks the package for the version of the game and enters the renderer in the game's settings; never by itself
- Sets up D2DX or D2GL for Diablo II and starts the game with the switch they need; never by itself
- Sets up OpenGLDrv for Deus Ex, Unreal Gold, Nerf Arena Blast, Klingon Honor Guard and X-COM: Enforcer, with all four entries in the settings of the game
- A newer renderer for a game with Unreal Engine 1 also gets 32 instead of 16 bits of colour, which the game would otherwise go on using
- Renderers made for one game stand in plain sight under “Set up”, no longer among the wrappers for every game
- Links to alternative renderers for Unreal, Deus Ex, Rune, The Wheel of Time, Nerf Arena Blast, X-COM: Enforcer and Klingon Honor Guard
- With more than two speakers, WiReWrap recommends EAX instead of A3D for Unreal, Unreal Tournament and Nerf Arena Blast
- “Set up” is divided into sound, graphics, controllers and other. What was recognised in the game and which wrappers suit it stands with the options it is about.
- Hides OpenAL Soft for games with EAX 1 to 4 in which no OpenAL was recognised, winmm.dll for games with EAX on more than two speakers, and marks that the game already has. “Also show what does not suit this game” brings them back.
- A recommendation that is carried out takes only one green line
- In a narrow window, such as on a handheld, the side bar shrinks to its icons and opens with a button. On wide screens the details of a game get more room, and options and updates use three columns.
- Long lists of games respond at once to what is typed into the search field, and need far less memory. The search for games no longer slows down with many of them.
- A second click while a game is starting no longer starts it twice
- While several games are set up one after the other, what is decided for one of them meanwhile stays
- A renderer that was entered in the settings of an Unreal game is taken out again even if its file is gone
- The page “This PC” shows that it is reading, “Check for updates now” tells when everything is up to date, and a loaded configuration can be discarded
- Setting up GD3D11, LegacyAltRenderer, D2DX, D2GL or the renderers for Unreal again keeps a file that an update of the game, a mod or you have put in the place of theirs since
- Security: the button for the sound settings of Windows no longer opens a file of the same name that lies beside WiReWrap. Settings files and logs made for it can no longer keep WiReWrap busy for minutes.

## [1.0.0-beta.3] - 2027-01-01

- Can be put into the Start menu: on the page “About”, or with the button that WiReWrap offers once
- Puts a game on the desktop: the shortcut starts it through WiReWrap, so that “Last run” shows what came of it
- Security: the standalone build no longer unpacks libraries into the folder for temporary files, from where they were loaded unchecked, also with administrator rights. WiReWrap now compares them each time, and does without them where it has such rights.

## [1.0.0-beta.2] - 2026-12-31

- A game stays in the list, and in its place there, when another program file is chosen for it
- Reads from Steam, Epic, EA app, Xbox and itch.io, and as before from GOG, with which program they start a game. WiReWrap sets up the game itself and starts it the same way.

## [1.0.0-beta.1] - 2026-12-31

First version, as a beta: it can still have bugs.

- Finds 517 games with EAX in Steam, GOG, Epic, Ubisoft Connect, EA app, Xbox, itch.io, the registry and usual folders, and lists the other games that the stores have installed
- Points to the extension Union, normal maps and the mod manager Spine for Gothic 1 and 2
- Names the wrappers that suit a game, and suggests one from the files of the game where nobody has reported anything
- Limits the list to games with EAX, to those that sound, graphics or other wrappers suit, or to those already set up
- Sets up reAL or OpenAL Soft with backup and restore
- DSOAL as another way for games with DirectSound, instead of reAL, where you tick it
- Options of reAL and OpenAL Soft, for all games or a single one
- Shows options, updates and information in two columns where there is room; what is changed is marked and can be shown alone, and what is rarely needed is folded up
- Hides options that do nothing with what is chosen elsewhere, such as HRTF with 5.1 speakers
- What takes effect at once has a switch, as in the settings of Windows; what is taken over later has a check box
- Whole numbers can be changed with buttons in the field and the arrow keys as well
- Lists the wrappers of a game with what is changed for it; the side bar shows only wrappers that are set up for a game, by sound, graphics and controllers
- Turns on EAX in the settings file of games where the entry is known, and puts it back
- Shows whether the last run of a game really used EAX, or why there is no log; games that Windows starts with administrator rights included
- Sound profiles that set both projects at once: headphones, two speakers, 5.1, 7.1
- For single games on request: dgVoodoo 2, dinputto8, Xidi, D3DRM.dll, the 3dfx start screen, and the mark that lets a 32-bit game use 4 GB
- DxWnd for single games, only after asking and without its own program (experimental)
- Downloads Microsoft's Visual C++ runtime for Xidi, checks its signature and starts its setup
- Limits the frame rate of a game on its page, through the wrapper that is ticked or else dgVoodoo 2
- Main options of dgVoodoo 2, Xidi and DxWnd per game, among them the virtual graphics card
- Downloads a project, in its current version, only once it is set up for a game; nothing is bundled
- Uses packages or unpacked folders of the projects that you already have, after comparing them with the project's checksums
- Update check once a day for the projects in use and for WiReWrap itself, which can replace and restart itself
- Changes a game as a whole or not at all: if a file is in the way, all that was done so far is taken back, the EAX switch and the settings files included, and what was ticked stays; a file that a virus scanner holds for a moment is waited for
- Notices when an update or a repair of a game, or a virus scanner, has replaced or removed its files, and offers to set the game up again
- Offers to undo the last change if a game ends right after its start
- Report for bug reports, without folders, user name or computer name
- Settings files that were in the game's folder before are kept aside and come back when the game is restored
- Lines of a settings file that an old editor has saved in another encoding stay as they are, and read-only files stay read-only
- Asks before it closes while several games are being changed
- Looks for Windows' own DLLs only in the folder of Windows, and uses administrator rights only for real folders on a drive of this computer
- “Restore original” also deletes the settings files made by WiReWrap, if wanted
- Asks before every version of DxWnd it downloads, and points out folders in which DxWnd cannot work
- Searches, downloads and changes run in the background, with their progress shown where they belong
- Warnings, notices and new versions stand out by colour and a sign, in the light and the dark design
- Messages appear at the top of the window
- Follows the Windows 11 design: Mica with a layer for the content, the type sizes of Windows, short transitions (none if they are turned off in Windows), a focus frame that is visible in both designs, and questions in windows of the same design
- Follows the text size set in the accessibility settings of Windows, also while it is running
- Readable in Windows' contrast themes, and usable with a screen reader, which now says messages as they appear
- If animations are turned off in Windows, nothing in the window moves any more
- Searches and downloads can be cancelled; a download that stands still is given up after 30 seconds
- A package without a checksum on GitHub is downloaded only after asking
- “Restore all” brings back the original files and settings in every game that is set up, and turns off what was set for all of Windows
- Leads games that ask Windows for DirectSound over COM, often through eax.dll, to the DLL in their own folder, also with administrator's rights
- Starts packed Steam games through Steam, and waits until Steam or GOG Galaxy has finished installing a game
- Takes a redirection of DirectSound over COM back if its file is gone
- Asks before unsaved settings are lost, keeps them in view if they cannot be saved, and asks before a game that is still set up is taken off the list
- Folders of your own that are searched are shown and can be removed again
- Programs, folders and shortcuts, those of Steam and GOG Galaxy as well, can be dragged into the window
- What is set up for one program of a game stays in view when you choose another one
- The page of a game has three parts: setting it up, its settings, and its logs with what the last run has shown
- Shows the logs of a game beside it, its own as well as those of the wrappers, and moves them to the recycle bin on request
- Sets up dxwrapper, with its main options, as another way for games with DirectDraw or Direct3D up to 9; only after asking
- Sets up DDrawCompat, with its main options, for games with DirectDraw or Direct3D 1 to 7 that dgVoodoo 2 does not suit; never by itself
- Sets up GD3D11 or LegacyAltRenderer for Gothic 1 and 2, with all their files, and takes them out again; never by itself
- Sets up DXVK, with its main options, as a further way for games with Direct3D 8 or 9; never by itself, and it says so if Vulkan is missing
- Offers only what suits the game and the computer and says why for the rest: “This PC” shows the graphics card, Direct3D, Vulkan, the screens with HDR, and the speakers set up in Windows; what cannot work with them is turned off
- Recognises DOSBox and ScummVM, copy protection (SafeDisc, SecuROM, StarForce) and anti-cheat software in a game’s files
- Sets up Special K, with some of its options, for HDR, a steady frame rate and a window without a frame: in games with Direct3D 10 to 12, and in older ones together with dgVoodoo 2; never by itself, and only after a warning if the game has anti-cheat software
- Sets up XLiveLessNess for games that need Games for Windows LIVE; never by itself, only after a warning, and with a copy of the saves made before
- Shows the interfaces recognised in a game, among them EAX with its version and Direct3D 10 to 12
- Skips the videos at the start of games: known ones for 75 games and others found by their name, only files that really are videos; they are renamed, not deleted
- Links to widescreen fixes, fan patches and new engines for 83 games
- Recommended configurations for 87 games, with their source; configurations can be saved, passed on and loaded
- Changes single values in the settings files and registry keys of games, from the list or entries of your own, shows them before and puts back what stood there
- Shows and changes the compatibility settings of Windows for a game (compatibility mode, high DPI scaling, reduced colours, fullscreen optimisations, 640 × 480, administrator rights) and puts back what stood there
- Says which parts by Microsoft a game lacks (Visual C++ since 2005, DirectX files of June 2010, DirectPlay) and installs them on request with Microsoft's own setup, after checking its signature
- Recognises programs for MS-DOS and 16-bit Windows, and old games under “Program Files” that may not write there
- A note of your own for every game
- Opens a form on GitHub in which you can say how a game works; it is only sent once you submit it there
- Waits until the next day with its own update check when GitHub takes no more requests from your internet connection
- Runs a 32-bit game on one processor core by a mark in its program file, without a wrapper
- Works together with mods: behind Ultimate ASI Loader, and Xidi loads the DirectInput DLL it replaces
- Puts reAL where Union and SystemPack load it from in Gothic 1 and 2, and turns off SystemPack's own surround sound (`FixMss`); without either, offers to turn on reDM, without which reAL is not loaded there; it is registered for the user alone, needs no administrator rights and writes a log of its own; says beforehand if instruments will be missing in the music, and offers to turn reDM off again after the last game that uses it
- Runs once at a time; keeps only the newest version of each project
- Explains errors in plain words and notes them in a file of its own, which goes into the report
- The window comes back where it was; Ctrl+F leads to the filter, F5 searches for games or updates, or looks at this PC, again
- English, German, French and Spanish
