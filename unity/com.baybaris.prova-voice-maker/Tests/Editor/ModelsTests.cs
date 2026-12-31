using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace ProvaVoice.Making.Tests
{
    public sealed class ModelsTests
    {
        /// <summary>Kartı ve işlemcisi istendiği gibi bozulabilen sahte bilgisayar; olanları sırasıyla yazar.</summary>
        sealed class Computer : IRunner
        {
            public readonly List<string> Events = new List<string>();
            public long? CardMemory = 12L << 30;
            public long SystemMemory = 32L << 30;
            public bool CardOpens = true;
            public int RunsBeforeFault = int.MaxValue;
            public string ProcessorFault = "";

            public long? FreeOnCard() => CardMemory;
            public long FreeOnSystem() => SystemMemory;

            public IOpenModel Open(string model, bool onCard)
            {
                if (model == "lost") throw new FileNotFoundException();
                if (onCard && !CardOpens) throw new NotSupportedException();
                Events.Add($"{model} {(onCard ? "kartta" : "işlemcide")} açıldı");
                return new Model { Computer = this, Name = model, OnCard = onCard };
            }

            sealed class Model : IOpenModel
            {
                public Computer Computer;
                public string Name;
                public bool OnCard;

                public float[][] Run(CancellationToken cancel, (string Name, float[] Values, int[] Shape)[] inputs)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (OnCard && Computer.RunsBeforeFault-- <= 0) throw new InvalidOperationException("887A0005");
                    if (!OnCard && Computer.ProcessorFault != "") throw new InvalidOperationException(Computer.ProcessorFault);
                    return inputs.Select(input => input.Values).ToArray();
                }

                public void Dispose() => Computer.Events.Add(Name + " kapandı");
            }
        }

        static OnnxModels Watched(Computer computer)
        {
            var models = new OnnxModels(computer);
            models.PlaceChanged += place =>
            {
                Assert.AreSame(place, models.Place);
                computer.Events.Add($"{place.Device} {place.Problem}");
            };
            return models;
        }

        static float Run(OnnxModels models, string model, float value, CancellationToken cancel = default) => models.Run(model, cancel, ("sound", new[] { value }, new[] { 1 }))[0][0];

        [Test]
        public void CardWorksWhenItCan()
        {
            var computer = new Computer();
            var models = Watched(computer);
            Assert.AreEqual(WorkDevice.Undecided, models.Place.Device);
            Assert.AreEqual(3, Run(models, "hear", 3));
            models.Release("hear");
            Assert.AreEqual(4, Run(models, "split", 4));
            CollectionAssert.AreEqual(new[] { "hear kartta açıldı", "Card None", "hear kapandı", "split kartta açıldı" }, computer.Events);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ComputerWithoutCardIsTold(bool found)
        {
            var computer = new Computer { CardMemory = found ? 12L << 30 : (long?)null, CardOpens = false };
            Assert.AreEqual(3, Run(Watched(computer), "hear", 3));
            CollectionAssert.AreEqual(new[] { "Processor NoCard", "hear işlemcide açıldı" }, computer.Events);
        }

        [Test]
        public void FullCardIsLeftUntouched()
        {
            var computer = new Computer { CardMemory = 3L << 30 };
            var models = Watched(computer);
            Run(models, "hear", 3);
            models.Release("hear");
            Assert.AreEqual(4, Run(models, "split", 4));
            CollectionAssert.AreEqual(new[] { "hear kartta açıldı", "Card None", "hear kapandı", "Processor LowMemory", "split işlemcide açıldı" }, computer.Events);
        }

        [Test]
        public void UnreadableMemoryCountsAsFull()
        {
            var computer = new Computer { CardMemory = 0 };
            Run(Watched(computer), "hear", 3);
            CollectionAssert.AreEqual(new[] { "Processor LowMemory", "hear işlemcide açıldı" }, computer.Events);
        }

        [Test]
        public void FaultyCardHandsOverThePiece()
        {
            var computer = new Computer { RunsBeforeFault = 1 };
            var models = Watched(computer);
            Assert.AreEqual(new[] { 3, 4, 5 }, new[] { 3, 4, 5 }.Select(value => Run(models, "split", value)));
            CollectionAssert.AreEqual(new[] { "split kartta açıldı", "Card None", "split kapandı", "Processor Fault", "split işlemcide açıldı" }, computer.Events);
        }

        [Test]
        public void ChosenProcessorIsNoProblem()
        {
            var computer = new Computer();
            var models = new OnnxModels(computer, false);
            Assert.AreEqual((WorkDevice.Processor, CardProblem.None), (models.Place.Device, models.Place.Problem));
            Run(models, "hear", 3);
            CollectionAssert.AreEqual(new[] { "hear işlemcide açıldı" }, computer.Events);
        }

        [Test]
        public void CancelIsNoFault()
        {
            using var stop = new CancellationTokenSource();
            var models = Watched(new Computer());
            Run(models, "split", 3, stop.Token);
            stop.Cancel();
            Assert.Throws<OperationCanceledException>(() => Run(models, "split", 4, stop.Token));
            Assert.AreEqual(WorkDevice.Card, models.Place.Device);
        }

        [Test]
        public void MissingModelIsNoFault()
        {
            var models = Watched(new Computer());
            Assert.Throws<FileNotFoundException>(() => Run(models, "lost", 3));
            Assert.AreEqual(WorkDevice.Undecided, models.Place.Device);
        }

        [Test]
        public void FreeMemoryIsRead()
        {
            Assert.Greater(FreeMemory.OnSystem(), 1L << 20);
            Assert.That(FreeMemory.OnCard(), Is.Null.Or.InRange(0L, 1L << 40));
        }

        [TestCase(1, "")]
        [TestCase(32, "bad allocation")]
        public void FullComputerIsTold(int free, string fault)
        {
            var computer = new Computer { SystemMemory = (long)free << 30, ProcessorFault = fault };
            StringAssert.StartsWith("Bilgisayarın belleği yetmiyor", Assert.Throws<InsufficientMemoryException>(() => Run(new OnnxModels(computer, false), "split", 3)).Message);
        }
    }
}
