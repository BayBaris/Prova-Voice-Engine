using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ProvaVoice.Making
{
    /// <summary>Sözün bir kelimesi; anlar saniye, güven 0 ile 1 arasında.</summary>
    sealed class Word
    {
        public string Text;
        public double Start, End, Trust;
        public double[] Letters;
    }

    /// <summary>Satırların üstünde yinelenen küçük işler.</summary>
    static class Lines
    {
        /// <summary>Sözleri aynı olan satırların sıra numaralarını bir araya toplar.</summary>
        public static List<List<int>> Same(List<List<Word>> lines) =>
            Enumerable.Range(0, lines.Count).GroupBy(index => TextOf(lines[index])).Select(group => group.ToList()).ToList();

        public static string TextOf(IEnumerable<Word> line) => string.Join(" ", line.Select(word => Plain(word.Text)));

        /// <summary>Karşılaştırma için küçük harfe çevirir; i, ı, I ve İ aynı sayılır.</summary>
        public static string Plain(string text) => text.Replace('ı', 'i').Replace('I', 'i').Replace('İ', 'i').ToLowerInvariant();

        public static void CutOverlaps(List<Word> line)
        {
            for (var i = 0; i + 1 < line.Count; i++) line[i].End = Math.Min(line[i].End, line[i + 1].Start);
        }

        /// <summary>Satır yalnız "oh", "la la" gibi tek bir sesin yinelenmesi mi.</summary>
        public static bool IsChant(IReadOnlyList<Word> line) => line.Select(word => word.Text.ToLowerInvariant()).Distinct().Count() == 1
            && Regex.IsMatch(line[0].Text.ToLowerInvariant(), @"^(o+h*|a+h*|la|na|hey)([-\s](o+h*|a+h*|la|na|hey))*$");
    }
}
