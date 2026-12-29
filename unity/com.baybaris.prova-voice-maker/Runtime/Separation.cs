using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Şarkıdan tek bir sesi (vokal, davul ya da bas) ayırır.</summary>
    sealed class Separation
    {
        public const int Rate = 44100;
        const int Piece = 343980, Stride = Piece * 3 / 4, Slack = Rate / 2;
        const int Size = 4096, Hop = Size / 4, Bins = Size / 2, Frames = (Piece + Hop - 1) / Hop, Edge = Hop / 2 * 3;

        static readonly double[] window = Fourier.Hann(Size);
        static readonly Fourier fourier = new Fourier(Size);

        readonly IModels models;

        public Separation(IModels models) => this.models = models;

        /// <param name="sides">Sol ve sağ kanal, 44100 Hz.</param>
        /// <param name="offset">Modelin sesi hangi kaymayla dinleyeceği, 0 ile 22050 örnek arası.</param>
        public float[][] Take(string model, float[][] sides, int offset, Action<float> progress, CancellationToken cancel)
        {
            int length = sides[0].Length, whole = length + Slack - offset;
            var (mean, spread) = Level(sides);
            var made = new[] { new float[length], new float[length] };
            var weights = new float[length];
            for (var start = 0; start < whole; start += Stride)
            {
                cancel.ThrowIfCancellationRequested();
                var size = Math.Min(Piece, whole - start);
                // Son parça kısa kalınca model yine tam boy dinler; parça ortaya gelir, iki yanı şarkının devamıyla dolar.
                var margin = (Piece - size) / 2;
                var first = offset + start - margin - Slack;
                var heard = Hear(model, sides, first, mean, spread);
                for (var i = 0; i < size; i++)
                {
                    var at = offset + start + i - Slack;
                    if (at < 0 || at >= length) continue;
                    var weight = Math.Min(i + 1, Piece - i) / (Piece / 2f);
                    weights[at] += weight;
                    for (var side = 0; side < 2; side++) made[side][at] += weight * heard[side][margin + i];
                }
                progress?.Invoke(Math.Min(1, (float)(start + Stride) / whole));
            }
            for (var side = 0; side < 2; side++)
                for (var i = 0; i < length; i++) made[side][i] = made[side][i] / weights[i] * spread + mean;
            return made;
        }

        static (float Mean, float Spread) Level(float[][] sides)
        {
            double count = sides.Sum(side => (double)side.Length), mean = sides.Sum(Total) / count;
            var spread = Math.Sqrt(sides.Sum(Away) / (count - 1));

            double Total(float[] side)
            {
                double sum = 0;
                foreach (var value in side) sum += value;
                return sum;
            }

            double Away(float[] side)
            {
                double sum = 0;
                foreach (var value in side) sum += (value - mean) * (value - mean);
                return sum;
            }

            return ((float)mean, (float)(spread + 1e-8));
        }

        float[][] Hear(string model, float[][] sides, int first, float mean, float spread)
        {
            var mix = new float[2 * Piece];
            for (var side = 0; side < 2; side++)
                for (var i = Math.Max(0, -first); i < Math.Min(Piece, sides[side].Length - first); i++) mix[side * Piece + i] = (sides[side][first + i] - mean) / spread;
            var spectrum = new float[4 * Bins * Frames];
            Parallel.For(0, 2, side => ToSpectrum(mix, side, spectrum));
            var output = models.Run(model, ("mix", mix, new[] { 1, 2, Piece }), ("mag", spectrum, new[] { 1, 4, Bins, Frames }));
            var made = new float[2][];
            Parallel.For(0, 2, side =>
            {
                made[side] = FromSpectrum(output[0], side);
                for (var i = 0; i < Piece; i++) made[side][i] += output[1][side * Piece + i];
            });
            return made;
        }

        /// <summary>Kenarlar ayna gibi katlanarak uzar.</summary>
        static double Mirrored(float[] mix, int side, int at)
        {
            // İki katlama art arda gelir: önce sesin boyu tamamlanır, sonra pencerenin yarısı eklenir.
            const int full = Frames * Hop + 2 * Edge;
            if (at < 0) at = -at;
            if (at >= full) at = 2 * (full - 1) - at;
            at -= Edge;
            if (at < 0) at = -at;
            if (at >= Piece) at = 2 * (Piece - 1) - at;
            return mix[side * Piece + at];
        }

        static void ToSpectrum(float[] mix, int side, float[] spectrum)
        {
            var scale = 1 / Math.Sqrt(Size);
            Parallel.For(0, Frames, () => (new double[Size], new double[Size]), (frame, _, room) =>
            {
                var (real, imaginary) = room;
                var start = (frame + 2) * Hop - Size / 2;
                for (var i = 0; i < Size; i++) (real[i], imaginary[i]) = (Mirrored(mix, side, start + i) * window[i], 0);
                fourier.Run(real, imaginary);
                for (var bin = 0; bin < Bins; bin++)
                {
                    spectrum[(2 * side * Bins + bin) * Frames + frame] = (float)(real[bin] * scale);
                    spectrum[((2 * side + 1) * Bins + bin) * Frames + frame] = (float)(imaginary[bin] * scale);
                }
                return room;
            }, _ => { });
        }

        static float[] FromSpectrum(float[] spectrum, int side)
        {
            var scale = 1 / Math.Sqrt(Size);
            var waves = new double[Frames][];
            Parallel.For(0, Frames, frame =>
            {
                double[] real = waves[frame] = new double[Size], imaginary = new double[Size];
                for (var bin = 0; bin < Bins; bin++)
                {
                    double r = spectrum[(2 * side * Bins + bin) * Frames + frame], i = bin == 0 ? 0 : spectrum[((2 * side + 1) * Bins + bin) * Frames + frame];
                    (real[bin], imaginary[bin]) = (r, i);
                    if (bin > 0) (real[Size - bin], imaginary[Size - bin]) = (r, -i);
                }
                fourier.Run(real, imaginary, true);
            });
            var made = new float[Piece];
            // Dönüşümün iki başına eklenen ikişer boş kare de pencere toplamına girer.
            Parallel.For(0, 2 * (Piece / Hop / 2 + 1), block =>
            {
                for (var i = block * Hop; i < Math.Min(Piece, (block + 1) * Hop); i++)
                {
                    var at = i + Edge + Size / 2;
                    double sum = 0, weight = 0;
                    for (var frame = Math.Max(0, (at - Size) / Hop + 1); frame <= Math.Min(Frames + 3, at / Hop); frame++)
                    {
                        var place = at - frame * Hop;
                        weight += window[place] * window[place];
                        if (frame >= 2 && frame < Frames + 2) sum += waves[frame - 2][place] * window[place];
                    }
                    made[i] = (float)(sum * scale / weight);
                }
            });
            return made;
        }
    }
}
