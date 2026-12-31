# Mac app

Also read the root [AGENTS.md](../AGENTS.md); its rules hold here.

- `mac/build.sh` builds everything into `artifacts/mac`. It needs Xcode 26 and the .NET 10 SDK.
- No detection logic in Swift. If a decision depends on what was typed, it belongs in `LayoutFixer.Core` and gets a C# test in `MacSessionTests`.
- `Exports.cs` and `Sources/CJoya/include/joyacore.h` change together. All functions are called from the main thread.
- Code inside `Engine.handle` holds up the keyboard of the whole Mac. No file access, no waiting. Accessibility calls only when a fix is about to be made; they have a time limit.
- Always stop the tap when the permission is gone.
- `live-test-ci.sh` edits the system's permission database. It is for GitHub's throwaway machines only and refuses to run elsewhere.
- With no Mac at hand: push, open a pull request, and read `live.txt` and the pictures in `screens` from the "Mac" workflow.
- Testing on your own Mac: a new unsigned build loses its Accessibility permission. Remove the old entry in System Settings and add the app again.
