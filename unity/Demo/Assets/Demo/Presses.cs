using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Demo
{
    public enum Verdict { Waiting, Perfect, Early, Late, WrongKey, Missed }

    /// <summary>Basılacak bir hece ya da nota ve oyuncunun ona ne yaptığı.</summary>
    public sealed class Press
    {
        public double Start, End;
        /// <summary>Basılacak tuşun sırası; sözlü şarkıda tek tuş vardır.</summary>
        public int Lane;
        /// <summary>Notanın perdesi, 0 ile 1 arası.</summary>
        public float Height;
        /// <summary>Sözsüz şarkıda boştur.</summary>
        public SongMap.Syllable Syllable;
        public bool Holds;
        public Verdict Verdict;
        /// <summary>Zamanında başka bir tuşa basıldığı; doğru tuş yetişirse sonucu değiştirmez.</summary>
        public bool Mistaken;
        /// <summary>Basışın olması gereken ana göre farkı, saniye; eksi ise erken.</summary>
        public double Off;
        /// <summary>Tutulan sesin bırakıldığı an; hâlâ basılıysa boş.</summary>
        public double? LetGo;
        public bool Hit => Verdict is Verdict.Perfect or Verdict.Early or Verdict.Late;
        public bool Held => Holds && Hit;

        /// <summary>Verilen ana kadar kaç saniye basılı tutulduğu.</summary>
        public double Filled(double now) => Held ? Math.Max(0, Math.Min(LetGo ?? now, End) - Start) : 0;
    }

    /// <summary>Haritadaki heceleri ya da notaları basışa çevirir ve basışları değerlendirir.</summary>
    public sealed class Presses
    {
        public const double Tight = 0.06, Wide = 0.16, LongNote = 0.6;

        readonly List<Press> all;
        readonly Press[] holding;
        int next;

        public Presses(SongMap map)
        {
            all = map.lines.SelectMany(line => line.words).SelectMany(word => word.syllables)
                .Select(syllable => new Press { Syllable = syllable, Start = syllable.start, End = syllable.end, Holds = syllable.Length >= LongNote }).ToList();
            holding = new Press[1];
            (Start, End) = (map.lines[0].start, map.lines[^1].end);
        }

        /// <summary>Bitiş, zorluk değişince değişmesin diye öndeki son notaya göredir.</summary>
        public Presses(SongMap map, SongMap.Chart chart)
        {
            all = chart.presses.Select(press => new Press { Start = press.start, End = press.end, Lane = press.lane, Height = map.notes[press.note].height, Holds = press.end > press.start }).ToList();
            holding = new Press[chart.keys.Length];
            Start = all.Count > 0 ? all[0].Start : 0;
            End = all.Select(press => press.End).Concat(map.notes.Where(note => note.lead).Select(note => note.end)).DefaultIfEmpty().Max();
        }

        /// <summary>Basılacak ilk ve son sesin anları.</summary>
        public double Start { get; }
        public double End { get; }

        public IReadOnlyList<Press> All => all;
        public Press Last { get; private set; }
        public int Count(Verdict verdict) => all.Count(press => press.Verdict == verdict);

        /// <summary>İstenen zorluk, haritada yoksa ilk zorluk.</summary>
        public static SongMap.Chart ChartOf(SongMap map, string level) => Array.Find(map.charts, chart => chart.level == level) ?? map.charts[0];

        /// <summary>Basılan anı, o tuşun en yakındaki bekleyen sesine verir; yakında yoksa null döner.</summary>
        public Press Strike(double now, int lane = 0)
        {
            Update(now);
            var best = Nearest(now, press => press.Lane == lane);
            if (best == null)
            {
                if (Nearest(now, press => !press.Mistaken) is { } meant) meant.Mistaken = true;
                return null;
            }
            best.Off = now - best.Start;
            best.Verdict = Math.Abs(best.Off) <= Tight ? Verdict.Perfect : best.Off < 0 ? Verdict.Early : Verdict.Late;
            holding[lane] = best.Holds ? best : null;
            return Last = best;
        }

        Press Nearest(double now, Func<Press, bool> fits)
        {
            Press best = null;
            for (var i = next; i < all.Count && all[i].Start <= now + Wide; i++)
                if (all[i].Verdict == Verdict.Waiting && fits(all[i]) && (best == null || Math.Abs(all[i].Start - now) < Math.Abs(best.Start - now)))
                    best = all[i];
            return best;
        }

        public void Release(double now, int lane = 0)
        {
            if (holding[lane] != null) holding[lane].LetGo = Math.Min(now, holding[lane].End);
            holding[lane] = null;
        }

        /// <summary>Zamanı geçenleri kaçmış ya da yanlış tuşa basılmış sayar, sesi biten tutuşu kapatır.</summary>
        public void Update(double now)
        {
            for (; next < all.Count && all[next].Start < now - Wide; next++)
                if (all[next].Verdict == Verdict.Waiting)
                    (Last = all[next]).Verdict = all[next].Mistaken ? Verdict.WrongKey : Verdict.Missed;
            for (var lane = 0; lane < holding.Length; lane++)
                if (holding[lane] != null && now >= holding[lane].End) Release(now, lane);
        }
    }
}
