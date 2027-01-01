<img src="docs/icon.png" width="96" alt="">

# WiReWrap

**English** · [Deutsch](README.de.md)

> **Beta:** WiReWrap can still have bugs, also when it sets up or restores a game. Back up your saves first, and please [report](https://github.com/beursken/WiReWrap/issues/new/choose) what goes wrong.

WiReWrap (**Wi**ndows **Re**tro **Wrap**per) helps older PC games run on today's Windows. It brings back EAX and 3D sound, as a free alternative to Creative ALchemy
that needs no Sound Blaster and also works with onboard Realtek chips. On request it also sets up wrappers for graphics, controllers and Games for Windows LIVE,
changes the compatibility settings of Windows and fetches missing parts from Microsoft. “Restore original” puts a game back.

![The list of games](docs/screenshot.png)

WiReWrap computes no sound itself. It finds your games and sets up the project that fits. For sound:

| Game | What is set up |
|---|---|
| 32-bit with DirectSound3D (EAX 1 to 4) | `dsound.dll` from [reAL](https://github.com/PlayNeth/reAL) |
| The same, if reAL does not help, or 64-bit with DirectSound | [DSOAL](https://github.com/kcat/dsoal) with the OpenAL Soft it brings along, instead of reAL, only where you tick it |
| 32- or 64-bit with OpenAL (EAX 1 to 5) | `OpenAL32.dll` from [OpenAL Soft](https://github.com/kcat/openal-soft), in the right architecture |
| 32-bit with waveOut only, or A3D | also reAL's `winmm.dll`, only after asking |
| 64-bit without OpenAL | nothing by itself; ALchemy cannot do that either |

For games with trouble beyond sound there are more wrappers, each only where you tick it, since a wrapper can also make a
game that runs well worse:

| Trouble with | What can be set up |
|---|---|
| Graphics: Glide, DirectDraw, Direct3D up to 9 | [dgVoodoo 2](https://github.com/dege-diosg/dgVoodoo2), with its main options. On rendering errors, first try the virtual GeForce 9800 GT with suitable video memory |
| The same up to Direct3D 9, if dgVoodoo 2 does not help | [dxwrapper](https://github.com/elishacloud/dxwrapper), with its main options and an older DDrawCompat built in, only after asking |
| DirectDraw and Direct3D 1 to 7, if dgVoodoo 2 is slow or draws wrongly | [DDrawCompat](https://github.com/narzoul/DDrawCompat), with its main options. It corrects these parts of Windows instead of replacing them; its author marks every version as a preview and does not mean it for playing over the internet |
| Gothic 1 and 2: a modern look, or trouble with newer graphics cards | [GD3D11](https://github.com/kirides/GD3D11) with modern effects; its settings open with F11 in the game. [LegacyAltRenderer](https://github.com/SaiyansKing/Gothic-LegacyAltRenderer) keeps the old look; its settings open when the game starts. Both need the “report version” of the game and Microsoft's Visual C++ runtime |
| Unreal 224 and 226, Unreal Tournament without patch 469, Deus Ex, Nerf Arena Blast, Klingon Honor Guard, X-COM: Enforcer, Harry Potter and the Philosopher’s Stone: wrong brightness, flicker, newer graphics cards | [Unreal Engine 1 Renderers](https://github.com/theastropath/UnrealEngine1Renderers) for Direct3D 9, Direct3D 10 or OpenGL. For some of the games also [OpenGLDrv](https://coding.hanfling.de/opengldrv/), for newer cards by NVIDIA and AMD. WiReWrap checks the version of the game and enters the renderer in its settings |
| Diablo II 1.09d to 1.14d: wider view, more frames per second | [D2DX](https://github.com/Jarcho/d2dx) with Direct3D 11 or [D2GL](https://github.com/bayaraa/d2gl) with OpenGL. Both need the start switch `-3dfx`, which WiReWrap adds when it starts the game, and Microsoft's Visual C++ runtime. Not for Battle.net, where you can be banned |
| Direct3D 8 and 9, if neither helps | [DXVK](https://github.com/doitsujin/dxvk), with its main options, through Vulkan. It needs a graphics card with Vulkan 1.4; its authors do not support it on Windows. Not for multiplayer, where replaced graphics files can count as cheating |
| No HDR, an unsteady frame rate, no window without a frame | [Special K](https://github.com/SpecialKO/SpecialK), with some of its options, for games with Direct3D 10 to 12, and for older ones behind dgVoodoo 2. Not for multiplayer: it can count as cheating, and WiReWrap warns if it finds anti-cheat software in the game |
| Mouse, keyboard, controllers in DirectInput 1 to 7 | [dinputto8](https://github.com/elishacloud/dinputto8) |
| Xbox controllers in DirectInput or WinMM | [Xidi](https://github.com/samuelgr/Xidi), with its main options; needs Microsoft's Visual C++ runtime, which WiReWrap can download from Microsoft |
| Games for Windows LIVE, which many games of 2007 to 2013 need to start or save | [XLiveLessNess](https://gitlab.com/GlitchyScripts/xlivelessness), offered only to 32-bit games that ask for the service, and only after a warning. Saves that the service has encrypted cannot be loaded with it, so WiReWrap copies the saves first where it knows their place. Its modules for single games and its settings for online play are left out; copy protection and product keys are not touched |
| Fullscreen only, or running too fast | [DxWnd](https://sourceforge.net/projects/dxwnd/), with its main options, only after asking (experimental) |
| Direct3D Retained Mode missing | Microsoft's `D3DRM.dll`, from dgVoodoo's author |
| Glide without the 3dfx start screen | the 3dfx files, from dgVoodoo's author |
| Crashes for lack of memory in late 32-bit games | a mark in the program file that allows 4 GB, undone to the byte by “Restore original” |
| Old games that crash or run too fast on several processor cores | a second mark, by which Windows runs the game on one core, however it is started |

- Contains none of these projects: each is downloaded from the project itself, in its current version, only once you set it up for a game
- Uses packages or unpacked folders that you already have instead of downloading them, compares them with the checksums
  of the project, and asks before it takes anything it cannot verify
- Knows 517 games with EAX and looks for them in Steam, GOG, Epic, Ubisoft Connect, EA app, Xbox, itch.io, the registry and usual game folders; what the stores have installed is listed as well, in a group of its own
- Limits the list to games with EAX, to those that sound, graphics or other wrappers suit, or to those already set up
- Shows the options of reAL and OpenAL Soft, for all games or a single one; those of OpenAL Soft also apply to DSOAL
- Shows after a start from WiReWrap whether the game really used EAX
- Shows which interfaces it recognised in a game: DirectSound, EAX and its version, OpenAL, Direct3D up to 12, Glide, OpenGL, DirectInput
- Offers only what suits the game and this PC, judged by the program file, the folder, the graphics card, the screens and the speakers, and says why for the rest; “This PC” shows what was recognised
- Limits the frame rate of a game, through the wrapper that is ticked or else dgVoodoo 2
- Shows and changes the compatibility settings of Windows for a game
- Says which parts by Microsoft a game lacks (Visual C++, DirectX, DirectPlay), and installs them on request
- Recommends settings for 87 games, mostly after PCGamingWiki, with the source
- Skips the videos at the start of a game, if you like
- Links to widescreen fixes, fan patches, alternative renderers and new engines for 91 games
- Sound profiles (headphones, two speakers, 5.1, 7.1) set reAL and OpenAL Soft at once
- Looks for updates of the projects you use, and of itself, once a day, and verifies downloads by checksum
- Offers to undo the last change if a game ends right after its start
- Writes a report for bug reports, without folders, user name or computer name; it sends nothing
- Backs up the game's own files and puts them back, in one game or in all at once
- Works together with many mods, see below
- Shows the logs of a game and of its wrappers beside the game
- English, German, French and Spanish

## Getting started

Windows 10 or 11, 64-bit. Download a file from the [releases](https://github.com/beursken/WiReWrap/releases):

- `WiReWrap-…-win-x64.zip` is small and needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- `WiReWrap-…-win-x64-standalone.zip` runs on its own

Unpack it into a folder of its own, not into the one for downloads. On the page “About” you can put WiReWrap into the Start
menu; “Put on the desktop”, on the page of a game, makes a shortcut that starts the game through WiReWrap.

Pick a game, choose “Set up”, then turn on EAX or “3D hardware” in the audio options of the game.
“Restore original” takes out everything WiReWrap has set up, brings back the original files of the game and, if you like, deletes the settings files WiReWrap has made for the game.
“Restore all” does that for every game, for example before you delete WiReWrap (take it out of the Start menu first), and turns off the redirection of DirectSound over COM and reDM as well.

For some games WiReWrap turns EAX on itself, if their settings file already has the entry (it is usually written at
the first start): many Unreal Engine 1 and 2 games, Doom 3, Quake 4, Prey, Jedi Outcast and Jedi Academy, Knights of the
Old Republic 1 and 2, Battle for Middle-earth, S.T.A.L.K.E.R., Spider-Man 2 and The Matrix: Path of Neo.

The page of a game has three parts: “Set up”, “Settings” and “Logs”. “Settings” changes single values in its settings files and its part of the registry:
recommended ones from the list, and entries of your own with a description. You see the old and the new value and tick what
you want; “Restore original” puts back what stood there, except where the game or you have changed it since. Possible are
settings files (`.ini`, `.cfg`, `.conf`, `.ltx`, `.txt`) in the folder of the game, Documents or AppData, and keys of games
under `HKCU\Software` and `HKLM\SOFTWARE`. “Save this configuration” writes all of it into a file to pass on. A file from
somebody else can change nothing that does not seem to belong to the game.

The side bar lists the wrappers that are set up for at least one game, by sound, graphics and controllers. Their pages hold the options, for all games or a single one.

“Skip videos at the start”, under “Settings”, lists the logos and intros in the folder of the game: those known for the game, and others that only their name points to.
WiReWrap offers only files that really are videos by their content. A ticked one gets another name, so the game no longer finds it; nothing is deleted. Should a game not start
without its videos, untick them or choose “Restore original”. Games known to need them are left out.

“Settings” also holds the compatibility settings of Windows for the program of the game, the same as in its file properties: compatibility
mode, high DPI scaling, reduced colours, fullscreen optimisations, 640 × 480 and administrator rights. They take
effect at the next start, and “Restore original” puts back what stood there, except where you have changed it elsewhere since. What is set for all users is shown but not changed.

If a game asks for parts by Microsoft that this computer lacks (Visual C++ 2005 to today, the DirectX files of June 2010, or DirectPlay, which Windows has turned off),
its page says so. On your request WiReWrap downloads them from Microsoft, checks the signature and starts Microsoft's own setup; DirectPlay is turned on
in Windows itself. These parts belong to Windows and stay when you restore a game. The page also tells you when a program is made for MS-DOS or
16-bit Windows, which 64-bit Windows cannot start, and when an old game lies under “Program Files”, where it may not write.

Where there are widescreen fixes, fan patches, alternative renderers or new engines for a game, “Set up” links to them. WiReWrap neither downloads nor installs any of them.

If something bothers you about a game, choose it under “Does something bother you about the game?”. WiReWrap then suggests one remedy after the other, sets it up when you
want to try it, and takes it back if it has not helped. The suggestions follow from what the game’s files name; they are not tested for each game.

“Last run” under “Logs” shows what the game did. Start it from WiReWrap for this: reAL and OpenAL Soft, also the one in DSOAL, then write a log, for that start
only. A launcher that starts the game anew can prevent it. For DXVK, DDrawCompat, Special K and other wrappers with a log of their own it says
whether they were loaded. If the game crashed, it names the file in which that happened, from the event log of Windows; if the file belongs to a
wrapper, WiReWrap offers to untick it. All of this stays on your computer.

You can also drag program files, shortcuts and folders into the window. Ctrl+F leads to the search field, F5 searches for games again,
or for new versions under “Updates”.

A game is changed as a whole or not at all: if a file is in the way, because the game is still running for example, WiReWrap takes back what it has done so far.

The program is not signed, so Windows SmartScreen may warn at the first start.

## Together with mods

Many mods bring a DLL under the same name that a wrapper needs. WiReWrap says beforehand what will happen to it:

| Already in the folder | What WiReWrap does |
|---|---|
| [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader), which loads many mods | It stays. The wrapper goes behind it as `<name>Hooked.dll`, and both work. Exceptions: dxwrapper, which takes its place and loads `.asi` mods itself, DxWnd, and reAL with its `winmm.dll` |
| Another `dinput.dll` or `dinput8.dll`, when you set up Xidi | Xidi takes its place and loads it (`[Import]` in `Xidi.ini`) |
| Gothic 1 and 2 with Union or SystemPack | Union gets reAL or DSOAL in `System\Autorun` as well; for SystemPack that is named in `pre.load`, and `FixMss` is set to 0. “Restore original” undoes both. Without either, the game opens DirectMusic first and never loads reAL; WiReWrap then offers to turn on reDM, for your user account and without administrator rights. reAL 3.3.1 cannot play compressed instruments, of which Gothic 2 has many: with reDM they are missing in the music, so Union or SystemPack is the better way. A game that Windows starts with administrator rights ignores it |
| `dinput8.dll`, when you set up dinputto8 | It stays; dinputto8 loads it by itself |
| ReShade, when you set up dgVoodoo 2 | It is backed up and rests. Install ReShade for “Direct3D 10/11/12”, then both work, but not together with Special K, which has the same file name `dxgi.dll` |
| Anything else | It is backed up and rests until you remove the wrapper |

## Where things are

| | |
|---|---|
| Downloaded components, logs of OpenAL Soft and reDM, errors of WiReWrap (`WiReWrap.log`), the last report and the program's settings | `%LOCALAPPDATA%\WiReWrap` |
| reAL, all games | `%APPDATA%\reAL\reAL.ini` (the same file `reALcfg.exe` uses) |
| OpenAL Soft and DSOAL, all games | `%APPDATA%\alsoft.ini` |
| A single game | `reAL.ini`, `alsoft.ini`, `dgVoodoo.conf`, `Xidi.ini`, `dxwnd.dxw`, `dxwrapper.ini`, `dxvk.conf`, `DDrawCompat.ini` and `dxgi.ini` (Special K) next to its program file |
| Special K, what it keeps itself | `logs` in the game's folder and `My Mods\SpecialK` in your documents; WiReWrap does not delete them |
| XLiveLessNess, what it keeps itself | `%LOCALAPPDATA%\XLiveLessNess`, for all games; WiReWrap adds the package's default values there and does not delete anything |
| Copies of saves, made before XLiveLessNess is set up | `%LOCALAPPDATA%\WiReWrap\saves` |
| Backups | `*.reAL-backup` and `*.WiReWrap-backup` in the game's folder |
| Compatibility settings of Windows | `HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`; what stood there before is in the program's settings |
| Skipped videos | `*.WiReWrap-skipped`, where the video was |

If an update or a repair of a game has replaced these files, or a virus scanner has removed them, the game's page says
so. "Set up again" puts them back and backs up the game's new files.

The environment variable `WIREWRAP_HOME` moves everything that does not belong to a game into a folder of its own.

## Antivirus and winmm.dll

On 28 December 2026, Microsoft Defender reported the `winmm.dll` of reAL 3.2.2 as `Trojan:Win32/Wacatac.H!ml`, a
judgement by machine learning. One day later it reported neither that file nor the one of 3.3.0. Both were rebuilt from
reAL's source with the compiler its README names: they are identical except for the time stamp in the header
([how to check](docs/winmm-check.md)). WiReWrap still downloads the file only if you select it for a game, and it does
not work around antivirus software.

Virus scanners have also reported parts of dgVoodoo 2 now and then. WiReWrap leaves out its control panel, the part
concerned most often, and shows the main options itself.

DxWnd changes the running game from inside, which virus scanners distrust: SourceForge's own scan reports “multiple
threats” in the package of version 2.06.16. In December 2026, VirusTotal showed for that version:

| File | Scanners reporting it |
|---|---|
| `dxwnd.dll` | 0 of 71 |
| Loaders `ddraw.dll`, `d3d8.dll`, `d3d9.dll`, `opengl32.dll` | 0 of 71 or 72 each |
| `dxwnd.exe`, its own program | 2 of 70 |
| The whole package | 1 of 62 |

WiReWrap takes only the files in the first two rows, which is what DxWnd's own “Proxy” menu puts beside a game, and only
after asking. The program, the video codecs and the other tools in the package are left out. No scan proves that a file is
harmless. Newer versions have not been looked at; WiReWrap says so before it downloads one.

dxwrapper also changes the running game from inside, and its loader passes for a DLL of Windows, as some malware does. In
December 2026, VirusTotal showed for version 1.10.8800.25:

| File | Scanners reporting it |
|---|---|
| `dxwrapper.dll` | 1 of 69 (Cynet) |
| Loaders `ddraw.dll`, `d3d8.dll`, `d3d9.dll`, all the same file | 1 of 69 (Cynet) |
| The whole package | 2 of 68 (Skyhigh and Trellix, which take the loader for the malware PDFSIDER) |

These are probably false alarms, but that is not proved. WiReWrap takes only the files in the first two rows, and only
after asking.

In a folder where the game may not write, such as Program Files, DxWnd may stay without effect: its loader creates a
temporary file there first. WiReWrap points this out where you tick DxWnd.

## Building

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet test tests\WiReWrap.Tests
dotnet publish src\WiReWrap -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

| | |
|---|---|
| `src\WiReWrap.Core` | finding and recognising games, installing, updates, options, translations |
| `src\WiReWrap` | user interface (WPF) |
| `tools\build_gamedb.py` | generates `games.json` from the two wiki lists |

Contributions are welcome, also translations and games: see [CONTRIBUTING.md](CONTRIBUTING.md).

## Licence

[MIT](LICENSE). The wrappers are downloaded from their authors unmodified and are not part of this project; each has its own licence.
dgVoodoo 2 may not be bundled with launchers or frameworks, so do not add it to a copy of WiReWrap. The game
list comes from the [VOGONS Wiki](https://www.vogonswiki.com/index.php/List_of_games_with_EAX_support) and the
[List Wiki on Fandom](https://list.fandom.com/wiki/List_of_games_with_EAX_support) (CC BY-SA). The layout is inspired by
[NewAlchemy](https://github.com/Choum28/NewAlchemy); none of its code is included. Details:
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Not a product of Creative Technology or Microsoft. Creative, ALchemy and EAX are trademarks of Creative Technology.
