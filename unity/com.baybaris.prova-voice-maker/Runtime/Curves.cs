using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Zaman içinde değişen bir ölçümün süzgeçleri ve tepeleri.</summary>
    static class Curves
    {
        /// <summary>Çan eğrisiyle yumuşatır; kenarda eğri aynalanır.</summary>
        public static double[] Smooth(double[] line, double spread)
        {
            var reach = (int)(4 * spread + 0.5);
            var weights = Enumerable.Range(-reach, 2 * reach + 1).Select(at => Math.Exp(-0.5 * at * at / (spread * spread))).ToArray();
            var whole = weights.Sum();
            return Average(line, weights.Select(weight => weight / whole).ToArray());
        }

        /// <summary>Her noktanın, komşularıyla ortalaması; size tek sayıdır.</summary>
        public static double[] Even(double[] line, int size) => Average(line, Enumerable.Repeat(1.0 / size, size).ToArray());

        static double[] Average(double[] line, double[] weights)
        {
            var reach = weights.Length / 2;
            var made = new double[line.Length];
            Parallel.For(0, (line.Length + 1023) / 1024, block =>
            {
                for (var i = block * 1024; i < Math.Min(line.Length, (block + 1) * 1024); i++)
                    for (var k = 0; k < weights.Length; k++) made[i] += weights[k] * line[Mirrored(i + k - reach, line.Length)];
            });
            return made;
        }

        static int Mirrored(int at, int count)
        {
            while (at < 0 || at >= count) at = at < 0 ? -1 - at : 2 * count - 1 - at;
            return at;
        }

        /// <summary>Çevredeki size noktanın en yükseği.</summary>
        public static double[] Top(double[] line, int size)
        {
            var reach = size / 2;
            var made = new double[line.Length];
            var open = new LinkedList<int>();
            for (var i = 0; i < line.Length + reach; i++)
            {
                if (i < line.Length)
                {
                    while (open.Count > 0 && line[open.Last.Value] <= line[i]) open.RemoveLast();
                    open.AddLast(i);
                }
                if (i < reach) continue;
                while (open.First.Value < i - 2 * reach) open.RemoveFirst();
                made[i - reach] = line[open.First.Value];
            }
            return made;
        }

        /// <summary>Çevredeki size noktanın ortancası; kenarda son değer sürer.</summary>
        public static double[] Middle(double[] line, int size)
        {
            var reach = size / 2;
            double At(int at) => line[Math.Max(0, Math.Min(line.Length - 1, at))];
            var made = new double[line.Length];
            var sorted = Enumerable.Range(-reach, size).Select(At).ToList();
            sorted.Sort();
            for (var i = 0; i < line.Length; i++)
            {
                made[i] = sorted[reach];
                sorted.RemoveAt(sorted.BinarySearch(At(i - reach)));
                var place = sorted.BinarySearch(At(i + reach + 1));
                sorted.Insert(place < 0 ? ~place : place, At(i + reach + 1));
            }
            return made;
        }

        /// <summary>En az height yüksekliğindeki tepeler; birbirine distance'tan yakın olanların yükseği, çevresinden en az rise kadar çıkanlar kalır.</summary>
        public static List<int> Peaks(double[] line, double height, int distance, double rise = 0)
        {
            var found = new List<int>();
            for (var i = 1; i < line.Length - 1; i++)
            {
                if (!(line[i - 1] < line[i])) continue;
                var ahead = i + 1;
                while (ahead < line.Length - 1 && line[ahead] == line[i]) ahead++;
                if (!(line[ahead] < line[i])) continue;
                if (line[i] >= height) found.Add((i + ahead - 1) / 2);
                i = ahead;
            }
            var kept = found.Select(_ => true).ToArray();
            foreach (var order in Enumerable.Range(0, found.Count).OrderByDescending(order => line[found[order]]))
            {
                if (!kept[order]) continue;
                for (var k = order - 1; k >= 0 && found[order] - found[k] < distance; k--) kept[k] = false;
                for (var k = order + 1; k < found.Count && found[k] - found[order] < distance; k++) kept[k] = false;
            }
            return found.Where((peak, order) => kept[order] && (rise <= 0 || RiseOf(line, peak) >= rise)).ToList();
        }

        static double RiseOf(double[] line, int peak)
        {
            double Lowest(int step)
            {
                var low = line[peak];
                for (var i = peak; i >= 0 && i < line.Length && line[i] <= line[peak]; i += step) low = Math.Min(low, line[i]);
                return low;
            }
            return line[peak] - Math.Max(Lowest(-1), Lowest(1));
        }

        /// <summary>Noktaların arasını doğruyla doldurur; places artan sıradadır.</summary>
        public static double Between(int[] places, double[] values, double at)
        {
            if (at < places[0]) return values[0];
            int low = 0, high = places.Length;
            while (high - low > 1)
            {
                var middle = (low + high) / 2;
                if (places[middle] <= at) low = middle;
                else high = middle;
            }
            return low == places.Length - 1 ? values[low] : values[low] + (values[low + 1] - values[low]) * (at - places[low]) / (places[low + 1] - places[low]);
        }

        /// <summary>Eşit aralıklı değerlerin arasını doğruyla doldurur.</summary>
        public static double Between(IReadOnlyList<double> values, double at)
        {
            if (at <= 0) return values[0];
            var low = (int)at;
            return low >= values.Count - 1 ? values[values.Count - 1] : values[low] + (values[low + 1] - values[low]) * (at - low);
        }

        /// <summary>Verilen frekansın altını, high ise üstünü geçiren dördüncü dereceden Butterworth süzgeci; verilen diziyi değiştirir.</summary>
        public static double[] Pass(double[] sound, int rate, double cut, bool high = false)
        {
            double turn = 2 * Math.PI * cut / rate, side = high ? -1 : 1;
            foreach (var sharpness in new[] { 0.541196100146197, 1.306562964876377 })
            {
                double alpha = Math.Sin(turn) / 2 / sharpness, scale = 1 + alpha, b = (1 - side * Math.Cos(turn)) / 2 / scale;
                Filter(sound, b, 2 * side * b, b, -2 * Math.Cos(turn) / scale, (1 - alpha) / scale);
            }
            return sound;
        }

        /// <summary>İkinci dereceden bir süzgeç katını dizinin üstünde uygular.</summary>
        public static double[] Filter(double[] sound, double b0, double b1, double b2, double a1, double a2)
        {
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (var i = 0; i < sound.Length; i++)
            {
                var x = sound[i];
                var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                (x2, x1, y2, y1) = (x1, x, y1, y);
                sound[i] = y;
            }
            return sound;
        }
    }
}
