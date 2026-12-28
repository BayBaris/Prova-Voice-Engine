using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace ProvaVoice.Making.Tests
{
    public sealed class PlacingTests
    {
        [Test]
        public void OnlyTheMiddleLeavesTheBeat()
        {
            var words = Enumerable.Range(1, 30).Select(at => (double)at).Concat(new[] { 31.1, 32.12 })
                .Select(at => new Word { Text = "I", Start = at, End = at + 0.2, Letters = new[] { at }, Trust = 1 }).ToList();
            Beats.SetTo(new List<List<Word>> { words }, Enumerable.Range(0, 40).Select(beat => (double)beat).ToList(), new Voice(new float[Voice.Rate * 40]), 4);
            Assert.AreEqual(31, words[30].Start, 0.01);
            Assert.AreEqual(32.12, words[31].Start, 0.01);
        }

        [Test]
        public void StrayRepeatReturnsToItsPlace()
        {
            var lines = Enumerable.Range(0, 12).Select(i => new[] { "abc".Substring(i % 3, 1) }).ToList();
            var marks = Enumerable.Range(0, 12).Select(i => new[] { 1.0, 4, 8 }[i % 3] + i / 3 * 10).ToList();
            CollectionAssert.AreEqual(marks, Placing.MendMarks(lines, marks));
            var stray = marks.ToList();
            stray[4] = 12.5;
            CollectionAssert.AreEqual(marks, Placing.MendMarks(lines, stray));
        }
    }
}
