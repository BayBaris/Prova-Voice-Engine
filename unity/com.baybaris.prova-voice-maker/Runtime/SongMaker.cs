using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Hazırlığın adımları. Sözlü şarkı vokal, davul, harfler ve yerleştirmeden; sözsüz şarkı vokal, davul, bas ve notalardan geçer.</summary>
    public enum MakingStep { Vocals, Drums, Letters, Placing, Bass, Notes }

    /// <summary>Bir şarkıyı, hece hece ya da nota nota oynanacak haritaya çevirir.</summary>
    public sealed class SongMaker
    {
        const int VocalShift = 15408, DrumShift = 12623, BassShift = 14101;

        readonly IModels models;

        public SongMaker(IModels models) => this.models = models;

        /// <summary>Hazırlığın açacağı modeller; sözsüz şarkıda dil boştur.</summary>
        public static string[] ModelsFor(Language language) => language != null ? new[] { "vocals", "drums", language.Code } : new[] { "vocals", "drums", "bass", NoteHearing.Model };

        /// <summary>Uzun sürer, oyunun ana iş parçacığında çağrılmaz. Söz duyulmaz ya da okunmazsa FormatException verir.</summary>
        /// <param name="left">Sol kanal; tek kanallı seste sağla aynıdır.</param>
        /// <param name="lyrics">Düz söz ya da satır zamanlı .lrc.</param>
        /// <param name="progress">Adım ve o adımın ne kadarının bittiği, 0 ile 1 arası.</param>
        public MadeSong Make(float[] left, float[] right, int rate, string lyrics, Language language, Action<MakingStep, float> progress = null, CancellationToken cancel = default) =>
            Make(left, right, rate, lyrics, language, VocalShift, DrumShift, progress, cancel);

        internal MadeSong Make(float[] left, float[] right, int rate, string lyrics, Language language, int vocalShift, int drumShift, Action<MakingStep, float> progress, CancellationToken cancel)
        {
            var sides = SidesOf(left, right, rate);
            var vocals = Take("vocals", sides, vocalShift, MakingStep.Vocals, progress, cancel);
            var drums = Take("drums", sides, drumShift, MakingStep.Drums, progress, cancel);
            var letters = Hearing.Letters(models, language.Code, vocals, Separation.Rate, language.Columns, part => progress?.Invoke(MakingStep.Letters, part), cancel);
            models.Release(language.Code);
            progress?.Invoke(MakingStep.Placing, 0);
            return Mapping.Make(lyrics, language, Resampling.Halve(vocals), Resampling.Halve(drums), drums, Separation.Rate, letters);
        }

        /// <summary>Sözü olmayan şarkının haritasını notalardan çıkarır. Uzun sürer, oyunun ana iş parçacığında çağrılmaz. Basılacak nota duyulmazsa FormatException verir.</summary>
        /// <param name="left">Sol kanal; tek kanallı seste sağla aynıdır.</param>
        /// <param name="progress">Adım ve o adımın ne kadarının bittiği, 0 ile 1 arası.</param>
        public MadeSong MakeWordless(float[] left, float[] right, int rate, Action<MakingStep, float> progress = null, CancellationToken cancel = default) =>
            MakeWordless(left, right, rate, VocalShift, DrumShift, BassShift, progress, cancel);

        internal MadeSong MakeWordless(float[] left, float[] right, int rate, int vocalShift, int drumShift, int bassShift, Action<MakingStep, float> progress, CancellationToken cancel) =>
            WordlessMapping.Make(StemsOf(SidesOf(left, right, rate), vocalShift, drumShift, bassShift, progress, cancel), part => progress?.Invoke(MakingStep.Notes, part), cancel, models);

        /// <summary>Şarkıyı seslerine ayırır; ayrı durur ki tam hızlı sesler notalar aranırken bellekte kalmasın.</summary>
        List<(string Source, float[] Sound)> StemsOf(float[][] sides, int vocalShift, int drumShift, int bassShift, Action<MakingStep, float> progress, CancellationToken cancel)
        {
            var vocals = Take("vocals", sides, vocalShift, MakingStep.Vocals, progress, cancel);
            var drums = Take("drums", sides, drumShift, MakingStep.Drums, progress, cancel);
            var bass = Take("bass", sides, bassShift, MakingStep.Bass, progress, cancel);
            var rest = new float[vocals.Length];
            for (var i = 0; i < rest.Length; i++) rest[i] = (sides[0][i] + sides[1][i]) / 2 - vocals[i] - drums[i] - bass[i];
            return new[] { ("drums", drums), ("bass", bass), ("vocals", vocals), ("other", rest) }.Select(stem => (stem.Item1, Resampling.Halve(stem.Item2))).ToList();
        }

        static float[][] SidesOf(float[] left, float[] right, int rate) => new[] { left, right }.Select(side => Resampling.Change(side, rate, Separation.Rate)).ToArray();

        /// <summary>Şarkıdan tek bir sesi ayırır ve tek kanala indirir.</summary>
        float[] Take(string model, float[][] sides, int shift, MakingStep step, Action<MakingStep, float> progress, CancellationToken cancel)
        {
            var taken = new Separation(models).Take(model, sides, shift, part => progress?.Invoke(step, part), cancel);
            models.Release(model);
            return taken[0].Zip(taken[1], (a, b) => (a + b) / 2).ToArray();
        }
    }
}
