# Architecture

One engine decides. A thin layer per operating system listens to the keyboard and types the fix.

```mermaid
flowchart LR
  subgraph Core["LayoutFixer.Core (C#, no operating system code)"]
    Session["TypingSession<br/>what was typed, what to do"] --> Detector --> WordModel
    Session --> Learned["LearnedWords, Settings"]
  end
  subgraph Win["Windows: LayoutFixer.App + Window"]
    Hook["KeyboardHook<br/>hook thread"] --> Engine
    Engine --> Gate["CorrectionGate<br/>holds keys during a fix"]
    Engine --> Worker["worker thread<br/>InputSender, LayoutSwitcher"]
    Guard["ContextGuard<br/>password? administrator?"] --> Engine
    Window["Tray and settings window"] --> Engine
  end
  subgraph Mac["Mac: mac/ + LayoutFixer.Bridge"]
    Tap["Engine.swift<br/>event tap, main thread"] --> Bridge["LayoutFixer.Bridge<br/>C functions, native library"]
    Menu["main.swift<br/>menu bar"] --> Tap
    Sources["InputSources.swift<br/>layouts"] --> Tap
  end
  Engine --> Session
  Bridge --> Session
```

## The engine

`TypingSession` is a state machine. Every key goes in with its code, whether Shift was down, the active layout, the time and a
`TypingContext` (may we fix here, careful mode). Out comes one of: let the key through, hold it and make an edit, or run a manual
conversion. An edit is "delete N characters, type this, switch to that layout". It also remembers the last words for undo and for
fixing two words together.

Keys are Windows virtual-key codes everywhere in the engine. On a Mac, `MacKeys` translates. What each key prints is read from the
layouts installed on the computer and put in `LayoutMap`, so both Hebrew layouts Windows ships work, and so does the Mac's.

**Caps Lock** is part of a key (`KeyStroke.Caps`), and `LayoutMap` holds what each key prints with it. The screen is rendered with it, the meaning without it. When it
was on by mistake the edit also says "turn it off".

How a word is judged: [DETECTION.md](DETECTION.md).

## Windows

**Threads.** The hook thread is the UI thread. It decides within 2 ms and never waits, because Windows silently removes a slow hook. A worker
thread types, reads the clipboard and saves settings. The settings window has a thread of its own.

**A fix, step by step.**

1. Space arrives at the hook. The session says "fix". The key is blocked, and the gate starts holding what is typed next.
2. The worker checks that focus did not move and nothing was clicked, then sends the deletions and the new text in one `SendInput`.
3. It asks the window to switch layout and waits until that really happened.
4. The Space goes out, then the held keys one at a time, each passing through the session as usual.

If the worker is late or stuck, the gate lets everything go in its original order: typing never freezes and no key is lost. The rules are
written at the top of `CorrectionGate.cs`, and `CorrectionGateTests` covers them.

**Own keys.** Everything the app types is marked in `dwExtraInfo`. The "injected" flag is not used, since on-screen keyboards and dictation set it too.

**Password fields.** `ContextGuard` asks the focused control through accessibility interfaces in the background and keeps the answer. No
answer counts as a password field, but the word typed meanwhile is remembered and fixed on the next key once the answer is "no" (`TypingSession.LateFix`). In a terminal, `TerminalText` checks that the typed word is
visible before fixing. It looks at the prompt line first (`PasswordPrompt`), because the same word may still be on screen from an earlier line.

**The bubble.** `HintBubble` has a thread of its own, because asking a program where its caret is can take long. The window never takes focus and clicks go
through it. No key is added: the double Shift that converts by hand accepts it. When a program does not say where its caret is, nothing is shown.

**Address bars** select the rest of a suggestion while you type, so the first Backspace of a fix would delete only that. There a space goes first and is deleted with the word.
On a Mac the selection is read and one more Delete is sent.

**Games** are left alone: Windows reports the ones that take over the screen, and those in a borderless window are found in the list of games Windows keeps.

**After a crash** Windows starts the app again (`RegisterApplicationRestart`), if it ran for a minute.

**The hook dies sometimes.** Every five seconds `HookHealth` compares the last input Windows saw with the last the hook saw, and reinstalls it.

## Mac

**One thread.** The event tap runs on the main thread and makes the edit right there: `tapPostEvent` puts our keys into the stream ahead of the
key that caused the fix. Nothing has to be held and replayed, so there is no gate and no worker.

**Switching layout takes a moment.** After a fix the next keys may still be printed on the old layout. For 0.4 seconds the tap writes the right
character on each of them itself.

**Passwords.** macOS turns on secure input in password fields and stops sending keys to the tap. The app also checks for it. In terminals the same
visibility check runs as on Windows. When Terminal gives no answer, nothing is fixed.

**Permission.** The tap needs Accessibility. It can be taken away at any time without notice, and a tap left behind can hold up the whole keyboard,
so the app checks every second and removes the tap.

**The library.** `LayoutFixer.Bridge` is compiled to `libjoyacore.dylib` with NativeAOT, so the Mac needs no .NET. `Exports.cs` is the whole
interface; `mac/Sources/CJoya/include/joyacore.h` must match it. NativeAOT has no reflection, which is why settings use generated JSON code.

## What is stored

| | Windows | Mac |
|---|---|---|
| Settings and learned words | `%APPDATA%\Joya-layoutfixer\settings.json` | `~/Library/Application Support/Joya-layoutfixer/settings.json` |
| Log: timings and errors, never words | `log.txt` next to it | none |

Recent fixes and the language usually written in each app are kept in memory only. A settings file that cannot be read is kept as `settings.json.bad` and the defaults are used.

## Known limits by design

- Windows running as administrator cannot be reached from a normal app.
- Hidden passphrases cannot be recognised in terminals that do not expose their text, nor inside code editors. In terminals that do, a prompt that does
  not say "password" or "passphrase" is missed if the same word is visible elsewhere on screen.
- Only Hebrew and English.
