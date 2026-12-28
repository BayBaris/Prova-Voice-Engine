using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Ayrılmış vokalin kendisi, her karedeki gücü ve ani yükselişi.</summary>
    sealed class Voice
    {
        public const int Rate = 22050, Hop = 220;
        public const double Sec = (double)Hop / Rate;

        public readonly float[] Sound;
        public readonly double[] Power, Cue;

        public Voice(float[] sound)
        {
            Sound = sound;
            var log = Mel.Bands(sound, Rate, 1024, Hop, 40, 100, 8000);
            foreach (var band in log)
                for (var i = 0; i < band.Length; i++) band[i] = (float)Math.Log(band[i] + 1e-5f);
            var frames = log[0].Length;
            var level = new double[frames];
            for (var i = 0; i < frames; i++) level[i] = Math.Log(log.Average(band => Math.Exp(band[i])));
            double low = Numbers.Percentile(level, 25), high = Numbers.Percentile(level, 92);
            Power = level.Select(value => Math.Max(0, Math.Min(1, (value - low) / (high - low)))).ToArray();
            var rise = new double[frames];
            for (var i = 0; i + 3 < frames; i++) rise[i + 2] = log.Average(band => (double)Math.Max(0, band[i + 3] - band[i]));
            var smooth = new double[frames];
            for (var i = 0; i < frames; i++) smooth[i] = (rise[Math.Max(0, i - 1)] + rise[i] + rise[Math.Min(frames - 1, i + 1)]) / 3;
            Cue = new double[frames];
            Parallel.For(0, frames, i =>
            {
                double top = 0;
                for (var k = Math.Max(0, i - 150); k < Math.Min(frames, i + 150); k++) top = Math.Max(top, smooth[k]);
                Cue[i] = Power[i] > 0.12 ? Math.Pow(Math.Max(0, Math.Min(1, rise[i] / (top + 1e-6))), 1.3) : 0;
            });
        }

        /// <summary>Verilen karelerin en yüksek yükselişi; kare sesin dışındaysa sayılmaz.</summary>
        public double Top(int from, int to)
        {
            double top = 0;
            for (var i = Math.Max(0, from); i < Math.Min(Cue.Length, to); i++) top = Math.Max(top, Cue[i]);
            return top;
        }

        /// <summary>Verilen anın çevresindeki en belirgin yükseliş.</summary>
        public double Peak(double seconds, int reach)
        {
            var frame = Numbers.Near(seconds / Sec);
            int from = Clip(frame - reach), to = Clip(frame + reach);
            return Top(from, to + 1);
        }

        public int Clip(int frame) => Math.Max(0, Math.Min(Cue.Length - 1, frame));

        /// <summary>Bulunan anı, hemen yanındaki en belirgin ses yükselişine çeker.</summary>
        public int Refine(int frame, int reach = 5)
        {
            var from = Math.Max(0, frame - reach);
            return Numbers.Best(Enumerable.Range(from, Math.Max(1, Math.Min(Cue.Length, frame + reach + 1) - from)), i => Cue[Clip(i)] - 0.05 * Math.Abs(i - frame));
        }

        /// <summary>Kelimenin sesinin söndüğü ya da sıradaki kelimenin başladığı kare.</summary>
        public int SoundEnd(int start, int stop, int limit)
        {
            while (stop < limit && Power[stop] > 0.35) stop++;
            return Math.Max(stop, start + 8);
        }

        /// <summary>Sessizlikten doğan uzun ünlüde harf modeli sesin ortasını yakalar; kelimeyi sesin doğduğu ana geri taşır.</summary>
        public int VoiceStart(int frame, int floor)
        {
            var lowest = Math.Max(floor, frame - Numbers.Near(1 / Sec));
            var begin = frame;
            while (begin > lowest && Power[begin - 1] >= 0.2) begin--;
            if (begin <= lowest || frame - begin < 4) return frame;
            var birth = Numbers.Best(Enumerable.Range(begin, Math.Min(9, Cue.Length - begin)), i => Cue[i]);
            return Cue[birth] > 0.4 ? Math.Min(frame, birth) : frame;
        }

        /// <summary>Şarkı sönerek bitiyorsa şarkıcının artık duyulmadığı an.</summary>
        public double LastHeard()
        {
            var level = Loudness(Rate, Rate / 4).Select(value => 20 * Math.Log10(value + 1e-6)).ToArray();
            var floor = Numbers.Percentile(level, 70) - 24;
            return Array.FindLastIndex(level, value => value > floor) / 4.0;
        }

        public double[] Loudness(int size, int hop) => Loudness(Sound, size, hop);

        /// <summary>Kare kare ortalama ses yüksekliği.</summary>
        public static double[] Loudness(float[] sound, int size, int hop)
        {
            var sums = new double[sound.Length + 1];
            for (var i = 0; i < sound.Length; i++) sums[i + 1] = sums[i] + (double)sound[i] * sound[i];
            var made = new double[sound.Length / hop + 1];
            for (var frame = 0; frame < made.Length; frame++)
            {
                var start = frame * hop - size / 2;
                made[frame] = Math.Sqrt(Math.Max(0, sums[Math.Max(0, Math.Min(sound.Length, start + size))] - sums[Math.Max(0, Math.Min(sound.Length, start))]) / size);
            }
            return made;
        }
    }
}
