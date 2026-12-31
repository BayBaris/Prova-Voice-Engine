using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Making
{
    /// <summary>Notalardan bir zorluk için basılacak yerleri ve tuşlarını seçer.</summary>
    sealed class Charts
    {
        public const double Long = 0.8;
        const double Release = 0.12, SameKey = 0.2, Clear = 0.25, Loud = 0.3, AtOnce = 0.02, Reach = 0.3, Sure = 0.5;
        // Zor, Orta'nın Apart katından az basış istiyorsa ikisi oynarken ayırt edilmiyor; Orta da seyrelirken Kolay'ın AboveEasy katından aza inmez.
        const double Apart = 1.4, AboveEasy = 1.15;
        static readonly double[] faints = { 1.4, 1.2, 1 };

        sealed class Level
        {
            public string Name, Keys;
            public double Gap, Beats, Least, Fill;
            public bool Holds;
        }

        static readonly Level[] levels =
        {
            new Level { Name = "easy", Keys = "FJ", Gap = 0.42, Beats = 0.9, Holds = false, Least = 0.5, Fill = 4 },
            new Level { Name = "medium", Keys = "DFJK", Gap = 0.26, Beats = 0.45, Holds = true, Least = 0.45, Fill = 4 },
            new Level { Name = "hard", Keys = "DFJK", Gap = 0.14, Beats = 0, Holds = true, Least = 0.4, Fill = 2 },
        };

        readonly List<MadeSong.Note> notes;
        readonly double[] starts, attacks, weights;
        readonly double gap;

        Charts(List<MadeSong.Note> notes, List<double> beats, double[] attacks, double gap)
        {
            (this.notes, this.attacks, this.gap) = (notes, attacks, gap);
            starts = notes.Select(note => note.Start).ToArray();
            weights = notes.Select(note => note.Power + 0.8 * BeatPlace(note.Start, beats) + 0.4 * Math.Min(1.5, note.End - note.Start) + 0.8 * note.Trust).ToArray();
        }

        /// <summary>Üç zorluğun basışları, kolaydan zora. Zor Orta'ya fazla yakın çıkarsa Zor'a ara notalar eklenir, Orta'nın zayıf notaları çıkar.</summary>
        /// <param name="attacks">Her notanın başındaki vuruşun belirginliği.</param>
        public static List<MadeSong.Chart> Make(List<MadeSong.Note> notes, List<double> beats, double[] attacks)
        {
            var pace = beats.Count > 1 ? Numbers.Median(Numbers.Gaps(beats)) : 0.5;
            MadeSong.Chart Of(Level level, double faint = 0, bool full = false) => new Charts(notes, beats, attacks, Math.Max(level.Gap, level.Beats * pace)).Make(level, pace, faint, full);
            MadeSong.Chart easy = Of(levels[0]), medium = Of(levels[1]), hard = Of(levels[2]);
            if (hard.Presses.Count < Apart * medium.Presses.Count)
            {
                hard = Of(levels[2], full: true);
                medium = faints.Select(faint => Of(levels[1], faint)).FirstOrDefault(chart => chart.Presses.Count >= AboveEasy * easy.Presses.Count) ?? medium;
            }
            return new List<MadeSong.Chart> { easy, medium, hard };
        }

        /// <param name="faint">Ağırlığı bunu geçmeyen nota seçilmez.</param>
        /// <param name="full">Basışların arasına ara notalar da eklenir.</param>
        MadeSong.Chart Make(Level level, double pace, double faint, bool full)
        {
            var front = Enumerable.Range(0, notes.Count).Where(i => notes[i].Lead && notes[i].Melody && notes[i].Trust >= level.Least && weights[i] > faint).ToList();
            var picked = SwapUnheard(FillGaps(Pick(front, gap, faint), level.Fill * pace));
            if (full) picked = AddBetween(picked);
            var lanes = LayOut(picked.Select(i => notes[i]).ToList(), level.Keys.Length);
            return new MadeSong.Chart
            {
                Level = level.Name, Keys = level.Keys,
                Presses = picked.Select((i, order) =>
                {
                    var end = Math.Min(notes[i].End, order + 1 < picked.Count ? starts[picked[order + 1]] - Release : double.PositiveInfinity);
                    var held = level.Holds && notes[i].Long && end - starts[i] >= Long;
                    return new MadeSong.Press { Note = i, Lane = lanes[order], Start = starts[i], End = held ? Numbers.Round3(end) : starts[i] };
                }).ToList(),
            };
        }

        /// <summary>Anın vuruşa göre ağırlığı: vuruşta 1, yarımda 0,5, arada 0.</summary>
        static double BeatPlace(double at, List<double> beats)
        {
            if (beats.Count < 2) return 0;
            var i = Math.Max(0, Math.Min(beats.Count - 2, Numbers.Place(beats, at) - 1));
            double wide = beats[i + 1] - beats[i], part = (at - beats[i]) / wide;
            bool Near(double place) => Math.Abs(part - place) * wide < 0.05;
            return Near(0) || Near(1) ? 1 : Near(0.5) ? 0.5 : 0;
        }

        /// <summary>Aralarında en az apart kalacak biçimde toplam ağırlığı en yüksek notaları seçer.</summary>
        List<int> Pick(List<int> order, double apart, double faint = 0)
        {
            var own = order.Select(i => starts[i]).ToArray();
            var best = new double[order.Count + 1];
            var took = new int[order.Count];
            for (var k = 0; k < order.Count; k++)
            {
                var free = Numbers.Place(own, own[k] - apart + 1e-6, true);
                var with = weights[order[k]] - faint + best[free];
                took[k] = with > best[k] ? free : -1;
                best[k + 1] = Math.Max(best[k], with);
            }
            var chosen = new List<int>();
            for (var k = order.Count; k > 0;)
                if (took[k - 1] < 0) k--;
                else
                {
                    chosen.Add(order[k - 1]);
                    k = took[k - 1];
                }
            chosen.Reverse();
            return chosen;
        }

        /// <summary>Öndeki ses uzun süre susarsa araya öbür kaynakların belirgin seslerini koyar; tutulan notanın üstüne koymaz.</summary>
        List<int> FillGaps(List<int> picked, double silence)
        {
            var made = new List<int>(picked);
            for (var order = 0; order <= picked.Count; order++)
            {
                var before = order > 0 ? notes[picked[order - 1]] : null;
                double start = before?.Start ?? starts[0] - gap, stop = order < picked.Count ? starts[picked[order]] : notes[notes.Count - 1].End + gap;
                if (before != null && before.Long) start = Math.Max(start, Math.Min(before.End, stop));
                if (stop - start < silence) continue;
                made.AddRange(Pick(Enumerable.Range(0, notes.Count).Where(i => starts[i] >= start + gap && starts[i] <= stop - gap && notes[i].Melody && notes[i].Power > Loud && notes[i].Trust > 0.4).ToList(), Math.Max(gap, silence / 8)));
            }
            return made.Distinct().OrderBy(i => starts[i]).ThenBy(i => i).ToList();
        }

        /// <summary>Vuruşu duyulmayan basışın yerine yakındaki net vuruşu koyar; başka bir kaynak tam o anda vuruyorsa ya da araya sığan net vuruş yoksa basış kalır.</summary>
        List<int> SwapUnheard(List<int> picked)
        {
            var clear = Enumerable.Range(0, notes.Count).Where(i => attacks[i] >= Clear && notes[i].Power > Loud).ToList();
            var kept = picked.ToList();
            for (var k = 0; k < kept.Count; k++)
            {
                var at = starts[kept[k]];
                if (attacks[kept[k]] >= Clear || clear.Any(i => Math.Abs(starts[i] - at) <= AtOnce)) continue;
                double first = Math.Max(at - Reach, k > 0 ? starts[kept[k - 1]] + gap : 0), last = Math.Min(at + Reach, k + 1 < kept.Count ? starts[kept[k + 1]] - gap : double.PositiveInfinity);
                var spare = clear.Where(i => notes[i].Melody && starts[i] >= first && starts[i] <= last).ToList();
                if (spare.Count > 0) kept[k] = Numbers.Best(spare, i => weights[i] + (notes[i].Lead ? 0.5 : 0) - 2 * Math.Abs(starts[i] - at));
            }
            return kept;
        }

        /// <summary>Ardışık basışların arasına, sığıyorsa, vuruşu net duyulan başka notaları koyar; tutulan notanın üstüne koymaz.</summary>
        List<int> AddBetween(List<int> picked)
        {
            var clear = Enumerable.Range(0, notes.Count).Where(i => attacks[i] >= Clear && notes[i].Power > Loud && notes[i].Trust >= Sure).ToList();
            var made = new List<int>(picked);
            for (var k = 0; k + 1 < picked.Count; k++)
            {
                var before = notes[picked[k]];
                double first = (before.Long ? before.End : before.Start) + SameKey, last = starts[picked[k + 1]] - SameKey;
                made.AddRange(Pick(clear.Where(i => starts[i] >= first && starts[i] <= last).ToList(), SameKey));
            }
            return made.Distinct().OrderBy(i => starts[i]).ThenBy(i => i).ToList();
        }

        /// <summary>Tuşları melodinin yönüne göre dağıtır: ses çıkarsa sağa, inerse sola; hızlı yinelemeyi aynı parmağa vermez.</summary>
        static int[] LayOut(List<MadeSong.Note> notes, int keys)
        {
            const int runs = 4;
            if (notes.Count == 0) return new int[0];
            var homes = notes.Select(note =>
            {
                var near = notes.Where(other => Math.Abs(other.Start - note.Start) < 5).ToList();
                double low = near.Min(other => other.Pitch), high = near.Max(other => other.Pitch);
                return high - low >= 1 ? (note.Pitch - low) / (high - low) * (keys - 1) : (keys - 1) / 2.0;
            }).ToArray();
            // Durum: basılan tuş ve o tuşun üst üste kaçıncı kez basıldığı.
            var cost = Enumerable.Range(0, keys * runs).Select(state => state % runs == 0 ? Math.Abs(state / runs - homes[0]) : double.PositiveInfinity).ToArray();
            var back = new int[notes.Count][];
            for (var k = 1; k < notes.Count; k++)
            {
                double wait = notes[k].Start - notes[k - 1].Start, move = notes[k].Source == notes[k - 1].Source ? notes[k].Pitch - notes[k - 1].Pitch : 0;
                var following = Enumerable.Repeat(double.PositiveInfinity, keys * runs).ToArray();
                back[k] = new int[keys * runs];
                for (var lane = 0; lane < keys; lane++)
                    for (var old = 0; old < keys; old++)
                    {
                        var step = lane - old;
                        var price = 0.5 * Math.Abs(lane - homes[k]);
                        if (step == 0) price += (wait < SameKey ? 30 : 0) + (Math.Abs(move) >= 1 ? 1.6 : -0.4);
                        else if (Math.Abs(move) < 1) price += 0.8 * Math.Abs(step);
                        else if (step * move < 0) price += wait < 1.5 ? 5 : 1.5;
                        if (Math.Abs(move) < 5) price += 0.35 * Math.Max(0, Math.Abs(step) - 1);
                        for (var run = 0; run < runs; run++)
                        {
                            var state = lane * runs + (step == 0 ? Math.Min(run + 1, runs - 1) : 0);
                            var total = cost[old * runs + run] + price + (step == 0 ? 2.5 * run : 0);
                            if (total < following[state]) (following[state], back[k][state]) = (total, old * runs + run);
                        }
                    }
                cost = following;
            }
            var lanes = new int[notes.Count];
            var last = Array.IndexOf(cost, cost.Min());
            for (var k = notes.Count - 1; k >= 0; k--)
            {
                lanes[k] = last / runs;
                if (k > 0) last = back[k][last];
            }
            return lanes;
        }
    }
}
