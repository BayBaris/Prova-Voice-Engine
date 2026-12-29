using System.IO;
using System.Linq;
using NUnit.Framework;
using ProvaVoice.Making;

namespace ProvaVoice.Demo.Tests
{
    public class PreparationTests
    {
        [TestCase(false, MakingStep.Vocals, 1, "Vokal ayrılıyor")]
        [TestCase(false, MakingStep.Bass, 3, "Bas ayrılıyor")]
        [TestCase(false, MakingStep.Notes, 4, "Notalar bulunuyor")]
        [TestCase(true, MakingStep.Drums, 2, "Davul ayrılıyor")]
        [TestCase(true, MakingStep.Letters, 3, "Harfler dinleniyor")]
        [TestCase(true, MakingStep.Placing, 4, "Heceler yerleştiriliyor")]
        public void StepsAreCountedInOrder(bool worded, MakingStep step, int place, string name) => Assert.That(Preparation.At(worded, step), Is.EqualTo((place, 4, name)));

        [TestCase("", "Şarkı", "Söyleyen", "", true)]
        [TestCase(" \n", "Şarkı", "Söyleyen", "", true)]
        [TestCase("", " Şarkı ", "Söyleyen", "Şarkı\nSöyleyen", false)]
        [TestCase("", "Başka", "Söyleyen", "Şarkı\nSöyleyen", true)]
        [TestCase("", "Şarkı", " ", "", false)]
        [TestCase("", "", "Söyleyen", "", false)]
        [TestCase("la la", "Şarkı", "Söyleyen", "", false)]
        public void ArchiveIsAskedOnce(string lyrics, string title, string artist, string asked, bool asks) => Assert.That(Preparation.AsksFirst(lyrics, title, artist, asked), Is.EqualTo(asks));

        [Test]
        public void OnlyAbsentLyricsGoOn()
        {
            var goes = new[] { Answer.Found, Answer.Absent, Answer.Unreachable, Answer.Stopped }.Where(answer => Preparation.GoesOn(answer, ""));
            Assert.That(goes, Is.EqualTo(new[] { Answer.Absent }));
            Assert.That(Preparation.GoesOn(Answer.Absent, "la la"), Is.False);
        }

        [Test]
        public void MissingModelsAreNamed()
        {
            var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var name in new[] { "vocals", "drums", "tr" }) File.WriteAllText(Path.Combine(folder, name + ".onnx"), "");
                Assert.That(Preparation.Missing(folder, SongMaker.ModelsFor(Language.Turkish)), Is.Empty);
                Assert.That(Preparation.Missing(folder, SongMaker.ModelsFor(Language.English)), Does.Contain("eksik: en.onnx."));
                Assert.That(Preparation.Missing(folder, SongMaker.ModelsFor(null)), Does.Contain("eksik: bass.onnx ve pitches.onnx."));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
