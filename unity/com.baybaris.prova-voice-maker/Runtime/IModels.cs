using System;

namespace ProvaVoice.Making
{
    /// <summary>Hazır modelleri çalıştıran yer; ekran kartıyla nasıl konuşulduğunu motorun geri kalanından ayırır.</summary>
    public interface IModels : IDisposable
    {
        /// <summary>Modeli verilen girdilerle çalıştırır; çıktıları modeldeki sırasıyla verir.</summary>
        float[][] Run(string model, params (string Name, float[] Values, int[] Shape)[] inputs);

        /// <summary>İşi biten modeli bellekten atar.</summary>
        void Release(string model);
    }
}
