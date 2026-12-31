# 2. Fix only when the other reading is far more likely

2026-12-15, changed 2026-12-31 · in force

**Context.** The first version asked two yes-or-no questions: is the typed word unknown, and is the other reading in the dictionary? It missed words whose keys happen to spell
something on both layouts. Judging by letter patterns alone is known to break real Hebrew words.

**Decision.** Give both readings a probability, from word frequency or, for unknown words, letter patterns with a penalty. Fix only when the difference passes a threshold, which is
higher when what was typed is also a word. The numbers are in [DETECTION.md](../DETECTION.md).

**What it costs.** Larger word lists in the app, and thresholds that must be measured, not guessed.

**What would change our mind.** A small local model that is measurably better at the same rate of wrong fixes, decides in under a millisecond and adds only a few megabytes. A cloud model never, see decision 5.
