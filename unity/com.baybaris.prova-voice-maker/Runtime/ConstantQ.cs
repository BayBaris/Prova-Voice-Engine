using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Sesin her karede, oktavı eşit bölen perdelerdeki gücü; kalın perde daha uzun dinlenir.</summary>
    static class ConstantQ
    {
        const double Spared = 0.01;

        /// <summary>Oktavın bütün perdeleri için, sesin tayfıyla çarpılacak süzgeçler.</summary>
        sealed class Octave
        {
            public Fourier Fourier;
            public int[] First;
            public double[][] Real, Imaginary;
        }

        /// <param name="sound">Tek kanal, 22050 Hz.</param>
        /// <param name="low">En kalın perdenin frekansı.</param>
        /// <param name="gamma">Kalın perdelerin dinlenme süresini kısaltan pay, Hz.</param>
        /// <returns>[perde][kare]</returns>
        public static float[][] Hear(float[] sound, int hop, double low, int bins, int perOctave, double gamma, CancellationToken cancel)
        {
            var made = new float[bins][];
            var frames = int.MaxValue;
            double rate = Voice.Rate;
            for (var top = bins; top > 0; top -= perOctave)
            {
                cancel.ThrowIfCancellationRequested();
                var bottom = Math.Max(0, top - perOctave);
                var octave = Prepare(Enumerable.Range(bottom, top - bottom).Select(bin => low * Math.Pow(2, (double)bin / perOctave)).ToArray(), rate, perOctave, gamma);
                Listen(sound, hop, octave).CopyTo(made, bottom);
                frames = Math.Min(frames, made[bottom].Length);
                if (bottom == 0 || hop % 2 != 0) continue;
                (hop, rate) = (hop / 2, rate / 2);
                sound = Resampling.Halve(sound);
                for (var i = 0; i < sound.Length; i++) sound[i] *= (float)Math.Sqrt(2);
            }
            return made.Select(row => row.Length > frames ? row.Take(frames).ToArray() : row).ToArray();
        }

        static Octave Prepare(double[] tones, double rate, int perOctave, double gamma)
        {
            double step = Math.Pow(2, 2.0 / perOctave), width = (step - 1) / (step + 1);
            double LengthOf(double tone, double at) => at / width / (tone + gamma / width);
            var size = 1;
            while (size < tones.Max(tone => LengthOf(tone, rate))) size *= 2;
            var fourier = new Fourier(size);
            var octave = new Octave { Fourier = fourier, First = new int[tones.Length], Real = new double[tones.Length][], Imaginary = new double[tones.Length][] };
            for (var row = 0; row < tones.Length; row++)
            {
                var length = LengthOf(tones[row], rate);
                int start = (int)Math.Floor(-length / 2), count = (int)Math.Floor(length / 2) - start, margin = (size - count) / 2;
                var window = Fourier.Hann(count);
                // Ses yarıya indirildikçe kaybolan güç geri verilir; uzunluğun etkisi ilk hıza göre silinir.
                var scale = length / size / window.Sum() * Math.Sqrt(Voice.Rate / rate) / Math.Sqrt(LengthOf(tones[row], Voice.Rate));
                double[] real = new double[size], imaginary = new double[size];
                for (var i = 0; i < count; i++)
                {
                    var angle = 2 * Math.PI * tones[row] / rate * (start + i);
                    (real[margin + i], imaginary[margin + i]) = (window[i] * Math.Cos(angle) * scale, window[i] * Math.Sin(angle) * scale);
                }
                fourier.Run(real, imaginary);
                var sizes = Enumerable.Range(0, size / 2 + 1).Select(bin => Math.Sqrt(real[bin] * real[bin] + imaginary[bin] * imaginary[bin])).ToArray();
                var least = LeastKept(sizes);
                int first = Array.FindIndex(sizes, value => value >= least), last = Array.FindLastIndex(sizes, value => value >= least);
                double[] Keep(double[] values) => Enumerable.Range(first, last - first + 1).Select(bin => sizes[bin] >= least ? values[bin] : 0).ToArray();
                (octave.First[row], octave.Real[row], octave.Imaginary[row]) = (first, Keep(real), Keep(imaginary));
            }
            return octave;
        }

        /// <summary>Toplamın yüzde birini tutan en küçük değerler atılınca kalan en küçük değer.</summary>
        static double LeastKept(double[] sizes)
        {
            var sorted = sizes.OrderBy(value => value).ToArray();
            double whole = sizes.Sum(), sum = 0;
            return sorted.First(value => (sum += value / whole) >= Spared);
        }

        static float[][] Listen(float[] sound, int hop, Octave octave)
        {
            int size = octave.Fourier.Size, frames = sound.Length / hop + 1;
            var made = octave.First.Select(_ => new float[frames]).ToArray();
            Parallel.For(0, frames, () => (new double[size], new double[size]), (frame, _, room) =>
            {
                var (real, imaginary) = room;
                Array.Clear(real, 0, size);
                Array.Clear(imaginary, 0, size);
                var start = frame * hop - size / 2;
                for (var i = Math.Max(0, -start); i < Math.Min(size, sound.Length - start); i++) real[i] = sound[start + i];
                octave.Fourier.Run(real, imaginary);
                for (var row = 0; row < made.Length; row++)
                {
                    double[] re = octave.Real[row], im = octave.Imaginary[row];
                    double x = 0, y = 0;
                    for (int i = 0, bin = octave.First[row]; i < re.Length; i++, bin++)
                    {
                        x += re[i] * real[bin] - im[i] * imaginary[bin];
                        y += re[i] * imaginary[bin] + im[i] * real[bin];
                    }
                    made[row][frame] = (float)Math.Sqrt(x * x + y * y);
                }
                return room;
            }, _ => { });
            return made;
        }
    }
}
