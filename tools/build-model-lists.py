"""Builds data/he_model.txt and data/en_model.txt: the 200,000 most frequent words (seen 3+ times) of FrequencyWords
2018, plus everyday tech, business and slang words that subtitles lack. Run from the repository root."""
import re
import urllib.request

SOURCE = "https://raw.githubusercontent.com/hermitdave/FrequencyWords/master/content/2018/{0}/{0}_full.txt"
FINAL = "ךםןףץ"
EXTRA = {
    "he": (1500, """סבבה יאללה תכלס וואלה אשכרה לייק לייקים פוסט פוסטים סטורי סטוריז וואטסאפ ווטסאפ טלגרם פייסבוק אינסטגרם
        טיקטוק לינקדאין יוטיוב גוגל קלוד ג'מיני קרוסלה אוטומציה אוטומציות אוטומטי פרומפט פרומפטים דשבורד ברייטסייד ג'ויאטק
        מיטיו פירוט שורטיפ טוקן טוקנים ליד לידים פאנל באג באגים דיפלוי ריפו קומיט קומיטים ברנץ' מרג' סוכן סוכנים אפליקציה
        אפליקציות אפיון ממשק ממשקים וידאו סרטון סרטונים מיתוג באנר קמפיין קמפיינים לוגו פיצ'ר פיצ'רים תמלול הקלטה הקלטות
        שירות סטארטאפ פרילנס פרילנסר חשבונית חשבוניות מע"מ עו"ד רו"ח מנכ"ל סמנכ"ל יו"ר דו"ח דו"חות ארה"ב צה"ל חו"ל בי"ס
        ביה"ס עפ"י ע"י ע"פ וכו' וכד' ש"ח תנ"ך חז"ל בע"מ נדל"ן מו"מ או"ם אח"כ בד"כ חיפה נתניה הרצליה רעננה מיילים מייל אימייל
        לינק לינקים קישור לאנדינג סליקה ריטיינר ריטיינרים דאטה דאטהבייס סרבר קאש טסט טסטים פרונט בקאנד קליינט קליינטים דמו
        דמואים פיילוט ספרינט משימה תעדוף אינטגרציה אינטגרציות וורקפלו צ'אט צ'אטבוט בוט בוטים חחח חחחח חחחחח"""),
    "en": (6000, """github gitlab git commit commits push pull merge rebase repo repos deploy deployed deployment vercel supabase
        cloudflare docker npm pnpm nextjs react node nodejs typescript javascript python json yaml api apis url urls html css sql
        postgres redis webhook webhooks backend frontend fullstack localhost dev prod staging prompt prompts token tokens chatgpt
        gpt claude anthropic openai gemini llm llms rag mcp cli sdk saas crm seo cta whatsapp facebook instagram tiktok linkedin
        youtube google gmail zoom slack notion figma airtable zapier lol btw omg gonna wanna gotta yeah nope yep asap fyi imo idk
        brb thx pls plz meetiew brightside peroot shortip joyatech layoutfixer refactor debug debugging config configs login
        logout signup signin dashboard feature features bug bugs app apps email emails online offline website websites wifi laptop
        pdf csv excel powerpoint"""),
}


def is_word(lang, word):
    if len(word) < 2:
        return False
    if lang == "en":
        return all("a" <= c <= "z" or c == "'" for c in word) and word[0] != "'" and word[-1] != "'"
    return all("א" <= c <= "ת" for c in word) and not any(c in FINAL for c in word[:-1])


for lang, (floor, extra) in EXTRA.items():
    words = {}
    with urllib.request.urlopen(SOURCE.format(lang)) as response:
        for line in response.read().decode("utf-8").splitlines():
            word, _, count = line.rpartition(" ")
            if int(count) < 3 or len(words) >= 200_000:
                break
            if is_word(lang, word):
                words.setdefault(word, int(count))
    for word in extra.split():
        word = word if lang == "en" else re.sub("[\"']", "", word)
        if is_word(lang, word):
            words[word] = max(words.get(word, 0), floor)
    with open(f"data/{lang}_model.txt", "w", encoding="utf-8", newline="\n") as out:
        out.writelines(f"{w} {n}\n" for w, n in sorted(words.items(), key=lambda item: -item[1]))
    print(lang, len(words))
