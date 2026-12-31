# 1. Listen to the keyboard and retype the word

2026-12-15 · in force

**Context.** The fix has to work in any app. An input method (a keyboard of our own) sees text cleanly but replaces the keyboard people know. Accessibility interfaces can
edit text in place but many apps, browsers and terminals support them badly.

**Decision.** A system-wide keyboard hook collects the word. To fix, the app sends Backspace for each character and types the new text.

**What it costs.** Antivirus programs distrust it. Focus, clicks and speed have to be handled with great care. Nothing works in windows running as administrator.

**What would change our mind.** Windows offering a supported way to correct text in any app.
