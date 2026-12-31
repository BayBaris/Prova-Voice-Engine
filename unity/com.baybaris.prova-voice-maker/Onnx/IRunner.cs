using System;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Modelleri kartta ya da işlemcide açan ve boş belleği okuyan yer.</summary>
    interface IRunner
    {
        /// <summary>Kartın boş belleği, bayt. Kart yoksa null, okunamıyorsa 0.</summary>
        long? FreeOnCard();

        /// <summary>Bilgisayarın daha verebileceği bellek, bayt.</summary>
        long FreeOnSystem();

        IOpenModel Open(string model, bool onCard);
    }

    interface IOpenModel : IDisposable
    {
        float[][] Run(CancellationToken cancel, (string Name, float[] Values, int[] Shape)[] inputs);
    }
}
