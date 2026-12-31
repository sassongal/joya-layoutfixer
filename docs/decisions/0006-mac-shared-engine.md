# 6. The Mac app uses the same C# engine

2026-12-31 · in force

**Context.** Detection is the hard part and changes often. Three ways to a Mac app were considered:

| | Good | Bad |
|---|---|---|
| Rewrite the engine in Swift | One language on the Mac | Two engines that drift apart, every fix done twice |
| The whole app in C# | One language | Weak access to the menu bar, permissions and event taps; heavy |
| **C# engine as a native library, Swift around it** | One engine, one set of tests, a real Mac app | Two languages and a C interface between them |

**Decision.** The third. `LayoutFixer.Bridge` compiles to a library with no .NET needed on the Mac. The Swift part listens, types and shows the menu.

The app is distributed outside the Mac App Store for now. The store requires a sandbox, and whether this way of typing into other apps works and passes review there
has not been tested. A comparable app is in the store, so it is worth trying once the direct download works well.

**What it costs.** `Exports.cs` and `joyacore.h` must be kept in step by hand. Building needs both the .NET SDK and Xcode.

**What would change our mind.** The engine settling down so much that a rewrite would be done once, or a need for iPhone.
