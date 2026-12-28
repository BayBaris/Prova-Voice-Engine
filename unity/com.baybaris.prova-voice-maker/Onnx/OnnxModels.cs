using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.ML.OnnxRuntime;

namespace ProvaVoice.Making
{
    /// <summary>Modelleri ONNX Runtime ile çalıştırır: varsa her markanın ekran kartında, yoksa işlemcide.</summary>
    public sealed class OnnxModels : IModels
    {
        readonly string folder;
        readonly Dictionary<string, InferenceSession> open = new Dictionary<string, InferenceSession>();
        bool card;

        /// <param name="folder">vocals.onnx, drums.onnx, dillerin (tr.onnx, en.onnx) ve sözsüz şarkı için bass.onnx ile pitches.onnx dosyalarının durduğu klasör.</param>
        public OnnxModels(string folder, bool useCard = true) => (this.folder, card) = (folder, useCard);

        /// <summary>İş ekran kartında mı yapılıyor; ilk model açılınca kesinleşir.</summary>
        public bool OnCard => card;

        public float[][] Run(string model, params (string Name, float[] Values, int[] Shape)[] inputs)
        {
            if (!open.TryGetValue(model, out var session)) open[model] = session = Open(model);
            var values = inputs.Select(input => OrtValue.CreateTensorValueFromMemory(input.Values, Array.ConvertAll(input.Shape, side => (long)side))).ToList();
            try
            {
                using var wish = new RunOptions();
                using var output = session.Run(wish, inputs.Select(input => input.Name).ToList(), values, session.OutputNames);
                return output.Select(each => each.GetTensorDataAsSpan<float>().ToArray()).ToArray();
            }
            finally
            {
                foreach (var value in values) value.Dispose();
            }
        }

        InferenceSession Open(string model)
        {
            var path = Path.Combine(folder, model + ".onnx");
            if (!File.Exists(path)) throw new FileNotFoundException($"{model}.onnx eksik. Motorun klasöründe models komutu çalıştırılınca hazırlanır.", path);
            if (card)
                try
                {
                    using var options = new SessionOptions { EnableMemoryPattern = false, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
                    // Birleştirme açıkken DirectML ses ayırma modelinde bozuk sonuç üretiyor.
                    options.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1");
                    options.AppendExecutionProvider("DML", new Dictionary<string, string> { ["performance_preference"] = "high_performance", ["device_filter"] = "gpu" });
                    return new InferenceSession(path, options);
                }
                catch (Exception error) when (error is OnnxRuntimeException || error is EntryPointNotFoundException || error is NotSupportedException)
                {
                    card = false;
                }
            return new InferenceSession(path);
        }

        public void Release(string model)
        {
            if (open.TryGetValue(model, out var session)) session.Dispose();
            open.Remove(model);
        }

        public void Dispose()
        {
            foreach (var model in open.Keys.ToList()) Release(model);
        }
    }
}
