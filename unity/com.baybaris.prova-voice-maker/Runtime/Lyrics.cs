using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ProvaVoice.Making
{
    /// <summary>Söz metnini kelimelere ayırır; satır zamanları varsa onları da okur.</summary>
    static class Lyrics
    {
        static readonly Regex Stamp = new Regex(@"^\[(\d+):(\d+(?:\.\d+)?)\](.*)");

        /// <summary>Sözün satırları; zamansız sözde Start boştur.</summary>
        public static List<(double? Start, string[] Words)> Read(string text, Language language) =>
            HasStamps(text) ? ReadStamped(text, language).Select(line => ((double?)line.Start, line.Words)).ToList() : ReadPlain(text, language).Select(words => ((double?)null, words)).ToList();

        public static bool HasStamps(string text) => Rows(text).Any(row => Stamp.IsMatch(row));

        /// <summary>Satır zamanlı .lrc metni; sözü olmayan damga boş satır verir.</summary>
        public static List<(double Start, string[] Words)> ReadStamped(string text, Language language)
        {
            var lines = Rows(text).Select(row => Stamp.Match(row)).Where(mark => mark.Success)
                .Select(mark => (int.Parse(mark.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + double.Parse(mark.Groups[2].Value, CultureInfo.InvariantCulture), Split(mark.Groups[3].Value, language))).ToList();
            return lines.Any(line => line.Item2.Length > 0) ? lines : throw new FormatException("Zaman damgalı söz satırı yok.");
        }

        /// <summary>Zamansız söz; [Nakarat] gibi başlıklar ve boş satırlar atlanır.</summary>
        public static List<string[]> ReadPlain(string text, Language language)
        {
            var lines = Rows(text).Select(row => Split(Regex.Replace(row, @"\[[^\]]*\]", " "), language)).Where(words => words.Length > 0).ToList();
            return lines.Count > 0 ? lines : throw new FormatException("Söz satırı yok.");
        }

        static string[] Rows(string text) => text.TrimStart('\uFEFF').Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);

        static string[] Split(string text, Language language)
        {
            var words = Regex.Split(Regex.Replace(text, @"\([^)]*\)", " ").Replace('’', '\''), @"\s+").Select(word => Regex.Replace(word, @"^[^\w]+|[^\w]+$", "")).Where(word => word.Length > 0).ToArray();
            var silent = words.FirstOrDefault(word => language.Spell(word).Length == 0);
            return silent == null ? words : throw new FormatException($"'{silent}' okunduğu gibi yazılmalı.");
        }
    }
}
