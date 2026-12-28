using System;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Hazırlığın adımları, sırasıyla.</summary>
    public enum MakingStep { Vocals, Drums, Letters, Placing }

    /// <summary>Bir şarkıyı ve sözlerini, hece hece oynanacak haritaya çevirir.</summary>
    public sealed class SongMaker
    {
        const int VocalShift = 15408, DrumShift = 12623;

        readonly IModels models;

        public SongMaker(IModels models) => this.models = models;

        /// <summary>Uzun sürer, oyunun ana iş parçacığında çağrılmaz. Söz duyulmaz ya da okunmazsa FormatException verir.</summary>
        /// <param name="left">Sol kanal; tek kanallı seste sağla aynıdır.</param>
        /// <param name="lyrics">Düz söz ya da satır zamanlı .lrc.</param>
        /// <param name="progress">Adım ve o adımın ne kadarının bittiği, 0 ile 1 arası.</param>
        public MadeSong Make(float[] left, float[] right, int rate, string lyrics, Language language, Action<MakingStep, float> progress = null, CancellationToken cancel = default) =>
            Make(left, right, rate, lyrics, language, VocalShift, DrumShift, progress, cancel);

        internal MadeSong Make(float[] left, float[] right, int rate, string lyrics, Language language, int vocalShift, int drumShift, Action<MakingStep, float> progress, CancellationToken cancel)
        {
            var sides = new[] { left, right }.Select(side => Resampling.Change(side, rate, Separation.Rate)).ToArray();
            float[] Take(string model, int shift, MakingStep step)
            {
                var taken = new Separation(models).Take(model, sides, shift, part => progress?.Invoke(step, part), cancel);
                models.Release(model);
                return taken[0].Zip(taken[1], (a, b) => (a + b) / 2).ToArray();
            }
            var vocals = Take("vocals", vocalShift, MakingStep.Vocals);
            var drums = Take("drums", drumShift, MakingStep.Drums);
            var letters = Hearing.Letters(models, language.Code, vocals, Separation.Rate, language.Columns, part => progress?.Invoke(MakingStep.Letters, part), cancel);
            models.Release(language.Code);
            progress?.Invoke(MakingStep.Placing, 0);
            return Mapping.Make(lyrics, language, Resampling.Halve(vocals), Resampling.Halve(drums), drums, Separation.Rate, letters);
        }
    }
}
