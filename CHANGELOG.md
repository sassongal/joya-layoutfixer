# Changelog

## Unreleased

- A small bubble offers the other word when it is not clear which one you meant, and two Shift presses accept it. Windows only for now; it can be turned off
- A word typed right after moving to a field is fixed too, as soon as it is clear that this is not a password field
- Learns from what you correct yourself: a word you deleted and typed again on the other layout twice is fixed from then on
- Remembers which language you usually write in each app, until you quit, so short messages come out right more often
- Fixes `was`, `what` and `want` typed on the Hebrew layout more often
- A fix in the address bar of a browser no longer leaves the first letter behind
- Stays out of games that run in a borderless window
- Starts again by itself after a crash
- Caps Lock left on: `AKUO` and `hELLO` are fixed and Caps Lock goes off. Capitals that were meant stay
- Learns names and terms from a text you choose, such as an exported chat. The text itself is not kept
- The app speaks English too. It follows the language of Windows, or the one you choose
- Leaves more short names alone in code
- Judges a word by the words before it, understands stretched words (`דייייי`, `soooo`) and lets numbers follow their neighbours: 41% fewer wrong fixes and 12% fewer missed words on real text
- First working Mac app, built from source for now: fixes as you type, undo, double Shift, careful mode in terminals, per-app modes
- Project documents for contributors and coding agents

## 2.2.0 (2026-12-31)

- Hidden passwords and passphrases in Windows Terminal and the classic console are left alone, also when they contain spaces
- One logo: a keyboard key with both letters
- Privacy policy, and a package ready for the Microsoft Store

## 2.1.0 (2026-12-31)

First public release.

- Fixes Hebrew typed on the English layout and English typed on the Hebrew layout, in any app
- Careful mode for terminals and code editors
- Settings window: status, word check, per-app modes, learned words, three icons
- Pause for an hour, undo with Backspace, manual conversion with a double Shift
