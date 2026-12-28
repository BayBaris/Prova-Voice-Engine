using System;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Sesin örnek sayısını değiştirir.</summary>
    static class Resampling
    {
        /// <summary>Hızı yarıya indirir; duyulan bölgeye dokunmayan dik bir süzgeçle.</summary>
        public static float[] Halve(float[] sound)
        {
            const int reach = 190;
            const double cut = 0.9565 / 4, beta = 12.3;
            var filter = new float[2 * reach + 1];
            for (var i = -reach; i <= reach; i++)
            {
                var wave = i == 0 ? 2 * cut : Math.Sin(2 * Math.PI * cut * i) / (Math.PI * i);
                filter[i + reach] = (float)(wave * Bessel(beta * Math.Sqrt(1 - (double)i * i / reach / reach)) / Bessel(beta));
            }
            return Convolve(sound, (sound.Length + 1) / 2, at => at * 2 - reach, _ => filter);
        }

        /// <summary>Örnek hızını değiştirir; harf modelinin eğitildiği süzgeci kullanır.</summary>
        public static float[] Change(float[] sound, int from, int to)
        {
            if (from == to) return sound;
            var shared = Divisor(from, to);
            (from, to) = (from / shared, to / shared);
            const int zeros = 6;
            var speed = Math.Min(from, to) * 0.99;
            var width = (int)Math.Ceiling(zeros * from / speed);
            var filters = new float[to][];
            for (var phase = 0; phase < to; phase++)
            {
                filters[phase] = new float[2 * width + from];
                for (var i = 0; i < filters[phase].Length; i++)
                {
                    var t = Math.Max(-zeros, Math.Min(zeros, (-(double)phase / to + (double)(i - width) / from) * speed));
                    var window = Math.Pow(Math.Cos(t * Math.PI / zeros / 2), 2);
                    filters[phase][i] = (float)((t == 0 ? 1 : Math.Sin(t * Math.PI) / (t * Math.PI)) * window * speed / from);
                }
            }
            return Convolve(sound, (int)Math.Ceiling((double)to * sound.Length / from), at => at / to * from - width, at => filters[at % to]);
        }

        static float[] Convolve(float[] sound, int length, Func<int, int> startOf, Func<int, float[]> filterOf)
        {
            var made = new float[length];
            Parallel.For(0, (length + 4095) / 4096, block =>
            {
                for (var at = block * 4096; at < Math.Min(length, (block + 1) * 4096); at++)
                {
                    var start = startOf(at);
                    var filter = filterOf(at);
                    double sum = 0;
                    var last = Math.Min(filter.Length, sound.Length - start);
                    for (var i = Math.Max(0, -start); i < last; i++) sum += filter[i] * sound[start + i];
                    made[at] = (float)sum;
                }
            });
            return made;
        }

        static int Divisor(int a, int b) => b == 0 ? a : Divisor(b, a % b);

        static double Bessel(double x)
        {
            double sum = 1, term = 1;
            for (var k = 1; term > sum * 1e-15; k++) sum += term *= x * x / 4 / k / k;
            return sum;
        }
    }
}
