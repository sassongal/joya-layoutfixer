"""Downloads running text to measure the engine on: news, wiki, parliament, comments and web pages that the word lists were
not built from. Run from the repository root; the files go to artifacts/bench. They have licences of their own, so they are
never committed. Every second sentence goes to *.dev.txt, for tuning. Judge a change by *.test.txt."""
import os
import re
import urllib.request

RAW = "https://raw.githubusercontent.com/"
UD = RAW + "UniversalDependencies/"
SOURCES = {
    "he-news": UD + "UD_Hebrew-HTB/master/he_htb-ud-train.conllu",
    "he-wiki": UD + "UD_Hebrew-IAHLTwiki/master/he_iahltwiki-ud-train.conllu",
    "he-talk": UD + "UD_Hebrew-IAHLTknesset/master/he_iahltknesset-ud-train.conllu",
    "he-chat": RAW + "omilab/Neural-Sentiment-Analyzer-for-Modern-Hebrew/master/data/token_train.tsv",
    "en-web": UD + "UD_English-EWT/master/en_ewt-ud-train.conllu",
    "en-mixed": UD + "UD_English-GUM/master/en_gum-ud-train.conllu",
}
os.makedirs("artifacts/bench", exist_ok=True)
for name, url in SOURCES.items():
    with urllib.request.urlopen(url) as response:
        lines = response.read().decode("utf-8").splitlines()
    if url.endswith(".tsv"):
        lines = [re.sub(r" ([.,!?:;)])", r"\1", line.split("\t")[0]) for line in lines]
    else:
        lines = [line[9:].strip() for line in lines if line.startswith("# text = ")]
    lines = [line for line in lines if 3 <= len(line.split()) <= 40]
    for part, rows in (("dev", lines[::2]), ("test", lines[1::2])):
        with open(f"artifacts/bench/{name}.{part}.txt", "w", encoding="utf-8", newline="\n") as out:
            out.write("\n".join(rows) + "\n")
    print(name, len(lines), "sentences")
