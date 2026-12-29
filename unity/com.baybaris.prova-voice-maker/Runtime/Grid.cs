using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Making
{
    /// <summary>Sözsüz şarkının vuruşlarını, ölçü başlarını ve bölümlerini bulur; hızlanan ya da yavaşlayan şarkıyı izler.</summary>
    static class Grid
    {
        const double Sec = Voice.Sec, Tightness = 200;
        static readonly double[] speeds = Enumerable.Range(0, 120).Select(i => 55 * Math.Pow(210 / 55.0, i / 119.0)).ToArray();

        /// <summary>Vuruş arayan eğri: seslerdeki ani girişlerle bulunan notaların başlangıçları.</summary>
        public static double[] BeatCue(IEnumerable<float[]> sounds, List<Moment> found)
        {
            double[] cue = null;
            foreach (var sound in sounds)
            {
                var line = Beats.Strength(sound, mean: true);
                var spread = Numbers.Spread(line) + 1e-9;
                cue = line.Select((value, i) => (cue == null ? 0 : cue[i]) + value / spread).ToArray();
            }
            var struck = new double[cue.Length];
            foreach (var moment in found)
            {
                var at = (int)(moment.Start / Sec);
                if (at < struck.Length) struck[at] += Math.Min(1, moment.Power) * (0.5 + Math.Min(1, moment.End - moment.Start));
            }
            struck = Curves.Smooth(struck, 1.5);
            double loud = Numbers.Spread(cue) + 1e-9, often = Numbers.Spread(struck) + 1e-9;
            return cue.Select((value, i) => value / loud + struck[i] / often).ToArray();
        }

        /// <summary>Her karede dakikadaki vuruş sayısı; komşu kareler arasında yavaş değişir.</summary>
        static double[] SpeedCurve(double[] strength)
        {
            const int step = 20;
            var lags = speeds.Select(speed => 60 / speed / Sec).ToArray();
            var score = new double[(strength.Length + step - 1) / step][];
            Beats.WalkEchoes(strength, Numbers.Near(6 / Sec), step, () => 0, (index, echo, _) =>
            {
                var own = echo.Take(Numbers.Near(6 / Sec)).ToArray();
                double At(double lag) => Curves.Between(own, lag);
                var row = lags.Select((lag, i) => (At(lag) + 0.5 * At(2 * lag) + 0.25 * At(0.5 * lag) + 0.25 * At(4 * lag)) * Math.Exp(-0.5 * Math.Pow(Math.Log(speeds[i] / 112, 2) / 0.75, 2))).ToArray();
                var top = row.Max() + 1e-9;
                score[index] = row.Select(value => value / top).ToArray();
            }, _ => { });
            var smooth = Curves.Smooth(BestPath(score, (i, k) => 0.09 * Math.Abs(i - k)).Select(at => Math.Log(speeds[at])).ToArray(), 6);
            return Enumerable.Range(0, strength.Length).Select(frame => Math.Exp(Curves.Between(smooth, (double)frame / step))).ToArray();
        }

        /// <summary>Her satırda bir sütun seçer; puanların toplamından geçiş bedelleri çıkınca en yüksek kalan yolu verir.</summary>
        public static int[] BestPath(double[][] score, Func<int, int, double> jump)
        {
            var best = score[0];
            var back = new List<int[]>();
            foreach (var row in score.Skip(1))
            {
                var from = new int[row.Length];
                var next = new double[row.Length];
                for (var i = 0; i < row.Length; i++)
                {
                    var top = double.NegativeInfinity;
                    for (var k = 0; k < row.Length; k++)
                    {
                        var value = best[k] - jump(i, k);
                        if (value > top) (top, from[i]) = (value, k);
                    }
                    next[i] = top + row[i];
                }
                back.Add(from);
                best = next;
            }
            var path = new int[score.Length];
            path[path.Length - 1] = Array.IndexOf(best, best.Max());
            for (var i = path.Length - 1; i > 0; i--) path[i - 1] = back[i - 1][path[i]];
            return path;
        }

        /// <summary>Şarkının çoğu tek hızdaysa ondan sapan yerleri o hıza çeker; hızlanan şarkıyı olduğu gibi bırakır.</summary>
        static double[] HoldSpeed(double[] curve)
        {
            bool Near(double value, double speed) => Math.Abs(Math.Log(value / speed)) < 0.04;
            var main = Numbers.Best(speeds, speed => curve.Count(value => Near(value, speed)));
            var places = Enumerable.Range(0, curve.Length).Where(i => Near(curve[i], main)).ToArray();
            if (places.Length < 0.4 * curve.Length) return curve;
            var values = places.Select(i => curve[i]).ToArray();
            return curve.Select((_, i) => Curves.Between(places, values, i)).ToArray();
        }

        /// <summary>Girişler, vuruşu parts parçaya bölen yerlere ne kadar oturuyor, 0 ile 1 arası.</summary>
        static double FitOf(double[] beats, double[] starts, int parts)
        {
            var inside = beats.Length > 1 ? starts.Where(at => at > beats[0] && at < beats[beats.Length - 1]).ToArray() : new double[0];
            if (inside.Length < 8) return 0;
            var turns = inside.Select(at =>
            {
                var i = Numbers.Place(beats, at, true) - 1;
                return 2 * Math.PI * parts * (at - beats[i]) / (beats[i + 1] - beats[i]);
            }).ToArray();
            return Math.Sqrt(Math.Pow(turns.Average(Math.Cos), 2) + Math.Pow(turns.Average(Math.Sin), 2));
        }

        /// <summary>Vuruşlar, düzenleri (0 ile 1 arası) ve vuruşun kaça bölündüğü; noktalı ritme kanan tempoyu girişlere bakarak düzeltir.</summary>
        public static (double[] Beats, double Steady, int Parts) FindBeats(double[] strength, double length, double[] starts)
        {
            var heard = SpeedCurve(strength);
            var held = HoldSpeed(heard);
            double usual = Numbers.Median(held), mean = strength.Average() + 1e-9;
            var best = (Worth: double.NegativeInfinity, Beats: new double[0], Steady: 0.0, Parts: 4);
            foreach (var (curve, turn) in new[] { (held, 1.0), (heard, 1), (held, 3 / 4.0), (held, 4 / 3.0), (held, 2 / 3.0), (held, 3 / 2.0) })
            {
                if (turn != 1 && !(usual * turn > 60 && usual * turn < 190)) continue;
                var (beats, steady) = Follow(strength, length, curve.Select(speed => speed * turn).ToArray());
                double three = FitOf(beats, starts, 3), four = FitOf(beats, starts, 4);
                var worth = beats.Length == 0 ? 0 : beats.Average(at => Around(strength, at)) / mean * (0.5 + Math.Max(three, four));
                if (worth > 1.15 * best.Worth) best = (worth, beats, steady, three > four + 0.2 ? 3 : 4);
            }
            return (best.Beats, best.Steady, best.Parts);
        }

        /// <summary>Eğrinin, verilen saniyenin hemen çevresindeki en yüksek değeri.</summary>
        static double Around(double[] line, double at) => Math.Max(0, Numbers.Top(line, (int)(at / Sec) - 4, (int)(at / Sec) + 5));

        static (double[] Beats, double Steady) Follow(double[] strength, double length, double[] curve)
        {
            var paces = curve.Select(speed => Numbers.Near((double)Voice.Rate / Voice.Hop * 60 / speed)).ToArray();
            var found = strength.Any(value => value > 0) ? Beats.Track(strength, paces, Tightness) : new List<int>();
            if (found.Count < 9) return (new double[0], 0);
            var times = found.Select(frame => frame * Sec).ToArray();
            var smooth = times.Select((_, i) => BendAt(times, i)).ToArray();
            var gaps = Numbers.Gaps(smooth).ToArray();
            double first = gaps.Take(3).Average(), last = gaps.Skip(gaps.Length - 3).Average();
            var whole = Numbers.Steps(smooth[0] - first, 0, -first).Reverse().Concat(smooth).Concat(Numbers.Steps(smooth[smooth.Length - 1] + last, length, last)).ToArray();
            double on = smooth.Average(at => Around(strength, at)), off = gaps.Select((gap, i) => Around(strength, smooth[i] + gap / 2)).Average();
            var even = 1 - Math.Min(1, 4 * Numbers.Median(times.Select((at, i) => Math.Abs(at - smooth[i]))) / Numbers.Median(gaps));
            return (whole, Math.Max(0, Math.Min(1, even * (0.4 + 0.6 * Math.Max(0, Math.Min(1, on / (off + 1e-9) - 0.8))))));
        }

        /// <summary>Komşu vuruşlardan geçen eğrinin, sıradaki vuruştaki yeri.</summary>
        static double BendAt(double[] times, int index)
        {
            int from = Math.Max(0, index - 4), to = Math.Min(times.Length - 1, index + 4);
            if (to - from + 1 <= 6) return Beats.LevelAt(times, index);
            var x = new double[5];
            var y = new double[3];
            for (var i = from; i <= to; i++)
                for (int power = 0, at = 1; power < 5; power++, at *= i - index)
                {
                    x[power] += at;
                    if (power < 3) y[power] += at * times[i];
                }
            double Volume(double a, double b, double c, double d, double e, double f, double g, double h, double k) => a * (e * k - f * h) - b * (d * k - f * g) + c * (d * h - e * g);
            return Volume(y[0], x[1], x[2], y[1], x[2], x[3], y[2], x[3], x[4]) / Volume(x[0], x[1], x[2], x[1], x[2], x[3], x[2], x[3], x[4]);
        }

        /// <summary>Kare özelliklerinin her vuruş boyunca ortalaması: [vuruş][özellik].</summary>
        static double[][] PerBeat(double[][] values, double[] beats)
        {
            var frames = values[0].Length;
            var edges = beats.Select(at => Math.Max(0, Math.Min(frames, (int)(at / Sec)))).ToArray();
            return Enumerable.Range(0, Math.Max(0, edges.Length - 1)).Select(i => values.Select(row =>
            {
                if (edges[i] >= frames) return 0;
                double sum = 0;
                var stop = Math.Max(edges[i] + 1, edges[i + 1]);
                for (var frame = edges[i]; frame < stop; frame++) sum += row[frame];
                return sum / (stop - edges[i]);
            }).ToArray()).ToArray();
        }

        /// <summary>Ölçü kaç vuruş ve hangi vuruşla başlıyor: akorun ve basın değiştiği vuruşlar kazanır.</summary>
        public static (int Size, int First) FindBars(double[] beats, double[][] chords, double[] low)
        {
            var rows = PerBeat(chords, beats).Select(row =>
            {
                var size = Math.Sqrt(row.Sum(value => value * value)) + 1e-9;
                return row.Select(value => value / size).ToArray();
            }).ToArray();
            double[] Even(double[] line)
            {
                double mean = line.Average(), spread = Numbers.Spread(line) + 1e-9;
                return line.Select(value => (value - mean) / spread).ToArray();
            }
            var change = Even(rows.Select((row, i) => i == 0 ? 0 : 1 - row.Zip(rows[i - 1], (a, b) => a * b).Sum()).ToArray());
            var thump = Even(beats.Take(beats.Length - 1).Select(at => Around(low, at)).ToArray());
            var cue = change.Select((value, i) => value + 0.5 * thump[i]).ToArray();
            return Numbers.Best(new[] { 4, 3 }.SelectMany(size => Enumerable.Range(0, size).Select(first => (size, first))), choice =>
            {
                var on = cue.Where((_, i) => i % choice.size == choice.first).ToArray();
                var off = cue.Where((_, i) => i % choice.size != choice.first).ToArray();
                return (on.Average() - off.Average()) * Math.Sqrt(on.Length) * (choice.size == 4 ? 1.1 : 1);
            });
        }

        /// <summary>Her kaynağın ne sıklıkta çaldığı ve melodisinin ne kadar tiz olduğu: [özellik][kare].</summary>
        public static double[][] Busyness(IEnumerable<List<Moment>> found, int size)
        {
            var rows = new List<double[]>();
            foreach (var moments in found)
            {
                var line = moments.Where(moment => moment.Melody).ToList();
                if (line.Count < 4) continue;
                var frames = line.Select(moment => Math.Max(0, Math.Min(size - 1, (int)(moment.Start / Sec)))).ToArray();
                var pitches = line.Select(moment => (double)moment.Pitch).ToArray();
                var often = new double[size];
                foreach (var frame in frames) often[frame]++;
                rows.Add(Curves.Smooth(often, 0.6 / Sec));
                rows.Add(Curves.Smooth(Enumerable.Range(0, size).Select(frame => Curves.Between(frames, pitches, frame)).ToArray(), 0.6 / Sec));
            }
            return rows.Count > 0 ? rows.ToArray() : new[] { new double[size] };
        }

        /// <summary>Ölçülerin birbirine benzerliğinden bölüm değişimlerini bulur, benzer bölümlere aynı harfi verir.</summary>
        /// <param name="features">Özellikler, ağırlıkları ve satırların aralarındaki farkın korunup korunmayacağı.</param>
        public static List<(double Start, string Kind)> FindSections(double[] beats, int size, int first, params (double[][] Values, double Weight, bool Even)[] features)
        {
            var bars = Numbers.Steps(first, beats.Length - size / 2, size).Select(at => beats[(int)at]).ToArray();
            if (bars.Length < 9) return new List<(double, string)> { (0, "A") };
            var count = bars.Length - 1;
            var table = Enumerable.Range(0, count).Select(_ => new List<double>()).ToArray();
            foreach (var (values, weight, even) in features)
            {
                var rows = PerBeat(values, bars);
                var width = values.Length;
                var centred = Enumerable.Range(0, width).Select(column =>
                {
                    var mean = rows.Average(row => row[column]);
                    return rows.Select(row => row[column] - mean).ToArray();
                }).ToArray();
                var whole = Numbers.Spread(centred.SelectMany(column => column).ToArray());
                foreach (var column in centred)
                {
                    var spread = (even ? whole : Numbers.Spread(column)) + 1e-9;
                    for (var i = 0; i < count; i++) table[i].Add(weight * column[i] / spread / Math.Sqrt(width));
                }
            }
            double Apart(IReadOnlyList<double> a, IReadOnlyList<double> b) => a.Zip(b, (x, y) => (x - y) * (x - y)).Sum();
            var apart = table.Select(row => table.Select(other => Apart(row, other)).ToArray()).ToArray();
            var usual = Numbers.Median(apart.SelectMany(row => row));
            var alike = apart.Select(row => row.Select(value => Math.Exp(-value / (usual + 1e-9))).ToArray()).ToArray();
            double Mean(int a, int b, int reach) => Enumerable.Range(a, reach).Average(i => Enumerable.Range(b, reach).Average(k => alike[i][k]));

            var news = new double[count];
            for (var at = 2; at < count - 1; at++)
            {
                var reach = Math.Min(4, Math.Min(at, count - at));
                news[at] = Mean(at - reach, at - reach, reach) / 2 + Mean(at, at, reach) / 2 - Mean(at - reach, at, reach);
            }
            var limit = Math.Max(0.12, news.Average() + 0.5 * Numbers.Spread(news));
            var cuts = new List<int> { 0 };
            foreach (var at in Enumerable.Range(0, count).OrderByDescending(i => news[i]))
                if (news[at] > limit && cuts.All(cut => Math.Abs(at - cut) >= 4) && count - at >= 3) cuts.Add(at);
            cuts.Sort();
            var means = new List<double[]>();
            return cuts.Select((cut, i) =>
            {
                var stop = i + 1 < cuts.Count ? cuts[i + 1] : count;
                var mean = Enumerable.Range(0, table[0].Count).Select(column => Enumerable.Range(cut, stop - cut).Average(row => table[row][column])).ToArray();
                var kind = means.Count == 0 ? 0 : Numbers.Best(Enumerable.Range(0, means.Count), k => -Apart(mean, means[k]));
                if (means.Count == 0 || !(Apart(mean, means[kind]) < 0.3 * usual))
                {
                    kind = means.Count;
                    means.Add(mean);
                }
                return (cut == 0 ? 0 : bars[cut], ((char)('A' + Math.Min(kind, 25))).ToString());
            }).ToList();
        }
    }
}
