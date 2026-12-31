# Microsoft Store listing

> The owner is holding the submission until the version is complete. The draft in Partner Center still has the 2.2.0 package and the texts of 2.2.0: before
> submitting, upload the new package and copy the texts below again.

Everything Partner Center asks for, ready to paste. Build the package with the identity Partner Center gave the app:

```powershell
store\build-msix.ps1 -Version 2.2.0 -IdentityName 'GalSasson.Joya-layoutfixer' -Publisher 'CN=DE9B8EF0-4BC5-4135-9DC6-66289E881565' -PublisherDisplayName 'Gal Sasson'
```

The Store ID is `9P5J71MZL0RK`.

| Field | Value |
|---|---|
| Name | Joya-layoutfixer |
| Price | Free |
| Category | Utilities & tools |
| Privacy policy | https://github.com/sassongal/joya-layoutfixer/blob/main/PRIVACY.md |
| Website | https://github.com/sassongal/joya-layoutfixer |
| Support | https://github.com/sassongal/joya-layoutfixer/issues |
| Search terms (7) | Hebrew keyboard, wrong keyboard layout, keyboard language, Hebrew typing, layout switcher, עברית, תיקון הקלדה |
| Screenshots | `docs/images/store-1.png` to `store-4.png` |
| App tile icon | `docs/images/store-icon.png` (300 x 300) |
| Age rating | No violence, user content, purchases, location or data sharing |

## English

**Short description:** Typed Hebrew on the English keyboard, or the other way round? It is fixed while you type.

**Description**

You need both an English and a Hebrew keyboard installed in Windows. The app speaks English and Hebrew.

Joya-layoutfixer notices when you typed on the wrong keyboard layout and fixes it as you go. Write "akuo", press Space, and it becomes "שלום". The keyboard switches to the right language too, so the rest of the sentence comes out right.

- Works in both directions, Hebrew and English, in the apps you already use
- A careful mode for terminals and code editors that never changes anything when you press Enter
- Undo with Backspace. Undo the same word twice and it is left alone for good
- Press Shift twice to convert the last word or selected text
- Off in password fields and full-screen games, and switchable for each app

Private by design: there is no network code in the app, no account and no tracking. The list of recent fixes is kept in memory only. Free and open source.

To remove it, go to Windows Settings, Apps, Joya-layoutfixer, Uninstall.

## עברית

**תיאור קצר:** הקלדתם עברית כשהמקלדת על אנגלית, או להפך? זה מתוקן תוך כדי הקלדה.

**תיאור**

צריך שיהיו ב-Windows גם מקלדת עברית וגם מקלדת אנגלית.

התוכנה מזהה שהקלדתם בפריסה הלא נכונה ומתקנת תוך כדי הקלדה. כותבים "akuo", לוחצים רווח, ומופיע "שלום". גם המקלדת עוברת לשפה הנכונה, כך שהמשך המשפט כבר יוצא כמו שצריך.

- עובדת בשני הכיוונים, בתוכנות שאתם כבר משתמשים בהן
- מצב זהיר לטרמינלים ולעורכי קוד, שלא משנה כלום בלחיצה על Enter
- ביטול ב-Backspace. ביטלתם אותה מילה פעמיים? היא לא תתוקן יותר
- לחיצה כפולה על Shift ממירה את המילה האחרונה או טקסט מסומן
- כבויה בשדות סיסמה ובמשחקים במסך מלא, ואפשר לכבות אותה לכל תוכנה בנפרד

פרטית מהיסוד: אין בתוכנה קוד רשת, אין חשבון ואין מעקב. רשימת התיקונים האחרונים נשמרת בזיכרון בלבד. חינם וקוד פתוח.

להסרה: הגדרות Windows, אפליקציות, Joya-layoutfixer, הסרת התקנה.

## Why the app needs runFullTrust

Joya-layoutfixer is a Win32 desktop app built with .NET. Its one function is to correct words typed on the wrong keyboard layout in whichever app the user is typing in. That needs a low-level keyboard hook, SendInput to type the correction, and UI Automation to recognise password fields and stay out of them. None of these work from an AppContainer. The app has no network code, installs no driver or service, and never asks for administrator rights. The source code is public at https://github.com/sassongal/joya-layoutfixer.

## Notes for certification

1. Add a Hebrew keyboard first: Settings > Time & language > Language & region > Add a language > Hebrew. Without it the app shows a message that explains this and closes.
2. Start the app. Its window opens on the first run; later it lives next to the clock.
3. Open Notepad with the English keyboard active, type `akuo` and press Space. The text becomes `שלום` and the keyboard switches to Hebrew.
4. Press Backspace right after a fix to undo it.

The app listens to the keyboard only to do this. It has no network code and no log of what is typed. The only words it stores, on this computer only, are the ones the user undid, converted by hand or taught it from a text they picked; they can be seen and removed in the app window. No sign-in is needed.
