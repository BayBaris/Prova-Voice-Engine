using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace ProvaVoice.Tests
{
    public class SongMapTests
    {
        const string Small = @"{""format"":""song-map"",""version"":1,""id"":""ornek"",""title"":""Örnek"",""artist"":"""",""language"":""tr"",
            ""duration"":5.0,""beats"":[-0.1,0.5,1.0],""beatParts"":4,""lines"":[{""start"":1.0,""end"":2.75,""words"":[
            {""text"":""ışık"",""start"":1.0,""end"":2.75,""trust"":0.9,""syllables"":[{""text"":""ı"",""start"":1.0,""end"":1.25},{""text"":""şık"",""start"":1.25,""end"":2.75}]}]}]}";

        [Test]
        public void MapIsRead()
        {
            var map = SongMap.Read(Small);
            var word = map.lines[0].words[0];
            Assert.That((map.title, map.duration, map.beatParts, map.beats[0]), Is.EqualTo(("Örnek", 5.0, 4, -0.1)));
            Assert.That(word.syllables.Select(part => part.text), Is.EqualTo(new[] { "ı", "şık" }));
            Assert.That(word.syllables[1].Length, Is.EqualTo(1.5));
        }

        [TestCase("{}")]
        [TestCase("bozuk")]
        [TestCase(@"{""format"":""song-map"",""version"":2}")]
        public void UnknownMapIsRefused(string json) => Assert.Throws<FormatException>(() => SongMap.Read(json));

        [Test]
        public void MissingFolderHasNoSongs() => Assert.That(SongFolder.List(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())), Is.Empty);

        [Test]
        public void OnlyWholeSongsAreListed()
        {
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                foreach (var name in new[] { "tam", "sessiz" })
                {
                    Directory.CreateDirectory(Path.Combine(root, name));
                    File.WriteAllText(Path.Combine(root, name, "map.json"), Small);
                }
                File.WriteAllText(Path.Combine(root, "tam", "audio.ogg"), "");
                Assert.That(SongFolder.List(root).Select(song => Path.GetFileName(song.Path)), Is.EqualTo(new[] { "tam" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
