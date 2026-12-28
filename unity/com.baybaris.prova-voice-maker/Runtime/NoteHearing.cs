using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Sesin içinde duyulan tek bir nota.</summary>
    sealed class Heard
    {
        public double Start, End, Power, Attack;
        public int Pitch;
    }

    /// <summary>Bir kaydın içindeki notaları bulur: ne zaman başladıkları, ne kadar sürdükleri ve perdeleri.</summary>
    sealed class NoteHearing
    {
        public const string Model = "pitches";
        const int Rate = Voice.Rate, Hop = 256, Fine = 64, Low = 28, Tones = 71, PerOctave = 36, Bins = 264, Chunk = 1024;
        const double Sec = (double)Hop / Rate, Span = (double)Fine / Rate, Early = 0.009, Renewal = 0.035;

        readonly float[] sound;
        readonly double[] curve, times, clear;
        readonly double[][] power;

        NoteHearing(float[] sound, double[][] power)
        {
            (this.sound, this.power) = (sound, power);
            curve = StrikeCurve(sound);
            (times, clear) = Strikes(curve);
        }

        /// <summary>Kayıttaki bütün notaları, aynı anda çalınanlar dahil, bulur.</summary>
        public static List<Heard> FindNotes(IModels models, float[] sound, Action<float> progress, CancellationToken cancel)
        {
            if (!sound.Any(value => Math.Abs(value) >= 1e-4f)) return new List<Heard>();
            var power = Powers(models, sound, progress, cancel);
            var top = Numbers.Percentile(Enumerable.Range(0, power[0].Length).Select(frame => (double)power.Max(line => line[frame])), 95) + 1e-9;
            var even = new double[Tones][];
            Parallel.For(0, Tones, row => even[row] = Curves.Even(power[row].Select(value => value / top).ToArray(), 3));
            cancel.ThrowIfCancellationRequested();
            return new NoteHearing(sound, even).Find();
        }

        /// <summary>Her perdenin her karedeki gücü; sesin tayfını hazır tını kalıplarına bölüştüren modelden gelir.</summary>
        static float[][] Powers(IModels models, float[] sound, Action<float> progress, CancellationToken cancel)
        {
            var seen = ConstantQ.Hear(sound, Hop, 440 * Math.Pow(2, (Low - 69) / 12.0), Bins, PerOctave, 12, cancel);
            var frames = seen[0].Length;
            var whole = (float)(Numbers.Percentile(Enumerable.Range(0, frames).Select(frame => seen.Sum(row => (double)row[frame])), 95) + 1e-9);
            var made = Enumerable.Range(0, Tones).Select(_ => new float[frames]).ToArray();
            for (var start = 0; start < frames; start += Chunk)
            {
                cancel.ThrowIfCancellationRequested();
                var count = Math.Min(Chunk, frames - start);
                var piece = new float[Bins * Chunk];
                for (var bin = 0; bin < Bins; bin++)
                    for (var i = 0; i < count; i++) piece[bin * Chunk + i] = seen[bin][start + i] / whole;
                var heard = models.Run(Model, ("seen", piece, new[] { Bins, Chunk }))[0];
                for (var tone = 0; tone < Tones; tone++) Array.Copy(heard, tone * Chunk, made[tone], start, count);
                progress?.Invoke((float)(start + count) / frames);
            }
            return made;
        }

        /// <summary>Titreşimden etkilenmeyen, yeni ses girişlerini gösteren eğri; kare aralığı Fine örnek.</summary>
        public static double[] StrikeCurve(float[] sound)
        {
            const int bands = 96, lag = 8;
            var seen = Mel.Bands(sound, Rate, 1024, Fine, bands, 60, 10000, true);
            var every = new double[bands * seen[0].Length];
            for (var band = 0; band < bands; band++) Array.Copy(seen[band], 0, every, band * seen[0].Length, seen[0].Length);
            var whole = Numbers.Percentile(every, 99.5) + 1e-9;
            Parallel.ForEach(seen, band =>
            {
                for (var i = 0; i < band.Length; i++) band[i] = (float)Math.Log(1 + 200 * (band[i] / whole));
            });
            const int block = 4096;
            var rise = new double[seen[0].Length];
            Parallel.For(0, (rise.Length + block - 1) / block, piece =>
            {
                for (var band = 0; band < bands; band++)
                {
                    float[] own = seen[band], under = seen[Math.Max(0, band - 1)], over = seen[Math.Min(bands - 1, band + 1)];
                    for (var i = Math.Max(lag, piece * block); i < Math.Min(own.Length, (piece + 1) * block); i++)
                    {
                        float before = own[i - lag], near = under[i - lag], far = over[i - lag];
                        if (near > before) before = near;
                        if (far > before) before = far;
                        if (own[i] > before) rise[i - lag / 2] += (own[i] - before) / bands;
                    }
                }
            });
            return Curves.Even(rise, 3);
        }

        /// <summary>Girişlerin saniyesi ve belirginliği, 0 ile 1 arası.</summary>
        public static (double[] Times, double[] Clear) Strikes(double[] curve)
        {
            var floor = Curves.Middle(curve, (int)(0.5 / Span) | 1);
            var top = Curves.Top(Curves.Even(curve, 5), (int)(6 / Span) | 1);
            var least = Math.Max(0.12, 0.25 * curve.Max());
            var clear = curve.Select((value, i) => (value - floor[i]) / Math.Max(top[i], least)).ToArray();
            var peaks = Curves.Peaks(clear, 0.12, (int)(0.05 / Span), 0.08);
            return (peaks.Select(peak => peak * Span + Early).ToArray(), peaks.Select(peak => Math.Min(1, clear[peak])).ToArray());
        }

        List<Heard> Find()
        {
            var rows = new List<Heard>[Tones];
            Parallel.For(0, Tones, row => rows[row] = power[row].Max() < 0.08 ? new List<Heard>() : RowNotes(row));
            var found = rows.SelectMany(row => row).ToList();
            found.AddRange(Repeats(found));
            return DropGhosts(found.OrderBy(note => note.Start).ToList());
        }

        List<Heard> RowNotes(int row)
        {
            const int lag = 4;
            var line = power[row];
            var rise = new double[line.Length];
            for (var i = lag; i < line.Length; i++) rise[i - lag / 2] = Math.Max(0, line[i] - line[i - lag]);
            var notes = new List<Heard>();
            foreach (var peak in Curves.Peaks(rise, 0.05, 5))
            {
                double ahead = Top(line, peak, peak + 9), behind = -Top(line, peak - 6, peak + 1, -1);
                if (ahead < 0.08 || ahead - behind < 0.35 * ahead) continue;
                var about = peak * Sec;
                var strike = Numbers.Best(Between(times, about - 0.06, about + 0.06).Append(-1), i => i < 0 ? -9 : clear[i] - 3 * Math.Abs(times[i] - about));
                var struck = strike >= 0 && clear[strike] > 0.25;
                if (!struck && Around(row).Max(near => Top(power[near], peak - 24, Math.Max(1, peak - 2))) > 0.45 * ahead && !IsStep(row, peak, ahead)) continue;
                var end = peak + 4;
                var floor = Math.Max(0.04, 0.1 * ahead);
                while (end < line.Length && line[end] > floor) end++;
                var start = struck ? times[strike] : BirthOf(about, row + Low);
                var last = notes.LastOrDefault();
                if (last != null && (start - last.Start < 0.07 || last.End > start - 0.02 && Top(line, peak - 12, peak) > 0.3 * ahead && !Renewed(start, row + Low))) continue;
                if (last != null) last.End = Math.Min(last.End, start);
                notes.Add(new Heard { Start = start, End = Math.Max(end * Sec, start + 0.05), Pitch = row + Low, Power = Top(line, peak, Math.Max(peak + 9, Math.Min(end, peak + 30))), Attack = strike >= 0 ? clear[strike] : 0 });
            }
            return notes;
        }

        /// <summary>Ses bu perdeye yandakinden kalıcı olarak mı geçti, yoksa titreşip geri mi dönüyor.</summary>
        bool IsStep(int row, int peak, double ahead)
        {
            if (Top(power[row], peak - 24, Math.Max(1, peak - 2)) > 0.45 * ahead) return false;
            var frames = power[row].Length;
            int from = Math.Min(peak + 4, frames - 1), to = Math.Min(peak + 20, frames);
            double Mean(int near) => Enumerable.Range(from, to - from).Average(frame => power[near][frame]);
            var own = Mean(row);
            return own >= 0.8 * Around(row).Max(Mean) && own > 0.6 * ahead;
        }

        static IEnumerable<int> Around(int row) => Enumerable.Range(row - 1, 3).Where(near => near >= 0 && near < Tones);

        /// <summary>Aynı perdede hızla yinelenen notalar perde gücünde birleşir; ses girişinde gücü yeniden yükselen perdeye yeni nota açar.</summary>
        List<Heard> Repeats(List<Heard> notes)
        {
            var renewed = new int[times.Length];
            Parallel.For(0, times.Length, i =>
            {
                renewed[i] = -1;
                if (clear[i] < 0.15) return;
                var frame = Math.Min((int)((times[i] + 0.03) / Sec), power[0].Length - 1);
                var top = power.Max(line => line[frame]);
                if (notes.Where(note => Math.Abs(note.Start - times[i]) < 0.045).Select(note => note.Power).DefaultIfEmpty(0).Max() > 0.5 * top) return;
                foreach (var row in Enumerable.Range(0, Tones).OrderByDescending(row => power[row][frame]).Take(4))
                {
                    if (power[row][frame] < Math.Max(0.12, 0.4 * top) || !Renewed(times[i], row + Low)) continue;
                    renewed[i] = row;
                    return;
                }
            });
            var fresh = new List<Heard>();
            for (var i = 0; i < times.Length; i++)
            {
                if (renewed[i] < 0) continue;
                int pitch = renewed[i] + Low, frame = Math.Min((int)((times[i] + 0.03) / Sec), power[0].Length - 1);
                var end = times[i] + 0.05;
                foreach (var note in notes.Concat(fresh))
                    if (note.Pitch == pitch && note.Start < times[i] && times[i] < note.End) (end, note.End) = (Math.Max(end, note.End), times[i]);
                fresh.Add(new Heard { Start = times[i], End = end, Pitch = pitch, Power = power[renewed[i]][frame], Attack = clear[i] });
            }
            return fresh;
        }

        /// <summary>Tek bir perdenin ilk beş harmoniğinin kısa pencereyle ölçülen güçleri ve ilk karenin saniyesi.</summary>
        (double[][] Lines, double First) PitchLines(double start, double end, int pitch)
        {
            const int size = (int)(0.036 * Rate), reach = (size - 1) / 2;
            int first = Math.Max(0, (int)(start * Rate)), count = Math.Min(sound.Length, (int)(end * Rate)) - first;
            if (count < 400) return (new[] { new double[1] }, start);
            var tone = 440 * Math.Pow(2, (pitch - 69) / 12.0);
            var lines = Enumerable.Range(1, 5).Where(part => part * tone < Rate * 0.45).Select(_ => new double[(count + Fine - 1) / Fine]).ToArray();
            double[] real = new double[count], imaginary = new double[count];
            for (var part = 0; part < lines.Length; part++)
            {
                double turn = 2 * Math.PI * tone * (part + 1) / Rate, cos = Math.Cos(turn), sin = Math.Sin(turn), x = 1, y = 0;
                for (var i = 0; i < count; i++)
                {
                    (real[i], imaginary[i]) = (sound[first + i] * x, sound[first + i] * y);
                    (x, y) = (x * cos - y * sin, x * sin + y * cos);
                }
                for (var k = 0; k < lines[part].Length; k++)
                {
                    double re = 0, im = 0;
                    int middle = k * Fine, from = Math.Max(0, middle - reach), to = Math.Min(count, middle + reach + 1);
                    for (var i = from; i < to; i++)
                    {
                        var weight = shortWindow[i - middle + reach];
                        re += weight * real[i];
                        im += weight * imaginary[i];
                    }
                    lines[part][k] = Math.Sqrt(re * re + im * im) / size;
                }
            }
            return (lines, (double)first / Rate);
        }

        static readonly double[] shortWindow = Fourier.Hann((int)(0.036 * Rate) - 1).Append(0).ToArray();

        /// <summary>Süren bir perde bu anda yeniden mi çalındı; titreşen seste harmonikler ayrı ayrı oynadığı için ortalamaları çukurlaşmaz.</summary>
        bool Renewed(double at, int pitch)
        {
            var (lines, first) = PitchLines(at - 0.12, at + 0.12, pitch);
            var middle = (int)((at - first) * Rate / Fine);
            if (middle < 5 || lines[0].Length < middle + 15) return false;
            var after = lines.Select(line => Top(line, middle, middle + 27)).ToArray();
            var heard = Enumerable.Range(0, lines.Length).Where(part => after[part] > 0.04 * after.Max()).ToArray();
            if (heard.Length == 0) return false;
            var mean = lines[0].Select((_, i) => heard.Average(part => lines[part][i] / after[part])).ToArray();
            var dip = 1 + Top(mean, middle - 16, middle + 5, -1) / Top(mean, middle, middle + 27);
            var frame = (int)(at * Rate / Fine);
            return dip > 0.25 && dip * Math.Max(0, Top(curve, frame - 12, frame + 12)) > Renewal;
        }

        /// <summary>Notanın sesinin gerçekten yükselmeye başladığı an.</summary>
        double BirthOf(double about, int pitch)
        {
            const double reach = 0.09;
            const int edge = (int)(0.03 / Span);
            var (lines, first) = PitchLines(about - reach - 0.05, about + reach + 0.05, pitch);
            var line = lines[0].Select((_, i) => Math.Sqrt(lines.Sum(part => part[i] * part[i]))).ToArray();
            if (line.Length < 12) return about;
            if (line.Length > 3 * edge) line = line.Skip(edge).Take(line.Length - 2 * edge).ToArray();
            var offset = first + edge * Span;
            var middle = Math.Max(1, Math.Min(line.Length - 1, (int)((about - offset) / Span)));
            double before = -Top(line, 0, middle + edge, -1), after = Top(line, middle, line.Length);
            if (after <= before * 1.15) return about;
            var low = middle;
            while (line[low] < before + 0.6 * (after - before)) low++;
            while (low > 0 && line[low] > before + 0.15 * (after - before)) low--;
            return offset + low * Span;
        }

        /// <summary>Daha güçlü bir notanın harmoniği ya da alt katı gibi duran zayıf notaları atar.</summary>
        static List<Heard> DropGhosts(List<Heard> notes)
        {
            var starts = notes.Select(note => note.Start).ToArray();
            bool IsGhost(Heard note)
            {
                foreach (var i in Between(starts, note.Start - 0.05, note.Start + 0.05))
                {
                    var other = notes[i];
                    if (other == note || !(other.Power > note.Power)) continue;
                    int above = note.Pitch - other.Pitch, below = -above;
                    if ((above == 12 || above == 19 || above == 24 || above == 28 || above == 31 || above == 34 || above == 36) && note.Power < 0.35 * other.Power) return true;
                    if ((below == 12 || below == 19 || below == 24) && note.Power < 0.3 * other.Power) return true;
                    if (Math.Abs(above) <= 1 && note.Power < 0.6 * other.Power) return true;
                }
                if (note.Attack >= 0.25) return false;
                return Between(starts, note.Start - 8, note.Start - 0.05).Select(i => notes[i]).Any(other =>
                {
                    var above = note.Pitch - other.Pitch;
                    return (above == 12 || above == 19 || above == 24 || above == 28) && other.End > note.Start + 0.05 && other.Power > 2.5 * note.Power;
                });
            }
            return notes.Where(note => !IsGhost(note)).ToList();
        }

        /// <summary>Sıralı anlardan verilen aralığa düşenlerin sırası; from dâhil, to değildir.</summary>
        static IEnumerable<int> Between(double[] sorted, double from, double to)
        {
            for (var i = Numbers.Place(sorted, from); i < sorted.Length && sorted[i] < to; i++) yield return i;
        }

        static double Top(double[] line, int from, int to, int sign = 1)
        {
            var top = double.NegativeInfinity;
            for (var i = Math.Max(0, from); i < Math.Min(line.Length, to); i++) top = Math.Max(top, sign * line[i]);
            return top;
        }
    }
}
