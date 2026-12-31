using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace ProvaVoice.Making
{
    /// <summary>Modelleri ONNX Runtime ile çalıştırır: varsa her markanın ekran kartında, yoksa işlemcide.</summary>
    public sealed class OnnxModels : IModels
    {
        const double Gigabyte = 1L << 30;
        const string Full = "Bilgisayarın belleği yetmiyor. Açık programları kapatıp yeniden dene.";

        // Kartın belleği taşarsa sürücüsü sıfırlanır; bu yüzden yeterli yer yoksa model kartta hiç açılmaz.
        static readonly Dictionary<string, (double Card, double System)> needs = new Dictionary<string, (double, double)> { ["hear"] = (1.7, 2), ["split"] = (3.3, 5) };
        static readonly (double Card, double System) usual = (2.4, 3);

        readonly IRunner runner;
        readonly Dictionary<string, IOpenModel> open = new Dictionary<string, IOpenModel>();
        volatile WorkPlace place;

        /// <param name="folder">hear.onnx, split.onnx, dillerin (tr.onnx, en.onnx) ve sözsüz şarkı için pitches.onnx dosyalarının durduğu klasör.</param>
        public OnnxModels(string folder, bool useCard = true) : this(new OnnxRunner(folder), useCard) { }

        internal OnnxModels(IRunner runner, bool useCard = true) => (this.runner, place) = (runner, new WorkPlace(useCard ? WorkDevice.Undecided : WorkDevice.Processor));

        /// <summary>İşin şu an nerede yapıldığı; ilk model açılınca kesinleşir. Her iş parçacığından okunabilir.</summary>
        public WorkPlace Place => place;

        /// <summary>İşin yeri değişince, yavaş iş başlamadan önce gelir. Hazırlığın iş parçacığında çağrılır.</summary>
        public event Action<WorkPlace> PlaceChanged;

        public float[][] Run(string model, CancellationToken cancel, params (string Name, float[] Values, int[] Shape)[] inputs)
        {
            cancel.ThrowIfCancellationRequested();
            if (place.Device != WorkDevice.Processor)
            {
                var problem = open.ContainsKey(model) ? CardProblem.None : OpenOnCard(model);
                if (problem == CardProblem.None)
                    try
                    {
                        return open[model].Run(cancel, inputs);
                    }
                    catch (Exception error) when (!(error is OperationCanceledException))
                    {
                        problem = CardProblem.Fault;
                    }
                foreach (var each in open.Keys.ToList()) Release(each);
                Move(new WorkPlace(WorkDevice.Processor, problem));
                cancel.ThrowIfCancellationRequested();
            }
            try
            {
                if (!open.ContainsKey(model)) open[model] = OpenOnProcessor(model);
                return open[model].Run(cancel, inputs);
            }
            catch (Exception error) when (!(error is InsufficientMemoryException) && error.Message.IndexOf("alloc", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                throw new InsufficientMemoryException(Full, error);
            }
        }

        CardProblem OpenOnCard(string model)
        {
            var free = runner.FreeOnCard();
            if (free == null) return CardProblem.NoCard;
            if (free < Needs(model).Card * Gigabyte) return CardProblem.LowMemory;
            try
            {
                open[model] = runner.Open(model, true);
            }
            catch (Exception error) when (!(error is FileNotFoundException))
            {
                return place.Device == WorkDevice.Card ? CardProblem.Fault : CardProblem.NoCard;
            }
            if (place.Device != WorkDevice.Card) Move(new WorkPlace(WorkDevice.Card));
            return CardProblem.None;
        }

        IOpenModel OpenOnProcessor(string model) =>
            runner.FreeOnSystem() < Needs(model).System * Gigabyte ? throw new InsufficientMemoryException(Full) : runner.Open(model, false);

        static (double Card, double System) Needs(string model) => needs.TryGetValue(model, out var need) ? need : usual;

        void Move(WorkPlace next)
        {
            place = next;
            PlaceChanged?.Invoke(next);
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
