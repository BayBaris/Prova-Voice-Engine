using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ProvaVoice.Making
{
    /// <summary>Bir dilin harf tablosu ve heceleme kuralı. Tablonun ilk iki sütunu sessizlik ve kelime arasıdır, kalanı büyük harflerdir.</summary>
    public sealed class Language
    {
        const string SilentE = "([aeiouy][^aeiouy]+)e(?=thing|one|where|what|how|time|day|body|light|walk|side|place|some|ness|ly|ful|less|self|ry)"
            + "|(^ev)e(?=ning)|([vgszrt])e(?=ments?$)|(r)e(?=n't$)|(y)e(?=$|-)";
        const string Hiatus = "[aeiou][aeiouy]*?(?=ing(s|'s)?$|in'$)|(?<=^qw)i(?=et)|(?<=^l)i(?=on)|(?<=^[dr])i(?=a|ot)|(?<=^v)i(?=o)|(?<=^sc)i(?=en)|(?<=^p)i(?=ano)"
            + "|(?<=^rad)i(?=o)|(?<=^vid)e(?=o)|(?<=^ster)e(?=o)|(?<=^cr)e(?=at(?!ure))|(?<=^b)e(?=yond)|(?<=^id)e(?=a)|(?<=^ar)e(?=a)|(?<=^p)o(?=e[mt])";
        const string SpokenEnd = @"[^aeiouyl]le[sd]?$|[td]ed$|([scxzg]|[cs]h)es$|^(maybe|(hundr|sacr|nak|wick)ed)$";
        const string Vowels = "aeıioöuüâîûAEIİOÖUÜÂÎÛ";
        static readonly Regex Cores = new Regex(Hiatus + @"|[aeiou][aeiouy]*|(?<=[^aeiouy\-])y|(?<=[dst])n(?='t$)", RegexOptions.CultureInvariant);

        public static readonly Language English = new Language("en", "-|ETAONIHSRDLUMWCFGYPBVK'XJQZ", text => text.ToUpperInvariant(), EnglishStarts, Enumerable.Range(0, 29).ToArray());
        public static readonly Language Turkish = new Language("tr", "-|ABCÇDEFGĞHIİJKLMNOÖPQRSŞTUÜVWXYZ", TurkishCapitals, TurkishStarts,
            new[] { 0, 4, 6, 7, 8, 32, 9, 10, 11, 12, 35, 13, 36, 14, 15, 16, 17, 18, 19, 20, 33, 21, 22, 23, 24, 37, 25, 26, 34, 27, 28, 29, 30, 31 });

        public readonly string Code, Table;
        /// <summary>Tablonun her sütununun, harf modelinin çıktısındaki yeri.</summary>
        internal readonly int[] Columns;
        readonly Func<string, string> capitals;
        readonly Func<string, List<int>> starts;

        Language(string code, string table, Func<string, string> capitals, Func<string, List<int>> starts, int[] columns)
        {
            (Code, Table, this.capitals, this.starts, Columns) = (code, table, capitals, starts, columns);
        }

        /// <summary>Sözde Türkçeye özgü harf varsa Türkçe, yoksa İngilizce.</summary>
        public static Language Of(string lyrics) => lyrics.Count(letter => "ğşıçöüİĞŞÇÖÜ".IndexOf(letter) >= 0) * 100 > lyrics.Length ? Turkish : English;

        /// <summary>Metnin harflerini, harf tablosundaki sütun numaralarına çevirir.</summary>
        public int[] Spell(string text) => capitals(text).Select(letter => Table.IndexOf(letter)).Where(place => place > 1).ToArray();

        /// <summary>Hecelerin başladığı harf sıraları.</summary>
        public List<int> SyllableStarts(string word) => starts(word);

        /// <summary>Hecelerin, kelimenin tabloda bulunan kaçıncı harfiyle başladığı.</summary>
        public int[] SyllableLetters(string word) => starts(word).Select(at => Spell(word.Substring(0, at)).Length).ToArray();

        static List<int> EnglishStarts(string word)
        {
            var plain = Regex.Replace(word.ToLowerInvariant().Replace("qu", "qw"), SilentE, "$1$2$3$4$5_");
            plain = Regex.Replace(plain, "(?<=[^aeiouyscxzg])e(?='(s|re|ve|ll)$)", "_");
            var cores = Cores.Matches(plain).Cast<Match>().Select(match => (match.Index, End: match.Index + match.Length)).ToList();
            if (cores.Count > 1 && Regex.IsMatch(plain, "[^aeiouy]e[sd]?$") && !Regex.IsMatch(plain, SpokenEnd)) cores.RemoveAt(cores.Count - 1);
            var found = new List<int> { 0 };
            for (var i = 1; i < cores.Count; i++)
                found.Add(cores[i].Index - OnsetSize(plain.Substring(cores[i - 1].End, cores[i].Index - cores[i - 1].End), plain.Substring(cores[i].Index)));
            return found;
        }

        /// <summary>İki ünlünün arasındaki harflerden kaçının sonraki heceyle söylendiği (no|where, con|trol, rock|et).</summary>
        static int OnsetSize(string between, string rest)
        {
            if (rest.StartsWith("n't", StringComparison.Ordinal) || Regex.IsMatch(between, "(gh|ck|x|_)$") || Regex.IsMatch(between + rest, "^th(out|in$)")) return 0;
            var last = between.Length > 0 ? between[between.Length - 1] : ' ';
            if (between.Length > 1 && last == 'l' && Regex.IsMatch(rest, "^e[sd]?$")) return 2;
            var tail = between.Substring(Math.Max(0, between.Length - 2)) + rest;
            if (Regex.IsMatch(between, "(th|[scpw]h|qw|[ptcbdgf]r|[pcbgf]l)$") && !Regex.IsMatch(tail, "^(theart|droom)") && (last != 'l' || between.Length > 2 || rest != "y")) return 2;
            return Math.Min(1, between.Length);
        }

        static List<int> TurkishStarts(string word)
        {
            var vowels = Enumerable.Range(0, word.Length).Where(at => Vowels.IndexOf(word[at]) >= 0).ToList();
            var found = new List<int> { 0 };
            for (var i = 1; i < vowels.Count; i++)
                found.Add(Math.Max(vowels[i - 1] + 1, "'’".IndexOf(word[vowels[i] - 1]) >= 0 ? vowels[i] - 2 : vowels[i] - 1));
            return found;
        }

        static string TurkishCapitals(string text)
        {
            const string from = "iıâîûÂÎÛ", to = "İIAİUAİU";
            return new string(text.Select(letter => from.IndexOf(letter) is var at && at >= 0 ? to[at] : letter).ToArray()).ToUpperInvariant();
        }
    }
}
