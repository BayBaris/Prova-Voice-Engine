using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static ProvaVoice.Demo.Drawing;

namespace ProvaVoice.Demo
{
    /// <summary>Sözsüz şarkının oynanışı: notalar perdesine göre inip çıkan bir çizgide akar ve kendi tuşlarıyla basılır.</summary>
    sealed class MelodyPlay
    {
        const float Speed = 300, Largest = 34, Bar = 26, KeyWidth = 110, KeyGap = 14;
        const double Flash = 0.18, Swell = 0.25;

        static readonly Rect field = new(0, 172, 0, 686);
        static readonly Color past = Color.Lerp(Panel, Teal, 0.7f);

        readonly Presses presses;
        readonly string keys;
        readonly string[] letters;
        readonly float[] sizes;
        readonly bool[] down;
        readonly double[] wrong;
        readonly List<Vector2> path = new();
        int first, clicked = -1;
        float hit;

        public MelodyPlay(Presses presses, string keys)
        {
            (this.presses, this.keys) = (presses, keys);
            letters = keys.Select(key => key.ToString()).ToArray();
            sizes = SizesOf(presses.All);
            down = new bool[keys.Length];
            wrong = Enumerable.Repeat(double.NegativeInfinity, keys.Length).ToArray();
        }

        /// <summary>Dairelerin yarıçapları; sık notalar komşusuna değmeyecek kadar küçülür.</summary>
        internal static float[] SizesOf(IReadOnlyList<Press> all)
        {
            float Gap(int i) => i < 0 || i + 1 >= all.Count ? float.PositiveInfinity : (float)(all[i + 1].Start - all[i].Start) * Speed;
            return Enumerable.Range(0, all.Count).Select(i => Mathf.Min(Largest, Mathf.Min(Gap(i - 1), Gap(i)) * 0.48f)).ToArray();
        }

        /// <summary>Klavye tuşunun sırası; oyunun tuşu değilse -1.</summary>
        internal static int LaneOf(string keys, KeyCode key) => key is >= KeyCode.A and <= KeyCode.Z ? keys.IndexOf((char)('A' + (key - KeyCode.A))) : -1;

        /// <summary>Olay oyunun bir tuşuysa işler ve true döner.</summary>
        public bool ReadKeys(Event act, double now)
        {
            if (act.type is not (EventType.KeyDown or EventType.KeyUp) ) return false;
            var lane = LaneOf(keys, act.keyCode);
            if (lane < 0 || act.type == EventType.KeyDown && (act.control || act.command)) return false;
            Push(lane, act.type == EventType.KeyDown, now);
            return true;
        }

        internal void Push(int lane, bool on, double now)
        {
            if (down[lane] == on) return;
            down[lane] = on;
            if (!on) presses.Release(now, lane);
            else if (presses.Strike(now, lane) == null) wrong[lane] = now;
        }

        /// <summary>Bu tuşa az önce boşuna mı basıldı.</summary>
        internal bool Wrong(int lane, double now) => now - wrong[lane] < Flash;

        /// <summary>Sahneyi çizer; son basışın değerlendirmesinin yazılacağı yeri döner.</summary>
        public Rect Draw(double now)
        {
            hit = Wide * DemoGame.HitLine;
            if (Event.current.type == EventType.Repaint) DrawNotes(now);
            return DrawKeys(now);
        }

        void DrawNotes(double now)
        {
            var all = presses.All;
            float X(double at) => hit + (float)(at - now) * Speed;
            Vector2 Head(Press press) => new(X(press.Start), Level(press.Height));
            Vector2 Tail(Press press) => new(X(press.Holds ? press.End : press.Start), Level(press.Height));

            while (first + 1 < all.Count && X(all[first + 1].Start) < -Largest && X(all[first].End) < -Largest) first++;
            var stop = first;
            while (stop < all.Count && X(all[stop].Start) < Wide + Largest) stop++;

            Fill(new Rect(0, field.y, Wide, field.height), Panel);
            path.Clear();
            for (var i = first; i < Math.Min(stop + 1, all.Count); i++)
            {
                if (i > first) Bend(Tail(all[i - 1]), Head(all[i]));
                else Extend(Head(all[i]));
                if (all[i].Holds) Extend(Tail(all[i]));
            }
            Curve(path, 8, hit, past, Dim);
            Fill(new Rect(hit - 3, field.y - 20, 6, field.height + 40), Red);
            for (var i = first; i < stop; i++) DrawNote(all[i], sizes[i], Head(all[i]), now);
        }

        static float Level(float height) => field.yMax - 85 - height * (field.height - 171);

        void DrawNote(Press press, float size, Vector2 at, double now)
        {
            var judged = press.Verdict != Verdict.Waiting;
            if (press.Holds)
            {
                Pill(new Rect(at.x - Bar / 2, at.y - Bar / 2, (float)(press.End - press.Start) * Speed + Bar, Bar), judged ? Edge : Soft);
                var filled = (float)press.Filled(now) * Speed;
                if (filled > 0) Pill(new Rect(at.x - Bar / 2, at.y - Bar / 2, filled + Bar, Bar), Teal);
            }
            if (judged && press.Verdict is not (Verdict.Missed or Verdict.WrongKey)) size += 14 * (1 - Mathf.Clamp01((float)((now - press.Start) / Swell)));
            var (color, letter) = (DemoGame.Tint(press, true), Ground);
            color.a = letter.a = judged ? 0.55f : 1;
            var round = new Rect(at.x - size, at.y - size, size * 2, size * 2);
            Pill(round, color);
            WriteLetter(round, press.Lane, (int)Mathf.Min(size, Largest), letter);
        }

        /// <summary>Yolu, uçlarında yataylaşan bir eğriyle sonraki notaya uzatır.</summary>
        void Bend(Vector2 from, Vector2 to)
        {
            var pieces = from.y == to.y ? 1 : Mathf.Clamp((int)(Vector2.Distance(from, to) / 6), 8, 80);
            var middle = (from.x + to.x) / 2;
            for (var i = 1; i <= pieces; i++)
            {
                float t = (float)i / pieces, rest = 1 - t, start = rest * rest * rest, end = t * t * t, inner = 3 * t * rest;
                Extend(new Vector2(start * from.x + inner * middle + end * to.x, (start + inner * rest) * from.y + (end + inner * t) * to.y));
            }
        }

        /// <summary>Renk tam kırmızı çizgide değişsin diye çizgiyi aşan parça orada bölünür.</summary>
        void Extend(Vector2 to)
        {
            if (path.Count > 0 && path[^1] is var from && from.x < hit && to.x > hit) path.Add(Vector2.Lerp(from, to, (hit - from.x) / (to.x - from.x)));
            path.Add(to);
        }

        /// <summary>Kalın yazının harften sonraki boşluğu harfi sola kaydırdığı için kutu o kadar sağa alınır.</summary>
        void WriteLetter(Rect place, int lane, int size, Color color)
        {
            place.x += size * 0.07f;
            Write(place, letters[lane], size, color, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

        Rect DrawKeys(double now)
        {
            var mouse = Event.current;
            var wide = keys.Length * (KeyWidth + KeyGap) - KeyGap;
            var key = new Rect(hit - wide / 2, 923, KeyWidth, 100);
            for (var lane = 0; lane < keys.Length; lane++, key.x += KeyWidth + KeyGap)
            {
                if (mouse.type == EventType.MouseDown && key.Contains(mouse.mousePosition)) Push(clicked = lane, true, now);
                var bad = Wrong(lane, now);
                Fill(key, bad ? Scan : down[lane] ? Teal : Edge);
                WriteLetter(key, lane, 44, bad || down[lane] ? Ground : Ink);
            }
            if (mouse.rawType == EventType.MouseUp && clicked >= 0)
            {
                Push(clicked, false, now);
                clicked = -1;
            }
            return new Rect(key.x + 26, key.y, 700, key.height);
        }
    }
}
