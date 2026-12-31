using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProvaVoice.Making
{
    /// <summary>Şarkıyı seslerine ayırır. Dinleyici model her parçayı önce duyar, ayırıcı model duyulanlara bakarak seslerin maskesini çıkarır.</summary>
    sealed class Separation
    {
        public const int Rate = 44100, Drums = 0, Bass = 1, Other = 2, Vocals = 3;
        public const string Listener = "hear", Splitter = "split";
        const int Piece = 8 * Rate, Stride = 6 * Rate, Shared = Piece - Stride, Fade = Piece / 10;
        const int Size = 2048, Hop = Rate / 100, Bins = Size / 2 + 1, Frames = Piece / Hop + 1, Stems = 4;
        const int MelRate = 24000, MelSize = 1024, MelHop = MelRate / 100, MelBands = 128, MelFrames = 800, Depth = 384;
        const float ListeningShare = 0.15f;

        static readonly double[] window = Fourier.Hann(Size);
        static readonly Fourier fourier = new Fourier(Size);

        readonly IModels models;

        public Separation(IModels models) => this.models = models;

        /// <summary>İstenen sesleri, istendiği sırayla ve tek kanala inmiş verir.</summary>
        /// <param name="sides">Sol ve sağ kanal, 44100 Hz.</param>
        /// <param name="stems">Vocals, Drums, Bass ya da Other.</param>
        public float[][] Take(float[][] sides, int[] stems, Action<float> progress, CancellationToken cancel)
        {
            int length = sides[0].Length, edge = length > 2 * Shared ? Shared : 0, stop = length + edge;
            var starts = Enumerable.Range(0, (edge + length + Stride - 1) / Stride).Select(k => k * Stride - edge).ToArray();
            var heard = new float[starts.Length][][];
            for (var k = 0; k < starts.Length; k++)
            {
                cancel.ThrowIfCancellationRequested();
                var piece = Cut(sides, starts[k], Math.Min(Piece, stop - starts[k]));
                heard[k] = models.Run(Listener, cancel, ("mel", ToMel(piece), new[] { 1, MelFrames, MelBands }));
                progress?.Invoke(ListeningShare * (k + 1) / starts.Length);
            }
            models.Release(Listener);

            var made = stems.Select(_ => new float[length]).ToArray();
            var weights = new float[length];
            for (var k = 0; k < starts.Length; k++)
            {
                cancel.ThrowIfCancellationRequested();
                var size = Math.Min(Piece, stop - starts[k]);
                var spectrum = ToSpectrum(Cut(sides, starts[k], size));
                var inputs = heard[k].Select((values, i) => ("r" + i, values, new[] { 1, values.Length / Depth, 1, Depth })).Prepend(("spectrum", spectrum, new[] { 1, 4, Frames, Bins })).ToArray();
                var masks = models.Run(Splitter, cancel, inputs)[0];
                heard[k] = null;
                bool first = k == 0, last = starts[k] + size == stop;
                var sounds = stems.Select(stem => FromSpectrum(masks, stem, spectrum)).ToArray();
                for (var i = Math.Max(0, -starts[k]); i < Math.Min(size, length - starts[k]); i++)
                {
                    var fade = Math.Min(first ? 1 : Math.Min(1, i / (Fade - 1f)), last ? 1 : Math.Min(1, (size - 1 - i) / (Fade - 1f)));
                    weights[starts[k] + i] += fade;
                    for (var stem = 0; stem < stems.Length; stem++) made[stem][starts[k] + i] += fade * sounds[stem][i];
                }
                progress?.Invoke(ListeningShare + (1 - ListeningShare) * (k + 1) / starts.Length);
            }
            models.Release(Splitter);
            foreach (var stem in made)
                for (var i = 0; i < length; i++) stem[i] /= weights[i];
            return made;
        }

        /// <summary>Şarkının bir parçası; şarkının iki ucu ayna gibi katlanarak uzar, kısa kalan son parça da kendi içinde katlanır.</summary>
        static float[][] Cut(float[][] sides, int first, int size) => sides.Select(side =>
        {
            var piece = new float[Piece];
            for (var i = 0; i < size; i++) piece[i] = side[Mirrored(first + i, side.Length)];
            if (size > Piece / 2)
                for (var i = size; i < Piece; i++) piece[i] = piece[Mirrored(i, size)];
            return piece;
        }).ToArray();

        static int Mirrored(int at, int length) => at < 0 ? -at : at >= length ? 2 * (length - 1) - at : at;

        static float[] Widen(float[] sound, int edge)
        {
            var made = new float[sound.Length + 2 * edge];
            for (var i = 0; i < made.Length; i++) made[i] = sound[Mirrored(i - edge, sound.Length)];
            return made;
        }

        /// <summary>Dinleyicinin girdisi: kare kare 128 bandın genlik günlüğü, modelin beklediği ölçekte.</summary>
        internal static float[] ToMel(float[][] piece)
        {
            const double middle = -4.089994845986366, spread = 2.0242277159094813;
            var sound = Resampling.Change(piece[0].Zip(piece[1], (a, b) => (a + b) / 2).ToArray(), Rate, MelRate);
            var bands = Mel.Filters(MelRate, MelSize, MelBands, 0, MelRate / 2);
            var made = new float[MelFrames * MelBands];
            Mel.Walk(Widen(sound, (MelSize - MelHop) / 2), MelSize, MelHop, 0, MelFrames, (frame, real, imaginary) =>
            {
                for (var bin = 0; bin <= MelSize / 2; bin++) real[bin] = Math.Sqrt(real[bin] * real[bin] + imaginary[bin] * imaginary[bin] + 1e-9);
                for (var band = 0; band < MelBands; band++)
                {
                    var (first, row) = (bands.First[band], bands.Weights[band]);
                    double sum = 0;
                    for (var i = 0; i < row.Length; i++) sum += row[i] * real[first + i];
                    made[frame * MelBands + band] = (float)((Math.Log(Math.Max(sum, 1e-5)) - middle) / spread);
                }
            });
            return made;
        }

        /// <summary>Ayırıcının girdisi: [kanal, gerçek ve sanal][kare][perde].</summary>
        internal static float[] ToSpectrum(float[][] piece)
        {
            var made = new float[4 * Frames * Bins];
            for (var side = 0; side < 2; side++)
            {
                var place = 2 * side * Frames * Bins;
                Mel.Walk(Widen(piece[side], Size / 2), Size, Hop, 0, Frames, (frame, real, imaginary) =>
                {
                    for (var bin = 0; bin < Bins; bin++)
                    {
                        made[place + frame * Bins + bin] = (float)real[bin];
                        made[place + (Frames + frame) * Bins + bin] = (float)imaginary[bin];
                    }
                });
            }
            return made;
        }

        /// <summary>Bir sesin maskesini tayfla çarpıp dalgaya çevirir; iki kanalın ortalamasını verir.</summary>
        /// <param name="masks">[gerçek ve sanal][ses][kanal][kare][perde].</param>
        internal static float[] FromSpectrum(float[] masks, int stem, float[] spectrum)
        {
            const int table = Frames * Bins;
            var waves = new double[Frames][];
            Parallel.For(0, Frames, frame =>
            {
                double[] real = waves[frame] = new double[Size], imaginary = new double[Size];
                for (var bin = 0; bin < Bins; bin++)
                {
                    var at = frame * Bins + bin;
                    double r = 0, i = 0;
                    for (var side = 0; side < 2; side++)
                    {
                        float maskReal = masks[(2 * stem + side) * table + at], maskImaginary = masks[(2 * (Stems + stem) + side) * table + at];
                        float mixReal = spectrum[2 * side * table + at], mixImaginary = spectrum[(2 * side + 1) * table + at];
                        r += (maskReal * mixReal - maskImaginary * mixImaginary) / 2;
                        i += (maskReal * mixImaginary + maskImaginary * mixReal) / 2;
                    }
                    if (bin == 0 || bin == Size / 2) (real[bin], imaginary[bin]) = (r, 0);
                    else (real[bin], imaginary[bin], real[Size - bin], imaginary[Size - bin]) = (r, i, r, -i);
                }
                fourier.Run(real, imaginary, true);
            });
            var made = new float[Piece];
            Parallel.For(0, Piece / Hop, block =>
            {
                for (var i = block * Hop; i < (block + 1) * Hop; i++)
                {
                    var at = i + Size / 2;
                    double sum = 0, weight = 0;
                    for (var frame = Math.Max(0, (at - Size) / Hop + 1); frame <= Math.Min(Frames - 1, at / Hop); frame++)
                    {
                        var place = at - frame * Hop;
                        weight += window[place] * window[place];
                        sum += waves[frame][place] * window[place];
                    }
                    made[i] = (float)(sum / Size / weight);
                }
            });
            return made;
        }
    }
}
