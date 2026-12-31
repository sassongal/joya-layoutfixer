# Roadmap

Ordered by value to the people using it. To start something, open a draft pull request (see [AGENTS.md](../AGENTS.md)). Anything marked "owner" needs an account, money or a decision only the owner can give.

## Now

| | Why | Done when |
|---|---|---|
| **Mac app, first public version** | People switch between a PC and a MacBook, and comparable paid apps run on both | It is signed and notarised (owner), and a person has used it on a real MacBook for a week |
| **Microsoft Store listing** | Installs without the "unknown publisher" warning, and updates itself | It is approved (owner submits) |

## Next

| | Why | Size | Done when |
|---|---|---|---|
| **1. Learn the user's own words from text** | Names, companies and slang are most of what is missed. Paste or drop a text file, and its frequent words are known at once. Stays on the computer | M | On a text the lists never saw, missed words drop by a third with no new wrong fixes |
| **2. Judge a word by its neighbours** | "Is this sentence Hebrew so far?" settles short and unclear words that now wait or stay wrong | M | Missed words drop at the same wrong-fix rate, measured on running text |
| **3. Fix wrong layout and Caps Lock together** | `AKUO` and `hELLO` are common and are left alone today | S | Both are fixed, and real capitals such as `NASA` never change |
| **4. Settings window in English** | The Store and GitHub reach people who do not read Hebrew | S | The window follows the Windows language |
| **5. Settings window on the Mac** | The menu has the basics, but no word check and no list of learned words | M | Same three pages as on Windows |
| **6. A hint when it is not sure** | A small bubble near the caret, Tab to accept. Turns a miss into one key | L | It never takes focus or swallows a Tab nobody meant for it |

## Later

- `winget install` for Windows and a Homebrew cask for the Mac.
- Hidden passphrases in more terminals and in VS Code's terminal.
- A weekly number: how many words were fixed. Counted on the computer, never the words.
- Mid-word fixing, so that the switch happens after four letters. Exists, off by default, wrong too often on rare words.
- Other pairs of layouts, Russian and Arabic first. Needs word lists, a layout reader that is not limited to two languages, and someone who types them daily.
- Settings that follow a user between computers, through a file they choose to sync.

## Not doing

- Cloud models, accounts, telemetry. [Decision 5](decisions/0005-no-network.md).
- Spelling and grammar. The app answers one question only: which layout was meant.
- Fixing inside windows that run as administrator. It would mean running the whole keyboard hook as administrator.
- iPhone and Android. Their keyboards already show which language is active.
