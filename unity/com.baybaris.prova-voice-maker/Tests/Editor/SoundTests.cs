using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace ProvaVoice.Making.Tests
{
    public sealed class SoundTests
    {
        /// <summary>Duyduğunu, istenirse dalga istenirse tayf olarak, olduğu gibi geri veren model.</summary>
        sealed class Echo : IModels
        {
            readonly bool asSpectrum;

            public Echo(bool asSpectrum) => this.asSpectrum = asSpectrum;

            public float[][] Run(string model, params (string Name, float[] Values, int[] Shape)[] inputs)
            {
                float[] wave = inputs[0].Values, spectrum = inputs[1].Values;
                return asSpectrum ? new[] { spectrum, new float[wave.Length] } : new[] { new float[spectrum.Length], wave };
            }

            public void Release(string model) { }
            public void Dispose() { }
        }

        static float[] Tone(int length, int rate, double pitch, double loud = 0.3) => Enumerable.Range(0, length).Select(i => (float)(loud * Math.Sin(2 * Math.PI * pitch * i / rate))).ToArray();

        static double Away(float[] a, float[] b, int edge = 0) => Enumerable.Range(edge, a.Length - 2 * edge).Max(i => Math.Abs(a[i] - b[i]));

        [TestCase(false, 300000)]
        [TestCase(true, 300000)]
        [TestCase(true, 700000)]
        public void PiecesJoinWithoutSeams(bool asSpectrum, int length)
        {
            var sides = new[] { Tone(length, 44100, 440), Tone(length, 44100, 97, 0.1) };
            var made = new Separation(new Echo(asSpectrum)).Take("vocals", sides, 9000, null, CancellationToken.None);
            Assert.Less(Away(sides[0], made[0]), 1e-3);
            Assert.Less(Away(sides[1], made[1]), 1e-3);
        }

        [Test]
        public void CancelStopsTheWork()
        {
            var sides = new[] { Tone(1000, 44100, 440), Tone(1000, 44100, 440) };
            Assert.Throws<OperationCanceledException>(() => new Separation(new Echo(false)).Take("vocals", sides, 0, null, new CancellationToken(true)));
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
