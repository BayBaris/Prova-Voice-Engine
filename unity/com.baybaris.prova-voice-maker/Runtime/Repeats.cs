using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ProvaVoice.Making
{
    /// <summary>Aynı satırın tekrarlarını birbirine bakarak düzeltir.</summary>
    static class Repeats
    {
        /// <summary>Tekrarlar birbirini doğrular: çoğunluktan sapan kelime, ortak yerine çekilir.</summary>
        public static void Agree(List<List<Word>> lines, List<double> marks, Voice voice)
        {
            foreach (var places in Lines.Same(lines))
            {
                var group = places.Select(i => lines[i]).ToList();
                if (group.Count < 2 || Lines.IsChant(group[0])) continue;
                int rows = group.Count, size = group[0].Count;
                var stamps = places.Select(i => marks[i]).ToArray();
                var trust = group.Select(line => line.Select(word => word.Trust + 0.02).ToArray()).ToArray();
                var place = group.Select(line => line.Select(word => word.Start - line[0].Start).ToArray()).ToArray();
                var common = Enumerable.Range(0, size).Select(i => Numbers.Median(place.Select(row => row[i]))).ToArray();
                var shift = new double[rows];
                for (var turn = 0; turn < 4; turn++)
                {
                    for (var r = 0; r < rows; r++) shift[r] = Numbers.WeightedMedian(place[r].Select((at, i) => at - common[i]).ToArray(), trust[r]);
                    for (var i = 0; i < size; i++) common[i] = Numbers.WeightedMedian(place.Select((row, r) => row[i] - shift[r]).ToArray(), trust.Select(row => row[i]).ToArray());
                }
                var begin = group.Select((line, r) => shift[r] + line[0].Start).ToArray();
                var lag = begin.Select((at, r) => at - stamps[r]).ToArray();
                var sure = trust.Select(row => row.Average()).ToArray();
                var known = Enumerable.Range(0, rows).Where(r => sure[r] > 0.3 && Math.Abs(lag[r] - 0.5) < 1).ToList();
                foreach (var r in Enumerable.Range(0, rows).Where(r => sure[r] <= 0.3))
                {
                    var usual = known.Count > 0 ? lag[Numbers.Best(known, k => -Math.Abs(k - r))] : Math.Max(0, Math.Min(0.5, Numbers.Median(lag)));
                    if (Math.Abs(lag[r] - usual) > 0.3) begin[r] = stamps[r] + usual;
                }
                Pull(group, begin, common, voice);
            }
        }

        static void Pull(List<List<Word>> group, double[] begin, double[] common, Voice voice)
        {
            var reach = Numbers.Near(0.11 / Voice.Sec);
            var wanted = begin.Select(at => common.Select(step => step + at).ToArray()).ToArray();
            for (var i = 0; i < common.Length; i++)
            {
                var frames = wanted.Select(row => Numbers.Near(row[i] / Voice.Sec)).ToArray();
                var shared = Enumerable.Range(-reach, 2 * reach + 1).Select(d => frames.Average(frame => voice.Cue[voice.Clip(frame + d)])).ToArray();
                for (var r = 0; r < frames.Length; r++)
                    wanted[r][i] += Numbers.Best(Enumerable.Range(-reach, 2 * reach + 1), d => voice.Cue[voice.Clip(frames[r] + d)] * 0.7 + shared[d + reach] * 0.6 - 0.012 * Math.Abs(d)) * Voice.Sec;
            }
            for (var r = 0; r < group.Count; r++)
            {
                var line = group[r];
                for (var i = 0; i < line.Count; i++)
                {
                    var move = wanted[r][i] - line[i].Start;
                    if (!(Math.Abs(move) > 0.1)) continue;
                    line[i].Start = Numbers.Round3(wanted[r][i]);
                    line[i].Letters = line[i].Letters.Select(at => Numbers.Round3(at + move)).ToArray();
                    line[i].End = Numbers.Round3(Math.Max(line[i].End + move, line[i].Start + 0.08));
                }
                for (var i = 0; i + 1 < line.Count; i++)
                {
                    line[i + 1].Start = Math.Max(line[i + 1].Start, Numbers.Round3(line[i].Start + 0.08));
                    line[i].End = Math.Min(line[i].End, line[i + 1].Start);
                }
            }
        }

        /// <summary>Tekrarları sesin kendisini üst üste bindirerek hizalar, sonra kelimeleri ortak ses doğuşlarına oturtur.</summary>
        public static void Match(List<List<Word>> lines, Voice voice)
        {
            var tone = Mel.Bands(voice.Sound, Voice.Rate, 1024, Voice.Hop, 32, 150, 7000);
            foreach (var band in tone)
            {
                for (var i = 0; i < band.Length; i++) band[i] = (float)Math.Log(band[i] + 1e-3f);
                var mean = (float)band.Average(value => (double)value);
                for (var i = 0; i < band.Length; i++) band[i] -= mean;
            }
            foreach (var places in Lines.Same(lines))
            {
                var group = places.Select(i => lines[i]).ToList();
                if (group.Count < 2 || group[0].Count < 2 || Lines.IsChant(group[0])) continue;
                var guide = Numbers.Best(group, line => line.Average(word => word.Trust));
                var size = Numbers.Near((guide[guide.Count - 1].End - guide[0].Start + 0.3) / Voice.Sec);
                var model = CutAt(guide[0].Start);
                size = Math.Min(size, tone[0].Length - model);
                var slides = group.Select(line => Slide(line[0].Start)).ToList();
                var known = Enumerable.Range(0, group.Count).Where(i => slides[i].HasValue).ToList();
                if (known.Select(i => Math.Abs(slides[i].Value)).DefaultIfEmpty(0).Max() < 0.08) continue;
                Settle(known.Select(i => group[i]).ToList(), known.Select(i => slides[i].Value).ToArray(), voice);

                double? Slide(double start)
                {
                    (double Alike, double Slide) best = (double.NegativeInfinity, 0);
                    for (var d = -130; d <= 130; d++)
                    {
                        var at = CutAt(start + d * Voice.Sec);
                        if (at + size > tone[0].Length) continue;
                        var alike = Alike(tone, model, at, size);
                        if (alike >= best.Alike) best = (alike, d * Voice.Sec);
                    }
                    return best.Alike > 0.38 ? best.Slide : (double?)null;
                }
            }
            int CutAt(double at) => Math.Max(0, Numbers.Near((at - 0.15) / Voice.Sec));
        }

        static double Alike(float[][] tone, int a, int b, int size)
        {
            double sa = 0, sb = 0, aa = 0, bb = 0, ab = 0;
            foreach (var band in tone)
                for (var i = 0; i < size; i++)
                {
                    double x = band[a + i], y = band[b + i];
                    sa += x;
                    sb += y;
                    aa += x * x;
                    bb += y * y;
                    ab += x * y;
                }
            double count = (double)size * tone.Length;
            return (ab - sa * sb / count) / Math.Sqrt((aa - sa * sa / count) * (bb - sb * sb / count));
        }

        static void Settle(List<List<Word>> group, double[] slides, Voice voice)
        {
            var begins = group.Select((line, r) => line[0].Start + slides[r]).ToArray();
            var steps = Enumerable.Range(0, group[0].Count).Select(w => Numbers.WeightedMedian(group.Select(line => line[w].Start - line[0].Start).ToArray(), group.Select(line => line[w].Trust + 0.02).ToArray())).ToArray();
            double Shared(double at) => begins.Average(begin => voice.Peak(begin + at, 2));
            var usual = -Numbers.Median(slides);
            var lead = Numbers.Best(Numbers.Steps(-0.5, 0.5, Voice.Sec), move => steps.Average(step => Shared(step + move)) - 0.5 * Math.Abs(move - usual));
            steps = Numbers.RunningMax(steps.Select(step => Numbers.Best(Numbers.Steps(-0.08, 0.081, Voice.Sec), move => Shared(step + lead + move) - Math.Abs(move)) + step + lead));
            for (var r = 0; r < group.Count; r++)
            {
                for (var w = 0; w < steps.Length; w++)
                {
                    var word = group[r][w];
                    var move = begins[r] + steps[w] - word.Start;
                    word.Start = Numbers.Round3(word.Start + move);
                    word.End = Numbers.Round3(word.End + move);
                    word.Letters = word.Letters.Select(at => Numbers.Round3(at + move)).ToArray();
                }
                Lines.CutOverlaps(group[r]);
            }
        }

        /// <summary>Yalnız "oh" gibi seslerden oluşan ardışık satırları, eşit aralıkla yinelenen ses doğuşlarına yerleştirir.</summary>
        public static void PlaceChants(List<List<Word>> lines, List<double> marks, List<double> beats, Voice voice)
        {
            var beat = Numbers.Median(Numbers.Gaps(beats));
            for (var index = 0; index < lines.Count;)
            {
                var last = index;
                while (last < lines.Count && Lines.IsChant(lines[last])) last++;
                var words = lines.Skip(index).Take(last - index).SelectMany(line => line).ToList();
                if (words.Count > 1)
                {
                    var mark = marks[index];
                    var (start, every) = Numbers.Best(Numbers.Steps(mark - 0.4, mark + 0.9, Voice.Sec * 2).Reverse().SelectMany(at => new[] { (at, beat * 4), (at, beat * 2) }),
                        plan => words.Select((_, i) => Numbers.Near((plan.Item1 + i * plan.Item2) / Voice.Sec)).Sum(frame => voice.Top(frame - 5, frame + 6)) / words.Count - 0.3 * Math.Abs(plan.Item1 - mark));
                    for (var i = 0; i < words.Count; i++)
                    {
                        var begin = voice.Refine(Numbers.Near((start + i * every) / Voice.Sec)) * Voice.Sec;
                        (words[i].Start, words[i].End, words[i].Trust) = (Numbers.Round3(begin), Numbers.Round3(begin + every * 0.6), 1);
                        words[i].Letters = Regex.Split(words[i].Text, @"[-\s]").SelectMany((part, k) => Enumerable.Repeat(Numbers.Round3(begin + beat * k), part.Length)).ToArray();
                    }
                }
                index = Math.Max(last, index + 1);
            }
        }
    }
}
