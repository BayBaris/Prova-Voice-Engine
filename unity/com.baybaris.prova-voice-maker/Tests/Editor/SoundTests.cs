using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace ProvaVoice.Making.Tests
{
    public sealed class SoundTests
    {
        /// <summary>Özgün modelin 1000 Hz'lik bir seste kimi bantlara verdiği değerler.</summary>
        static readonly (int Band, double Value)[] listened = { (0, -3.667), (31, -0.7759), (36, 2.2913), (37, 2.5387), (38, 2.0287), (43, -1.0957), (127, -3.667) };

        static float[] Tone(int length, int rate, double pitch, double loud = 0.3) => Enumerable.Range(0, length).Select(i => (float)(loud * Math.Sin(2 * Math.PI * pitch * i / rate))).ToArray();

        static double Away(float[] a, float[] b, int edge = 0) => Enumerable.Range(edge, a.Length - 2 * edge).Max(i => Math.Abs(a[i] - b[i]));

        static float[] Middle(float[][] sides) => sides[0].Zip(sides[1], (a, b) => (a + b) / 2).ToArray();

        [TestCase(1000)]
        [TestCase(200000)]
        [TestCase(700000)]
        public void PiecesJoinWithoutSeams(int length)
        {
            var sides = new[] { Tone(length, 44100, 440), Tone(length, 44100, 97, 0.1) };
            var made = new Separation(new StillModels(0.2f, 1, 0.5f, 0.1f)).Take(sides, new[] { Separation.Bass, Separation.Vocals, Separation.Drums, Separation.Other }, null, CancellationToken.None);
            var mix = Middle(sides);
            foreach (var (share, sound) in new[] { 0.5f, 0.2f, 1, 0.1f }.Zip(made, (share, sound) => (share, sound))) Assert.Less(Away(mix.Select(value => value * share).ToArray(), sound), 1e-4);
        }

        [Test]
        public void MasksTurnThePhase()
        {
            var sides = new[] { Tone(8 * 44100, 44100, 441), new float[8 * 44100] };
            var spectrum = Separation.ToSpectrum(sides);
            var masks = StillModels.Heard("split", 0, 0, 0, 0)[0];
            for (int i = 14 * 801 * 1025, last = i + 801 * 1025; i < last; i++) masks[i] = 1;
            var turned = Enumerable.Range(0, 8 * 44100).Select(i => (float)(0.15 * Math.Cos(2 * Math.PI * 441 * i / 44100))).ToArray();
            Assert.Less(Away(turned, Separation.FromSpectrum(masks, Separation.Vocals, spectrum), 4096), 1e-4);
        }

        [Test]
        public void ListenerHearsTheTone()
        {
            var tone = Tone(8 * 44100, 44100, 1000);
            var mel = Separation.ToMel(new[] { tone, tone });
            Assert.AreEqual(800 * 128, mel.Length);
            foreach (var (band, value) in listened) Assert.AreEqual(value, mel[400 * 128 + band], 1e-3, band.ToString());
        }

        [Test]
        public void CancelStopsTheWork()
        {
            var sides = new[] { Tone(1000, 44100, 440), Tone(1000, 44100, 440) };
            Assert.Throws<OperationCanceledException>(() => new Separation(new StillModels(1, 1, 1, 1)).Take(sides, new[] { Separation.Vocals }, null, new CancellationToken(true)));
        }

        [Test]
        public void HalvingKeepsHeardTones()
        {
            Assert.Less(Away(Tone(20000, 22050, 3000), Resampling.Halve(Tone(40000, 44100, 3000)), 400), 1e-3);
            Assert.Less(Resampling.Halve(Tone(40000, 44100, 15000)).Skip(400).Take(19000).Max(), 1e-3);
        }

        [Test]
        public void RateChangeKeepsPitch() => Assert.Less(Away(Tone(16000, 16000, 500), Resampling.Change(Tone(44100, 44100, 500), 44100, 16000), 200), 2e-3);

        [Test]
        public void SteadyDrumsGiveSteadyBeats()
        {
            var drums = new float[22050 * 30];
            for (var beat = 0.4; beat < 29.5; beat += 0.5)
                for (var i = 0; i < 1500; i++) drums[(int)(beat * 22050) + i] = (float)(Math.Sin(i * 0.03 + i % 7) * Math.Exp(-i / 300.0));
            var beats = Beats.Find(drums);
            Assert.AreEqual(0.5, Numbers.Median(Numbers.Gaps(beats)), 0.003);
            Assert.Less(Math.Abs(beats[20] - 0.4 - 0.5 * Math.Round((beats[20] - 0.4) / 0.5)), 0.03);
        }

        [Test]
        public void SilenceHasNoBeats() => Assert.Throws<FormatException>(() => Beats.Find(new float[22050 * 10]));

        [Test]
        public void WeightedMedianFollowsWeight() => Assert.AreEqual(5, Numbers.WeightedMedian(new double[] { 5, 1, 2 }, new[] { 3.0, 1, 1 }));
    }
}
