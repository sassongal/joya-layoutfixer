# Privacy policy

**Joya-layoutfixer** · published by Gal Sasson (JoyaTech) · last updated 31 December 2026

[עברית למטה](#מדיניות-פרטיות)

Joya-layoutfixer does not collect, send, sell or share any personal information. It has no network code, no account, no
analytics and no advertising.

**What it reads.** To notice a word typed on the wrong keyboard layout, the app sees the keys you press while it runs. It keeps
the last few words in memory, only for as long as it needs to fix or undo them, and which language you usually write in each app, until you quit. In a terminal it also looks at the text on
screen, only to check that what you type is visible, so that it leaves hidden passwords alone.

**What it saves, on your computer only.**

- Your settings, in `%APPDATA%\Joya-layoutfixer\settings.json`.
- Words you undid, converted by hand, or deleted and typed again on the other layout, in the same file, so it learns your preferences. You can see and remove them in the
  app window. Nothing is learned in password fields, terminals or code editors.
- Words you taught it from a text, if you did. You pick the file or paste the text; the app keeps only names and terms that repeat in
  it and that its lists lack, not the text. You can remove them in the app.
- A log of timings and errors. It never contains what you typed.

On a Mac the settings are in `~/Library/Application Support/Joya-layoutfixer`, and there is no log.

**What it does not touch.** Password fields are skipped. When the app cannot tell whether a field is a password field, it does
nothing until it can.

**Clipboard (Windows).** Converting selected text by hand copies it and pastes the result, then puts your clipboard back.

**Removing your data.** Uninstall the app and delete the folder `%APPDATA%\Joya-layoutfixer`. The Microsoft Store version keeps
its files inside its own package, and Windows deletes them when you uninstall.

**Reporting a problem** happens on GitHub, only if you choose to, and is public. Questions:
[open an issue](https://github.com/sassongal/joya-layoutfixer/issues).

<div dir="rtl">

## מדיניות פרטיות

התוכנה לא אוספת, לא שולחת, לא מוכרת ולא משתפת מידע אישי. אין בה קוד רשת, אין חשבון, אין מדידה ואין פרסומות.

**מה היא קוראת.** כדי לזהות מילה שהוקלדה בפריסה הלא נכונה, התוכנה רואה את המקשים שאתם לוחצים בזמן שהיא פועלת. היא מחזיקה בזיכרון רק את המילים האחרונות, ורק כל עוד צריך אותן לתיקון או לביטול, ובאיזו שפה אתם כותבים בדרך כלל בכל אפליקציה, עד היציאה. בטרמינל היא גם בודקת שמה שהוקלד מופיע על המסך, כדי לא לגעת בסיסמאות מוסתרות.

**מה נשמר, ורק במחשב שלכם.** ההגדרות, מילים שביקשתם ללמוד מטקסט שבחרתם (רק שמות ומונחים שחוזרים בו, לא הטקסט), מילים שביטלתם, המרתם ידנית או מחקתם והקלדתם שוב בפריסה השנייה, ויומן של זמנים ושגיאות שלא כולל את מה שהקלדתם. את המילים אפשר לראות ולמחוק בחלון התוכנה. בשדות סיסמה, בטרמינלים ובעורכי קוד לא נלמד דבר.

**הלוח.** המרה ידנית של טקסט מסומן מעתיקה אותו, מדביקה את התוצאה ומחזירה ללוח את מה שהיה בו.

**מחיקה.** מסירים את התוכנה ומוחקים את התיקייה `%APPDATA%\Joya-layoutfixer`. בגרסת Microsoft Store הכול נמחק עם ההסרה. ב-Mac ההגדרות נמצאות ב-`~/Library/Application Support/Joya-layoutfixer`, ואין יומן.

</div>
