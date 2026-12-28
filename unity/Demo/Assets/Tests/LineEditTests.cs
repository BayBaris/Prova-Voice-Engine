using System.Linq;
using NUnit.Framework;

namespace ProvaVoice.Demo.Tests
{
    public class LineEditTests
    {
        static SongMap.Line Line(params double[] cuts) => new()
        {
            words = new[] { new SongMap.Word { syllables = Enumerable.Range(0, cuts.Length - 1).Select(i => new SongMap.Syllable { text = "la", start = cuts[i], end = cuts[i + 1] }).ToArray() } },
        };

        static SongMap Song() => new() { duration = 10, lines = new[] { Line(1, 1.5, 2), Line(2, 2.5, 3), Line(5, 6) } };

        [Test]
        public void MovedStartPullsTheJoinedEnd()
        {
            var map = Song();
            new LineEdit(map).Move(0, 1, Side.Start, 1.7, 0);
            Assert.That(map.lines[0].words[0].syllables.Select(part => (part.start, part.end)), Is.EqualTo(new[] { (1.0, 1.7), (1.7, 2.0) }));
        }

        [Test]
        public void SyllablesNeverOverlap()
        {
            var map = Song();
            var edit = new LineEdit(map);
            edit.Move(1, 1, Side.Whole, 8, 8.5);
            edit.Move(0, 0, Side.End, 0, 9);
            edit.Shift(2, -4);
            var all = map.lines.SelectMany(line => line.words).SelectMany(word => word.syllables).ToList();
            Assert.That(all.Zip(all.Skip(1), (a, b) => a.end <= b.start && a.end > a.start), Is.All.True);
        }

        [Test]
        public void ShiftMovesTheWholeLine()
        {
            var map = Song();
            new LineEdit(map).Shift(2, 0.25);
            Assert.That((map.lines[2].start, map.lines[2].end, map.lines[2].words[0].start), Is.EqualTo((5.25, 6.25, 5.25)));
        }

        [Test]
        public void UndoBringsTimesBack()
        {
            var map = Song();
            var edit = new LineEdit(map);
            edit.Keep();
            edit.Put(1, new[] { (2.2, 2.4), (2.6, 9.0) });
            Assert.That(map.lines[1].end, Is.EqualTo(5));
            edit.Undo();
            Assert.That((map.lines[1].start, map.lines[1].end), Is.EqualTo((2.0, 3.0)));
            Assert.That(edit.CanUndo, Is.False);
        }

        [Test]
        public void TapsBecomeSyllables()
        {
            var taps = new LineTaps(3);
            foreach (var (down, up) in new[] { (1.0, 1.1), (1.3, 2.0), (2.5, 2.6) })
            {
                Assert.That(taps.Done, Is.False);
                taps.Down(down);
                taps.Up(up);
            }
            Assert.That(taps.Done, Is.True);
            Assert.That(taps.Times().Select(part => System.Math.Round(part.End, 2)), Is.EqualTo(new[] { 1.3, 2.0, 2.92 }));
        }

        [TestCase("Kuzey Rüzgârı - Uzun Yol (Lyrics Video)", "Kuzey Rüzgârı", "Uzun Yol")]
        [TestCase("Kayıt_01", "", "Kayıt 01")]
        public void NamesComeFromTheFile(string file, string artist, string title) => Assert.That(AddScreen.NamesOf(file), Is.EqualTo((artist, title)));

        [TestCase("Işıklı Çağrı", "isikli-cagri")]
        [TestCase("Don't Look Back!", "don-t-look-back")]
        public void FolderNamesArePlain(string title, string plain) => Assert.That(LyricArchive.Plain(title), Is.EqualTo(plain));

        [Test]
        public void ClosestRecordIsPicked()
        {
            const string json = @"[{""trackName"":""Yağmur"",""artistName"":""Başkası"",""duration"":200,""plainLyrics"":""a""},{""trackName"":""Yağmur"",""artistName"":""Kuzey Rüzgârı"",""duration"":300,""plainLyrics"":""b""},
                {""trackName"":""Yağmur"",""artistName"":""Kuzey Rüzgârı"",""duration"":281,""plainLyrics"":""c""}]";
            Assert.That(LyricArchive.Pick(json, "yağmur", "Kuzey Ruzgari", 279), Is.EqualTo("c"));
            Assert.That(LyricArchive.Pick("[]", "yağmur", "Kuzey", 279), Is.Null);
        }
    }
}
