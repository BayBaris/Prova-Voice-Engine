using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Making
{
    /// <summary>Kelime içindeki heceleri, satırın bütün tekrarlarında sesin ortak yükselişlerine uyan tek kalıba oturtur.</summary>
    static class Syllables
    {
        public static void Settle(List<List<Word>> lines, double step, Voice voice, Language language)
        {
            var groups = new Dictionary<string, List<(Word Word, double Room)>>();
            var heard = new Dictionary<string, List<double[]>>();
            foreach (var line in lines)
                for (var i = 0; i < line.Count; i++)
                {
                    var word = line[i];
                    var starts = language.SyllableLetters(word.Text);
                    if (starts.Length < 2 || Lines.IsChant(new[] { word })) continue;
                    Into(groups, Lines.TextOf(line.Take(i + 1))).Add((word, (i + 1 < line.Count ? line[i + 1].Start : word.End) - word.Start));
                    Into(heard, Lines.Plain(word.Text)).Add(starts.Select(at => word.Letters[at] - word.Start).ToArray());
                }
            foreach (var places in groups.Values)
            {
                var starts = language.SyllableLetters(places[0].Word.Text);
                var plan = PlanOf(places, heard[Lines.Plain(places[0].Word.Text)], starts.Length, step, voice);
                foreach (var (word, _) in places)
                {
                    var marks = plan.Select(at =>
                    {
                        if (at == 0) return word.Start;
                        var frame = voice.Refine(Numbers.Near((word.Start + at) / Voice.Sec), 4);
                        return voice.Cue[voice.Clip(frame)] > 0.35 ? frame * Voice.Sec : word.Start + at;
                    }).ToArray();
                    word.Letters = word.Letters.Select((_, letter) => Numbers.Round3(marks[starts.Count(start => start <= letter) - 1])).ToArray();
                }
            }
        }

        /// <summary>Hecelerin kelime başına göre yerleri: duyulan ya da vuruşa oturan kalıplardan sese en çok uyanı.</summary>
        static double[] PlanOf(List<(Word Word, double Room)> places, List<double[]> heard, int count, double step, Voice voice)
        {
            var room = Numbers.Median(places.Select(place => place.Room));
            var usual = Enumerable.Range(0, count).Select(k => Numbers.Median(heard.Select(plan => plan[k]))).ToArray();
            var steady = new[] { 1, 2, 3, 4 }.Select(n => Enumerable.Range(0, count).Select(k => k * n * step).ToArray());
            var longFirst = new[] { Enumerable.Range(0, count).Select(k => k == 0 ? 0 : (k + 1) * step).ToArray() };
            var plans = heard.Concat(steady).Concat(longFirst).Where(plan => plan[count - 1] < room - 0.08 && Numbers.Gaps(plan).All(gap => gap > 0.09)).ToList();
            if (plans.Count == 0) return Enumerable.Range(0, count).Select(k => room * k / count).ToArray();
            return Numbers.Best(plans, plan => Enumerable.Range(1, count - 1).Average(k => places.Average(place => voice.Peak(place.Word.Start + plan[k], 3)) - 0.6 * Math.Abs(plan[k] - usual[k])));
        }

        static List<T> Into<T>(Dictionary<string, List<T>> table, string key) => table.TryGetValue(key, out var list) ? list : table[key] = new List<T>();
    }
}
