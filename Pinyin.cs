using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

internal sealed class Pinyin
{
    private sealed class Entry
    {
        public string Text;
        public string Code;
        public double Score;
        public bool Phrase;
    }

    private sealed class Spelling
    {
        public readonly string Code;
        public readonly HashSet<int> Breaks = new HashSet<int>();
        private readonly List<int> ends = new List<int> { 0 };

        public Spelling(string input)
        {
            var letters = new System.Text.StringBuilder();
            for (int i = 0; i < input.Length; i++)
            {
                if (input[i] == '\'')
                {
                    Breaks.Add(letters.Length);
                    ends[letters.Length] = i + 1;
                    continue;
                }
                letters.Append(input[i]);
                ends.Add(i + 1);
            }
            Code = letters.ToString();
        }

        public int Consumed(int letters) { return ends[letters]; }
    }

    internal sealed class Candidate
    {
        public readonly string Text;
        public readonly int Consumed;
        public Candidate(string text, int consumed) { Text = text; Consumed = consumed; }
    }

    private readonly Dictionary<string, List<Entry>> entries = new Dictionary<string, List<Entry>>();
    private readonly Dictionary<string, List<Entry>> initials = new Dictionary<string, List<Entry>>();
    private readonly Dictionary<string, Dictionary<string, int>> learned = new Dictionary<string, Dictionary<string, int>>();
    private readonly string[] syllables;
    private readonly string[] wordCodes;
    private readonly string memoryPath;
    private bool memoryChanged;
    private int longestCode;

    public Pinyin(TextReader dictionary, TextReader phrases, TextReader vocabulary, string memoryPath)
    {
        this.memoryPath = memoryPath;
        ReadDictionary(dictionary, false);
        syllables = entries.Keys.OrderBy(code => code, StringComparer.Ordinal).ToArray();
        ReadDictionary(vocabulary, true);
        string line;
        while ((line = phrases.ReadLine()) != null)
        {
            string[] fields = line.Split('\t');
            if (fields.Length == 2) Add(fields[1], fields[0], -2.2, true);
        }
        wordCodes = entries.Where(pair => pair.Value.Any(entry => entry.Phrase))
            .Select(pair => pair.Key).OrderBy(code => code, StringComparer.Ordinal).ToArray();
        foreach (var items in entries.Values)
        {
            items.Sort((a, b) => b.Score.CompareTo(a.Score));
        }
        foreach (var items in initials.Values) items.Sort((a, b) => b.Score.CompareTo(a.Score));
        ReadMemory();
    }

    private void ReadDictionary(TextReader reader, bool words)
    {
        string line;
        while ((line = reader.ReadLine()) != null && line != "...") { }
        while ((line = reader.ReadLine()) != null)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] fields = line.Split('\t');
            double weight;
            if (fields.Length >= 3 && double.TryParse(fields[2], NumberStyles.Float,
                CultureInfo.InvariantCulture, out weight) && (!words || weight >= 100))
                Add(fields[0], fields[1], Math.Log10(Math.Max(weight, 1)) - (words ? 7.3 : 9), words,
                    words && weight >= 3000);
        }
    }

    private void Add(string text, string spacedCode, double score, bool phrase, bool indexInitials = false)
    {
        string code = spacedCode.Replace(" ", "");
        if (text.Length == 0 || code.Length == 0 || code.Any(c => c < 'a' || c > 'z')) return;
        List<Entry> bucket;
        if (!entries.TryGetValue(code, out bucket))
        {
            bucket = new List<Entry>();
            entries.Add(code, bucket);
            longestCode = Math.Max(longestCode, code.Length);
        }
        var entry = new Entry { Text = text, Code = spacedCode, Score = score, Phrase = phrase };
        bucket.Add(entry);
        if (!indexInitials) return;
        var parts = spacedCode.Split(' ');
        if (parts.Length < 2 || parts.Length > 7 || parts.Any(part => part.Length == 0)) return;
        string shortCode = new string(parts.Select(part => part[0]).ToArray());
        if (!initials.TryGetValue(shortCode, out bucket))
        {
            bucket = new List<Entry>();
            initials.Add(shortCode, bucket);
        }
        bucket.Add(entry);
    }

    private void ReadMemory()
    {
        if (memoryPath == null || !File.Exists(memoryPath)) return;
        try
        {
            foreach (string line in File.ReadLines(memoryPath))
            {
                string[] fields = line.Split('\t');
                int count;
                if (fields.Length == 3 && int.TryParse(fields[2], out count) && count > 0)
                    Remember(fields[0], fields[1], Math.Min(10000, count));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Learn(string spelling, string text)
    {
        if (spelling.Length == 0 || text.Length == 0 || text.IndexOfAny(new[] { '\t', '\n', '\r' }) >= 0) return;
        Remember(spelling.TrimEnd('\''), text, 1);
        memoryChanged = true;
    }

    private void Remember(string spelling, string text, int count)
    {
        Dictionary<string, int> choices;
        if (!learned.TryGetValue(spelling, out choices))
        {
            choices = new Dictionary<string, int>();
            learned.Add(spelling, choices);
        }
        int previous;
        choices.TryGetValue(text, out previous);
        choices[text] = Math.Min(10000, count + previous);
    }

    public void SaveMemory()
    {
        if (!memoryChanged || memoryPath == null) return;
        string temp = memoryPath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(memoryPath));
            File.WriteAllLines(temp, learned.SelectMany(pair => pair.Value.Select(choice =>
                pair.Key + "\t" + choice.Key + "\t" + choice.Value.ToString(CultureInfo.InvariantCulture))));
            if (File.Exists(memoryPath)) File.Replace(temp, memoryPath, null);
            else File.Move(temp, memoryPath);
            memoryChanged = false;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool Fits(Entry entry, Spelling spelling, int start, int end)
    {
        if (spelling.Breaks.Count == 0) return true;
        int position = start;
        int[] boundaries = entry.Code.Split(' ').Select(part => position += part.Length).ToArray();
        return spelling.Breaks.All(b => b <= start || b >= end || boundaries.Contains(b));
    }

    public List<Candidate> Find(string input)
    {
        var spelling = new Spelling(input);
        string code = spelling.Code;
        var results = new List<Candidate>();
        if (code.Length == 0) return results;
        var seen = new HashSet<string>();
        Action<string, int> add = (text, length) =>
        {
            int consumed = spelling.Consumed(length);
            if (results.Count < 100 && seen.Add(consumed + "|" + text))
                results.Add(new Candidate(text, consumed));
        };

        Dictionary<string, int> personalized;
        if (learned.TryGetValue(input.TrimEnd('\''), out personalized))
            foreach (var item in personalized.OrderByDescending(item => item.Value)) add(item.Key, code.Length);

        List<Entry> exact;
        bool hasExactWord = false;
        if (entries.TryGetValue(code, out exact))
        {
            foreach (var entry in exact.Where(entry => entry.Phrase && Fits(entry, spelling, 0, code.Length)).Take(20))
            {
                add(entry.Text, code.Length);
                hasExactWord = true;
            }
            foreach (var entry in exact.Where(entry => !entry.Phrase && Fits(entry, spelling, 0, code.Length)).Take(5))
                add(entry.Text, code.Length);
        }

        if (!hasExactWord && code.Length >= 3 && !spelling.Breaks.Contains(code.Length))
            foreach (var completion in CompleteWord(spelling)) add(completion.Text, code.Length);
        if (!hasExactWord)
            foreach (string sentence in Combine(spelling)) add(sentence, code.Length);
        List<Entry> shorthand;
        if (spelling.Breaks.Count == 0 && initials.TryGetValue(code, out shorthand) &&
            (exact == null || results.Count < 5))
            foreach (var entry in shorthand.Take(16)) add(entry.Text, code.Length);

        // Offer shorter words as well, so picking one can leave the remaining Pinyin in the bar.
        for (int length = Math.Min(longestCode, code.Length); length > 0; length--)
        {
            if (length < code.Length && learned.TryGetValue(
                input.Substring(0, spelling.Consumed(length)).TrimEnd('\''), out personalized))
                foreach (var item in personalized.OrderByDescending(item => item.Value).Take(4))
                    add(item.Key, length);
            List<Entry> prefix;
            if (!entries.TryGetValue(code.Substring(0, length), out prefix)) continue;
            var compatible = prefix.Where(entry => Fits(entry, spelling, 0, length));
            foreach (var entry in length == code.Length ? compatible : compatible.Take(8))
                add(entry.Text, length);
        }

        // Incomplete syllables such as "zh" still show useful completions.
        if (results.Count < 5 && spelling.Breaks.Count == 0)
        {
            var completions = syllables.Where(s => s.Length > code.Length &&
                s.StartsWith(code, StringComparison.Ordinal));
            foreach (var entry in completions.SelectMany(s => entries[s].Take(4)).OrderByDescending(e => e.Score))
                add(entry.Text, code.Length);
        }
        return results;
    }

    private IEnumerable<Entry> CompleteWord(Spelling spelling)
    {
        string code = spelling.Code;
        int index = Array.BinarySearch(wordCodes, code, StringComparer.Ordinal);
        if (index < 0) index = ~index;
        return wordCodes.Skip(index).TakeWhile(key => key.StartsWith(code, StringComparison.Ordinal)).Take(128)
            .Where(key => key.Length > code.Length && key.Length <= code.Length + 3)
            .SelectMany(key => entries[key].Where(entry => entry.Phrase && Fits(entry, spelling, 0, key.Length)).Take(2))
            .OrderByDescending(entry => entry.Score - .4 * (entry.Code.Replace(" ", "").Length - code.Length))
            .Take(3);
    }

    private sealed class PathChoice
    {
        public string Text;
        public double Score;
    }

    private IEnumerable<string> Combine(Spelling spelling)
    {
        const int alternatives = 6;
        string code = spelling.Code;
        var suffixes = new List<PathChoice>[code.Length + 1];
        suffixes[code.Length] = new List<PathChoice> { new PathChoice { Text = "" } };
        for (int start = code.Length - 1; start >= 0; start--)
        {
            var paths = new List<PathChoice>();
            for (int length = 1; length <= longestCode && start + length <= code.Length; length++)
            {
                int end = start + length;
                List<Entry> bucket;
                if (suffixes[end].Count == 0 || !entries.TryGetValue(code.Substring(start, length), out bucket)) continue;
                foreach (var entry in bucket.Where(item => Fits(item, spelling, start, end)).Take(4))
                foreach (var tail in suffixes[end])
                    paths.Add(new PathChoice { Text = entry.Text + tail.Text, Score = entry.Score + tail.Score });
            }
            var unique = new HashSet<string>();
            suffixes[start] = paths.OrderByDescending(path => path.Score)
                .Where(path => unique.Add(path.Text)).Take(alternatives).ToList();
        }
        return suffixes[0].Select(path => path.Text);
    }
}
