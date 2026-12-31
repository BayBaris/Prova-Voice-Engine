using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Hazırlığın adımları. İkisi de seslere ayırmayla başlar; sözlü şarkı harfler ve yerleştirmeyle, sözsüz şarkı notalarla sürer.</summary>
    public enum MakingStep { Stems, Letters, Placing, Notes }

    /// <summary>Bir şarkıyı, hece hece ya da nota nota oynanacak haritaya çevirir.</summary>
    public sealed class SongMaker
    {
        readonly IModels models;

        public SongMaker(IModels models) => this.models = models;

        /// <summary>Hazırlığın açacağı modeller; sözsüz şarkıda dil boştur.</summary>
        public static string[] ModelsFor(Language language) => new[] { Separation.Listener, Separation.Splitter, language?.Code ?? NoteHearing.Model };

        /// <summary>Uzun sürer, oyunun ana iş parçacığında çağrılmaz. Söz duyulmaz ya da okunmazsa FormatException, vazgeçilince OperationCanceledException verir.</summary>
        /// <param name="left">Sol kanal; tek kanallı seste sağla aynıdır.</param>
        /// <param name="lyrics">Düz söz ya da satır zamanlı .lrc.</param>
        /// <param name="progress">Adım ve o adımın ne kadarının bittiği, 0 ile 1 arası.</param>
        public MadeSong Make(float[] left, float[] right, int rate, string lyrics, Language language, Action<MakingStep, float> progress = null, CancellationToken cancel = default)
        {
            var lines = Lyrics.Read(lyrics, language);
            var stems = StemsOf(left, right, rate, new[] { Separation.Vocals, Separation.Drums }, progress, cancel);
            var (vocals, drums) = (stems[0], stems[1]);
            var letters = Hearing.Letters(models, language.Code, vocals, Separation.Rate, language.Columns, part => progress?.Invoke(MakingStep.Letters, part), cancel);
            models.Release(language.Code);
            progress?.Invoke(MakingStep.Placing, 0);
            return Mapping.Make(lines, language, Resampling.Halve(vocals), Resampling.Halve(drums), drums, Separation.Rate, letters, cancel);
        }

        /// <summary>Sözü olmayan şarkının haritasını notalardan çıkarır. Uzun sürer, oyunun ana iş parçacığında çağrılmaz. Basılacak nota duyulmazsa FormatException, vazgeçilince OperationCanceledException verir.</summary>
        /// <param name="left">Sol kanal; tek kanallı seste sağla aynıdır.</param>
        /// <param name="progress">Adım ve o adımın ne kadarının bittiği, 0 ile 1 arası.</param>
        public MadeSong MakeWordless(float[] left, float[] right, int rate, Action<MakingStep, float> progress = null, CancellationToken cancel = default) =>
            WordlessMapping.Make(HalvesOf(left, right, rate, progress, cancel), part => progress?.Invoke(MakingStep.Notes, part), cancel, models);

        /// <summary>Şarkının dört sesi, yarı hızda; ayrı durur ki tam hızlı sesler notalar aranırken bellekte kalmasın.</summary>
        List<(string Source, float[] Sound)> HalvesOf(float[] left, float[] right, int rate, Action<MakingStep, float> progress, CancellationToken cancel)
        {
            var stems = StemsOf(left, right, rate, new[] { Separation.Drums, Separation.Bass, Separation.Vocals, Separation.Other }, progress, cancel);
            return new[] { "drums", "bass", "vocals", "other" }.Zip(stems, (source, sound) => (source, Resampling.Halve(sound))).ToList();
        }

        float[][] StemsOf(float[] left, float[] right, int rate, int[] stems, Action<MakingStep, float> progress, CancellationToken cancel)
        {
            var sides = new[] { left, right }.Select(side => Resampling.Change(side, rate, Separation.Rate)).ToArray();
            return new Separation(models).Take(sides, stems, part => progress?.Invoke(MakingStep.Stems, part), cancel);
        }
    }
}
