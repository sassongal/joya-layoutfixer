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
   A number says nothing and follows the words around it. A stretched word (`דייייי`, `soooo`) is judged as the word it stretches.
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

6. **The words before it count too** (`TypingSession.NextLean`). Every word shifts the threshold for the next one: after words that fit the layout the
   next needs up to 1.5 more, after unclear words that lean the other way up to 4 less. One word can never outweigh that by itself, and the shift is
   forgotten on Enter, a click or a change of app. Careful mode does not use it.
   **At the start of a line** nothing came before, so the language usually written in this app counts instead (`TypingSession.Habit`): up to 2, for or against. It is kept in memory
   only, and does not count once the user switched the layout there by hand. More than 2 makes wrong fixes jump.
7. **Not enough, but close?** The word is remembered as unclear. If the next word is fixed to that language, both are fixed together
   (`TypingSession`). This is how `nv akunl` becomes `מה שלומך`.
8. **Still not enough, and nothing says otherwise?** From 2 up, the other reading is offered in a bubble (`KeyResult.Hint`). Lower would ask about every correct
   `גם` and `עם`.

A Hebrew reading that starts with an apostrophe loses 4: hardly any word does, and `was`, `who` and `want` come out that way because `w` is the apostrophe key.

## Careful mode

Terminals and code editors (`CodeApps`). Changing a command is worse than missing a word, so only Space can fix, never Enter or Tab.
Evidence must be stronger, brackets and quotes stop it, known commands are never touched, and nothing is learned.

## Caps Lock left on

Two cases are fixed, and Caps Lock goes off with them: `hELLO`, which nobody types on purpose, and capitals that spell a Hebrew word (`AKUO`), on either layout.
Capitals are often meant, so the Hebrew word needs 4 letters and 3 more evidence, and must be known. Of the 50,000 most common English words in capitals none
changes; of 3,483 words really written in capitals 3 would (`CNRS`, `CFTC`), and only while Caps Lock itself is on. Never in careful mode.

## The user's own words

A word the user typed, deleted and typed again with the same keys on the other layout counts like a conversion by hand: twice, and it is always fixed (`TypingSession.Retyped`).
Not when the word was fine in the language it was first typed in, not after more than 20 seconds, and never in password fields, terminals or editors.

`MyWords.Learn` reads a text the user picked and keeps the words that the lists lack and that appear twice. It skips a word whose keys spell a word in the other
language, since knowing it would start changing that one. The kept words count as fairly common ones.

## What it achieves

| Measured on | Result | Checked by |
|---|---|---|
| Words typed correctly, both languages | at most 0.05% changed | `WordModelTests`, every build |
| Words on the wrong layout, one at a time | about 9 of 10 recognised | `WordModelTests`, every build |
| Running text on the right layout, 286,000 words of news, comments and web pages | 39 changed | `tests/Benchmark`, by hand |
| The same text started on the wrong layout | 0.3% left wrong | `tests/Benchmark`, by hand |
| A message of one word on the wrong layout | 88.7% fixed, 90.6% in an app where that language is usual. Another 5.3% offered in the bubble | `tests/Benchmark`, by hand |
| The bubble while typing on the right layout | 24 times in 286,000 words | `tests/Benchmark`, by hand |
| 12.4 million words of source code, careful mode | 1,169 changed, about 1 in 10,000. 503 once the names it got wrong were added to `CodeApps` | measured by hand, December 2026 |

Running text does so much better than single words because the first clear word takes the unclear ones before it along, and the keyboard is right from then on.

## Changing it

- **A missing word:** add it to `EXTRA` in `tools/build-model-lists.py`, run the script and commit the lists. No threshold changes.
- **A short word:** the lists in `ShortWords` and `WordModel` are checked by hand. For each one, look at what its keys spell on the other
  layout: that is what it will be confused with.
- **A threshold or a rule:** show wrong fixes and missed words before and after, with `tests/Benchmark` (see [TESTING.md](TESTING.md)). If wrong fixes rise, the
  answer is no, even if many more words are caught.
- **Speed:** a decision takes microseconds and must stay that way. It runs while the key waits.

## Word lists

`data/*_model.txt` hold the most frequent words of [FrequencyWords](https://github.com/hermitdave/FrequencyWords) with their counts, plus
everyday tech and business words that film subtitles lack. The shorter `*_50k.txt` lists serve the mid-word check, which is off by default because it was wrong
on rare words. The lists are CC BY-SA 4.0, the code is MIT; keep them in separate files.
