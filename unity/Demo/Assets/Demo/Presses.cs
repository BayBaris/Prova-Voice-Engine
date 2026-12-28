using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Demo
{
    public enum Verdict { Waiting, Perfect, Early, Late, Missed }

    /// <summary>Basılacak bir hece ve oyuncunun ona ne yaptığı.</summary>
    public sealed class Press
    {
        public SongMap.Syllable Syllable;
        public int Line;
        public bool Holds;
        public Verdict Verdict;
        /// <summary>Basışın heceye göre farkı, saniye; eksi ise erken.</summary>
        public double Off;
        /// <summary>Tutulan hecenin bırakıldığı an; hâlâ basılıysa boş.</summary>
        public double? LetGo;
        public bool Held => Holds && Verdict is Verdict.Perfect or Verdict.Early or Verdict.Late;
    }

    /// <summary>Haritadaki heceleri basışa çevirir ve basışları değerlendirir.</summary>
    public sealed class Presses
    {
        public const double Tight = 0.06, Wide = 0.16, LongNote = 0.6;

        readonly List<Press> all = new();
        int next;
        Press holding;

        public Presses(SongMap map)
        {
            for (var line = 0; line < map.lines.Length; line++)
                foreach (var syllable in map.lines[line].words.SelectMany(word => word.syllables))
                    all.Add(new Press { Syllable = syllable, Line = line, Holds = syllable.Length >= LongNote });
        }

        public IReadOnlyList<Press> All => all;
        public Press Last { get; private set; }
        public int Count(Verdict verdict) => all.Count(press => press.Verdict == verdict);

        /// <summary>Basılan anı en yakındaki bekleyen heceye verir; yakında hece yoksa null döner.</summary>
        public Press Strike(double now)
        {
            Update(now);
            Press best = null;
            for (var i = next; i < all.Count && all[i].Syllable.start <= now + Wide; i++)
                if (all[i].Verdict == Verdict.Waiting && (best == null || Math.Abs(all[i].Syllable.start - now) < Math.Abs(best.Syllable.start - now)))
                    best = all[i];
            if (best == null) return null;
            best.Off = now - best.Syllable.start;
            best.Verdict = Math.Abs(best.Off) <= Tight ? Verdict.Perfect : best.Off < 0 ? Verdict.Early : Verdict.Late;
            holding = best.Holds ? best : null;
            return Last = best;
        }

        public void Release(double now)
        {
            if (holding != null) holding.LetGo = Math.Min(now, holding.Syllable.end);
            holding = null;
        }

        /// <summary>Zamanı geçen heceleri kaçmış sayar, sesi biten tutuşu kapatır.</summary>
        public void Update(double now)
        {
            for (; next < all.Count && all[next].Syllable.start < now - Wide; next++)
                if (all[next].Verdict == Verdict.Waiting)
                    (Last = all[next]).Verdict = Verdict.Missed;
            if (holding != null && now >= holding.Syllable.end) Release(now);
        }
    }
}
