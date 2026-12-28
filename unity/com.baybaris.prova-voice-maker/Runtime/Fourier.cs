using System;

namespace ProvaVoice.Making
{
    /// <summary>Uzunluğu ikinin kuvveti olan Fourier dönüşümü.</summary>
    sealed class Fourier
    {
        public readonly int Size;
        readonly double[] cos, sin;
        readonly int[] place;

        public Fourier(int size)
        {
            Size = size;
            (cos, sin, place) = (new double[size / 2], new double[size / 2], new int[size]);
            for (var i = 0; i < size / 2; i++) (cos[i], sin[i]) = (Math.Cos(2 * Math.PI * i / size), Math.Sin(2 * Math.PI * i / size));
            for (int i = 1, turned = 0; i < size; i++)
            {
                var bit = size >> 1;
                for (; (turned & bit) != 0; bit >>= 1) turned ^= bit;
                place[i] = turned ^= bit;
            }
        }

        /// <summary>Dönüşümü yerinde yapar; geri dönüşüm boya bölünmez.</summary>
        public void Run(double[] real, double[] imaginary, bool back = false)
        {
            for (var i = 0; i < Size; i++)
            {
                if (place[i] <= i) continue;
                (real[i], real[place[i]]) = (real[place[i]], real[i]);
                (imaginary[i], imaginary[place[i]]) = (imaginary[place[i]], imaginary[i]);
            }
            for (var half = 1; half < Size; half *= 2)
            {
                var skip = Size / half / 2;
                for (var start = 0; start < Size; start += half * 2)
                    for (var k = 0; k < half; k++)
                    {
                        double wr = cos[k * skip], wi = back ? sin[k * skip] : -sin[k * skip];
                        int a = start + k, b = a + half;
                        double r = real[b] * wr - imaginary[b] * wi, i = real[b] * wi + imaginary[b] * wr;
                        (real[b], imaginary[b]) = (real[a] - r, imaginary[a] - i);
                        real[a] += r;
                        imaginary[a] += i;
                    }
            }
        }

        public static double[] Hann(int size)
        {
            var window = new double[size];
            for (var i = 0; i < size; i++) window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / size);
            return window;
        }
    }
}
