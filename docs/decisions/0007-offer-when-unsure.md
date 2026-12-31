# 7. Offer the other word when unsure

2026-12-31 · in force, Windows

**Context.** About one message of one word in nine stays wrong, mostly short words that exist in both languages. Lowering the threshold fixes them and breaks correct words.

**Decision.** When the other reading is likelier but not by enough, and nothing written before says otherwise, a small bubble under the caret offers it. It takes no key of its own: the double Shift that always converted by hand accepts it. It appears after a quarter of a second, so people who type on do not see it, and goes away on the next key. It can be turned off.

**What it costs.** One more window and thread. Programs that do not say where their caret is get no bubble.

**What would change our mind.** People turning it off. Then it needs a higher threshold, or to stay hidden for words that were ignored before.
