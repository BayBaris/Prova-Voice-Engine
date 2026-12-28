using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace ProvaVoice.Making.Tests
{
    public sealed class TextTests
    {
        static string Cut(Language language, string word)
        {
            var starts = language.SyllableStarts(word);
            return string.Join("|", starts.Select((at, i) => word.Substring(at, (i + 1 < starts.Count ? starts[i + 1] : word.Length) - at)));
        }

        [TestCase("akşamüstü", "ak|şa|müs|tü")]
        [TestCase("Güneş'i", "Gü|ne|ş'i")]
        [TestCase("İstanbul", "İs|tan|bul")]
        [TestCase("bir", "bir")]
        public void TurkishWordsAreCut(string word, string cut) => Assert.AreEqual(cut, Cut(Language.Turkish, word));

        [TestCase("something", "some|thing")]
        [TestCase("control", "con|trol")]
        [TestCase("playing", "play|ing")]
        [TestCase("there's", "there's")]
        [TestCase("wonderland", "won|der|land")]
        public void EnglishWordsAreCut(string word, string cut) => Assert.AreEqual(cut, Cut(Language.English, word));

        [Test]
        public void LanguageIsGuessed()
        {
            Assert.AreSame(Language.Turkish, Language.Of("Gölgen uzarken"));
            Assert.AreSame(Language.English, Language.Of("If the world was ending"));
        }

        [Test]
        public void HeadingsAreSkipped()
        {
            var lines = Lyrics.ReadPlain("[Nakarat]\r\nGel (gel) gör, beni\r\n\r\nSonra...", Language.Turkish);
            CollectionAssert.AreEqual(new[] { "Gel gör beni", "Sonra" }, lines.Select(line => string.Join(" ", line)));
        }

        [Test]
        public void StampsAreRead()
        {
            var lines = Lyrics.ReadStamped("[ti:Şarkı]\n[01:02.50] Gel gör\n[01:05.00]", Language.Turkish);
            Assert.AreEqual(62.5, lines[0].Start);
            Assert.AreEqual(0, lines[1].Words.Length);
        }

        [Test]
        public void UnreadableWordIsRefused() => Assert.Throws<FormatException>(() => Lyrics.ReadPlain("Gel 1987 gör", Language.Turkish));

        [Test]
        public void JsonKeepsQuotes()
        {
            var song = new MadeSong { Language = "tr", Duration = 1.5, Beats = new List<double> { 0.25 }, BeatParts = 4, Lines = new List<MadeSong.Line>() };
            StringAssert.Contains("\"title\": \"a \\\"b\\\"\", \"artist\": \"\"", song.ToJson("x", "a \"b\"", null));
            StringAssert.Contains("\"beats\": [0.25]", song.ToJson("x", "y", "z"));
        }
    }
}
