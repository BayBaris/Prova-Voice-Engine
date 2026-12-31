using System.Linq;
using System.Threading;

namespace ProvaVoice.Making.Tests
{
    /// <summary>Şarkının her yerinde her sese aynı payı veren ayırma modeli.</summary>
    sealed class StillModels : IModels
    {
        readonly float[] shares;

        public StillModels(params float[] shares) => this.shares = shares;

        /// <param name="shares">Vokal, davul, bas ve kalanın payı.</param>
        public static float[][] Heard(string model, params float[] shares)
        {
            const int table = 801 * 1025;
            // Ayırıcı sesleri davul, bas, kalan, vokal sırasıyla verir.
            shares = new[] { 1, 2, 3, 0 }.Select(stem => shares[stem]).ToArray();
            return model == "hear" ? new[] { new float[384] } : new[] { shares.SelectMany(share => Enumerable.Repeat(share, 2 * table)).Concat(new float[8 * table]).ToArray() };
        }

        public float[][] Run(string model, CancellationToken cancel, params (string Name, float[] Values, int[] Shape)[] inputs) => Heard(model, shares);
        public void Release(string model) { }
        public void Dispose() { }
    }
}
