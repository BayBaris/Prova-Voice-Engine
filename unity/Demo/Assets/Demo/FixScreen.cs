using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static ProvaVoice.Demo.Drawing;

namespace ProvaVoice.Demo
{
    /// <summary>Oyuncunun, motorun kaydırdığı satırları dinleyip düzelttiği ekran.</summary>
    sealed class FixScreen
    {
        const float Row = 58, Grip = 12;
        const double RunUp = 2.5, Ahead = 0.12;
        const int Points = 200;

        readonly SongFolder folder;
        readonly AudioClip clip;
        readonly SongClock clock;
        readonly AudioSource[] tickers;
        readonly Action play;
        readonly LineEdit edit;
        readonly float[] shape;

        int picked = -1, ticker, dragged = -1;
        Side side;
        Vector2 scroll;
        double until = double.PositiveInfinity, ticked, dragFrom, dragStart, dragEnd;
        bool moved;
        LineTaps taps;

        /// <param name="tickers">Hecelerin başladığını duyuran kısa sesin çalarları; sırayla kullanılır.</param>
        /// <param name="play">Oyuncu şarkıyı oynamak isteyince çağrılır.</param>
        public FixScreen(SongFolder folder, AudioClip clip, SongClock clock, AudioSource[] tickers, Action play)
        {
            (this.folder, this.clip, this.clock, this.tickers, this.play) = (folder, clip, clock, tickers, play);
            edit = new LineEdit(folder.Map);
            shape = ShapeOf(clip);
        }

        SongMap Map => folder.Map;
        SongMap.Line Line => Map.lines[picked];

        /// <summary>Vazgeçilecek bir basma işi varsa onu bırakır ve true döner.</summary>
        public bool Cancel()
        {
            if (taps == null) return false;
            taps = null;
            clock.Pause();
            return true;
        }

        public void Update()
        {
            if (!clock.Playing) return;
            var now = clock.Now;
            if (now > until)
            {
                clock.Pause();
                return;
            }
            if (taps != null) return;
            foreach (var part in Map.lines.SelectMany(line => line.words).SelectMany(word => word.syllables))
            {
                if (part.start <= ticked || part.start > now + Ahead || part.start > until) continue;
                var source = tickers[ticker++ % tickers.Length];
                source.volume = clock.volume * clock.volume;
                source.PlayScheduled(clock.ScheduleOf(part.start));
            }
            ticked = Math.Max(ticked, now + Ahead);
        }

        void Listen(double from, double to)
        {
            (ticked, until) = (from, to);
            clock.Play(clip, Math.Max(0, from));
        }

        void Around() => Listen(Line.start - 1, Line.end + 0.6);

        void Pick(int line)
        {
            taps = null;
            picked = Mathf.Clamp(line, 0, Map.lines.Length - 1);
            scroll.y = Mathf.Clamp(scroll.y, (picked + 1) * Row - 820, picked * Row);
            if (Line.doubtful)
            {
                Line.doubtful = false;
                folder.Save();
            }
            Around();
        }

        void Change(Action act)
        {
            edit.Keep();
            act();
            folder.Save();
            Around();
        }

        public void ReadKeys(Event now)
        {
            if (now.type == EventType.KeyUp && now.keyCode == KeyCode.Space) Tap(false);
            else if (now.type != EventType.KeyDown) return;
            else if (now.keyCode == KeyCode.Space) Tap(true);
            else if (now.keyCode == KeyCode.Backspace && taps != null) StartTaps();
            else if (now.keyCode == KeyCode.Z && now.control) Undo();
            else if (now.keyCode is KeyCode.UpArrow or KeyCode.DownArrow) Pick(picked + (now.keyCode == KeyCode.UpArrow ? -1 : 1));
            else return;
            now.Use();
        }

        void Tap(bool down)
        {
            if (taps == null)
            {
                if (!down || picked < 0) return;
                if (clock.Playing) clock.Pause();
                else Around();
                return;
            }
            if (!clock.Playing) return;
            if (down) taps.Down(clock.Now);
            else taps.Up(clock.Now);
            if (!taps.Done) return;
            var times = taps.Times();
            taps = null;
            Change(() => edit.Put(picked, times));
        }

        void StartTaps()
        {
            taps = new LineTaps(edit.Parts(picked).Count);
            Listen(Line.start - RunUp, Line.end + 6);
        }

        void Undo()
        {
            if (taps != null || !edit.CanUndo) return;
            clock.Pause();
            edit.Undo();
            folder.Save();
        }

        public void Draw()
        {
            var unsure = Map.lines.Count(line => line.doubtful);
            Write(new Rect(48, 120, 900, 60), unsure > 0 ? $"Motor {unsure} satırı net duyamadı" : "Kayan satır varsa düzelt", 40, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            if (Button(new Rect(Wide - 298, 116, 250, 72), "Oyna", Red, taps == null)) play();
            DrawLines(new Rect(48, 210, 640, 820));
            var side = new Rect(728, 210, Wide - 776, 820);
            Fill(side, Panel);
            if (picked < 0) Write(new Rect(side.x + 60, side.y, side.width - 120, side.height), unsure > 0 ? "Soldaki pembe satırlara tıkla. Satır çalar, her hecenin başında bir tık duyarsın. Tıklar sözle birlikte geliyorsa satır doğrudur." : "Bir satıra tıkla, çalsın. Her hecenin başında bir tık duyarsın.", 28, Soft, wrap: true);
            else if (taps != null) DrawTaps(side);
            else DrawLine(side);
        }

        void DrawLines(Rect place)
        {
            var now = clock.Now;
            scroll = GUI.BeginScrollView(place, scroll, new Rect(0, 0, place.width - 20, Map.lines.Length * Row));
            for (var i = 0; i < Map.lines.Length; i++)
            {
                var line = Map.lines[i];
                var row = new Rect(0, i * Row, place.width - 20, Row - 4);
                var sung = clock.Playing && now >= line.start && now < line.end;
                if (i == picked || row.Contains(Event.current.mousePosition)) Fill(row, i == picked ? Edge : Panel);
                if (line.doubtful) Fill(new Rect(0, row.y, 5, row.height), Scan);
                Write(new Rect(20, row.y, 80, row.height), $"{(int)line.start / 60}:{(int)line.start % 60:00}", 20, Dim, TextAnchor.MiddleLeft);
                Write(new Rect(100, row.y, row.width - 110, row.height), TextOf(line), 24, sung ? Teal : line.doubtful ? Scan : Ink, TextAnchor.MiddleLeft);
                if (GUI.Button(row, GUIContent.none, GUIStyle.none)) Pick(i);
            }
            GUI.EndScrollView();
        }

        void DrawLine(Rect place)
        {
            var parts = edit.Parts(picked);
            Write(new Rect(place.x, place.y + 40, place.width, 80), TextOf(Line), Fit(TextOf(Line), 48, place.width - 80), Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var track = new Rect(place.x + 40, place.y + 170, place.width - 80, 230);
            DrawTrack(track, parts);
            var (x, y) = (place.x + 40, place.y + 440);
            if (Button(new Rect(x, y, 200, 70), clock.Playing ? "Durdur" : "Dinle", Edge)) Tap(true);
            if (Button(new Rect(x + 215, y, 200, 70), "Daha erken", Edge)) Change(() => edit.Shift(picked, -0.05));
            if (Button(new Rect(x + 430, y, 200, 70), "Daha geç", Edge)) Change(() => edit.Shift(picked, 0.05));
            if (Button(new Rect(x, y + 85, 415, 70), "Bu satırı basarak ver", Edge)) StartTaps();
            if (Button(new Rect(x + 430, y + 85, 200, 70), "Geri al", Edge, edit.CanUndo)) Undo();
            Write(new Rect(x, y + 180, place.width - 80, 120), "Kayan heceyi tutup sesin başladığı yere taşı. Uzayan hecenin sağ kenarını çek.", 24, Soft, TextAnchor.UpperLeft, wrap: true);
        }

        void DrawTrack(Rect track, IReadOnlyList<SongMap.Syllable> parts)
        {
            double from = Math.Max(0, parts[0].start - 0.8), to = parts[^1].end + 0.9;
            if (dragged >= 0) (from, to) = (dragStart, dragEnd);
            float Place(double at) => track.x + (float)((at - from) / (to - from)) * track.width;
            Fill(track, Ground);
            if (Event.current.type == EventType.Repaint)
                for (float x = 0; x < track.width; x += 3)
                {
                    var tall = shape[Mathf.Clamp((int)((from + (to - from) * x / track.width) * Points), 0, shape.Length - 1)] * track.height * 0.9f;
                    Fill(new Rect(track.x + x, track.center.y - tall / 2, 2, tall), Edge);
                }
            for (var i = 0; i < parts.Count; i++)
            {
                var box = new Rect(Place(parts[i].start), track.y + 40, Place(parts[i].end) - Place(parts[i].start) - 1, track.height - 80);
                Fill(box, new Color(Teal.r, Teal.g, Teal.b, i == dragged ? 0.6f : 0.32f));
                Fill(new Rect(box.x, box.y, 4, box.height), Red);
                Write(new Rect(box.x + 12, box.y, box.width, box.height), parts[i].text, 26, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            }
            if (clock.Now >= from && clock.Now <= to) Fill(new Rect(Place(clock.Now) - 1, track.y, 3, track.height), Ink);
            Drag(track, parts, from, to, Place);
        }

        void Drag(Rect track, IReadOnlyList<SongMap.Syllable> parts, double from, double to, Func<double, float> place)
        {
            var mouse = Event.current;
            var at = from + (mouse.mousePosition.x - track.x) / track.width * (to - from);
            if (mouse.type == EventType.MouseDown && track.Contains(mouse.mousePosition))
            {
                dragged = parts.ToList().FindIndex(part => at >= part.start && at < part.end);
                if (dragged < 0) return;
                float left = mouse.mousePosition.x - place(parts[dragged].start), right = place(parts[dragged].end) - mouse.mousePosition.x;
                side = right < Grip && right < left ? Side.End : left < Grip ? Side.Start : Side.Whole;
                (dragFrom, dragStart, dragEnd, moved) = (at, from, to, false);
                clock.Pause();
                edit.Keep();
                mouse.Use();
            }
            else if (dragged >= 0 && mouse.type == EventType.MouseDrag)
            {
                var part = parts[dragged];
                edit.Move(picked, dragged, side, part.start + at - dragFrom, part.end + at - dragFrom);
                (dragFrom, moved) = (at, true);
                mouse.Use();
            }
            else if (dragged >= 0 && mouse.rawType == EventType.MouseUp)
            {
                var part = parts[dragged];
                dragged = -1;
                if (moved)
                {
                    folder.Save();
                    Around();
                    return;
                }
                edit.Undo();
                Listen(part.start - 0.3, part.end + 0.2);
            }
        }

        void DrawTaps(Rect place)
        {
            var parts = edit.Parts(picked);
            var words = Line.words.SelectMany(word => word.syllables.Select((part, i) => (i == 0 ? " " : "") + part.text)).ToArray();
            var size = Fit(string.Concat(words), 60, place.width - 80);
            var x = place.center.x - words.Sum(part => Width(part, size, FontStyle.Bold)) / 2;
            for (var i = 0; i < words.Length; i++)
            {
                Write(new Rect(x, place.y + 140, 10, 90), words[i], size, i < taps.Given ? Ink : i == taps.Given ? Teal : Dim, TextAnchor.MiddleLeft, FontStyle.Bold);
                x += Width(words[i], size, FontStyle.Bold);
            }
            Write(new Rect(place.x + 60, place.y + 260, place.width - 120, 80), "Her hece söylenirken boşluğa bas, uzayan heceyi basılı tut.", 28, Soft, wrap: true);
            if (Button(new Rect(place.center.x - 330, place.y + 400, 320, 76), "Baştan al", Edge)) StartTaps();
            if (Button(new Rect(place.center.x + 10, place.y + 400, 320, 76), "Vazgeç", Edge)) Cancel();
            Write(new Rect(place.x + 60, place.y + 490, place.width - 120, 50), $"{taps.Given} hece verildi, toplam {parts.Count}", 24, Dim);
        }

        static int Fit(string words, int size, float room) => Mathf.Min(size, (int)(size * room / Mathf.Max(1, Width(words, size, FontStyle.Bold))));

        static string TextOf(SongMap.Line line) => string.Join(" ", line.words.Select(word => word.text));

        /// <summary>Sesin saniyede iki yüz noktalık yüksekliği, en gürültülü yere göre.</summary>
        static float[] ShapeOf(AudioClip clip)
        {
            var all = new float[clip.samples * clip.channels];
            clip.GetData(all, 0);
            var step = clip.frequency * clip.channels / Points;
            var tops = new float[all.Length / step + 1];
            for (var i = 0; i < all.Length; i++) tops[i / step] = Mathf.Max(tops[i / step], Mathf.Abs(all[i]));
            var most = Mathf.Max(0.01f, tops.Max());
            return tops.Select(top => top / most).ToArray();
        }
    }
}
