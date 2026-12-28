using System;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Sesin, kulağın duyduğu aralıklara bölünmüş gücü.</summary>
    static class Mel
    {
        const double Linear = 200.0 / 3, Bend = 1000, BendMel = Bend / Linear;
        static readonly double Growth = Math.Log(6.4) / 27;

        /// <summary>Her bant için kare kare güç: [bant][kare].</summary>
        public static float[][] Bands(float[] sound, int rate, int size, int hop, int bands, double low, double high)
        {
            var frames = sound.Length / hop + 1;
            var (weights, first) = Filters(rate, size, bands, low, high);
            var window = Fourier.Hann(size);
            var fourier = new Fourier(size);
            var made = new float[bands][];
            for (var band = 0; band < bands; band++) made[band] = new float[frames];
            Parallel.For(0, frames, () => (new double[size], new double[size]), (frame, _, room) =>
            {
                var (real, imaginary) = room;
                var start = frame * hop - size / 2;
                for (var i = 0; i < size; i++)
                {
                    var at = start + i;
                    real[i] = at >= 0 && at < sound.Length ? sound[at] * window[i] : 0;
                    imaginary[i] = 0;
                }
                fourier.Run(real, imaginary);
                for (var band = 0; band < bands; band++)
                {
                    double sum = 0;
                    var row = weights[band];
                    for (var i = 0; i < row.Length; i++)
                    {
                        var bin = first[band] + i;
                        sum += row[i] * (real[bin] * real[bin] + imaginary[bin] * imaginary[bin]);
                    }
                    made[band][frame] = (float)sum;
                }
                return room;
            }, _ => { });
            return made;
        }

        static (double[][], int[]) Filters(int rate, int size, int bands, double low, double high)
        {
            var edges = new double[bands + 2];
            for (var i = 0; i < edges.Length; i++) edges[i] = ToHertz(ToMel(low) + (ToMel(high) - ToMel(low)) * i / (bands + 1));
            var weights = new double[bands][];
            var first = new int[bands];
            for (var band = 0; band < bands; band++)
            {
                double from = edges[band], top = edges[band + 1], to = edges[band + 2], unit = (double)rate / size;
                first[band] = Math.Max(0, (int)Math.Ceiling(from / unit));
                var last = Math.Min(size / 2, (int)Math.Floor(to / unit));
                weights[band] = new double[Math.Max(0, last - first[band] + 1)];
                for (var i = 0; i < weights[band].Length; i++)
                {
                    var hertz = (first[band] + i) * unit;
                    weights[band][i] = Math.Max(0, Math.Min((hertz - from) / (top - from), (to - hertz) / (to - top))) * 2 / (to - from);
                }
            }
            return (weights, first);
        }

        static double ToMel(double hertz) => hertz < Bend ? hertz / Linear : BendMel + Math.Log(hertz / Bend) / Growth;

        static double ToHertz(double mel) => mel < BendMel ? mel * Linear : Bend * Math.Exp(Growth * (mel - BendMel));
    }
}
