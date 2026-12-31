# 5. No network code, not even for updates

2026-12-31 · in force

**Context.** The app sees every key. "We do not send anything" is a promise; "there is no code that could" is something anyone can check.

**Decision.** No network calls of any kind. The update button opens the releases page in the browser. Updates come from GitHub by hand or through the Microsoft Store.

**What it costs.** People stay on old versions. No crash reports and no usage numbers, so we learn only from issues.

**What would change our mind.** Nothing for typed text. Automatic updates may come from a store or package manager, outside the app.
