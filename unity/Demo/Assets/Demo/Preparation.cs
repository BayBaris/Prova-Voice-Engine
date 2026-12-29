using System;
using System.IO;
using System.Linq;
using ProvaVoice.Making;

namespace ProvaVoice.Demo
{
    /// <summary>Söz arşivinin cevabı; Stopped, arama yarıda kaldı demektir.</summary>
    enum Answer { Found, Absent, Unreachable, Stopped }

    /// <summary>Şarkı hazırlanmadan önceki kararlar ve hazırlığın adımları; söz varsa ve yoksa farklıdır.</summary>
    static class Preparation
    {
        static readonly (MakingStep Step, string Name)[]
            sung = { (MakingStep.Vocals, "Vokal ayrılıyor"), (MakingStep.Drums, "Davul ayrılıyor"), (MakingStep.Letters, "Harfler dinleniyor"), (MakingStep.Placing, "Heceler yerleştiriliyor") },
            wordless = { (MakingStep.Vocals, "Vokal ayrılıyor"), (MakingStep.Drums, "Davul ayrılıyor"), (MakingStep.Bass, "Bas ayrılıyor"), (MakingStep.Notes, "Notalar bulunuyor") };

        public static bool Worded(string lyrics) => lyrics.Trim() != "";
        public static bool Named(string title, string artist) => title.Trim() != "" && artist.Trim() != "";

        /// <summary>Arşive sorulan şarkının adı; aynı şarkı ikinci kez aranmasın diye saklanır.</summary>
        public static string Wanted(string title, string artist) => title.Trim() + "\n" + artist.Trim();

        /// <summary>Söz kutusu boşsa ve sözü daha aranmadıysa, notalara geçmeden önce arşive bakılır.</summary>
        public static bool AsksFirst(string lyrics, string title, string artist, string asked) => !Worded(lyrics) && Named(title, artist) && asked != Wanted(title, artist);

        /// <summary>Arşivin cevabından sonra iş kendiliğinden başlasın mı; başlamazsa oyuncu düğmeye yeniden basar.</summary>
        public static bool GoesOn(Answer answer, string lyrics) => answer == Answer.Absent && !Worded(lyrics);

        /// <summary>Adımın kaçıncı olduğu, toplamı ve ekranda yazan adı.</summary>
        public static (int Place, int Count, string Name) At(bool worded, MakingStep step)
        {
            var steps = worded ? sung : wordless;
            var place = Array.FindIndex(steps, each => each.Step == step);
            return (place + 1, steps.Length, steps[place].Name);
        }

        /// <summary>Eksik modelleri adıyla söyler; hepsi yerindeyse boş döner.</summary>
        /// <param name="language">Sözün dili (tr, en); sözsüz şarkıda null.</param>
        public static string Missing(string folder, string language)
        {
            var needed = language != null ? new[] { "vocals", "drums", language } : new[] { "vocals", "drums", "bass", "pitches" };
            var gone = needed.Select(name => name + ".onnx").Where(name => !File.Exists(Path.Combine(folder, name))).ToArray();
            if (gone.Length == 0) return "";
            var names = gone.Length == 1 ? gone[0] : string.Join(", ", gone.Take(gone.Length - 1)) + " ve " + gone[^1];
            return $"Motorun modelleri eksik: {names}. Önce motorun klasöründe models komutu çalıştırılmalı.";
        }
    }
}
