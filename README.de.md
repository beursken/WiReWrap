<img src="docs/icon.png" width="96" alt="">

# WiReWrap

[English](README.md) · **Deutsch**

> **Beta:** WiReWrap kann noch Fehler haben, auch beim Einrichten und Wiederherstellen von Spielen. Sichere vorher deine Spielstände und [melde](https://github.com/beursken/WiReWrap/issues/new/choose) bitte, was nicht klappt.

WiReWrap (**Wi**ndows **Re**tro **Wrap**per) hilft älteren PC-Spielen, unter heutigem Windows zu laufen. Es bringt EAX und 3D-Klang zurück, als freie Alternative zu Creative ALchemy,
die keine Sound-Blaster-Karte braucht und auch mit Onboard-Chips von Realtek läuft. Auf Wunsch richtet es außerdem Wrapper für Grafik, Controller und Games for Windows LIVE ein,
ändert die Kompatibilitätseinstellungen von Windows und holt fehlende Bestandteile von Microsoft. „Original wiederherstellen“ setzt ein Spiel zurück.

![Die Liste der Spiele](docs/screenshot.de.png)

WiReWrap berechnet selbst keinen Klang. Es findet die Spiele und richtet das passende Projekt ein. Für den Klang:

| Spiel | Eingerichtet wird |
|---|---|
| 32 Bit mit DirectSound3D (EAX 1 bis 4) | `dsound.dll` von [reAL](https://github.com/PlayNeth/reAL) |
| Dasselbe, wenn reAL nicht hilft, oder 64 Bit mit DirectSound | [DSOAL](https://github.com/kcat/dsoal) mit seinem mitgelieferten OpenAL Soft, anstelle von reAL und nur, wo du es ankreuzt |
| 32 oder 64 Bit mit OpenAL (EAX 1 bis 5) | `OpenAL32.dll` von [OpenAL Soft](https://github.com/kcat/openal-soft), passend zur Architektur |
| 32 Bit nur mit waveOut, oder mit A3D | zusätzlich `winmm.dll` von reAL, nur nach Rückfrage |
| 64 Bit ohne OpenAL | von selbst nichts, das kann auch ALchemy nicht |

Für Spiele, bei denen mehr hakt als der Klang, gibt es weitere Wrapper. Sie werden nur eingerichtet, wo du sie ankreuzt,
denn ein Wrapper kann ein gut laufendes Spiel auch verschlechtern:

| Problem mit | Einrichten lässt sich |
|---|---|
| Grafik: Glide, DirectDraw, Direct3D bis 9 | [dgVoodoo 2](https://github.com/dege-diosg/dgVoodoo2) mit seinen wichtigsten Optionen. Bei Darstellungsfehlern zuerst die virtuelle GeForce 9800 GT mit passendem Grafikspeicher probieren |
| Dasselbe bis Direct3D 9, wenn dgVoodoo 2 nicht hilft | [dxwrapper](https://github.com/elishacloud/dxwrapper) mit seinen wichtigsten Optionen und einem eingebauten, älteren DDrawCompat, nur nach Rückfrage |
| DirectDraw und Direct3D 1 bis 7, wenn dgVoodoo 2 langsam ist oder falsch zeichnet | [DDrawCompat](https://github.com/narzoul/DDrawCompat) mit seinen wichtigsten Optionen. Es korrigiert diese Teile von Windows, statt sie zu ersetzen; der Autor kennzeichnet jede Version als Vorabversion und hat es nicht für das Spielen im Internet gedacht |
| Gothic 1 und 2: moderneres Aussehen oder Ärger mit neueren Grafikkarten | [GD3D11](https://github.com/kirides/GD3D11) mit modernen Effekten; die Einstellungen öffnet F11 im Spiel. [LegacyAltRenderer](https://github.com/SaiyansKing/Gothic-LegacyAltRenderer) behält das alte Aussehen; seine Einstellungen öffnen sich beim Start des Spiels. Beide brauchen die „Reportversion“ des Spiels und die Visual-C++-Laufzeit von Microsoft |
| Unreal 224 und 226, Unreal Tournament ohne den Patch 469, Deus Ex, Nerf Arena Blast, Klingon Honor Guard, X-COM: Enforcer, Harry Potter und der Stein der Weisen: falsche Helligkeit, Flimmern, neuere Grafikkarten | [Unreal Engine 1 Renderers](https://github.com/theastropath/UnrealEngine1Renderers) für Direct3D 9, Direct3D 10 oder OpenGL. Für einige der Spiele auch [OpenGLDrv](https://coding.hanfling.de/opengldrv/), für neuere Karten von NVIDIA und AMD. WiReWrap prüft die Version des Spiels und trägt den Renderer in dessen Einstellungen ein |
| Diablo II 1.09d bis 1.14d: breiteres Bild, mehr Bilder pro Sekunde | [D2DX](https://github.com/Jarcho/d2dx) mit Direct3D 11 oder [D2GL](https://github.com/bayaraa/d2gl) mit OpenGL. Beide brauchen den Startparameter `-3dfx`, den WiReWrap beim Start des Spiels ergänzt, und die Visual-C++-Laufzeit von Microsoft. Nicht für das Battle.net, dort kannst du gesperrt werden |
| Direct3D 8 und 9, wenn beide nicht helfen | [DXVK](https://github.com/doitsujin/dxvk) mit seinen wichtigsten Optionen, über Vulkan. Es braucht eine Grafikkarte mit Vulkan 1.4; unter Windows leisten die Autoren keine Hilfe. Nicht für Mehrspieler, wo ersetzte Grafikdateien als Schummeln gelten können |
| Kein HDR, ungleichmäßige Bildrate, kein Fenster ohne Rahmen | [Special K](https://github.com/SpecialKO/SpecialK) mit einigen seiner Optionen, für Spiele mit Direct3D 10 bis 12 und für ältere hinter dgVoodoo 2. Nicht für Mehrspieler: Es kann als Schummeln gelten, und WiReWrap warnt, wenn es im Spiel einen Schutz dagegen findet |
| Maus, Tastatur, Controller bei DirectInput 1 bis 7 | [dinputto8](https://github.com/elishacloud/dinputto8) |
| Xbox-Controller bei DirectInput oder WinMM | [Xidi](https://github.com/samuelgr/Xidi) mit seinen wichtigsten Optionen; braucht die Visual-C++-Laufzeit, die WiReWrap bei Microsoft laden kann |
| Games for Windows LIVE, das viele Spiele von 2007 bis 2013 zum Starten oder Speichern brauchen | [XLiveLessNess](https://gitlab.com/GlitchyScripts/xlivelessness), nur für 32-Bit-Spiele, die den Dienst verlangen, und nur nach einer Warnung. Spielstände, die der Dienst verschlüsselt hat, lassen sich damit nicht laden; WiReWrap kopiert die Spielstände deshalb vorher, soweit es ihren Ort kennt. Die Module für einzelne Spiele und die Einstellungen fürs Onlinespiel bleiben weg; Kopierschutz und Produktschlüssel werden nicht angerührt |
| Nur Vollbild, oder läuft zu schnell | [DxWnd](https://sourceforge.net/projects/dxwnd/) mit seinen wichtigsten Optionen, nur nach Rückfrage (experimentell) |
| Fehlender Direct3D Retained Mode | `D3DRM.dll` von Microsoft, geladen beim Autor von dgVoodoo |
| Glide ohne 3dfx-Startbild | die 3dfx-Dateien, geladen beim Autor von dgVoodoo |
| Abstürze aus Speichermangel bei späten 32-Bit-Spielen | eine Markierung in der Programmdatei, die 4 GB erlaubt; „Original wiederherstellen“ macht sie bytegenau rückgängig |
| Alte Spiele, die auf mehreren Prozessorkernen abstürzen oder zu schnell laufen | eine zweite Markierung, mit der Windows das Spiel auf einem Kern ausführt, egal wie es gestartet wird |

WiReWrap enthält keines dieser Projekte. Es lädt eines erst, wenn du es für ein Spiel einrichtest, und zwar die aktuelle Version direkt beim Projekt.
Hast du die Pakete oder entpackten Ordner schon, verwendet WiReWrap auf der Seite „Updates“ diese: Es vergleicht Pakete mit den
Prüfsummen des Projekts und fragt nach, bevor es etwas Ungeprüftes übernimmt.

## Starten

Windows 10 oder 11, 64 Bit. Die Dateien liegen bei den [Releases](https://github.com/beursken/WiReWrap/releases). Der kleine Download braucht die [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0),
die Variante `standalone` läuft für sich. Entpacke sie in einen eigenen Ordner, nicht direkt in den für Downloads.
Auf der Seite „Info“ kannst du WiReWrap ins Startmenü aufnehmen; „Auf den Desktop legen“ auf der Seite eines Spiels legt eine Verknüpfung an, die das Spiel über WiReWrap startet.
Die Sprache (Deutsch, Englisch, Französisch, Spanisch) lässt sich links unten umschalten.

1. „Spiele“ zeigt, was gefunden wurde: Steam, GOG, Epic, Ubisoft Connect, EA app, Xbox, itch.io, die Registrierung und übliche Spieleordner. Was ein Store sonst noch installiert hat, steht darunter. Die Auswahl über der Liste beschränkt sie auf Spiele mit EAX, auf solche, zu denen Audio-, Grafik- oder andere Wrapper passen, oder auf eingerichtete. Angeboten wird, was zum Spiel und zum Rechner passt; beim Rest steht, woran es scheitert. „Dieser PC“ zeigt, was am Rechner erkannt wurde.
2. Spiel auswählen, „Einrichten“.
3. Im Spiel EAX oder „3D-Hardware“ einschalten.
4. Das Spiel aus WiReWrap heraus starten. „Protokolle“ zeigt danach unter „Letzter Spielstart“, ob es EAX wirklich verwendet hat.
   Startet ein Launcher das Spiel neu, kann das Protokoll fehlen. Dort steht auch, ob DXVK, DDrawCompat, Special K und andere Wrapper mit eigenem Protokoll geladen wurden.
   Ist das Spiel abgestürzt, nennt WiReWrap die Datei, in der es passiert ist (aus der Ereignisanzeige von Windows). Gehört sie zu einem Wrapper, kannst du ihn dort abwählen. All das bleibt auf deinem PC.

Bei einigen Spielen schaltet WiReWrap EAX selbst ein, wenn der Eintrag in ihrer Einstellungsdatei schon steht (meist
nach dem ersten Start): bei vielen Spielen mit Unreal Engine 1 und 2, Doom 3, Quake 4, Prey, Jedi Outcast und Jedi
Academy, Knights of the Old Republic 1 und 2, Schlacht um Mittelerde, S.T.A.L.K.E.R., Spider-Man 2 und Path of Neo.

Wenn dich etwas an einem Spiel stört, wähle es unter „Stört dich etwas am Spiel?“ aus. WiReWrap schlägt dann eine Abhilfe nach der anderen vor, richtet sie zum Ausprobieren ein
und nimmt sie zurück, wenn sie nicht geholfen hat. Die Vorschläge ergeben sich aus den Dateien des Spiels, sie sind nicht für jedes Spiel getestet.

Die Seite eines Spiels hat drei Bereiche: „Einrichten“, „Einstellungen“ und „Protokolle“. „Einstellungen“ ändert beim jeweiligen Spiel einzelne Werte in seinen Einstellungsdateien und seinem Teil
der Registrierung: empfohlene aus der Liste und eigene Einträge mit Beschreibung. Du siehst den alten und den neuen Wert und
kreuzt an, was du möchtest. „Original wiederherstellen“ setzt den früheren Wert zurück, außer das Spiel oder du habt ihn
seitdem geändert. Möglich sind Einstellungsdateien (`.ini`, `.cfg`, `.conf`, `.ltx`, `.txt`) im Ordner des Spiels, unter
Dokumente oder AppData und Schlüssel von Spielen unter `HKCU\Software` und `HKLM\SOFTWARE`. „Diese Konfiguration speichern“
schreibt alles in eine Datei zum Weitergeben. Eine Datei von anderen kann nichts ändern, was nicht zum Spiel zu gehören scheint.

„Videos beim Start überspringen“, ebenfalls unter „Einstellungen“, listet Logos und Intros im Ordner des Spiels auf: solche, die für das Spiel bekannt sind, und andere, auf die nur ihr Name hindeutet.
Angeboten werden nur Dateien, die ihrem Inhalt nach wirklich Videos sind. Ein angekreuztes Video bekommt einen anderen Namen, sodass das Spiel es nicht findet; gelöscht wird nichts.
Startet ein Spiel ohne seine Videos nicht, entferne die Häkchen oder wähle „Original wiederherstellen“. Spiele, die ihre Videos bekanntermaßen brauchen, sind ausgenommen.

„Einstellungen“ enthält auch die Kompatibilitätseinstellungen von Windows für die Programmdatei, dieselben wie in ihren Eigenschaften: Kompatibilitätsmodus,
hohe DPI-Skalierung, reduzierte Farben, Vollbildoptimierungen, 640 × 480 und Administratorrechte. Sie gelten ab dem nächsten
Start, und „Original wiederherstellen“ setzt zurück, was vorher dort stand, außer du hast es seitdem anderswo geändert. Was für alle Benutzer eingestellt ist, wird gezeigt, aber nicht geändert.

Verlangt ein Spiel Bestandteile von Microsoft, die auf dem Computer fehlen (Visual C++ 2005 bis heute, die DirectX-Dateien vom Juni 2010 oder DirectPlay, das in Windows ausgeschaltet ist),
steht das beim Spiel. Auf Wunsch lädt WiReWrap sie bei Microsoft, prüft die Signatur und startet das Installationsprogramm von Microsoft; DirectPlay wird in
Windows selbst eingeschaltet. Diese Bestandteile gehören zu Windows und bleiben, wenn du ein Spiel zurücksetzt. Beim Spiel steht auch, wenn ein Programm für MS-DOS oder
16-Bit-Windows gemacht ist, das 64-Bit-Windows nicht starten kann, und wenn ein altes Spiel unter „Programme“ liegt, wo es nicht schreiben darf.

„Einrichten“ zeigt, welche Schnittstellen im Spiel erkannt wurden: DirectSound, EAX und seine Version, OpenAL, Direct3D bis 12, Glide, OpenGL und DirectInput.
Bei 91 Spielen stehen dort auch Links zu Breitbild-Korrekturen, Fan-Patches, alternativen Renderern und neuen Engines. WiReWrap lädt und installiert davon nichts.
Für 87 Spiele gibt es Empfehlungen, meist nach PCGamingWiki und mit Quelle. Auch die Bildrate lässt sich hier begrenzen: über den angekreuzten Wrapper oder sonst über dgVoodoo 2.

Die Seitenleiste zeigt die Wrapper, die für mindestens ein Spiel eingerichtet sind, geordnet nach Klang, Grafik und Controllern. Auf ihren Seiten stehen die Optionen, für alle Spiele oder ein einzelnes.

„Klangprofile“ stellt reAL und OpenAL Soft gemeinsam ein: Kopfhörer, zwei Lautsprecher, 5.1 oder 7.1.
Die Einstellungen von OpenAL Soft gelten auch für DSOAL.

„Original wiederherstellen“ nimmt alles heraus, was WiReWrap eingerichtet hat, stellt die Dateien des Spiels wieder her und löscht auf Wunsch auch die Einstellungsdateien, die
WiReWrap für das Spiel angelegt hat. Eigene DLLs des Spiels bleiben als
`*.reAL-backup` oder `*.WiReWrap-backup` daneben liegen, solange etwas eingerichtet ist.

Hat ein Update oder eine Reparatur des Spiels die Dateien ersetzt, oder ein Virenscanner sie entfernt, dann steht das
oben beim Spiel. „Erneut einrichten“ setzt sie wieder ein und sichert dabei die neuen Dateien des Spiels.

„Alle wiederherstellen“ macht das für alle eingerichteten Spiele auf einmal, zum Beispiel bevor du WiReWrap löschst (nimm es dann zuerst aus dem Startmenü). Auch die Umleitung von DirectSound über COM und reDM werden dann ausgeschaltet.
Programmdateien, Verknüpfungen und Ordner lassen sich auch ins Fenster ziehen. Strg+F führt ins Suchfeld, F5 sucht erneut nach Spielen
oder unter „Updates“ nach neuen Versionen.

Ein Spiel wird ganz geändert oder gar nicht: Ist eine Datei im Weg, etwa weil das Spiel noch läuft, nimmt WiReWrap zurück, was es bis dahin getan hat.

Das Programm ist nicht signiert, deshalb kann Windows SmartScreen beim ersten Start warnen.

## Zusammen mit Mods

Viele Mods bringen eine DLL mit demselben Namen mit, den auch ein Wrapper braucht. WiReWrap sagt vorher, was damit geschieht:

| Schon im Ordner | Was WiReWrap macht |
|---|---|
| [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader), der Lader vieler Mods | Er bleibt. Der Wrapper kommt als `<Name>Hooked.dll` dahinter, beides wirkt. Ausnahmen: dxwrapper, das seinen Platz einnimmt und `.asi`-Mods selbst lädt, DxWnd, und reAL mit seiner `winmm.dll` |
| Andere `dinput.dll` oder `dinput8.dll`, wenn du Xidi einrichtest | Xidi tritt an die Stelle und lädt sie nach (`[Import]` in `Xidi.ini`) |
| Gothic 1 und 2 mit Union oder SystemPack | Union bekommt reAL oder DSOAL zusätzlich in `System\Autorun`; für SystemPack wird die Datei in `pre.load` eingetragen und `FixMss` auf 0 gesetzt. „Original wiederherstellen“ macht beides rückgängig. Ohne beide öffnet das Spiel zuerst DirectMusic und lädt reAL nie; WiReWrap bietet dann an, reDM einzuschalten, für dein Benutzerkonto und ohne Administratorrechte. reAL 3.3.1 kann komprimierte Instrumente nicht abspielen, und Gothic 2 hat viele davon: Mit reDM fehlen sie in der Musik, deshalb sind Union oder SystemPack der bessere Weg. Ein Spiel, das Windows mit Administratorrechten startet, beachtet reDM nicht |
| `dinput8.dll`, wenn du dinputto8 einrichtest | Sie bleibt, dinputto8 lädt sie von selbst |
| ReShade, wenn du dgVoodoo 2 einrichtest | Es wird gesichert und ruht. ReShade für „Direct3D 10/11/12“ installieren, dann wirkt beides, aber nicht zusammen mit Special K, das denselben Dateinamen `dxgi.dll` hat |
| Alles andere | Es wird gesichert und ruht, bis du den Wrapper entfernst |

## Wenn etwas nicht klappt

„Protokolle“ beim Spiel zeigt, was reAL, OpenAL Soft, dinputto8, Xidi, DxWnd, dxwrapper, DDrawCompat, DXVK, Special K und das Spiel selbst aufgeschrieben haben,
und verschiebt sie auf Wunsch in den Papierkorb. Die Protokolle von Xidi liegen sonst auf dem Desktop.

Beendet sich ein Spiel gleich nach dem Start, bietet WiReWrap an, die letzte Änderung zurückzunehmen. „Bericht für eine
Fehlermeldung erstellen“ schreibt Versionen, Einstellungen und Protokolle in eine Textdatei, ohne Ordner, Benutzer- und
Computernamen. Gesendet wird nichts; lies die Datei durch, bevor du sie weitergibst.

Nach Updates der verwendeten Projekte und von WiReWrap selbst sieht das Programm höchstens einmal am Tag.

## Wo was steht

| | |
|---|---|
| Komponenten, Protokolle von OpenAL Soft, eigene Fehler (`WiReWrap.log`), der letzte Bericht und Einstellungen des Programms | `%LOCALAPPDATA%\WiReWrap` |
| reAL, alle Spiele | `%APPDATA%\reAL\reAL.ini` (dieselbe Datei wie bei `reALcfg.exe`) |
| OpenAL Soft und DSOAL, alle Spiele | `%APPDATA%\alsoft.ini` |
| Einzelnes Spiel | `reAL.ini`, `alsoft.ini`, `dgVoodoo.conf`, `Xidi.ini`, `dxwnd.dxw`, `dxwrapper.ini`, `dxvk.conf`, `DDrawCompat.ini` und `dxgi.ini` (Special K) neben der Programmdatei |
| Was XLiveLessNess selbst ablegt | `%LOCALAPPDATA%\XLiveLessNess`, für alle Spiele; WiReWrap ergänzt dort die Standardwerte aus dem Paket und löscht nichts |
| Kopien der Spielstände, bevor XLiveLessNess eingerichtet wird | `%LOCALAPPDATA%\WiReWrap\saves` |
| Was Special K selbst ablegt | `logs` im Spielordner und `My Mods\SpecialK` in deinen Dokumenten; WiReWrap löscht das nicht |
| Kompatibilitätseinstellungen von Windows | `HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers`; was vorher dort stand, merkt sich das Programm in seinen Einstellungen |
| Übersprungene Videos | `*.WiReWrap-skipped`, dort, wo das Video lag |

Mit der Umgebungsvariable `WIREWRAP_HOME` liegt alles, was nicht zu einem Spiel gehört, in einem eigenen Ordner.

## Virenschutz

Am 28. Dezember 2026 hat Microsoft Defender die `winmm.dll` von reAL 3.2.2 als `Trojan:Win32/Wacatac.H!ml` gemeldet,
eine Einschätzung durch maschinelles Lernen. Einen Tag später meldete er weder diese Datei noch die von 3.3.0. Beide
wurden mit dem Compiler, den reALs README nennt, aus dem Quelltext nachgebaut und sind bis auf den Zeitstempel im
Dateikopf identisch ([Anleitung, englisch](docs/winmm-check.md)). WiReWrap lädt die Datei trotzdem nur, wenn du sie für
ein Spiel auswählst, und umgeht den Virenschutz nicht.

Auch Teile von dgVoodoo 2 wurden schon von Virenscannern gemeldet. WiReWrap lässt dessen Control Panel weg und zeigt die
wichtigsten Optionen selbst.

DxWnd verändert das laufende Spiel von innen, und dem misstrauen Virenscanner: Der Scan von SourceForge meldet im Paket
der Version 2.06.16 „multiple threats“. VirusTotal zeigte im Dezember 2026 für diese Version:

| Datei | Scanner mit Meldung |
|---|---|
| `dxwnd.dll` | 0 von 71 |
| Lader `ddraw.dll`, `d3d8.dll`, `d3d9.dll`, `opengl32.dll` | je 0 von 71 oder 72 |
| `dxwnd.exe`, das eigene Programm | 2 von 70 |
| Das ganze Paket | 1 von 62 |

WiReWrap nimmt nur die Dateien der ersten beiden Zeilen, also was DxWnd über sein Menü „Proxy“ selbst neben ein Spiel
legt, und das erst nach Rückfrage. Das Programm, die Video-Codecs und die übrigen Werkzeuge bleiben weg. Kein Scan
beweist, dass eine Datei harmlos ist. Neuere Versionen sind nicht geprüft; das sagt WiReWrap vor dem Herunterladen dazu.

Auch dxwrapper verändert das laufende Spiel von innen, und sein Lader gibt sich als DLL von Windows aus, wie es auch
manche Schadsoftware tut. VirusTotal zeigte im Dezember 2026 für Version 1.10.8800.25:

| Datei | Scanner mit Meldung |
|---|---|
| `dxwrapper.dll` | 1 von 69 (Cynet) |
| Lader `ddraw.dll`, `d3d8.dll`, `d3d9.dll`, alle dieselbe Datei | 1 von 69 (Cynet) |
| Das ganze Paket | 2 von 68 (Skyhigh und Trellix, die den Lader für die Schadsoftware PDFSIDER halten) |

Wahrscheinlich sind das Fehlalarme, bewiesen ist es nicht. WiReWrap nimmt nur die Dateien der ersten beiden Zeilen, und
das erst nach Rückfrage.

In einem Ordner, in den das Spiel nicht schreiben darf, etwa unter Programme, bleibt DxWnd womöglich ohne Wirkung: Sein
Lader legt dort zuerst eine temporäre Datei an. WiReWrap weist beim Ankreuzen darauf hin.

## Bauen

```powershell
dotnet test tests\WiReWrap.Tests
dotnet publish src\WiReWrap -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

Mit `--self-contained true` läuft die Datei auch ohne installiertes .NET, wird aber deutlich größer.

| | |
|---|---|
| `src\WiReWrap.Core` | Spielesuche, Erkennung, Installation, Updates, Optionen |
| `src\WiReWrap` | Oberfläche (WPF) |
| `tools\build_gamedb.py` | erzeugt `games.json` neu aus den beiden Wiki-Listen; `tools\aliases.json` enthält weitere Titel |

## Lizenz

[MIT](LICENSE). Die Wrapper werden unverändert bei ihren Autoren geladen und liegen diesem Projekt nicht bei; jeder hat seine eigene Lizenz.
dgVoodoo 2 darf nicht mit Launchern oder Frameworks gebündelt werden, also bitte keiner Kopie von WiReWrap beilegen.
Die Spieleliste stammt aus dem [VOGONS Wiki](https://www.vogonswiki.com/index.php/List_of_games_with_EAX_support) und dem
[List Wiki auf Fandom](https://list.fandom.com/wiki/List_of_games_with_EAX_support) (CC BY-SA). Der Aufbau orientiert sich
an [NewAlchemy](https://github.com/Choum28/NewAlchemy); Code daraus ist nicht enthalten. Näheres (englisch):
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Unabhängig von Creative Technology und Microsoft. Creative, ALchemy und EAX sind Marken von Creative Technology.
