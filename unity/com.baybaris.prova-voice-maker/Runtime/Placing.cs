using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Sözün harflerini, modelin duyduğu harflerin üstüne sırayla dizer.</summary>
    sealed class Placing
    {
        const double Letter = 0.02, Rest = 0.4, Fresh = 10;

        readonly float[][] chances;
        readonly Voice voice;
        readonly Language language;
        readonly CancellationToken cancel;
        readonly double[] near, coarse;
        readonly bool[] fresh;

        /// <param name="chances">Her 20 ms için harf tablosunun olasılık günlükleri.</param>
        public Placing(float[][] chances, Voice voice, Language language, CancellationToken cancel = default)
        {
            (this.chances, this.voice, this.language, this.cancel) = (chances, voice, language, cancel);
            near = chances.Select((_, i) => voice.Power[Math.Min(voice.Power.Length - 1, (int)(i * Letter / Voice.Sec))]).ToArray();
            coarse = chances.Select((_, i) => (int)(i * Letter / Voice.Sec)).Select(at => voice.Top(at - 1, at + 3)).ToArray();
            fresh = AfterSilence(near);
        }

        /// <summary>Bir süre sustuktan sonra başlayan sesin ilk anları.</summary>
        static bool[] AfterSilence(double[] power)
        {
            var found = new bool[power.Length];
            for (int frame = 0, still = 0; frame < power.Length; frame++)
            {
                if (power[frame] < 0.15)
                {
                    still++;
                    continue;
                }
                if (still >= Numbers.Near(Rest / Letter))
                    for (var i = Math.Max(0, frame - 5); i < Math.Min(power.Length, frame + 10); i++) found[i] = true;
                still = 0;
            }
            return found;
        }

        /// <summary>Zamansız sözü bütün şarkıya tek seferde dizer; her satırın başladığı anı verir.</summary>
        public List<double> FindMarks(List<string[]> lines)
        {
            var words = lines.SelectMany(line => line).ToArray();
            if (chances.Length <= words.Sum(word => language.Spell(word).Length)) throw new FormatException("Söz şarkıya sığmıyor: şarkı ile söz birbirinin mi?");
            var heads = new List<int>();
            for (int i = 0, at = 0; i < lines.Count; at += lines[i++].Length) heads.Add(at);
            var found = PlaceLetters(words, 0, chances.Length, new HashSet<int>(heads)).Found;
            return MendMarks(lines, heads.Select(at => Math.Round(found[at][0] * Letter, 2)).ToList());
        }

        /// <summary>Başka yerde aynı komşularıyla yinelenen bir satır oradakinden farklı aralıkta kaldıysa, onu tekrarlarının aralığına çeker.</summary>
        internal static List<double> MendMarks(List<string[]> lines, List<double> marks)
        {
            var texts = lines.Select(line => Lines.Plain(string.Join(" ", line))).ToList();

            double? UsualGap(int index)
            {
                var gaps = Enumerable.Range(0, marks.Count - 1).Where(k => texts[k] == texts[index] && texts[k + 1] == texts[index + 1]).Select(k => marks[k + 1] - marks[k]).ToList();
                var usual = Numbers.Median(gaps);
                return gaps.Count > 2 && gaps.Count(gap => Math.Abs(gap - usual) < 0.25) * 2 > gaps.Count ? usual : (double?)null;
            }

            var mended = marks.ToList();
            for (var index = 1; index < marks.Count - 1; index++)
            {
                if (!(UsualGap(index - 1) is { } before) || !(UsualGap(index) is { } after)) continue;
                double first = marks[index - 1] + before, second = marks[index + 1] - after, hope = (first + second) / 2;
                // İki komşu aynı yeri gösteriyorsa yanlış olan komşu değil, satırın kendisidir.
                if (Math.Abs(first - second) < 0.5 && Math.Abs(hope - marks[index]) > 0.5) mended[index] = Math.Round(hope, 2);
            }
            return mended;
        }

        /// <summary>Her satırı kendi zamanının çevresinde arar; kelimelerin ve harflerin başladığı anları verir.</summary>
        public List<List<Word>> PlaceLines(List<(double Start, string[] Words)> lines, double spare = 0.1)
        {
            var made = new List<List<Word>>();
            for (var index = 0; index < lines.Count; index++)
            {
                var (start, words) = lines[index];
                if (words.Length == 0) continue;
                var limit = index + 1 < lines.Count ? lines[index + 1].Start : start + 6;
                var first = Math.Max(0, start - 0.6);
                if (made.Count > 0) first = Math.Max(first, made[made.Count - 1].Last().Start + 0.12);
                var last = Math.Min(Math.Min(limit + spare, start + 14), voice.Power.Length * Voice.Sec);
                made.Add(PlaceLine(words, first, last, limit));
            }
            return made;
        }

        List<Word> PlaceLine(string[] words, double first, double last, double limit)
        {
            var (found, stops, trust) = PlaceLetters(words, (int)(first / Letter), Math.Min(chances.Length, (int)(last / Letter)));
            foreach (var letters in found)
            {
                // İlk harf uzun bir sessizliğin öbür yanında kaldıysa ikincinin yanına çekilir.
                if (letters.Length < 2 || !(letters[1] - letters[0] > 0.4 / Letter)) continue;
                if (Enumerable.Range(letters[0] + 2, letters[1] - letters[0] - 2).Min(i => near[i]) < 0.12)
                    letters[0] = Numbers.Best(Enumerable.Range(letters[1] - 13, 14), i => coarse[i]);
            }
            var begins = found.Select((letters, i) => voice.VoiceStart(voice.Refine((int)(letters[0] * Letter / Voice.Sec)), (int)(i == 0 ? first / Voice.Sec : stops[i - 1] * Letter / Voice.Sec))).ToArray();
            return words.Select((word, i) =>
            {
                var edge = i + 1 < words.Length ? begins[i + 1] : Math.Min(voice.Power.Length - 1, (int)((limit + 0.3) / Voice.Sec));
                var end = voice.SoundEnd(begins[i], (int)(stops[i] * Letter / Voice.Sec), edge);
                var move = begins[i] * Voice.Sec - found[i][0] * Letter;
                return new Word
                {
                    Text = word, Start = Numbers.Round3(begins[i] * Voice.Sec), End = Numbers.Round3(Math.Min(end, Math.Max(edge, begins[i] + 6)) * Voice.Sec),
                    Letters = found[i].Select((at, k) => Numbers.Round3(at * Letter + (k == 0 ? move : 0))).ToArray(), Trust = Math.Round(trust[i], 2),
                };
            }).ToList();
        }

        /// <summary>Harflerin başladığı kareler, kelimelerin bittiği kareler ve ne kadar net duyuldukları.</summary>
        /// <param name="heads">Satır başı olan kelimelerin sırası; bunlar sessizlikten doğan sese öncelikle oturur.</param>
        (int[][] Found, int[] Stops, double[] Trust) PlaceLetters(string[] words, int first, int last, HashSet<int> heads = null)
        {
            var spelled = words.Select(language.Spell).ToArray();
            var codes = new List<int> { 0 };
            var owners = new List<(int Word, int Letter)> { (-1, -1) };
            for (var w = 0; w < spelled.Length; w++)
                for (var k = 0; k < spelled[w].Length; k++)
                {
                    codes.AddRange(new[] { spelled[w][k], 0 });
                    owners.AddRange(new[] { (w, k), (-1, -1) });
                }
            int count = codes.Count, frames = last - first;
            if (frames < count / 2) throw new FormatException($"Söz ayrılan yere sığmıyor: {string.Join(" ", words)}");
            var score = new double[frames][];
            for (var frame = 0; frame < frames; frame++)
            {
                cancel.ThrowIfCancellationRequested();
                var heard = chances[first + frame];
                var quiet = near[first + frame] < 0.12;
                var silence = Math.Max(Math.Log(Math.Exp(heard[0]) + Math.Exp(heard[1])), -3);
                var row = score[frame] = new double[count];
                for (var i = 0; i < count; i++)
                    row[i] = codes[i] > 0 ? Math.Max(heard[codes[i]], -9) - (quiet ? 2.5 : 0) : silence - (quiet && i > 0 && i < count - 1 ? 0.05 : 0);
            }
            var total = Enumerable.Repeat(double.NegativeInfinity, count).ToArray();
            (total[0], total[1]) = (score[0][0], score[0][1]);
            var trace = new byte[frames][];
            for (var frame = 1; frame < frames; frame++)
            {
                cancel.ThrowIfCancellationRequested();
                var row = trace[frame] = new byte[count];
                var push = 2.5 * coarse[first + frame];
                var start = fresh[first + frame] ? Fresh : 0;
                for (var i = count - 1; i >= 0; i--)
                {
                    var lead = owners[i].Letter != 0 ? 0 : heads != null && heads.Contains(owners[i].Word) ? push + start : push;
                    var best = total[i];
                    if (i > 0 && total[i - 1] + lead > best) (best, row[i]) = (total[i - 1] + lead, 1);
                    // Ardışık iki harf farklıysa aradaki sessizlik atlanabilir.
                    if (i > 1 && codes[i] > 0 && codes[i] != codes[i - 2] && total[i - 2] + lead > best) (best, row[i]) = (total[i - 2] + lead, 2);
                    total[i] = best + score[frame][i];
                }
            }
            var path = new int[frames];
            var state = total[count - 1] > total[count - 2] ? count - 1 : count - 2;
            for (var frame = frames - 1; frame > 0; frame--)
            {
                path[frame] = state;
                state -= trace[frame][state];
            }
            path[0] = state;
            var found = spelled.Select(letters => Enumerable.Repeat(-1, letters.Length).ToArray()).ToArray();
            var stops = new int[words.Length];
            var sums = new (double Sum, int Count)[words.Length];
            for (var frame = 0; frame < frames; frame++)
            {
                var (w, k) = owners[path[frame]];
                if (w < 0) continue;
                if (found[w][k] < 0) found[w][k] = first + frame;
                sums[w] = (sums[w].Sum + score[frame][path[frame]], sums[w].Count + 1);
                stops[w] = first + frame + 1;
            }
            return (found, stops, sums.Select(each => each.Count > 0 ? Math.Exp(each.Sum / each.Count) : 0).ToArray());
        }

        /// <summary>Söz dosyası kaydın başka bir baskısına göre yazılmışsa, emin olunan satırlardan kaymayı ölçüp zamanları düzeltir; kayma yoksa null.</summary>
        public static List<(double Start, string[] Words)> CorrectMarks(List<(double Start, string[] Words)> lines, List<List<Word>> placed)
        {
            var sure = lines.Where(line => line.Words.Length > 0).Zip(placed, (line, words) => (line.Start, Words: words))
                .Where(each => each.Words.Average(word => word.Trust) > 0.45 && each.Words[0].Trust > 0.2).Select(each => (each.Start, Lag: each.Words[0].Start - each.Start)).ToList();
            if (sure.Count < 4 || Math.Abs(Numbers.Median(sure.Select(each => each.Lag))) < 0.6) return null;
            var slopes = new List<double>();
            for (var a = 0; a < sure.Count; a++)
                for (var b = a + 1; b < sure.Count; b++)
                    if (sure[b].Start - sure[a].Start > 15) slopes.Add((sure[b].Lag - sure[a].Lag) / (sure[b].Start - sure[a].Start));
            var slope = slopes.Count > 0 ? Numbers.Median(slopes) : 0;
            var lean = Numbers.Median(sure.Select(each => each.Lag - slope * each.Start));
            return lines.Select(line => (line.Start + lean + slope * line.Start, line.Words)).ToList();
        }
    }
}
