using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Ayrılmış seslerden sözsüz şarkının haritasını çıkarır: notalar, ölçüler, bölümler ve üç zorluğun basışları.</summary>
    static class WordlessMapping
    {
        const int Rate = Voice.Rate;

        /// <param name="stems">Davul (drums), bas (bass), vokal (vocals) ve kalan (other); tek kanal, 22050 Hz.</param>
        /// <param name="progress">İşin ne kadarının bittiği, 0 ile 1 arası.</param>
        public static MadeSong Make(List<(string Source, float[] Sound)> stems, Action<float> progress, CancellationToken cancel, IModels models)
        {
            void Reach(double part)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Invoke((float)part);
            }
            var size = stems.Min(stem => stem.Sound.Length);
            var mix = Sum(stems.Select(stem => stem.Sound), size);
            var length = (double)size / Rate;
            stems = Tidy(stems, mix);
            var found = new List<List<Moment>>();
            foreach (var (source, sound) in stems)
            {
                float done = found.Count;
                Reach(0.75 * done / stems.Count);
                found.Add(source == "drums" ? Moments.OfDrums(sound, source) : Moments.Gather(NoteHearing.FindNotes(models, sound, part => Reach(0.75 * (done + 0.8 * part) / stems.Count), cancel), source));
            }
            models.Release(NoteHearing.Model);
            var ordered = found.SelectMany(group => group).OrderBy(moment => moment.Start).ToList();
            if (ordered.Count == 0) throw new FormatException("Bu şarkıda basılacak nota duyulmuyor.");
            Reach(0.75);

            var drums = stems.FirstOrDefault(stem => stem.Source == "drums").Sound;
            var strength = Grid.BeatCue(drums != null && Numbers.Spread(drums) > 0.1 * Numbers.Spread(mix) ? new[] { mix, drums } : new[] { mix }, ordered);
            Reach(0.78);
            var (beats, steady, parts) = Grid.FindBeats(strength, length, ordered.Where(moment => moment.Trust > 0.6).Select(moment => moment.Start).ToArray());
            Reach(0.82);
            var (barSize, bars) = (0, new double[0]);
            var sections = new List<(double Start, string Kind)> { (0, "A") };
            List<double> edges;
            if (beats.Length > 0)
            {
                var pitched = stems.Where(stem => stem.Source != "drums").Select(stem => stem.Sound).ToList();
                var chords = Harmony.Chords(pitched.Count > 0 ? Sum(pitched, size) : mix, strength.Length, cancel);
                Reach(0.92);
                var (perBar, first) = Grid.FindBars(beats, chords, Beats.Strength(mix, 8, 200, true));
                var colour = Harmony.Colour(mix);
                Reach(0.95);
                sections = Grid.FindSections(beats, perBar, first, (chords, 0.8, true), (colour, 0.6, true), (stems.Select(stem => LevelOf(stem.Sound)).ToArray(), 0.8, true), (Grid.Busyness(found, strength.Length), 1, false));
                double[] Every(int from) => beats.Where((_, i) => i >= from && (i - from) % perBar == 0).ToArray();
                (barSize, bars) = (perBar, Every(first));
                edges = bars.Concat(Every(first + perBar / 2)).Where(at => at > 0.3 && at < length - 0.3).Distinct().OrderBy(at => at).Prepend(0).Append(length).ToList();
            }
            else edges = Numbers.Steps(0, length - 1, 2).Append(length).ToList();
            var leads = Leads.Find(stems, ordered, edges);
            Reach(0.98);

            var notes = ordered.Select(moment => ToNote(moment, leads)).ToList();
            SetHeights(notes);
            var kept = beats.Select(Numbers.Round3).ToList();
            var song = new MadeSong
            {
                Language = "", Duration = Numbers.Round3(length), Beats = kept, BeatParts = parts, Lines = new List<MadeSong.Line>(),
                BeatTrust = Math.Round(steady, 2), BarSize = barSize, Bars = bars.Select(Numbers.Round3).ToList(),
                Sections = sections.Select((section, i) => new MadeSong.Section { Start = Numbers.Round3(section.Start), End = Numbers.Round3(i + 1 < sections.Count ? sections[i + 1].Start : length), Kind = section.Kind }).ToList(),
                Leads = leads.Select(lead => new MadeSong.Lead { Start = Numbers.Round3(lead.Start), End = Numbers.Round3(lead.End), Source = lead.Source }).ToList(),
                Notes = notes, Charts = Charts.Make(notes, kept, ordered.Select(moment => moment.Attack).ToArray()),
            };
            Reach(1);
            return song;
        }

        static float[] Sum(IEnumerable<float[]> sounds, int size)
        {
            var made = new float[size];
            foreach (var sound in sounds)
                for (var i = 0; i < size; i++) made[i] += sound[i];
            return made;
        }

        /// <summary>Duyulmayan kanalları atar; vokal kanalı öne çıkmıyorsa orada bir çalgının kırıntısı vardır, onu diğer çalgılara katar.</summary>
        static List<(string Source, float[] Sound)> Tidy(List<(string Source, float[] Sound)> stems, float[] mix)
        {
            const int block = Rate / 2;
            var size = mix.Length;
            stems = stems.Select(stem => (stem.Source, Sound: stem.Sound.Length > size ? stem.Sound.Take(size).ToArray() : stem.Sound)).ToList();
            var whole = Numbers.Spread(mix);
            double[] Blocks(float[] sound) => size < block ? new double[1] : Enumerable.Range(0, size / block).Select(at => Math.Sqrt(Enumerable.Range(at * block, block).Average(i => (double)sound[i] * sound[i]))).ToArray();
            int vocals = stems.FindIndex(stem => stem.Source == "vocals"), other = stems.FindIndex(stem => stem.Source == "other");
            if (vocals >= 0 && other >= 0)
            {
                double[] own = Blocks(stems[vocals].Sound), rest = Blocks(Sum(stems.Where(stem => stem.Source != "vocals").Select(stem => stem.Sound), size));
                if (own.Where((level, i) => level > 0.5 * rest[i] + 0.02 * whole).Count() < 0.1 * own.Length)
                {
                    stems[other] = ("other", Sum(new[] { stems[other].Sound, stems[vocals].Sound }, size));
                    stems.RemoveAt(vocals);
                }
            }
            var heard = stems.Where(stem => Numbers.Spread(stem.Sound) > 0.018 * whole).ToList();
            return heard.Count > 0 ? heard : new List<(string, float[])> { ("other", mix) };
        }

        /// <summary>Kaynağın kare kare ses düzeyi, desibel; en gür yerinin 50 dB altı sessizlik sayılır.</summary>
        static double[] LevelOf(float[] sound)
        {
            var level = Voice.Loudness(sound, 2048, Voice.Hop).Select(value => 20 * Math.Log10(Math.Max(1e-5, value))).ToArray();
            var floor = level.Max() - 50;
            return level.Select(value => Math.Max(value, floor)).ToArray();
        }

        static MadeSong.Note ToNote(Moment moment, List<MadeSong.Lead> leads)
        {
            var front = leads.FirstOrDefault(lead => lead.Start <= moment.Start && moment.Start < lead.End) ?? leads[leads.Count - 1];
            return new MadeSong.Note
            {
                Start = Numbers.Round3(moment.Start), End = Numbers.Round3(moment.End), Pitch = moment.Pitch, Power = Numbers.Round3(Math.Min(1, moment.Power)), Trust = Math.Round(moment.Trust, 2),
                Source = moment.Source, Lead = moment.Source == front.Source, Melody = moment.Melody, Long = moment.End - moment.Start >= Charts.Long,
            };
        }

        /// <summary>Perdeyi, o kaynağın şarkı boyunca gezdiği aralıkta 0 ile 1 arasına yerleştirir.</summary>
        static void SetHeights(List<MadeSong.Note> notes)
        {
            foreach (var own in notes.GroupBy(note => note.Source))
            {
                var line = own.Any(note => note.Melody) ? own.Where(note => note.Melody) : own;
                var pitches = line.Select(note => (double)note.Pitch).ToArray();
                double low = Numbers.Percentile(pitches, 3), high = Numbers.Percentile(pitches, 97);
                foreach (var note in own) note.Height = Numbers.Round3(Math.Max(0, Math.Min(1, (note.Pitch - low) / Math.Max(high - low, 1))));
            }
        }
    }
}
