using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.ML.OnnxRuntime;

namespace ProvaVoice.Making
{
    /// <summary>Klasördeki modelleri ONNX Runtime ile açar.</summary>
    sealed class OnnxRunner : IRunner
    {
        readonly string folder;

        public OnnxRunner(string folder) => this.folder = folder;

        public long? FreeOnCard() => FreeMemory.OnCard();

        public long FreeOnSystem() => FreeMemory.OnSystem();

        public IOpenModel Open(string model, bool onCard)
        {
            var path = Path.Combine(folder, model + ".onnx");
            if (!File.Exists(path)) throw new FileNotFoundException($"{model}.onnx eksik. Motorun klasöründe models komutu çalıştırılınca hazırlanır.", path);
            using var options = new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
            if (onCard) UseCard(options);
            // İşlemcide ara değerlerin yeri hemen geri verilir; biriktirilirse ayırma iki kat bellek tutuyor.
            else options.EnableCpuMemArena = false;
            return new OpenModel(new InferenceSession(path, options));
        }

        static void UseCard(SessionOptions options)
        {
            (options.EnableMemoryPattern, options.ExecutionMode) = (false, ExecutionMode.ORT_SEQUENTIAL);
            // Birleştirme açıkken DirectML ses ayırma modelini kat kat yavaş çalıştırıyor.
            options.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1");
            options.AppendExecutionProvider("DML", new Dictionary<string, string> { ["performance_preference"] = "high_performance", ["device_filter"] = "gpu" });
        }

        sealed class OpenModel : IOpenModel
        {
            readonly InferenceSession session;

            public OpenModel(InferenceSession session) => this.session = session;

            public float[][] Run(CancellationToken cancel, (string Name, float[] Values, int[] Shape)[] inputs)
            {
                var values = inputs.Select(input => OrtValue.CreateTensorValueFromMemory(input.Values, Array.ConvertAll(input.Shape, side => (long)side))).ToList();
                try
                {
                    // Vazgeçilen iş hata diye günlüğe yazılmasın; gerçek hata zaten istisna olarak çıkar.
                    using var wish = new RunOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL };
                    using var stop = cancel.Register(() => wish.Terminate = true);
                    using var output = session.Run(wish, inputs.Select(input => input.Name).ToList(), values, session.OutputNames);
                    return output.Select(each => each.GetTensorDataAsSpan<float>().ToArray()).ToArray();
                }
                catch (OnnxRuntimeException) when (cancel.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancel);
                }
                finally
                {
                    foreach (var value in values) value.Dispose();
                }
            }

            public void Dispose() => session.Dispose();
        }
    }
}
