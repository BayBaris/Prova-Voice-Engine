namespace ProvaVoice.Making
{
    public enum WorkDevice { Undecided, Card, Processor }

    /// <summary>İşin ekran kartında yapılamamasının nedeni.</summary>
    public enum CardProblem
    {
        None,
        /// <summary>Uygun ekran kartı yok ya da kart modeli açamıyor.</summary>
        NoCard,
        /// <summary>Kartın boş belleği yetmiyor ya da okunamıyor.</summary>
        LowMemory,
        /// <summary>Kart çalışırken hata verdi.</summary>
        Fault,
    }

    /// <summary>Modellerin nerede çalıştığı; işlemcideyse nedeniyle. İşlemciyi oyun istediyse neden None'dır.</summary>
    public sealed class WorkPlace
    {
        public readonly WorkDevice Device;
        public readonly CardProblem Problem;

        public WorkPlace(WorkDevice device, CardProblem problem = CardProblem.None) => (Device, Problem) = (device, problem);
    }
}
