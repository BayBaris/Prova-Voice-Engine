using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using ProvaVoice.Making;
using UnityEngine;

namespace ProvaVoice.Demo.Tests
{
    public class PreparationTests
    {
        [TestCase(false, MakingStep.Stems, 1, 2, "Sesler ayrılıyor")]
        [TestCase(false, MakingStep.Notes, 2, 2, "Notalar bulunuyor")]
        [TestCase(true, MakingStep.Stems, 1, 3, "Sesler ayrılıyor")]
        [TestCase(true, MakingStep.Letters, 2, 3, "Harfler dinleniyor")]
        [TestCase(true, MakingStep.Placing, 3, 3, "Heceler yerleştiriliyor")]
        public void StepsAreCountedInOrder(bool worded, MakingStep step, int place, int count, string name) => Assert.That(Preparation.At(worded, step), Is.EqualTo((place, count, name)));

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

        [TestCase(WorkDevice.Undecided, CardProblem.None, "Ekran kartına bakılıyor.")]
        [TestCase(WorkDevice.Card, CardProblem.None, "Ekran kartın yalnız bu şarkı hazırlanırken çalışır")]
        [TestCase(WorkDevice.Processor, CardProblem.NoCard, "Uygun ekran kartı bulunamadı, işlemciyle sürüyor. Daha uzun sürecek")]
        [TestCase(WorkDevice.Processor, CardProblem.LowMemory, "Ekran kartının belleği yetmedi, işlemciyle sürüyor. Daha uzun sürecek")]
        [TestCase(WorkDevice.Processor, CardProblem.Fault, "Ekran kartı hata verdi, işlemciyle sürüyor. Daha uzun sürecek")]
        public void SlowerWorkIsExplained(WorkDevice device, CardProblem problem, string start) => Assert.That(Preparation.Pace(new WorkPlace(device, problem)), Does.StartWith(start));

        [Test]
        public void MissingModelsAreNamed()
        {
            var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var name in new[] { "hear", "split", "tr" }) File.WriteAllText(Path.Combine(folder, name + ".onnx"), "");
                Assert.That(Preparation.Missing(folder, SongMaker.ModelsFor(Language.Turkish)), Is.Empty);
                Assert.That(Preparation.Missing(folder, SongMaker.ModelsFor(Language.English)), Does.Contain("eksik: en.onnx."));
                Assert.That(Preparation.Missing(folder, SongMaker.ModelsFor(null)), Does.Contain("eksik: pitches.onnx."));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void RealModelRuns()
        {
            var folder = Path.Combine(Application.streamingAssetsPath, "ProvaVoice");
            if (!File.Exists(Path.Combine(folder, "pitches.onnx"))) Assert.Ignore("Motorun modelleri hazırlanmamış.");
            using var models = new OnnxModels(folder);
            var heard = models.Run("pitches", CancellationToken.None, ("seen", new float[264 * 1024], new[] { 264, 1024 }));
            Assert.That(heard[0].Length, Is.EqualTo(71 * 1024));
            Assert.That(models.Place.Device, Is.Not.EqualTo(WorkDevice.Undecided));
            Debug.Log($"{models.Place.Device} {models.Place.Problem}");
        }
    }
}
