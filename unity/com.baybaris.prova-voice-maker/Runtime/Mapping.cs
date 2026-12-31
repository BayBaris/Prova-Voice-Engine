using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Hazırlanan şarkı: vuruşlar ve heceleriyle sözler; sözsüz şarkıda sözlerin yerine notalar ve basışlar.</summary>
    public sealed class MadeSong
    {
        public sealed class Line
        {
            public double Start, End;
            public List<Word> Words;
            /// <summary>Harfleri net duyulmadı ya da kelimeleri sesle birlikte başlamıyor; bir dinlemekte yarar var.</summary>
            public bool Doubtful;
        }

        public sealed class Word
        {
            public string Text;
            public double Start, End, Trust;
            public List<Syllable> Syllables;
        }

        public sealed class Syllable
        {
            public string Text;
            public double Start, End;
        }

        /// <summary>Şarkının benzer yerleri aynı harfi taşır.</summary>
        public sealed class Section
        {
            public double Start, End;
            public string Kind;
        }

        /// <summary>O arada önde olan ses: drums, bass, vocals ya da other.</summary>
        public sealed class Lead
        {
            public double Start, End;
            public string Source;
        }

        public sealed class Note
        {
            public double Start, End, Height, Power, Trust;
            public int Pitch;
            public string Source;
            public bool Lead, Melody, Long;
        }

        /// <summary>Bir zorluğun basışları.</summary>
        public sealed class Chart
        {
            public string Level, Keys;
            public List<Press> Presses;
        }

        /// <summary>Tek basış; End, Start'tan büyükse tuş o ana kadar basılı tutulur.</summary>
        public sealed class Press
        {
            public int Note, Lane;
            public double Start, End;
        }

        public string Language;
        public double Duration;
        public List<double> Beats;
        public int BeatParts;
        public List<Line> Lines;

        /// <summary>Yalnız sözsüz şarkıda dolu; sözlü şarkıda null.</summary>
        public List<Note> Notes;
        public List<Chart> Charts;
        public List<Section> Sections;
        public List<Lead> Leads;
        public List<double> Bars;
        /// <summary>Ölçü kaç vuruş; vuruş duyulmayan şarkıda 0.</summary>
        public int BarSize;
        /// <summary>Vuruşların ne kadar düzenli duyulduğu, 0 ile 1 arası.</summary>
        public double BeatTrust;

        /// <summary>Haritanın, okuyucunun açtığı map.json metni.</summary>
        public string ToJson(string id, string title, string artist)
        {
            string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
            string Span(double start, double end) => $"\"start\": {Number(start)}, \"end\": {Number(end)}";
            string List<T>(IEnumerable<T> items, Func<T, string> write) => "[" + string.Join(", ", items.Select(write)) + "]";
            string Yes(bool value) => value ? "true" : "false";
            var wordless = Notes == null ? "" : $", \"beatTrust\": {Number(BeatTrust)}, \"barSize\": {BarSize}, \"bars\": {List(Bars, Number)}, \"sections\": "
                + List(Sections, section => $"{{{Span(section.Start, section.End)}, \"kind\": {Quote(section.Kind)}}}") + ", \"leads\": "
                + List(Leads, lead => $"{{{Span(lead.Start, lead.End)}, \"source\": {Quote(lead.Source)}}}") + ", \"notes\": "
                + List(Notes, note => $"{{{Span(note.Start, note.End)}, \"pitch\": {note.Pitch}, \"height\": {Number(note.Height)}, \"power\": {Number(note.Power)}, \"trust\": {Number(note.Trust)}, "
                    + $"\"source\": {Quote(note.Source)}, \"lead\": {Yes(note.Lead)}, \"melody\": {Yes(note.Melody)}, \"long\": {Yes(note.Long)}}}") + ", \"charts\": "
                + List(Charts, chart => $"{{\"level\": {Quote(chart.Level)}, \"keys\": {Quote(chart.Keys)}, \"presses\": "
                    + List(chart.Presses, press => $"{{\"note\": {press.Note}, \"lane\": {press.Lane}, {Span(press.Start, press.End)}}}") + "}");
            return $"{{\"format\": \"song-map\", \"version\": 1, \"id\": {Quote(id)}, \"title\": {Quote(title)}, \"artist\": {Quote(artist)}, \"language\": {Quote(Language)}, "
                + $"\"duration\": {Number(Duration)}, \"beats\": {List(Beats, Number)}, \"beatParts\": {BeatParts}, \"lines\": "
                + List(Lines, line => $"{{{Span(line.Start, line.End)}, {(line.Doubtful ? "\"doubtful\": true, " : "")}\"words\": "
                    + List(line.Words, word => $"{{\"text\": {Quote(word.Text)}, {Span(word.Start, word.End)}, \"trust\": {Number(word.Trust)}, \"syllables\": "
                        + List(word.Syllables, part => $"{{\"text\": {Quote(part.Text)}, {Span(part.Start, part.End)}}}") + "}") + "}") + wordless + "}";
        }

        static string Quote(string text)
        {
            var made = new StringBuilder("\"");
            foreach (var letter in text ?? "")
                if (letter == '"' || letter == '\\') made.Append('\\').Append(letter);
                else if (letter < ' ') made.Append("\\u").Append(((int)letter).ToString("x4"));
                else made.Append(letter);
            return made.Append('"').ToString();
        }
    }

    /// <summary>Ayrılmış sesten ve duyulan harflerden şarkının haritasını çıkarır.</summary>
    static class Mapping
    {
        const double Shortest = 0.03, Fade = 12, Least = 0.08, Joined = 0.06, Unsure = 0.8;

        /// <param name="lyrics">Sözün satırları; zamanı olmayanlar sesten bulunur.</param>
        /// <param name="vocals">Tek kanal vokal, 22050 Hz.</param>
        /// <param name="drums">Tek kanal davul, 22050 Hz.</param>
        /// <param name="kick">Tek kanal davul, kendi hızında.</param>
        public static MadeSong Make(List<(double? Start, string[] Words)> lyrics, Language language, float[] vocals, float[] drums, float[] kick, int kickRate, float[][] chances, CancellationToken cancel)
        {
            var voice = new Voice(vocals);
            var placing = new Placing(chances, voice, language, cancel);
            var marked = lyrics.All(line => line.Start.HasValue)
                ? lyrics.Select(line => (Start: line.Start.Value, line.Words)).ToList()
                : placing.FindMarks(lyrics.Select(line => line.Words).ToList()).Zip(lyrics, (start, line) => (Start: start, line.Words)).ToList();
            var lines = placing.PlaceLines(marked);
            var corrected = Placing.CorrectMarks(marked, lines);
            if (corrected != null) lines = placing.PlaceLines(marked = corrected, -0.2);
            cancel.ThrowIfCancellationRequested();
            var beats = Beats.Find(drums);
            var end = voice.LastHeard();
            var kept = marked.Where(line => line.Words.Length > 0).Select(line => line.Start).Zip(lines, (mark, line) => (mark, line)).Where(each => each.line[0].Start < end - 1).ToList();
            if (kept.Count == 0) throw new FormatException("Sözler bu şarkıda duyulmadı.");
            var marks = kept.Select(each => each.mark).ToList();
            lines = kept.Select(each => each.line).ToList();

            cancel.ThrowIfCancellationRequested();
            Repeats.Agree(lines, marks, voice);
            Repeats.Match(lines, voice);
            Repeats.PlaceChants(lines, marks, beats, voice);
            DropLate(lines);
            lines.RemoveAll(line => !(line[0].Start < end - 0.5));

            cancel.ThrowIfCancellationRequested();
            var split = Beats.SplitOf(lines, beats);
            var (lean, step) = Beats.SetTo(lines, beats, voice, split);
            Syllables.Settle(lines, step, voice, language);
            beats = Beats.OnKick(kick, kickRate, beats.Select(beat => Numbers.Round3(beat + lean)).ToList());
            var song = new MadeSong
            {
                Language = language.Code, Duration = Numbers.Round3((double)vocals.Length / Voice.Rate), Beats = beats, BeatParts = split,
                Lines = lines.Select(line => new MadeSong.Line { Start = line[0].Start, Words = line.Select(word => Cut(word, language)).ToList() }).ToList(),
            };
            SettleEnds(song, voice);
            foreach (var line in song.Lines) line.Doubtful = line.Words.Average(word => 2 * word.Trust + voice.Peak(word.Start, 5)) < Unsure;
            return song;
        }

        /// <summary>Sıradaki satır başladıktan sonra kalan kelimeleri satırdan çıkarır.</summary>
        static void DropLate(List<List<Word>> lines)
        {
            for (var i = 0; i + 1 < lines.Count; i++)
            {
                double next = lines[i + 1][0].Start;
                var first = lines[i][0];
                lines[i].RemoveAll(word => !(word.Start < next - 0.15));
                if (lines[i].Count == 0) lines[i].Add(first);
                var last = lines[i][lines[i].Count - 1];
                last.End = Math.Min(last.End, next);
            }
        }

        /// <summary>Kelimeyi hecelere ayırır; her hece sıradakinin başladığı anda biter, üst üste binen heceler eşit dağıtılır.</summary>
        static MadeSong.Word Cut(Word word, Language language)
        {
            var cuts = language.SyllableStarts(word.Text);
            var shift = word.Start - word.Letters[0];
            var starts = language.SyllableLetters(word.Text).Select((at, k) => k == 0 ? word.Start : Numbers.Round3(word.Letters[at] + shift)).ToArray();
            if (Numbers.Gaps(starts.Append(word.End).ToArray()).Any(gap => gap < Shortest))
                starts = starts.Select((_, k) => Numbers.Round3(word.Start + (word.End - word.Start) * k / starts.Length)).ToArray();
            return new MadeSong.Word
            {
                Text = word.Text, Start = word.Start, End = word.End, Trust = word.Trust,
                Syllables = cuts.Select((at, k) => new MadeSong.Syllable
                {
                    Text = word.Text.Substring(at, (k + 1 < cuts.Count ? cuts[k + 1] : word.Text.Length) - at), Start = starts[k], End = k + 1 < starts.Length ? starts[k + 1] : word.End,
                }).ToList(),
            };
        }

        /// <summary>Her kelimenin bitişini, son hecesinin sesinin söndüğü ana koyar; ses sürüyorsa sıradaki kelimeye kadar uzatır.</summary>
        static void SettleEnds(MadeSong song, Voice voice)
        {
            var level = voice.Loudness(4 * Voice.Hop, Voice.Hop).Select(value => 20 * Math.Log10(value + 1e-5)).ToArray();
            var words = song.Lines.SelectMany(line => line.Words).ToList();
            for (var i = 0; i < words.Count; i++)
            {
                var last = words[i].Syllables[words[i].Syllables.Count - 1];
                var limit = i + 1 < words.Count ? words[i + 1].Start : song.Duration;
                var end = Math.Max(FadeOf(level, Numbers.Near(last.Start / Voice.Sec), Numbers.Near(limit / Voice.Sec)) * Voice.Sec, last.Start + Least);
                if (limit - end < Joined) end = limit;
                words[i].End = last.End = Numbers.Round3(Math.Max(end, last.Start + Shortest));
            }
            foreach (var line in song.Lines) line.End = line.Words[line.Words.Count - 1].End;
        }

        /// <summary>Sesin, hecenin en gürültülü yerinden belirgin biçimde kısıldığı kare; kısılmıyorsa stop.</summary>
        static int FadeOf(double[] level, int start, int stop)
        {
            stop = Math.Min(stop, level.Length);
            var peak = double.NegativeInfinity;
            for (var frame = start; frame < stop; frame++)
            {
                peak = Math.Max(peak, -Numbers.Top(level, frame, frame + 3, -1));
                // Hecenin başındaki ünsüzün kısa kesintisi sönme sayılmaz.
                if (frame - start > 5 && Numbers.Top(level, frame, frame + (frame - start < 15 ? 6 : 3)) < peak - Fade) return frame;
            }
            return stop;
        }
    }
}
