<p align="center">
  <img src="docs/images/demo.svg" alt="Joya-layoutfixer: akuo becomes שלום as you type, and git typed on the Hebrew layout becomes git" width="900">
</p>

<p align="center">
  <a href="https://github.com/sassongal/joya-layoutfixer/releases/latest"><img src="https://img.shields.io/github/v/release/sassongal/joya-layoutfixer?label=download&color=14835A" alt="Latest release"></a>
  <a href="https://github.com/sassongal/joya-layoutfixer/actions/workflows/ci.yml"><img src="https://github.com/sassongal/joya-layoutfixer/actions/workflows/ci.yml/badge.svg" alt="Build status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2F6BFF" alt="MIT license"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-141B34" alt="Windows 10 and 11">
</p>

<p align="center"><b>English</b> · <a href="README.he.md">עברית</a></p>

**Joya-layoutfixer is a free Windows app that notices when you typed Hebrew on the English keyboard layout, or English on the Hebrew one, and fixes it while you type.** You write `akuo`, press Space, and it becomes `שלום`. The keyboard switches to the right language too, so the rest of the sentence comes out right.

It runs quietly next to the clock, works in the apps you already use, and never connects to the internet.

## Install

1. Download **`Joya-layoutfixer-Setup.exe`** from the [latest release](https://github.com/sassongal/joya-layoutfixer/releases/latest).
2. Run it. It installs for your user only, so no administrator password is needed.
3. Type `akuo` and a space in any app.

Prefer not to install? Download **`Joya-layoutfixer-portable.zip`**, unzip it and run the file inside.

> [!NOTE]
> The app is not code-signed yet, so Windows may show a blue "Windows protected your PC" screen. Choose **More info → Run anyway** only if you downloaded it from this page. You can check that a file was built by this repository from this source code: `gh attestation verify Joya-layoutfixer-Setup.exe --repo sassongal/joya-layoutfixer`

**You need:** Windows 10 or 11 (64-bit), with both an English and a Hebrew keyboard installed. Tested on Windows 11. The app speaks English and Hebrew.

## What it does

| | |
|---|---|
| **Fixes as you type** | Both directions, Hebrew ↔ English, on Space, Enter or Tab |
| **Switches the keyboard for you** | After a fix, the next word is already in the right language |
| **Goes back when it understands** | Short or unclear words are fixed together with the next word that settles it |
| **Asks when it is not sure** | A small bubble offers the other word. Press Shift twice to take it, or just keep typing |
| **Undo with Backspace** | Press it right after a fix. Undo the same word twice and it is left alone for good |
| **Notices Caps Lock** | `AKUO` and `hELLO` are fixed and Caps Lock goes off. `NASA` stays |
| **Learns your words** | A word you corrected yourself twice is fixed from then on. Or give it a text you wrote, and the names and terms in it are fixed too |
| **Fix by hand** | Press Shift twice to convert the last word, or text you selected |
| **Works in terminals and code editors** | A careful mode built for commands, see below |
| **Stays out of the way** | Off in password fields and in games, and switchable per app |

<p align="center">
  <img src="docs/images/window-status.png" alt="The main window: status, a box that checks what happens to a word, and recent fixes" width="49%">
  <img src="docs/images/window-words.png" alt="Your words: add one, or learn names and terms from a text" width="49%">
</p>

## Terminals and code editors

Here, changing a command is worse than missing a word, so Joya-layoutfixer uses a **careful mode**:

- It fixes only after a space. It never touches anything on Enter or Tab, so a command cannot change as it runs.
- It needs stronger evidence before it acts.
- It leaves hidden input alone. If the terminal does not show what you type, as at a password prompt, nothing is changed.
- It knows common commands. `git status` typed on the Hebrew layout (`עןא דאשאוד`) is fixed, and `git status` typed correctly is left alone.

We ran careful mode over 12 million words of real source code. It would have wrongly changed about 1 in 10,000.

## Privacy

An app like this sees every key you press, so here is exactly what it does with them:

- **There is no network code in it.** No account, telemetry, cloud or AI service. It does not check for updates either; the button in the window just opens this site in your browser.
- **Nothing you type is saved.** The list of recent fixes lives in memory and disappears when you quit. The log holds timings and errors, never words.
- **One exception, and you control it:** words you undo, convert or retype by hand, or teach it from a text are remembered in `%APPDATA%\Joya-layoutfixer\settings.json`, so it learns your preferences. You can see and remove them in the window. Nothing is learned in password fields, terminals or code editors.
- **Password fields are skipped.** When it cannot tell whether a field is a password field, it does nothing until it can.

The full [privacy policy](PRIVACY.md) says the same in more detail. The code is all here. Start with [`Engine.cs`](src/LayoutFixer.App/Engine.cs) and [`ContextGuard.cs`](src/LayoutFixer.App/ContextGuard.cs).

## How it decides

Every word you type is read twice: as it appears, and as it would look on the other layout. A small language model built from word frequencies and letter patterns scores both readings, and the word is changed only when the other one is far more likely. It all happens on your computer, before the space reaches the app you are typing in.

## Known limits

- **It misses some words.** In a sentence, 3 words in 1,000 stayed wrong in our tests on 286,000 words of real text. A message of one word is harder: about 9 of 10 are recognised, and half of the rest get the bubble.
- **Names and rare words** may need a double Shift the first times. Convert a word by hand twice and it is fixed automatically from then on.
- **Hidden passwords in a terminal** are left alone in Windows Terminal and the classic console: when what you type does not appear on screen, nothing is fixed. Other terminals, and terminals inside code editors, do not let the app check. There, pause it before typing a passphrase that has spaces.
- **Windows running as administrator** are not reachable from a normal app, so nothing is fixed there.
- **The Mac app is not released yet.** It works in our automated tests on macOS 15, 26 and 27 and is being tried on real computers. You can [build it yourself](#build-it-yourself).

## Questions

<details><summary><b>My antivirus complains. Why?</b></summary>
<br>Fixing text everywhere requires listening to the keyboard and typing on your behalf. Harmful programs do those things too, and an unsigned app has no reputation yet. Read the code, build it yourself, or verify the download with the command above.
</details>

<details><summary><b>It changed a word it should not have. What now?</b></summary>
<br>Press Backspace right away to undo it. If it happens with the same word again, undo it again and it will be left alone. Please <a href="https://github.com/sassongal/joya-layoutfixer/issues/new/choose">tell us the word</a> too.
</details>

<details><summary><b>How do I update?</b></summary>
<br>Download the new installer and run it. Your settings stay.
</details>

<details><summary><b>How do I remove it?</b></summary>
<br>Windows Settings → Apps → Joya-layoutfixer → Uninstall. Your settings stay in <code>%APPDATA%\Joya-layoutfixer</code>; delete that folder if you do not want them.
</details>

<details><summary><b>Does it support other languages?</b></summary>
<br>Only Hebrew and English for now.
</details>

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
git clone https://github.com/sassongal/joya-layoutfixer
cd joya-layoutfixer
dotnet test tests/LayoutFixer.Core.Tests
dotnet run --project src/LayoutFixer.App -- --window
```

On a Mac, with Xcode and the .NET 10 SDK, run `mac/build.sh`. The app appears in `artifacts/mac`.

| Folder | What is in it |
|---|---|
| `src/LayoutFixer.Core` | Detection, learning and undo. Plain C# with no Windows code |
| `src/LayoutFixer.App` | Keyboard hook, password detection, typing the fix, tray icon |
| `src/LayoutFixer.Window` | The settings window |
| `src/LayoutFixer.Bridge`, `mac` | The Mac app: the same engine, with a menu bar app in Swift |
| `tests` | 351 automated tests, plus tests that type into real apps on Windows and Mac |
| `store` | The Microsoft Store package and its texts |

## Contributing

The most useful thing you can send is a word: one it missed, or one it changed by mistake. See [CONTRIBUTING.md](CONTRIBUTING.md). Security problems go through [SECURITY.md](SECURITY.md).

How it is built and why: [architecture](docs/ARCHITECTURE.md), [how a word is judged](docs/DETECTION.md), [testing](docs/TESTING.md), [decisions](docs/decisions/README.md) and the [roadmap](docs/ROADMAP.md). Coding agents start with [AGENTS.md](AGENTS.md).

If it saves you some retyping, a ⭐ helps other people find it.

## License

The code is [MIT](LICENSE): free to use, change and share, also commercially. The word lists in `data` come from [FrequencyWords](https://github.com/hermitdave/FrequencyWords) by Hermit Dave (OpenSubtitles 2018) and are [CC BY-SA 4.0](data/ATTRIBUTION.md).

Made by Gal Sasson, [JoyaTech](https://joya-tech.net).
