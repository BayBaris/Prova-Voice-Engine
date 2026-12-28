using System.Linq;
using NUnit.Framework;

namespace ProvaVoice.Demo.Tests
{
    public class PressesTests
    {
        static Presses Make(params (double start, double end)[] syllables) => new(new SongMap
        {
            lines = new[]
            {
                new SongMap.Line { words = syllables.Select(at => new SongMap.Word { syllables = new[] { new SongMap.Syllable { text = "la", start = at.start, end = at.end } } }).ToArray() },
            },
        });

        [TestCase(1.03, Verdict.Perfect)]
        [TestCase(0.9, Verdict.Early)]
        [TestCase(1.1, Verdict.Late)]
        public void PressIsJudged(double at, Verdict verdict) => Assert.That(Make((1, 1.3)).Strike(at).Verdict, Is.EqualTo(verdict));

        [Test]
        public void FarPressHitsNothing()
        {
            var presses = Make((1, 1.3));
            Assert.That(presses.Strike(0.5), Is.Null);
            Assert.That(presses.All[0].Verdict, Is.EqualTo(Verdict.Waiting));
        }

        [Test]
        public void PressTakesTheNearestSyllable()
        {
            var presses = Make((1, 1.2), (1.2, 1.4));
            Assert.That(presses.Strike(1.13), Is.SameAs(presses.All[1]));
            Assert.That(presses.Strike(1.15), Is.SameAs(presses.All[0]));
        }

        [Test]
        public void UnpressedSyllableIsMissed()
        {
            var presses = Make((1, 1.3), (3, 3.3));
            presses.Update(1.5);
            Assert.That(presses.All.Select(press => press.Verdict), Is.EqualTo(new[] { Verdict.Missed, Verdict.Waiting }));
        }

        [Test]
        public void HoldEndsWithTheVoice()
        {
            var presses = Make((1, 3), (4, 6));
            presses.Strike(1);
            presses.Release(2);
            presses.Strike(4);
            presses.Update(7);
            Assert.That(presses.All.Select(press => press.LetGo), Is.EqualTo(new double?[] { 2, 6 }));
        }

        [Test]
        public void ShortSyllableIsNotHeld()
        {
            var presses = Make((1, 1.3));
            presses.Strike(1);
            presses.Release(1.1);
            Assert.That((presses.All[0].Held, presses.All[0].LetGo), Is.EqualTo((false, (double?)null)));
        }
    }
}
