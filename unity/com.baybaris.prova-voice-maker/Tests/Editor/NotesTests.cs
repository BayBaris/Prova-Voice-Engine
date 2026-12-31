using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace ProvaVoice.Making.Tests
{
    public sealed class NotesTests
    {
        const double Pace = 0.5;
        static readonly int[] tune = Enumerable.Repeat(new[] { 60, 64, 67, 72, 71, 67, 64, 62 }, 4).SelectMany(pitch => pitch).ToArray();

        /// <summary>Bütün şarkıyı kalan çalgılara veren, perde olarak da en güçlü tek sesi duyan model.</summary>
        sealed class OneVoice : IModels
        {
            public readonly List<string> Released = new List<string>();

            public float[][] Run(string model, CancellationToken cancel, params (string Name, float[] Values, int[] Shape)[] inputs)
            {
                if (model != "pitches") return StillModels.Heard(model, 0, 0, 0, 1);
                var seen = inputs[0].Values;
                var frames = inputs[0].Shape[1];
                var made = new float[71 * frames];
                for (var frame = 0; frame < frames; frame++)
                {
                    float Heard(int tone) => new[] { (0, 1f), (36, 0.5f), (57, 0.33f) }.Where(part => tone * 3 + part.Item1 < 264).Sum(part => part.Item2 * seen[(tone * 3 + part.Item1) * frames + frame]);
                    var best = Enumerable.Range(0, 71).OrderByDescending(Heard).First();
                    made[best * frames + frame] = Heard(best);
                }
                return new[] { made };
            }

            public void Release(string model) => Released.Add(model);
            public void Dispose() { }
        }

        /// <summary>Eşit aralıklı, sönerek çalınan notalar.</summary>
        static float[] Played(int rate)
        {
            var sound = new float[(int)((tune.Length + 2) * Pace * rate)];
            for (var place = 0; place < tune.Length; place++)
                for (var i = 0; i < Pace * rate; i++)
                {
                    double at = (double)i / rate, tone = 440 * Math.Pow(2, (tune[place] - 69) / 12.0);
                    sound[(int)((place + 1) * Pace * rate) + i] += (float)(0.3 * Math.Exp(-3 * at) * Enumerable.Range(1, 5).Sum(part => Math.Sin(2 * Math.PI * part * tone * at) / part));
                }
            return sound;
        }

        static MadeSong Make(float[] sound, CancellationToken cancel = default) => WordlessMapping.Make(new List<(string, float[])> { ("other", sound) }, null, cancel, new OneVoice());

        [Test]
        public void PlayedNotesAreHeard()
        {
            var front = Make(Played(22050)).Notes.Where(note => note.Lead && note.Melody).ToList();
            CollectionAssert.AreEqual(tune, front.Select(note => note.Pitch));
            Assert.Less(front.Select((note, i) => Math.Abs(note.Start - (i + 1) * Pace)).Max(), 0.02);
        }

        [Test]
        public void PressesSitOnNotes()
        {
            var song = Make(Played(22050));
            CollectionAssert.AreEqual(new[] { "easy", "medium", "hard" }, song.Charts.Select(chart => chart.Level));
            foreach (var chart in song.Charts)
            {
                Assert.Greater(chart.Presses.Count, 20);
                Assert.IsTrue(chart.Presses.All(press => press.Start == song.Notes[press.Note].Start && press.Lane >= 0 && press.Lane < chart.Keys.Length));
            }
        }

        [Test]
        public void BeatsFollowTheTune() => Assert.AreEqual(Pace, Numbers.Median(Numbers.Gaps(Make(Played(22050)).Beats)), 0.005);

        [Test]
        public void SilenceHasNoNotes() => Assert.Throws<FormatException>(() => Make(new float[22050 * 10]));

        [Test]
        public void CancelStopsNoteFinding() => Assert.Throws<OperationCanceledException>(() => Make(Played(22050), new CancellationToken(true)));

        [Test]
        public void WordlessSongPassesItsSteps()
        {
            var sound = Played(44100);
            var models = new OneVoice();
            var steps = new List<(MakingStep Step, float Part)>();
            var song = new SongMaker(models).MakeWordless(sound, sound, 44100, (step, part) => steps.Add((step, part)));
            CollectionAssert.AreEqual(new[] { MakingStep.Stems, MakingStep.Notes }, steps.Select(each => each.Step).Distinct());
            CollectionAssert.AreEqual(SongMaker.ModelsFor(null), models.Released);
            foreach (var step in steps.GroupBy(each => each.Step, each => each.Part)) CollectionAssert.IsOrdered(step);
            Assert.AreEqual(1, steps.Last(each => each.Step == MakingStep.Stems).Part);
            Assert.AreEqual(1, steps.Last().Part);
            Assert.AreEqual(tune.Length, song.Notes.Count(note => note.Lead && note.Melody));
        }

        [Test]
        public void WordlessJsonHasNotes()
        {
            var json = Make(Played(22050)).ToJson("x", "y", "z");
            foreach (var part in new[] { "\"language\": \"\"", "\"lines\": []", "\"barSize\": ", "\"kind\": \"A\"", "\"source\": \"other\"", "\"melody\": true", "\"keys\": \"DFJK\"", "\"lane\": " }) StringAssert.Contains(part, json);
        }

        [Test]
        public void SungJsonHasNoNotes()
        {
            var song = new MadeSong { Language = "tr", Beats = new List<double>(), Lines = new List<MadeSong.Line>() };
            StringAssert.EndsWith("\"lines\": []}", song.ToJson("x", "y", "z"));
        }

        static MadeSong.Note Sung(double at) => new MadeSong.Note { Start = at, End = at + 0.3, Pitch = 65, Power = 0.8, Trust = 0.5, Source = "vocals", Lead = true, Melody = true };

        static MadeSong.Note Struck(double at, double power = 0.8) => new MadeSong.Note { Start = at, End = at + 0.1, Pitch = 40, Power = power, Trust = 1, Source = "drums", Melody = true };

        static double[] Pressed(params MadeSong.Note[] notes)
        {
            var ordered = notes.OrderBy(note => note.Start).ToList();
            var charts = Charts.Make(ordered, Numbers.Steps(0, 9, Pace).ToList(), ordered.Select(note => note.Trust == 1 ? 1.0 : 0).ToArray());
            return charts[1].Presses.Select(press => press.Start).ToArray();
        }

        [Test]
        public void UnheardPressMovesToStrike() => CollectionAssert.AreEqual(new[] { 1.15 }, Pressed(Sung(1), Struck(1.15)));

        [Test]
        public void StrikeAtOnceKeepsMelody() => CollectionAssert.AreEqual(new[] { 1.0 }, Pressed(Sung(1), Struck(1.01)));

        [Test]
        public void WeakStrikeLeavesNoHole() => CollectionAssert.AreEqual(new[] { 1.0, 2 }, Pressed(Sung(1), Sung(2), Struck(1.2, 0.2)));

        /// <summary>Yarım vuruşların ikisinde güçlü, birinde zayıf melodi, dördüncüsünde yalnız bas olan şarkı.</summary>
        [TestCase(1, 80, 120, 159)]
        [TestCase(0, 80, 120, 140)]
        public void CloseLevelsAreParted(double bass, int easy, int medium, int hard)
        {
            var beats = Enumerable.Range(0, 80).Select(i => Numbers.Round3(i * 0.6)).ToList();
            var notes = beats.Select(Sung).Concat(beats.Select((at, i) =>
            {
                var note = Sung(Numbers.Round3(at + 0.3));
                if (i % 4 == 2) note.Power = 0.35;
                if (i % 4 == 3) (note.Source, note.Lead, note.Trust) = ("bass", false, 0.9);
                return note;
            })).OrderBy(note => note.Start).ToList();
            var charts = Charts.Make(notes, beats, notes.Select(note => note.Source == "bass" ? bass : 1).ToArray());
            CollectionAssert.AreEqual(new[] { easy, medium, hard }, charts.Select(chart => chart.Presses.Count));
        }

        [TestCase(0)]
        [TestCase(37.5)]
        [TestCase(99.5)]
        [TestCase(100)]
        public void PercentileMatchesSorting(double percent)
        {
            var random = new Random(1);
            var values = Enumerable.Range(0, 1001).Select(_ => Math.Round(random.NextDouble(), 2)).ToArray();
            var sorted = values.OrderBy(value => value).ToArray();
            double place = percent * 10;
            var low = (int)place;
            Assert.AreEqual(sorted[low] + (low < 1000 ? (sorted[low + 1] - sorted[low]) * (place - low) : 0), Numbers.Percentile(values, percent), 1e-12);
        }

        [Test]
        public void HigherPeakWinsNearby()
        {
            var line = new double[] { 0, 3, 0, 5, 0, 0, 0, 0, 2, 2, 0, 1, 0 };
            CollectionAssert.AreEqual(new[] { 3, 8 }, Curves.Peaks(line, 1.5, 4));
            CollectionAssert.AreEqual(new[] { 1, 3 }, Curves.Peaks(line, 0, 1, 2.5));
        }
    }
}
