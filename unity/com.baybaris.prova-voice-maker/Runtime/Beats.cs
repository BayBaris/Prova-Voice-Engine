using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Davuldan vuruşları bulur ve sözleri onlara oturtur.</summary>
    static class Beats
    {
        const double Usual = 118, Tightness = 250, Between = 0.45;

        /// <summary>Şarkının baştan sona vuruşları; davulun sustuğu baş ve son aynı tempoyla doldurulur.</summary>
        public static List<double> Find(float[] drums)
        {
            var strength = Strength(drums);
            var found = strength.Any(value => value > 0) ? Track(strength, Enumerable.Repeat(PaceOf(strength), strength.Length).ToArray(), Tightness) : new List<int>();
            if (found.Count < 9) throw new FormatException("Şarkıda düzenli bir vuruş duyulmuyor.");
            var times = found.Select(frame => frame * Voice.Sec).ToArray();
            var smooth = times.Select((_, i) => LevelAt(times, i)).ToList();
            double pace = Numbers.Median(Numbers.Gaps(smooth)), end = (double)drums.Length / Voice.Rate;
            var before = Numbers.Steps(smooth[0] - pace, 0, -pace).Reverse();
            var after = Numbers.Steps(smooth[smooth.Count - 1] + pace, end, pace);
            return before.Concat(smooth).Concat(after).Select(Numbers.Round3).ToList();
        }

        /// <summary>Komşu vuruşlardan geçen doğrunun, sıradaki vuruştaki yeri.</summary>
        public static double LevelAt(double[] times, int index)
        {
            int from = Math.Max(0, index - 4), to = Math.Min(times.Length - 1, index + 4), count = to - from + 1;
            double x = 0, y = 0, xx = 0, xy = 0;
            for (var i = from; i <= to; i++)
            {
                double at = i - index;
                x += at;
                y += times[i];
                xx += at * at;
                xy += at * times[i];
            }
            return (y * xx - x * xy) / (count * xx - x * x);
        }

        /// <summary>Her karede bantların güç artışının ortancası, istenirse ortalaması.</summary>
        public static double[] Strength(float[] sound, int bands = 128, double high = Voice.Rate / 2.0, bool mean = false)
        {
            const int size = 2048, late = 1 + size / (2 * Voice.Hop);
            var mel = Mel.Bands(sound, Voice.Rate, size, Voice.Hop, bands, 0, high);
            var top = Mel.ToDecibels(mel);
            var made = new double[mel[0].Length];
            Parallel.For(late, made.Length, frame =>
            {
                var at = frame - late;
                var rises = new float[bands];
                for (var band = 0; band < bands; band++) rises[band] = Math.Max(0, Math.Max(mel[band][at + 1], top - 80) - Math.Max(mel[band][at], top - 80));
                if (mean)
                {
                    made[frame] = rises.Average();
                    return;
                }
                Array.Sort(rises);
                made[frame] = (rises[bands / 2 - 1] + rises[bands / 2]) / 2;
            });
            return made;
        }

        /// <summary>Bir vuruşun kaç kare sürdüğü.</summary>
        static int PaceOf(double[] strength)
        {
            const int size = 8 * Voice.Rate / Voice.Hop;
            var count = strength.Length;
            var sums = new double[size];
            WalkEchoes(strength, size, 1, () => new double[size], (_, echo, own) =>
            {
                for (var i = 0; i < size; i++) own[i] += echo[i];
            }, own => { lock (sums) for (var i = 0; i < size; i++) sums[i] += own[i]; });
            double Tempo(int lag) => 60.0 * Voice.Rate / (Voice.Hop * (double)lag);
            var period = Numbers.Best(Enumerable.Range(1, size - 1).Where(lag => Tempo(lag) < 320), lag => Math.Log(1 + 1e6 * sums[lag] / count) - 0.5 * Math.Pow(Math.Log(Tempo(lag) / Usual, 2), 2));
            return Numbers.Near((double)Voice.Rate / Voice.Hop * 60 / Tempo(period));
        }

        /// <summary>Çevresindeki size kare, kaç kare kaydırılınca kendisine ne kadar benziyor; her step karede bir ölçülür.</summary>
        public static void WalkEchoes<T>(double[] strength, int size, int step, Func<T> open, Action<int, double[], T> hear, Action<T> close)
        {
            var half = size / 2;
            var window = Fourier.Hann(size);
            var fourier = new Fourier(2048);
            var count = strength.Length;
            double Padded(int at) => at < 0 ? strength[0] * (at + half) / half : at >= count ? strength[count - 1] * (count + half - 1 - at) / half : strength[at];
            Parallel.For(0, (count + step - 1) / step, () => (new double[2048], new double[2048], open()), (index, _, room) =>
            {
                var (real, imaginary, own) = room;
                Array.Clear(real, 0, real.Length);
                Array.Clear(imaginary, 0, imaginary.Length);
                for (var i = 0; i < size; i++) real[i] = Padded(index * step - half + i) * window[i];
                fourier.Run(real, imaginary);
                for (var i = 0; i < real.Length; i++) (real[i], imaginary[i]) = (real[i] * real[i] + imaginary[i] * imaginary[i], 0);
                fourier.Run(real, imaginary, true);
                var whole = real[0];
                for (var i = 0; i < size; i++) real[i] = whole > 1e-30 ? real[i] / whole : 0;
                hear(index, real, own);
                return room;
            }, room => close(room.Item3));
        }

        /// <summary>Güçlü yerlerden geçen ve tempodan en az sapan vuruş dizisi.</summary>
        /// <param name="paces">Her karede bir vuruşun kaç kare sürdüğü.</param>
        public static List<int> Track(double[] strength, int[] paces, double tightness)
        {
            var count = strength.Length;
            double mean = strength.Average(), spread = Math.Sqrt(strength.Sum(value => (value - mean) * (value - mean)) / (count - 1));
            var shapes = paces.Distinct().ToDictionary(pace => pace, pace => Enumerable.Range(0, 2 * pace + 1).Select(k => Math.Exp(-0.5 * Math.Pow((k - pace) * 32.0 / pace, 2))).ToArray());
            var score = new double[count];
            for (var i = 0; i < count; i++)
            {
                int reach = paces[i];
                var shape = shapes[reach];
                for (var k = Math.Max(0, i + reach - count + 1); k < Math.Min(i + reach, 2 * reach + 1); k++) score[i] += shape[k] * strength[i + reach - k] / spread;
            }
            var costs = paces.Distinct().ToDictionary(pace => pace, pace => Enumerable.Range(0, 2 * pace + 1).Select(gap => gap == 0 ? 0 : tightness * Math.Pow(Math.Log(gap) - Math.Log(pace), 2)).ToArray());
            var total = new double[count];
            var link = new int[count];
            var floor = 0.01 * score.Max();
            var opening = true;
            for (var i = 0; i < count; i++)
            {
                var top = double.NegativeInfinity;
                int before = -1, pace = paces[i];
                var cost = costs[pace];
                for (var gap = Numbers.Near(pace / 2.0); gap <= 2 * pace && gap <= i; gap++)
                    if (total[i - gap] - cost[gap] > top) (top, before) = (total[i - gap] - cost[gap], i - gap);
                total[i] = before >= 0 ? score[i] + top : score[i];
                opening = opening && score[i] < floor;
                link[i] = opening ? -1 : before;
            }
            var peaks = Enumerable.Range(0, count).Where(i => total[i] > total[Math.Max(0, i - 1)] && total[i] >= total[Math.Min(count - 1, i + 1)]).ToList();
            var enough = Numbers.Median(peaks.Select(i => total[i])) / 2;
            var beats = new List<int>();
            for (var at = peaks.Last(i => total[i] >= enough); at >= 0; at = link[at]) beats.Add(at);
            beats.Reverse();
            var first = Array.FindIndex(score, value => value > 0);
            var last = Array.FindLastIndex(score, value => value > 0);
            return beats.Where(at => at >= first && at <= last).ToList();
        }

        /// <summary>Sözler vuruşu dörde mi, üçlemeyle üçe mi bölüyor; güvenilir kelimelerin oturduğu bölme kazanır.</summary>
        public static int SplitOf(List<List<Word>> lines, List<double> beats)
        {
            var places = new List<double>();
            foreach (var word in lines.SelectMany(line => line).Where(word => word.Trust > 0.2 && word.Start > beats[0] && word.Start < beats[beats.Count - 1]))
            {
                var index = beats.BinarySearch(word.Start);
                if (index < 0) index = ~index - 1;
                places.Add((word.Start - beats[index]) / (beats[index + 1] - beats[index]));
            }
            double Fit(int parts) => Turn(places, parts).Size;
            return Fit(3) > Fit(4) + 0.2 ? 3 : 4;
        }

        /// <summary>Yerlerin çember üstündeki ortalaması: ne kadar toplandıkları ve nerede toplandıkları.</summary>
        static (double Size, double Angle) Turn(List<double> places, double times)
        {
            double x = places.Average(place => Math.Cos(2 * Math.PI * place * times)), y = places.Average(place => Math.Sin(2 * Math.PI * place * times));
            return (Math.Sqrt(x * x + y * y), Math.Atan2(y, x));
        }

        /// <summary>Kelime ve hece başlarını vuruşun en yakın bölmesine oturtur; şarkıcı belirgin biçimde vuruşun dışında ya da iki bölmenin tam ortasında başlıyorsa ona uyar.</summary>
        public static (double Lean, double Step) SetTo(List<List<Word>> lines, List<double> beats, Voice voice, int split)
        {
            var grid = new double[(beats.Count - 1) * split];
            for (var i = 0; i < grid.Length; i++) grid[i] = beats[i / split] + (beats[i / split + 1] - beats[i / split]) * (i % split) / split;
            var step = Numbers.Median(Numbers.Gaps(grid));
            var away = lines.SelectMany(line => line).Select(word => word.Start - Numbers.Nearest(grid, word.Start)).ToList();
            var lean = Turn(away, 1 / step).Angle / 2 / Math.PI * step;
            for (var i = 0; i < grid.Length; i++) grid[i] += lean;

            double Settle(double at)
            {
                var beat = Numbers.Nearest(grid, at);
                var frame = voice.Refine(Numbers.Near(at / Voice.Sec), 7);
                if (voice.Cue[voice.Clip(frame)] > 0.35 && Math.Abs(frame * Voice.Sec - beat) > 0.03) return frame * Voice.Sec;
                // Ortada kalan an, küçük bir farkla öbür bölmeye atlamasın diye olduğu yerde bırakılır.
                return Math.Abs(at - beat) > Between * step ? at : beat;
            }

            var last = -1.0;
            foreach (var line in lines)
            {
                foreach (var word in line)
                {
                    var at = Settle(word.Start);
                    if (at < last + step * 0.6) at = Math.Max(Numbers.Nearest(grid, last + step), last + step * 0.9);
                    word.Letters = Numbers.RunningMax(word.Letters.Select((letter, i) => i == 0 ? at : Settle(letter))).Select(Numbers.Round3).ToArray();
                    (word.Start, last) = (Numbers.Round3(at), at);
                    word.End = Numbers.Round3(Math.Max(word.End, at + step * 0.7));
                }
                Lines.CutOverlaps(line);
            }
            return (lean, step);
        }

        /// <summary>Vuruşlar davulun kalın sesine denk gelmiyorsa yarım vuruş kaydırır.</summary>
        public static List<double> OnKick(float[] drums, int rate, List<double> beats)
        {
            var low = Curves.Pass(Curves.Pass(drums.Select(value => (double)value).ToArray(), rate, 120, 0.541196100146197), rate, 120, 1.306562964876377);
            double Strength(List<double> times) => times.Where(at => at > 0 && (at + 0.1) * rate < low.Length).Average(at =>
            {
                int from = (int)(at * rate), to = (int)((at + 0.07) * rate);
                double sum = 0;
                for (var i = from; i < to; i++) sum += Math.Abs(low[i]);
                return sum / (to - from);
            });
            var halves = Enumerable.Range(0, beats.Count - 1).Select(i => Numbers.Round3((beats[i] + beats[i + 1]) / 2)).ToList();
            return Strength(halves) > Strength(beats) * 1.05 ? halves : beats;
        }
    }
}
