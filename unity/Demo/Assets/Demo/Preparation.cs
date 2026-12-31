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
            sung = { (MakingStep.Stems, "Sesler ayrılıyor"), (MakingStep.Letters, "Harfler dinleniyor"), (MakingStep.Placing, "Heceler yerleştiriliyor") },
            wordless = { (MakingStep.Stems, "Sesler ayrılıyor"), (MakingStep.Notes, "Notalar bulunuyor") };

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

        /// <summary>İşin nerede yapıldığı ve ne kadar süreceği.</summary>
        public static string Pace(WorkPlace place) => place.Device switch
        {
            WorkDevice.Undecided => "Ekran kartına bakılıyor.",
            WorkDevice.Card => "Ekran kartın yalnız bu şarkı hazırlanırken çalışır, bitince durur. Hızlı bir kartta yaklaşık bir dakika sürer.",
            _ => place.Problem switch
            {
                CardProblem.NoCard => "Uygun ekran kartı bulunamadı, işlemciyle sürüyor.",
                CardProblem.LowMemory => "Ekran kartının belleği yetmedi, işlemciyle sürüyor.",
                CardProblem.Fault => "Ekran kartı hata verdi, işlemciyle sürüyor.",
                _ => "İşlemciyle sürüyor.",
            } + " Daha uzun sürecek, dört dakikalık şarkıda 20 dakikayı bulabilir.",
        };

        /// <summary>Eksik modelleri adıyla söyler; hepsi yerindeyse boş döner.</summary>
        public static string Missing(string folder, string[] needed)
        {
            var gone = needed.Select(name => name + ".onnx").Where(name => !File.Exists(Path.Combine(folder, name))).ToArray();
            if (gone.Length == 0) return "";
            var names = gone.Length == 1 ? gone[0] : string.Join(", ", gone.Take(gone.Length - 1)) + " ve " + gone[^1];
            return $"Motorun modelleri eksik: {names}. Önce motorun klasöründe models komutu çalıştırılmalı.";
        }
    }
}
