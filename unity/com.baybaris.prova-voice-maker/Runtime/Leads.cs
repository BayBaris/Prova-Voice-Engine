using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Making
{
    /// <summary>Her an hangi ses kaynağının önde olduğunu seçer.</summary>
    static class Leads
    {
        const double Switch = 9, Silent = -28;
        static readonly (string Source, double Bias)[] order = { ("vocals", 5), ("other", 3), ("bass", -1), ("drums", -3) };

        /// <summary>Aralık başına önde gelen kaynak; kısa süreli değişimlere uymaz, ardışık aynı kaynakları birleştirir.</summary>
        public static List<MadeSong.Lead> Find(List<(string Source, float[] Sound)> stems, List<Moment> moments, List<double> edges)
        {
            var names = order.Where(each => stems.Any(stem => stem.Source == each.Source)).ToArray();
            var levels = names.Select(each => Loudness(stems.First(stem => stem.Source == each.Source).Sound, edges)).ToArray();
            var count = edges.Count - 1;
            var whole = Enumerable.Range(0, count).Select(i => 10 * Math.Log10(levels.Sum(level => Math.Pow(10, level[i] / 10)))).ToArray();
            var top = Numbers.Percentile(whole, 90);
            var score = names.Select((each, row) =>
            {
                var starts = moments.Where(moment => moment.Source == each.Source && moment.Melody).Select(moment => moment.Start).ToArray();
                if (each.Source == "vocals" && Numbers.Percentile(levels[row].Select((level, i) => level - whole[i]), 90) < -15) return Enumerable.Repeat(-1e3, count).ToArray();
                return levels[row].Select((level, i) => Math.Max(level - Math.Max(whole[i], top - 20), Silent) + each.Bias - (starts.Any(at => at >= edges[i] && at < edges[i + 1]) ? 0 : 8)).ToArray();
            }).ToArray();

            var rows = Enumerable.Range(0, names.Length).ToArray();
            var best = rows.Select(row => score[row][0]).ToArray();
            var back = new List<int[]>();
            for (var i = 1; i < count; i++)
            {
                var old = best;
                double From(int row, int before) => old[before] - (row == before ? 0 : Switch);
                back.Add(rows.Select(row => Numbers.Best(rows, before => From(row, before))).ToArray());
                best = rows.Select(row => From(row, back[back.Count - 1][row]) + score[row][i]).ToArray();
            }
            var path = new int[count];
            path[count - 1] = Numbers.Best(rows, row => best[row]);
            for (var i = count - 1; i > 0; i--) path[i - 1] = back[i - 1][path[i]];

            var leads = new List<MadeSong.Lead>();
            for (var i = 0; i < count; i++)
                if (i > 0 && path[i] == path[i - 1]) leads[leads.Count - 1].End = edges[i + 1];
                else leads.Add(new MadeSong.Lead { Start = edges[i], End = edges[i + 1], Source = names[path[i]].Source });
            return leads;
        }

        /// <summary>Aralıkların kulağa göre ağırlıklı yüksekliği, desibel.</summary>
        static double[] Loudness(float[] sound, List<double> edges)
        {
            const int size = 1024, hop = 512;
            var weights = Enumerable.Range(0, size / 2 + 1).Select(bin => Math.Pow(10, HeardAt(Math.Max(20, (double)bin * Voice.Rate / size)) / 10)).ToArray();
            var line = new double[sound.Length / hop + 1];
            Mel.Walk(sound, size, hop, (frame, real, imaginary) =>
            {
                double sum = 0;
                for (var bin = 0; bin < weights.Length; bin++) sum += weights[bin] * (real[bin] * real[bin] + imaginary[bin] * imaginary[bin]);
                line[frame] = sum;
            });
            var frames = edges.Select(at => Math.Max(0, Math.Min(line.Length - 1, (int)(at * Voice.Rate / hop)))).ToArray();
            return Enumerable.Range(0, frames.Length - 1).Select(i => 10 * Math.Log10(line.Skip(frames[i]).Take(Math.Max(1, frames[i + 1] - frames[i])).Average() + 1e-9)).ToArray();
        }

        /// <summary>Kulağın bu frekansı ne kadar duyduğu (A eğrisi), desibel.</summary>
        static double HeardAt(double hertz)
        {
            var square = hertz * hertz;
            double Part(double edge) => Math.Log10(square + edge * edge);
            return Math.Max(-80, 2 + 20 * (2 * Math.Log10(12194.217) + 2 * Math.Log10(square) - Part(12194.217) - Part(20.598997) - 0.5 * Part(107.65265) - 0.5 * Part(737.86223)));
        }
    }
}
