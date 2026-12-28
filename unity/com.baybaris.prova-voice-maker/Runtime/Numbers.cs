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
        public static double Percentile(IEnumerable<double> values, double percent)
        {
            var sorted = values.ToArray();
            Array.Sort(sorted);
            var place = percent / 100 * (sorted.Length - 1);
            var low = (int)place;
            return low + 1 < sorted.Length ? sorted[low] + (sorted[low + 1] - sorted[low]) * (place - low) : sorted[low];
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

        public static double[] RunningMax(IEnumerable<double> values)
        {
            var top = double.NegativeInfinity;
            return values.Select(value => top = Math.Max(top, value)).ToArray();
        }
    }
}
