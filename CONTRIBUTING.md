# Contributing

Issues and pull requests are welcome in English or Hebrew.

## Report a word

Open the app window, type the word into the "בדיקת מילה" box exactly as it appeared on screen, and copy what it says into a
[new issue](https://github.com/sassongal/joya-layoutfixer/issues/new/choose). Do not include anything private: issues are public.

## Change the code

1. Install the .NET 10 SDK and run `dotnet test tests/LayoutFixer.Core.Tests`.
2. Add a test for what you change. `WordModelTests.cs` types whole sentences and compares the result.
3. A change to detection must keep the tests that count wrong fixes passing. A missed word is annoying; a correct word that
   gets changed is worse.

The rules for people and coding agents alike, including how to work on this at the same time as others, are in
[AGENTS.md](AGENTS.md). [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) explains how the parts fit and
[docs/DETECTION.md](docs/DETECTION.md) how a word is judged.

`tools/run-live.ps1` builds the app, installs it and types into a real terminal and into Chrome. Leave the keyboard and mouse
alone while it runs. `tests/WindowShots` draws the settings window to image files. GitHub runs the typing test on every pull request, so
you do not have to.

## Good places to help

- Words, names and slang that are missed
- Detecting password prompts inside terminals
- Trying the Mac app on a real MacBook and telling us what happened
- Anything under "Next" in the [roadmap](docs/ROADMAP.md)
