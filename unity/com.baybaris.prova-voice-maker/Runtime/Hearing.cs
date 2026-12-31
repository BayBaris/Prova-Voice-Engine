using System;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Vokalin her 20 ms'sinde hangi harfin duyulduğunu bulur.</summary>
    static class Hearing
    {
        const int Rate = 16000, Step = 320, Chunk = 20 * Rate, Edge = 2 * Rate;

        public static float[][] Letters(IModels models, string model, float[] vocals, int rate, int[] columns, Action<float> progress, CancellationToken cancel)
        {
            var sound = Resampling.Change(vocals, rate, Rate);
            var pieces = (sound.Length + Chunk - 1) / Chunk;
            var made = new float[pieces * (Chunk / Step)][];
            for (var piece = 0; piece < pieces; piece++)
            {
                cancel.ThrowIfCancellationRequested();
                var heard = new float[Chunk + 2 * Edge];
                var first = piece * Chunk - Edge;
                for (var i = Math.Max(0, -first); i < Math.Min(heard.Length, sound.Length - first); i++) heard[i] = sound[first + i];
                var mean = heard.Average(value => (double)value);
                var spread = Math.Sqrt(heard.Sum(value => (value - mean) * (value - mean)) / (heard.Length - 1)) + 1e-5;
                for (var i = 0; i < heard.Length; i++) heard[i] = (float)((heard[i] - mean) / spread);
                var output = models.Run(model, cancel, ("sound", heard, new[] { 1, heard.Length }))[0];
                var width = output.Length / ((heard.Length - 80) / Step);
                for (var i = 0; i < Chunk / Step; i++) made[piece * (Chunk / Step) + i] = columns.Select(column => output[(Edge / Step + i) * width + column]).ToArray();
                progress?.Invoke((piece + 1f) / pieces);
            }
            return made;
        }
    }
}
