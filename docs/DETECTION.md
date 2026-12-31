# How a word is judged

Everything here is in `src/LayoutFixer.Core` and runs the same on Windows and Mac.

## The question

The person pressed some keys and then Space. The same keys give two readings, one per layout: `akuo` and `שלום`. The app asks one
thing: **how much likelier is the other reading than the one on screen?** It never checks spelling, and it never guesses from
grammar or meaning.

## Steps

1. **Render both readings** (`LayoutMap`). The map is read from the layouts installed on the computer.
2. **Leave early** (`Detector.Evaluate`). No fix when the word has digits, code characters or camelCase, when both readings are equal,
   when the other reading would start with punctuation, or when the user undid this word twice.
3. **Learned words** the user converted by hand twice are fixed at once.
4. **Score both readings** (`WordModel.Judge`). A known word scores the log of its frequency. Hebrew prefixes (ו, ה, ב, כש…) and simple
   English endings are stripped at a cost. An unknown word is scored by its letter patterns, with a penalty.
5. **Compare with a threshold.** The difference is in natural log units, so 5 means about 150 times likelier.

| The other reading is | Needed |
|---|---|
| a known word | 5 |
| a known word, and what was typed is a word too | 7 |
| a known word of up to 3 letters | 6 |
| a Hebrew acronym that is not in the lists (`צה"ל`) | 9 |
| an unknown word of 5 letters or more | 13 |
| 2 letters | only words from a hand-checked list |
| anything, in careful mode | 3 more, and known words only |

6. **Not enough, but close?** The word is remembered as unclear. If the next word is fixed to that language, both are fixed together
   (`TypingSession`). This is how `nv akunl` becomes `מה שלומך`.

## Careful mode

Terminals and code editors (`CodeApps`). Changing a command is worse than missing a word, so only Space can fix, never Enter or Tab.
Evidence must be stronger, brackets and quotes stop it, known commands are never touched, and nothing is learned.

## What it achieves

| Measured on | Result | Checked by |
|---|---|---|
| Words typed correctly, both languages | at most 0.05% changed | `WordModelTests`, every build |
| Words on the wrong layout, one at a time | about 9 of 10 recognised | `WordModelTests`, every build |
| 3.28 million words of source code, careful mode | 65 changed | measured once for 2.2.0 |

Most of the missed tenth is fixed with the following word.

## Changing it

- **A missing word:** add it to `EXTRA` in `tools/build-model-lists.py`, run the script and commit the lists. No threshold changes.
- **A short word:** the lists in `ShortWords` and `WordModel` are checked by hand. For each one, look at what its keys spell on the other
  layout: that is what it will be confused with.
- **A threshold:** show wrong fixes and missed words before and after, on text the lists were not built from. If wrong fixes rise, the
  answer is no, even if many more words are caught.
- **Speed:** a decision takes microseconds and must stay that way. It runs while the key waits.

## Word lists

`data/*_model.txt` hold the most frequent words of [FrequencyWords](https://github.com/hermitdave/FrequencyWords) with their counts, plus
everyday tech and business words that film subtitles lack. The shorter `*_50k.txt` lists serve the mid-word check, which is off by default because it was wrong
on rare words. The lists are CC BY-SA 4.0, the code is MIT; keep them in separate files.
