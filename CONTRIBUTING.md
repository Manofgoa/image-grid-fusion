<img src="https://flagcdn.com/w20/gb.png" width="20" alt="GB"> English · [<img src="https://flagcdn.com/w20/fr.png" width="20" alt="FR"> Français](CONTRIBUTING.fr.md)

# Contributing

Thanks for your interest in Image Grid Fusion. Issues and pull requests are welcome.

## Build

- Requires the .NET 10 SDK, on **Windows 10 version 2004 or later**.
- Run: `dotnet run --project src/ImageGridFusion`
- Publish: `dotnet publish src/ImageGridFusion -c Release` →
  `src/ImageGridFusion/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish/ImageGridFusion.exe`,
  a framework-dependent single-file ReadyToRun exe that requires the .NET 10 Desktop Runtime and
  Windows 10 version 2004 or later.

## WinRT Projection

The Windows types the app calls — PDF, video, OCR, sound — come from `src/ImageGridFusion.WinRT`, a projection of
the namespaces it uses only, generated at build time ([RULES.md § WinRT Projection](RULES.md#winrt-projection)).
Calling a WinRT type of another namespace fails the build: add its namespace to `WinRTSeedNamespaces` in
`src/ImageGridFusion.WinRT/ImageGridFusion.WinRT.csproj`, with the file needing it, then, with Python:

```bash
dotnet restore src/ImageGridFusion.WinRT
python tools/winrt-closure.py
```

It rewrites the namespaces the projection includes and leaves out, between the `winrt-closure` markers.

## Tests

- Run: `dotnet test tests/ImageGridFusion.Tests` — MSTest, a test-only dependency, never shipped.
- The tests cover what can be checked without the window (the icon cache, the emoji icons' drawing); check
  everything else by hand in the running app.

## Flag Font

`src/ImageGridFusion/Imaging/TwemojiFlags.ttf`, the texts' flags, is made from
[Twemoji Mozilla v0.7.0](https://github.com/mozilla/twemoji-colr/releases/tag/v0.7.0) by
[`tools/make-flag-font.py`](tools/make-flag-font.py), which says what it changes. To make it again, with
Python and fontTools:

```bash
pip install fonttools
python tools/make-flag-font.py Twemoji.Mozilla.ttf src/ImageGridFusion/Imaging/TwemojiFlags.ttf
```

Its art is Twemoji's, under CC-BY 4.0: see `src/ImageGridFusion/Imaging/TwemojiFlags.LICENSE.md`.

## Before changing the code

- [RULES.md](RULES.md) holds the rules every change follows — effects, toolbars, output format,
  undo history, settings, UI language. A change that breaks one of them updates the rule in the same pull request.
- [GLOSSARY.md](GLOSSARY.md) gives each word its one meaning: use its terms in the code, the
  comments and the documentation.
- [`workfiles/`](workfiles) keeps the design of each feature, the origin of the rules.

## Pull requests

- One feature or fix per pull request, in English: code, comments, commit messages.
- Match the surrounding code: naming, comment density, idioms.
- No new dependency: the app uses Windows' own components only, see [README § Tech](README.md#tech).
- A change the user can see updates [README.md](README.md) and [README.fr.md](README.fr.md); a new
  UI text is added in English and French (`Resources/Strings.resx`, `Resources/Strings.fr.resx`).
