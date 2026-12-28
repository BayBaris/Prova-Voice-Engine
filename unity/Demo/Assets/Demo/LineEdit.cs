using System;
using System.Collections.Generic;
using System.Linq;

namespace ProvaVoice.Demo
{
    public enum Side { Start, Whole, End }

    /// <summary>Haritadaki hecelerin zamanını düzeltir; heceler hiçbir zaman üst üste binmez.</summary>
    public sealed class LineEdit
    {
        const double Least = 0.05, Joined = 0.03;

        readonly SongMap map;
        readonly List<SongMap.Syllable> all;
        readonly List<int> first = new();
        readonly Stack<(double Start, double End)[]> past = new();

        public LineEdit(SongMap map)
        {
            this.map = map;
            all = new List<SongMap.Syllable>();
            foreach (var line in map.lines)
            {
                first.Add(all.Count);
                all.AddRange(line.words.SelectMany(word => word.syllables));
            }
            first.Add(all.Count);
        }

        public bool CanUndo => past.Count > 0;

        public IReadOnlyList<SongMap.Syllable> Parts(int line) => all.GetRange(first[line], first[line + 1] - first[line]);

        /// <summary>Değişiklikten önceki hâli saklar; Undo buna döner.</summary>
        public void Keep() => past.Push(all.Select(part => (part.start, part.end)).ToArray());

        public void Undo()
        {
            if (past.Count == 0) return;
            var times = past.Pop();
            for (var i = 0; i < times.Length; i++) (all[i].start, all[i].end) = times[i];
            Settle();
        }

        /// <summary>Heceyi ya da tek bir kenarını verilen yere taşır; komşusuna girecekse sınırda durur.</summary>
        public void Move(int line, int part, Side side, double start, double end)
        {
            var at = first[line] + part;
            var mine = all[at];
            var (low, high, joined) = Room(at, at);
            if (side == Side.End) mine.end = Math.Min(high, Math.Max(mine.start + Least, end));
            else if (side == Side.Start) mine.start = Math.Min(mine.end - Least, Math.Max(low, start));
            else
            {
                var length = mine.end - mine.start;
                mine.start = Math.Min(high - Math.Min(length, Least * 2), Math.Max(low, start));
                mine.end = Math.Min(high, mine.start + length);
            }
            if (joined) all[at - 1].end = mine.start;
            Settle();
        }

        /// <summary>Satırı bütün heceleriyle kaydırır.</summary>
        public void Shift(int line, double by)
        {
            int from = first[line], to = first[line + 1] - 1;
            var (low, high, joined) = Room(from, to);
            by = Math.Max(by, low - all[from].start);
            by = Math.Min(by, high - Least - all[to].start);
            for (var i = from; i <= to; i++) (all[i].start, all[i].end) = (all[i].start + by, Math.Min(high, all[i].end + by));
            if (joined) all[from - 1].end = all[from].start;
            Settle();
        }

        /// <summary>Satırın hecelerine yeni zamanlar verir; komşu satırların ucu gerekirse kısalır.</summary>
        public void Put(int line, IReadOnlyList<(double Start, double End)> times)
        {
            int from = first[line], to = first[line + 1] - 1;
            for (var i = from; i <= to; i++) (all[i].start, all[i].end) = times[i - from];
            if (from > 0) all[from - 1].end = Math.Max(all[from - 1].start + Least, Math.Min(all[from - 1].end, all[from].start));
            if (to + 1 < all.Count) all[to].end = Math.Max(all[to].start + Least, Math.Min(all[to].end, all[to + 1].start));
            Settle();
        }

        (double Low, double High, bool Joined) Room(int from, int to)
        {
            var before = from > 0 ? all[from - 1] : null;
            var joined = before != null && all[from].start - before.end < Joined;
            return (before == null ? 0 : joined ? before.start + Least : before.end, to + 1 < all.Count ? all[to + 1].start : map.duration, joined);
        }

        void Settle()
        {
            foreach (var line in map.lines)
            {
                foreach (var word in line.words) (word.start, word.end) = (word.syllables[0].start, word.syllables[^1].end);
                (line.start, line.end) = (line.words[0].start, line.words[^1].end);
            }
        }
    }

    /// <summary>Şarkı çalarken basılan tuşları bir satırın hece zamanlarına çevirir.</summary>
    public sealed class LineTaps
    {
        const double Usual = 0.42, Held = 0.35, Least = 0.05;

        readonly List<(double Start, double End)> taps = new();
        readonly int count;
        bool down;

        public LineTaps(int count) => this.count = count;

        public int Given => taps.Count;
        public bool Done => taps.Count == count && !down;

        public void Down(double now)
        {
            if (down || taps.Count == count || taps.Count > 0 && now <= taps[^1].Start + Least) return;
            taps.Add((now, now));
            down = true;
        }

        public void Up(double now)
        {
            if (down) taps[^1] = (taps[^1].Start, now);
            down = false;
        }

        /// <summary>Heceler: basılı tutulan bırakıldığı ana, kısa basılan en geç sonraki basışa kadar sürer.</summary>
        public List<(double Start, double End)> Times() => taps.Select((tap, i) =>
        {
            var end = tap.End - tap.Start >= Held ? tap.End : tap.Start + Usual;
            return (tap.Start, Math.Max(tap.Start + Least, i + 1 < taps.Count ? Math.Min(end, taps[i + 1].Start) : end));
        }).ToList();
    }
}
