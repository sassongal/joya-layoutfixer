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
| **1. Settings window on the Mac** | The menu has the basics, but no word check and no list of learned words | M | Same pages as on Windows |
| **2. The bubble on the Mac** | On Windows it offers the other word when it is not clear. About half of the missed one-word messages get it | M | It shows under the caret in Safari, Chrome and Notes, and never takes focus |
| **3. Code-signed Windows installer** (owner) | People who download from GitHub still see the "unknown publisher" warning | S | The installer opens without it |

## Later

- Autocomplete in Excel cells: a suggestion there may leave the first letter behind, as address bars did.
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
