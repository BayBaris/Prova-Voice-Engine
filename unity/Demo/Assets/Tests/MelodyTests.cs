using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProvaVoice.Demo.Tests
{
    public class MelodyTests
    {
        static SongMap Song(string keys, params (double start, double end, int lane)[] presses) => new()
        {
            lines = new SongMap.Line[0],
            notes = presses.Select((at, i) => new SongMap.Note { start = at.start, end = at.start + 0.2, height = i / 10f, lead = true }).ToArray(),
            charts = new[]
            {
                new SongMap.Chart { level = "easy", keys = "FJ", presses = new SongMap.Press[0] },
                new SongMap.Chart { level = "medium", keys = keys, presses = presses.Select((at, i) => new SongMap.Press { note = i, lane = at.lane, start = at.start, end = at.end }).ToArray() },
            },
        };

        static Presses Make(params (double start, double end, int lane)[] presses) => Of(Song("DFJK", presses));
        static Presses Of(SongMap map) => new(map, Presses.ChartOf(map, "medium"));

        [Test]
        public void PressCountsOnItsOwnKey()
        {
            var presses = Make((1, 1, 0), (1.1, 1.1, 3));
            Assert.That(presses.Strike(1.01, 3), Is.SameAs(presses.All[1]));
            Assert.That(presses.All[0].Verdict, Is.EqualTo(Verdict.Waiting));
        }

        [Test]
        public void WrongKeyBurnsNoNote()
        {
            var presses = Make((1, 1, 0));
            var play = new MelodyPlay(presses, "DFJK");
            play.Push(2, true, 1);
            Assert.That((presses.All[0].Verdict, play.Wrong(2, 1.1), play.Wrong(2, 1.3), play.Wrong(0, 1.1)), Is.EqualTo((Verdict.Waiting, true, false, false)));
            play.Push(0, true, 1.02);
            Assert.That((presses.All[0].Verdict, play.Wrong(0, 1.03)), Is.EqualTo((Verdict.Perfect, false)));
        }

        [Test]
        public void WrongKeyIsNotMissed()
        {
            var presses = Make((1, 1, 0), (2, 2, 0), (3, 3, 0), (3.3, 3.3, 1));
            presses.Strike(1.05, 2);
            presses.Strike(1.95, 2);
            presses.Strike(2.05, 0);
            presses.Strike(3.5, 2);
            presses.Update(5);
            Assert.That(presses.All.Select(press => press.Verdict), Is.EqualTo(new[] { Verdict.WrongKey, Verdict.Perfect, Verdict.Missed, Verdict.Missed }));
        }

        [Test]
        public void EachWrongPressMarksOneNote()
        {
            var presses = Make((1, 1, 0), (1.1, 1.1, 1), (1.2, 1.2, 0));
            presses.Strike(1, 3);
            presses.Strike(1.1, 3);
            presses.Update(5);
            Assert.That(presses.All.Select(press => press.Verdict), Is.EqualTo(new[] { Verdict.WrongKey, Verdict.WrongKey, Verdict.Missed }));
        }

        [Test]
        public void TwoKeysHoldAtOnce()
        {
            var presses = Make((1, 3, 0), (1.5, 2.5, 3));
            presses.Strike(1, 0);
            presses.Strike(1.5, 3);
            presses.Release(2, 3);
            Assert.That(presses.All.Select(press => press.LetGo), Is.EqualTo(new double?[] { null, 2 }));
            Assert.That(presses.All.Select(press => press.Filled(2.2)), Is.EqualTo(new[] { 1.2, 0.5 }).Within(1e-9));
            presses.Update(4);
            Assert.That(presses.All[0].LetGo, Is.EqualTo(3));
        }

        [Test]
        public void HeldKeyStrikesOnce()
        {
            var presses = Make((1, 1, 1), (1.1, 1.1, 1));
            var play = new MelodyPlay(presses, "DFJK");
            play.Push(1, true, 1);
            play.Push(1, true, 1.1);
            Assert.That(presses.All.Select(press => press.Verdict), Is.EqualTo(new[] { Verdict.Perfect, Verdict.Waiting }));
        }

        [Test]
        public void ShortNoteIsNotHeld()
        {
            var presses = Make((1, 1, 0));
            presses.Strike(1);
            Assert.That((presses.All[0].Holds, presses.All[0].Filled(2)), Is.EqualTo((false, 0.0)));
        }

        [TestCase("FJ", KeyCode.F, 0)]
        [TestCase("FJ", KeyCode.J, 1)]
        [TestCase("FJ", KeyCode.D, -1)]
        [TestCase("DFJK", KeyCode.K, 3)]
        [TestCase("DFJK", KeyCode.Space, -1)]
        [TestCase("DFJK", KeyCode.None, -1)]
        public void KeysComeFromTheMap(string keys, KeyCode key, int lane) => Assert.That(MelodyPlay.LaneOf(keys, key), Is.EqualTo(lane));

        [Test]
        public void UnknownLevelFallsBack()
        {
            var map = Song("DFJK", (1, 1, 0));
            Assert.That((Presses.ChartOf(map, "medium").keys, Presses.ChartOf(map, "hard").level), Is.EqualTo(("DFJK", "easy")));
        }

        [Test]
        public void EveryLevelEndsTogether()
        {
            var map = Song("DFJK", (1, 1, 0), (2, 4, 1), (6, 6, 2));
            Assert.That((Of(map).Start, Of(map).End, new Presses(map, map.charts[0]).End), Is.EqualTo((1.0, 6.2, 6.2)));
        }

        [Test]
        public void CloseNotesShrink()
        {
            var sizes = MelodyPlay.SizesOf(Make((1, 1, 0), (2, 2, 1), (2.1, 2.1, 2)).All);
            Assert.That(sizes, Is.EqualTo(new[] { 34, 14.4f, 14.4f }).Within(0.01f));
        }

        [Test]
        public void SideStandsAcrossTheWay()
        {
            var points = new List<Vector2> { new(0, 0), new(6, 8), new(12, 0) };
            Assert.That(Vector2.Distance(Drawing.SideOf(points, 0), new Vector2(-0.8f, 0.6f)), Is.LessThan(1e-4f));
            Assert.That(Vector2.Distance(Drawing.SideOf(points, 1), new Vector2(0, 1)), Is.LessThan(1e-4f));
        }
    }
}
