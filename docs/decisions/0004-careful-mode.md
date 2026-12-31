# 4. Terminals and editors get a careful mode

2026-12-30 · in force

**Context.** The app was off in terminals and editors, because most tokens there are in no dictionary and a changed command can do harm. But many users spend their day in exactly those apps, often writing Hebrew to a coding assistant.

**Decision.** Keep it on with stricter rules: only Space fixes, never Enter or Tab; more evidence; known commands untouched; nothing learned; and in terminals that can be read, only when the typed word is visible on screen.

**What it costs.** Fewer words are caught there. Terminals inside editors cannot be checked for hidden input.

**What would change our mind.** Reports of changed commands. Then the default for terminals becomes "off".
