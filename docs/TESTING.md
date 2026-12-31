# Testing

| Test | Proves | Runs |
|---|---|---|
| `tests/LayoutFixer.Core.Tests` | What gets fixed, undo, learning, key order, settings files. Uses the real word lists | every push, Windows and Mac |
| `MacSessionTests` in the same project | The engine as the Mac app sees it: Mac key codes in, edits out | every push |
| `store-package` job in `ci.yml` | The Windows Store package installs, starts and listens | every push |
| `types-into-a-real-window` job in `mac.yml` | The built Mac app fixes real key presses in a text window, Terminal, Safari and Chrome, on three macOS versions | every push to `main` and pull request |
| `tools/run-live.ps1` | The built Windows app fixes real key presses in a text window, Windows Terminal, the classic console and Chrome | by hand |
| `tests/WindowShots` | What the settings window looks like | by hand |
| `tests/manual/CHECKLIST.md` | Everything else: full-screen games, administrator windows, clipboard history | by hand, before a big release |

## Windows typing test

```powershell
tools\run-live.ps1                    # builds, replaces the installed app, waits for 20 idle seconds, types
tools\run-live.ps1 -NoBuild -Apps browser
```

It types into the window in front. Leave the keyboard and mouse alone, and never run two at once. The result is in `artifacts\live.txt`.

## Mac typing test

CI builds the app once, then installs it on macOS 15, 26 and 27, gives it the Accessibility permission and types. Each run keeps `live.txt` and a picture of the
screen. These machines have system protection turned off, so **the permission dialogs a real user sees are not tested there**.

On your own Mac: run `mac/build.sh`, open the app, give both `Joya-layoutfixer` and `LiveTyping` the Accessibility permission, then

```bash
open -W artifacts/mac/LiveTyping.app --args "$PWD/live.txt"; cat live.txt
```

## Writing tests

- Detection: add a sentence to `WordModelTests`. Give both what is typed and what must appear.
- A bug someone reported: first a test that fails, then the fix.
- Two tests are gates: at most 0.05% of correctly typed words may change, and at least 90% of common words must be recognised. Do not lower them to get a build through.
- `CorrectionGateTests` time real threads. They run on Windows only, where the gate is used.
- Never put real people's typed text in a test.
