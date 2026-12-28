# Contributing

Issues and pull requests are welcome, in English or German.

```powershell
dotnet test tests\WiReWrap.Tests
dotnet run --project src\WiReWrap
```

Set `WIREWRAP_HOME` to an empty folder first if your own settings should stay untouched. Warnings count as errors.
Please add a test for changes in `WiReWrap.Core`, and a line to `CHANGELOG.md`.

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

## Releases

1. Set the version in `Directory.Build.props` and the date in `CHANGELOG.md`.
2. Push a tag `v1.2.3`. The workflow builds, tests and creates a **draft** release.
3. Check the draft and publish it.

A build made by GitHub Actions knows its repository (`GITHUB_REPOSITORY`) and looks there for new versions of itself; it
needs the asset names of the release workflow. Local builds do not look, unless you pass `-p:GitHubRepository=owner/name`.

By contributing you agree that your contribution is under the MIT License.
