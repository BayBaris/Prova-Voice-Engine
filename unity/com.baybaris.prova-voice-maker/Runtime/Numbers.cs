using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Making
{
    /// <summary>Ölçümlerin ortak hesapları.</summary>
    static class Numbers
    {
        public static double Round3(double value) => Math.Round(value, 3);

        public static int Near(double value) => (int)Math.Round(value);

        public static double Median(IEnumerable<double> values) => Percentile(values, 50);

        /// <summary>Sıralı değerlerin yüzde kaçıncısı; iki değerin arasına düşerse aradan oranlanır.</summary>
        public static double Percentile(IEnumerable<double> values, double percent) => PercentileIn(values.ToArray(), percent);

        /// <summary>Percentile'ın kopya almayan hâli; verilen diziyi karıştırır.</summary>
        public static double PercentileIn(double[] own, double percent)
        {
            var place = percent / 100 * (own.Length - 1);
            var low = (int)place;
            var value = Select(own, low);
            if (low + 1 == own.Length) return value;
            var next = double.PositiveInfinity;
            for (var i = low + 1; i < own.Length; i++) next = Math.Min(next, own[i]);
            return value + (next - value) * (place - low);
        }

        /// <summary>Sıralansa verilen yere gelecek değer; diziyi, küçükler solda kalacak biçimde karıştırır.</summary>
        static double Select(double[] values, int place)
        {
            int from = 0, to = values.Length - 1;
            while (from < to)
            {
                double middle = values[from + (to - from) / 2];
                int left = from, right = to;
                while (left <= right)
                {
                    while (values[left] < middle) left++;
                    while (values[right] > middle) right--;
                    if (left > right) break;
                    (values[left], values[right]) = (values[right], values[left]);
                    left++;
                    right--;
                }
                if (place <= right) to = right;
                else if (place >= left) from = left;
                else break;
            }
            return values[place];
        }

        public static double WeightedMedian(double[] values, double[] weights)
        {
            var order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
            double half = weights.Sum() / 2, sum = 0;
            foreach (var i in order)
            {
                sum += weights[i];
                if (sum >= half) return values[i];
            }
            return values[order[order.Length - 1]];
        }

        /// <summary>Puanı en yüksek olan; eşitlikte ilk gelen.</summary>
        public static T Best<T>(IEnumerable<T> choices, Func<T, double> score)
        {
            T best = default;
            var top = double.NegativeInfinity;
            var any = false;
            foreach (var choice in choices)
            {
                var value = score(choice);
                if (any && !(value > top)) continue;
                (best, top, any) = (choice, value, true);
            }
            return best;
        }

        /// <summary>Baştan sona eşit adımlar; son dâhil değildir.</summary>
        public static IEnumerable<double> Steps(double from, double to, double step)
        {
            var count = (int)Math.Ceiling((to - from) / step);
            for (var i = 0; i < count; i++) yield return from + i * step;
        }

        public static IEnumerable<double> Gaps(IReadOnlyList<double> values)
        {
            for (var i = 1; i < values.Count; i++) yield return values[i] - values[i - 1];
        }

        public static double Nearest(double[] sorted, double at)
        {
            var place = Array.BinarySearch(sorted, at);
            if (place >= 0) return sorted[place];
            place = ~place;
            if (place == 0) return sorted[0];
            if (place == sorted.Length) return sorted[place - 1];
            return at - sorted[place - 1] <= sorted[place] - at ? sorted[place - 1] : sorted[place];
        }

        /// <summary>Değerin sıralı dizide gireceği yer; after ise eşitlerinin ardı.</summary>
        public static int Place(IReadOnlyList<double> sorted, double at, bool after = false)
        {
            int low = 0, high = sorted.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (sorted[middle] < at || after && sorted[middle] == at) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        /// <summary>Değerlerin ortalamadan ne kadar saptığı.</summary>
        public static double Spread(double[] values)
        {
            var mean = values.Average();
            return Math.Sqrt(values.Average(value => (value - mean) * (value - mean)));
        }

        public static double Spread(float[] values)
        {
            double sum = 0, off = 0;
            foreach (var value in values) sum += value;
            var mean = sum / values.Length;
            foreach (var value in values) off += (value - mean) * (value - mean);
            return Math.Sqrt(off / values.Length);
        }

        /// <summary>from ile to arasındaki en yüksek değer; sign eksiyse en düşüğün eksilisi.</summary>
        public static double Top(double[] line, int from, int to, int sign = 1)
        {
            var top = double.NegativeInfinity;
            for (var i = Math.Max(0, from); i < Math.Min(line.Length, to); i++) top = Math.Max(top, sign * line[i]);
            return top;
        }

        public static double[] RunningMax(IEnumerable<double> values)
        {
            var top = double.NegativeInfinity;
            return values.Select(value => top = Math.Max(top, value)).ToArray();
        }
    }
}
