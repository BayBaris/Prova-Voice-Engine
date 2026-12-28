using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Sesin rengi: hangi notaların duyulduğu ve tınının biçimi.</summary>
    static class Harmony
    {
        const int Hop = 256, PerOctave = 36, Octaves = 7, Kinds = 12, Blur = 43;
        static readonly double[] steps = { 0.4, 0.2, 0.1, 0.05 };

        /// <summary>On iki notanın her karedeki payı, vuruş aranan karelere taşınmış: [nota][kare].</summary>
        public static double[][] Chords(float[] sound, int frames, CancellationToken cancel)
        {
            var low = 440 * Math.Pow(2, (24 - 69) / 12.0 + TuningOf(sound) / PerOctave);
            var seen = ConstantQ.Hear(sound, Hop, low, Octaves * PerOctave, PerOctave, 0, cancel);
            var count = seen[0].Length;
            var chords = Enumerable.Range(0, Kinds).Select(_ => new double[count]).ToArray();
            for (var bin = 0; bin < seen.Length; bin++)
                for (var i = 0; i < count; i++) chords[(bin + 1) / 3 % Kinds][i] += seen[bin][i];
            for (var i = 0; i < count; i++)
            {
                var whole = chords.Sum(row => row[i]);
                foreach (var row in chords) row[i] = whole > 0 ? steps.Count(step => row[i] / whole > step) / 4.0 : 0;
            }
            var window = Fourier.Hann(Blur - 1);
            var sum = window.Sum();
            chords = chords.Select(row => row.Select((_, i) =>
            {
                double mean = 0;
                for (var k = Math.Max(0, Blur / 2 - i); k < Math.Min(window.Length, count - i + Blur / 2); k++) mean += window[k] * row[i + k - Blur / 2];
                return mean / sum;
            }).ToArray()).ToArray();
            for (var i = 0; i < count; i++)
            {
                var size = Math.Sqrt(chords.Sum(row => row[i] * row[i]));
                if (size > 0) foreach (var row in chords) row[i] /= size;
            }
            return chords.Select(row => Enumerable.Range(0, frames).Select(frame => Curves.Between(row, (double)frame * Voice.Hop / Hop)).ToArray()).ToArray();
        }

        /// <summary>Çalgıların akordu, en yakın perde basamağından ne kadar sapıyor; -0,5 ile 0,5 basamak arası.</summary>
        static double TuningOf(float[] sound)
        {
            const int size = 2048;
            var peaks = new List<(double Tone, double Power)>();
            Mel.Walk(sound, size, size / 4, (frame, real, imaginary) =>
            {
                var line = new double[size / 2 + 1];
                for (var bin = 0; bin < line.Length; bin++) line[bin] = Math.Sqrt(real[bin] * real[bin] + imaginary[bin] * imaginary[bin]);
                var least = 0.1 * line.Max();
                var found = new List<(double, double)>();
                for (var bin = 1; bin < line.Length - 1; bin++)
                {
                    var tone = (double)bin * Voice.Rate / size;
                    if (tone < 150 || tone >= 4000 || !(line[bin] > least) || !(line[bin] > line[bin - 1]) || !(line[bin] >= line[bin + 1])) continue;
                    double bend = line[bin + 1] + line[bin - 1] - 2 * line[bin], slope = (line[bin + 1] - line[bin - 1]) / 2;
                    var shift = Math.Abs(slope) >= Math.Abs(bend) ? 0 : -slope / bend;
                    found.Add(((bin + shift) * Voice.Rate / size, line[bin] + 0.5 * slope * shift));
                }
                lock (peaks) peaks.AddRange(found);
            });
            if (peaks.Count == 0) return 0;
            var usual = Numbers.Median(peaks.Select(peak => peak.Power));
            var counts = new int[100];
            foreach (var (tone, power) in peaks)
            {
                if (power < usual) continue;
                var place = PerOctave * Math.Log(tone / 27.5, 2);
                place -= Math.Floor(place);
                counts[(int)Math.Min(99, Math.Floor((place >= 0.5 ? place - 1 : place) * 100 + 50))]++;
            }
            return Array.IndexOf(counts, counts.Max()) / 100.0 - 0.5;
        }

        /// <summary>Tınının, bantların desibelinden çıkan ilk on üç katsayısı: [katsayı][kare].</summary>
        public static double[][] Colour(float[] sound)
        {
            const int bands = 128, kept = 13;
            var mel = Mel.Bands(sound, Voice.Rate, 2048, Voice.Hop, bands, 0, Voice.Rate / 2.0);
            var floor = Mel.ToDecibels(mel) - 80;
            return Enumerable.Range(0, kept).Select(k =>
            {
                var made = new double[mel[0].Length];
                for (var band = 0; band < bands; band++)
                {
                    var weight = Math.Sqrt((k == 0 ? 1.0 : 2.0) / bands) * Math.Cos(Math.PI * k * (2 * band + 1) / (2 * bands));
                    for (var i = 0; i < made.Length; i++) made[i] += weight * Math.Max(mel[band][i], floor);
                }
                return made;
            }).ToArray();
        }
    }
}
