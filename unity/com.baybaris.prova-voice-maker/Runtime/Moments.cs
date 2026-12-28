using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Bir kaynakta aynı anda başlayan seslerin tek basış anı.</summary>
    sealed class Moment
    {
        public string Source;
        public double Start, End, Power, Attack, Trust;
        public int Pitch;
        public bool Melody = true;
    }

    /// <summary>Aynı anda çalınan notaları tek bir basış anında toplar ve melodiyi eşlikten ayırır.</summary>
    static class Moments
    {
        const double Together = 0.04;
        const int Rate = Voice.Rate, Kick = 36, Snare = 50, Hat = 64;

        /// <summary>Notaları basış anlarına çevirir; her anın perdesi, üstte kalan belirgin sestir.</summary>
        public static List<Moment> Gather(List<Heard> notes, string source)
        {
            var groups = new List<List<Heard>>();
            foreach (var note in notes)
                if (groups.Count > 0 && note.Start - groups[groups.Count - 1][0].Start < Together) groups[groups.Count - 1].Add(note);
                else groups.Add(new List<Heard> { note });
            var found = groups.Select(group =>
            {
                var note = Numbers.Best(group, each => each.Power * (1 + 0.05 * (each.Pitch - 60)));
                var strongest = Numbers.Best(group, each => each.Power);
                var start = note.Attack > 0 || !(strongest.Attack > 0) ? note.Start : strongest.Start;
                return new Moment { Source = source, Start = start, End = Math.Max(note.End, start + 0.05), Pitch = note.Pitch, Power = note.Power, Attack = note.Attack };
            }).ToList();
            SetTrust(found);
            MarkMelody(found);
            return found;
        }

        /// <summary>Vurgulu başlayan nota güvenilirdir; vurgusuz başlayana, ancak çevresindeki sesler de yumuşak giriyorsa güvenilir.</summary>
        static void SetTrust(List<Moment> found)
        {
            var starts = found.Select(moment => moment.Start).ToArray();
            double Clear(Moment moment) => Math.Min(1, moment.Attack / 0.8);
            foreach (var moment in found)
            {
                double sum = 0, whole = 0;
                for (int i = Numbers.Place(starts, moment.Start - 4), stop = Numbers.Place(starts, moment.Start + 4, true); i < stop; i++)
                {
                    sum += Clear(found[i]) * (found[i].Power + 1e-6);
                    whole += found[i].Power + 1e-6;
                }
                double soft = 1 - sum / whole, full = Math.Min(1, moment.Power / 0.5);
                moment.Trust = Math.Max(0, Math.Min(1, 0.1 + 0.2 * full + 0.7 * Math.Max(Clear(moment), 0.8 * soft * soft * full)));
            }
        }

        /// <summary>Çevresindeki melodinin belirgin biçimde altında kalan ya da çok zayıf olan anlar eşliktir.</summary>
        static void MarkMelody(List<Moment> found)
        {
            var starts = found.Select(moment => moment.Start).ToArray();
            for (var i = 0; i < found.Count; i++)
            {
                var moment = found[i];
                var from = Numbers.Place(starts, moment.Start - 3);
                var near = found.GetRange(from, Numbers.Place(starts, moment.Start + 3) - from);
                var lowest = near.Min(other => other.Pitch);
                double Weight(Moment other) => other.Power * other.Power * (other.Pitch - lowest + 1);
                var top = near.Sum(other => other.Pitch * Weight(other)) / near.Sum(Weight);
                var held = false;
                for (var k = Numbers.Place(starts, moment.Start - 6); k < i && !held; k++)
                    held = found[k].Melody && found[k].End > moment.Start + 0.2 && found[k].Pitch > moment.Pitch + 7 && found[k].Power > 0.7 * moment.Power;
                moment.Melody = moment.Pitch > top - 11 && !held && moment.Power > 0.3 * Numbers.Percentile(near.Select(other => other.Power), 75);
            }
            var line = found.Where(moment => moment.Melody).ToList();
            for (var i = 0; i + 1 < line.Count; i++) line[i].End = Math.Max(line[i].Start + 0.05, Math.Min(line[i].End, line[i + 1].Start));
        }

        /// <summary>Davuldaki vuruşlar; perde yerine kalın, orta ya da ince ses oluşu yazılır.</summary>
        public static List<Moment> OfDrums(float[] sound, string source)
        {
            if (!sound.Any(value => Math.Abs(value) >= 1e-4f)) return new List<Moment>();
            var (times, clear) = NoteHearing.Strikes(NoteHearing.StrikeCurve(sound));
            const double soft = 0.541196100146197, sharp = 1.306562964876377;
            var plain = sound.Select(value => (double)value).ToArray();
            (double[] Line, double Top) low = default, middle = default, high = default;
            Parallel.Invoke(
                () => low = LevelOf(Curves.Pass(Curves.Pass(plain, Rate, 130, soft), Rate, 130, sharp)),
                () => middle = LevelOf(Middle(plain)),
                () => high = LevelOf(Curves.Pass(Curves.Pass(plain, Rate, 6000, soft, true), Rate, 6000, sharp, true)));
            return times.Select((at, i) =>
            {
                int here = Math.Min((int)(at * Rate) + 60, sound.Length - 1), before = Math.Max(0, (int)((at - 0.05) * Rate));
                double Rise((double[] Line, double Top) level) => Math.Max(0, level.Line[here] - level.Line[before]) / level.Top;
                double deep = Rise(low), body = Rise(middle), power = Math.Max(Math.Max(deep, body), 0.35 * Rise(high));
                var pitch = body > 0.35 ? Snare : deep > 0.3 ? Kick : Hat;
                return new Moment { Source = source, Start = at, End = at + 0.1, Pitch = pitch, Power = Math.Min(1, power), Attack = clear[i], Trust = Math.Min(1, 0.3 + clear[i]), Melody = pitch != Hat && power > 0.3 };
            }).ToList();
        }

        /// <summary>22050 Hz'de 160 ile 3500 Hz arasını geçiren dördüncü dereceden Butterworth süzgeci.</summary>
        static double[] Middle(double[] sound)
        {
            const double scale = 0.01916106885866966;
            sound = Curves.Filter(sound, scale, 2 * scale, scale, -0.6847815221908271, 0.15448430194630672);
            sound = Curves.Filter(sound, 1, 2, 1, -0.848327777773943, 0.5422467749292199);
            sound = Curves.Filter(sound, 1, -2, 1, -1.912162306237714, 0.9144723507662347);
            return Curves.Filter(sound, 1, -2, 1, -1.965693559779849, 0.9677826251034753);
        }

        /// <summary>Her örneğin ardındaki 30 ms'nin ses düzeyi ve şarkıdaki en gür yeri.</summary>
        static (double[] Line, double Top) LevelOf(double[] sound)
        {
            const int size = 660;
            var line = new double[sound.Length];
            double sum = 0;
            for (var i = sound.Length - 1; i >= 0; i--)
            {
                sum += sound[i] * sound[i] - (i + size < sound.Length ? sound[i + size] * sound[i + size] : 0);
                line[i] = Math.Sqrt(Math.Max(0, sum) / size);
            }
            return (line, Numbers.Percentile(line.Where((_, i) => i % 200 == 0), 98) + 1e-9);
        }
    }
}
