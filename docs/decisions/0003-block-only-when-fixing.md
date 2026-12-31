# 3. Hold keys only while a fix is running

2026-12-15 · in force, Windows

**Context.** On Windows a fix must reach the app before the Space that caused it, and before whatever is typed next. Holding every Space until it was checked adds a delay people feel.

**Decision.** Decide inside the hook. Only when there is something to fix, block the key, hold what follows and replay it in order (`CorrectionGate`). A time limit releases everything if anything gets stuck.

**What it costs.** The most delicate code in the project. It has its own test file, and changes to it need the live typing test.

**What would change our mind.** Nothing on Windows. The Mac does not need it: there the fix can be put into the key stream directly.
