# Contributing

Issues and pull requests are welcome, in English or German.

```powershell
dotnet test tests\WiReWrap.Tests
dotnet run --project src\WiReWrap
```

Set `WIREWRAP_HOME` to an empty folder first if your own settings should stay untouched. Warnings count as errors.
Please add a test for changes in `WiReWrap.Core`, and a line to `CHANGELOG.md`.
`UiTests.cs` opens the real window outside the screen, without the net and without your own settings: please add a test
there if a change concerns what the user sees or clicks.

## Translations

The English text stands in the code and is the key: `Texts.T("…")`, `Texts.F("… {0}", x)`, `{l:T '…'}` in XAML.
The other languages are in `src/WiReWrap.Core/Lang/xx.json`.

- **Correcting a text:** change the value in the file of the language.
- **New language:** copy `de.json`, translate the values, add the language to `Texts.Languages`.
- **New text in the program:** write it in English and add it to every language file.

The tests report missing and unused texts, and placeholders such as `{0}` that were lost.
French and Spanish have not been read by native speakers yet, so corrections are especially welcome.

## Games

`games.json` is generated; please do not edit it. Other titles of a game belong in `tools/aliases.json`, short hints in
your own words in `tools/notes.json` (and in the language files). Then run `python tools/build_gamedb.py`.

### Recommended configurations

`src/WiReWrap.Core/Data/recommendations.json` says what helps which game. To suggest an entry, set up the game, choose
“Tell the project how it works” on its page and paste what “Save this configuration” has written. An entry has

- `name`, and other `titles` of the game;
- `install`: names from `Engines` (`DgVoodoo` stands for the interfaces that the game itself knows);
- `options`: by project, as `section/key`; only what the options pages offer, and of reAL only what single games need;
- `fixes`: values in the game's own settings files or registry keys, each with
  - `style`: `Ini` (`key=value`), `Cvar` (`seta key "value"`), `Words` (`key value`), or `Text` and `Number` for the registry,
  - `place`: `{exe}\\game.ini`, with `{exe}`, `{documents}`, `{roaming}`, `{local}` or `{public}` (up to two `..` after
    `{exe}`), or a key such as `HKLM\\SOFTWARE\\Maker\\Game`, without `WOW6432Node`,
  - `section` (only `Ini`), `key`, `value`, and `why`, which is what the user reads: say what it is good for;
- `why`: in your own words, in English, with translations in the language files. Do not copy from PCGamingWiki: its
  licence (CC BY-NC-SA) does not fit this project;
- `source`: the page that says so;
- `tested`: date and versions, only if you have played the game this way.

The same file begins with `eax`: how games say in their settings files that they use EAX. The first of the `settings` is the
switch itself; an entry without `games` applies to every game with such a file.

Leave out sound settings and anything that merely suits one computer.

An entry becomes “tested” when somebody has played the game with exactly what the entry sets up, and it was better than
before: copy `tested` from the saved configuration, in English. If it was worse, correct or remove the entry.

## Releases

1. Set the version in `Directory.Build.props` and the date in `CHANGELOG.md`.
2. Push a tag `v1.2.3`. The workflow builds, tests and creates a **draft** release.
3. Check the draft and publish it.

A build made by GitHub Actions knows its repository (`GITHUB_REPOSITORY`) and looks there for new versions of itself; it
needs the asset names of the release workflow. Local builds do not look, unless you pass `-p:GitHubRepository=owner/name`.

By contributing you agree that your contribution is under the MIT License.
