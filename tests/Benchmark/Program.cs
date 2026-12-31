// Types running text through the engine and counts what goes wrong. Usage: dotnet run -c Release --project tests/Benchmark -- <files>
// Each file holds one sentence per line. The language is taken from the text. See docs/TESTING.md.
using System.Text;
using LayoutFixer.Core;

var map = LayoutMap.CreateStandard();
StreamReader Open(string file) => new(Path.Combine(AppContext.BaseDirectory, "data", file));
Lexicon Words(Lang lang, string file) { using var reader = Open(file); return new Lexicon(WordList.Load(lang, reader)); }
WordModel Model(Lang lang, string file) { using var reader = Open(file); return WordModel.Load(lang, reader); }
var learned = new LearnedWords();
var detector = new Detector(map, Words(Lang.En, "en_50k.txt"), Words(Lang.He, "he_50k.txt"), learned, 0,
    Model(Lang.En, "en_model.txt"), Model(Lang.He, "he_model.txt"));
new Settings().ConfigureDetector(detector);

bool show = args.Contains("--show");
int hints = 0;
foreach (var file in args.Where(a => a.StartsWith("--learn=")))
    Console.WriteLine($"learned {MyWords.Learn(File.ReadAllText(file["--learn=".Length..]), map, detector, learned).Count} words");
var texts = args.Where(a => !a.StartsWith("--")).Select(file => (Name: Path.GetFileNameWithoutExtension(file), Lines: Read(file))).ToList();
var others = texts.SelectMany(t => t.Lines).ToLookup(line => TextLanguage.Guess(line));

Console.WriteLine($"{"text",-16}{"words",9}{"wrong fixes",13}{"per 100k",10}{"missed",9}{"% missed",10}{"after switch",14}{"% missed",10}{"alone",9}{"% missed",10}{"in a chat",11}{"% missed",10}{"wrong",7}{"asked in vain",15}{"offered",9}");
foreach (var (name, lines) in texts)
{
    int words = 0, wrong = 0, missed = 0, switchWords = 0, switchMissed = 0, alone = 0, chat = 0, chatWrong = 0, vain = 0, offered = 0;
    for (int i = 0; i < lines.Count; i++)
    {
        var lang = TextLanguage.Guess(lines[i]);
        var line = lines[i];
        words += line.Length == 0 ? 0 : line.Split(' ').Length;
        hints = 0;
        wrong += Differences(line, Type([(line, lang)], lang), "changed");             // on the right layout: nothing may change
        vain += hints;                                                                 // and nothing should be asked
        missed += Differences(line, Type([(line, lang)], lang.Other()), "missed");     // on the wrong layout: everything must
        foreach (var word in line.Split(' ')) 
        {
            hints = 0;
            alone += Type([(word, lang)], lang.Other()) == word ? 0 : 1; // a message of one word
            offered += hints;                                            // not fixed, but the bubble offers it
        }
        // The same in an app where this language was written before, coming from another app. And the opposite: for once the writer
        // means the language of the keyboard there.
        foreach (var word in line.Split(' '))
        {
            chat += Type([(word, lang)], lang.Other(), habit: lang) == word ? 0 : 1;
            chatWrong += Type([(word, lang)], lang, habit: lang.Other()) == word ? 0 : 1;
        }
        // The writer changes language in the middle of a line and forgets to switch the keyboard.
        var pool = others[lang.Other()].ToList();
        if (pool.Count == 0) continue;
        string before = string.Join(' ', pool[i * 31 % pool.Count].Split(' ').Take(4)), after = string.Join(' ', line.Split(' ').Take(8));
        switchWords += after.Split(' ').Length;
        switchMissed += Differences(before + " " + after, Type([(before, lang.Other()), (after, lang)], lang.Other()), "after switch");
    }
    Console.WriteLine($"{name,-16}{words,9}{wrong,13}{wrong * 100_000.0 / words,10:0.0}{missed,9}{missed * 100.0 / words,10:0.00}{switchMissed,14}{switchMissed * 100.0 / Math.Max(1, switchWords),10:0.00}{alone,9}{alone * 100.0 / words,10:0.00}{chat,11}{chat * 100.0 / words,10:0.00}{chatWrong,7}{vain,15}{offered,9}");
}

int Differences(string expected, string screen, string what)
{
    string[] a = expected.Split(' '), b = screen.Split(' ');
    int count = 0;
    for (int i = 0; i < a.Length; i++)
        if (i >= b.Length || a[i] != b[i]) { count++; if (show) Console.WriteLine($"  {what}: {a[i]}  ({(i < b.Length ? b[i] : "")})"); }
    return count;
}

/// Presses the keys that spell the parts, starting on layout <paramref name="active"/>, and returns what is on screen.
string Type((string Text, Lang Lang)[] parts, Lang active, Lang? habit = null)
{
    var session = new TypingSession(map, detector, learned);
    if (habit is { } usual)
    {
        foreach (var word in (usual == Lang.He ? "אני רוצה לדבר איתך מחר בבוקר" : "please send me the file tomorrow morning").Split(' '))
        {
            foreach (var key in map.ToKeys(word, usual)) session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, 0), new TypingContext(usual, true, false, App: "chat"));
            session.OnKey(new KeyInput(Vk.Space, true, false, false, false, false, 0), new TypingContext(usual, true, false, App: "chat"));
        }
        session.Reset();
        session.OnKey(new KeyInput(Vk.Escape, true, false, false, false, false, 0), new TypingContext(active, true, false, App: "other"));
    }
    var screen = new StringBuilder();
    long time = 0;
    foreach (var (text, lang) in parts)
        foreach (var word in text.Split(' '))
        {
            var context = new TypingContext(active, true, false, App: habit is null ? "" : "chat");
            foreach (var key in map.ToKeys(word, lang))
            {
                session.OnKey(new KeyInput(key.Vk, true, key.Shift, false, false, false, time += 60), context);
                if (map.TryGetChar(active, key, out char c)) screen.Append(c);
            }
            var result = session.OnKey(new KeyInput(Vk.Space, true, false, false, false, false, time += 60), context);
            if (result.Hint is not null) hints++;
            if (result.Command is { } fix)
            {
                screen.Length -= fix.Backspaces;
                screen.Append(fix.Text);
                active = fix.SwitchTo;
            }
            screen.Append(' ');
        }
    return screen.ToString(0, Math.Max(0, screen.Length - 1));
}

/// Keeps the words that one layout can type. A word of the other language inside a sentence is a layout change of its own.
List<string> Read(string file) => [.. File.ReadLines(file).Select(line =>
{
    var lang = TextLanguage.Guess(line);
    return string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word =>
        word.All(c => map.TryGetKey(lang, c, out _)) && (lang == Lang.En || !word.Any(char.IsAsciiLetter))));
}).Where(line => line.Contains(' '))];
