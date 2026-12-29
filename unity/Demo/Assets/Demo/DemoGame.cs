using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static ProvaVoice.Demo.Drawing;

namespace ProvaVoice.Demo
{
    /// <summary>Hazırlanan şarkıyı çalıp hecelerini ya da notalarını bastıran küçük deneme oyunu.</summary>
    [RequireComponent(typeof(SongClock))]
    public sealed class DemoGame : MonoBehaviour
    {
        internal const float HitLine = 0.28f;
        const float LaneSpeed = 330, Lead = 2;

        [Tooltip("Şarkı klasörlerinin durduğu yer. Boşsa motorun kendi songs klasörü okunur.")]
        public string songsPath = "";

        SongClock clock;
        AudioSource sampler;
        List<SongFolder> songs = new();
        AudioSource[] tickers;
        SongFolder song;
        AudioClip sound;
        Presses presses;
        MelodyPlay melody;
        AddScreen add;
        FixScreen fix;
        Vector2 scroll;
        bool pressed, sliding, finished;
        string problem = "", level, verdict;
        Press judged;

        string Root => songsPath != "" ? songsPath : Path.GetFullPath(Path.Combine(Application.dataPath, "../../../songs"));

        /// <summary>Oyuncunun eklediği şarkılar; yalnız bunlar oyunun içinde düzeltilir.</summary>
        static string Own => Path.Combine(Application.persistentDataPath, "songs");

        bool Wordless => IsWordless(song.Map);
        static bool IsWordless(SongMap map) => map.charts.Length > 0;

        void Awake()
        {
            // Ekranlar yerlerini kendileri hesaplar; açık kalsaydı her olayda çizim iki kez koşardı.
            useGUILayout = false;
            clock = GetComponent<SongClock>();
            clock.volume = PlayerPrefs.GetFloat("volume", clock.volume);
            sampler = gameObject.AddComponent<AudioSource>();
            sampler.clip = MakeChord();
            tickers = Enumerable.Range(0, 6).Select(_ => gameObject.AddComponent<AudioSource>()).ToArray();
            var tick = MakeTick();
            foreach (var ticker in tickers) (ticker.clip, ticker.playOnAwake) = (tick, false);
            ListSongs();
        }

        void ListSongs() => songs = SongFolder.List(Own).Concat(SongFolder.List(Root)).ToList();

        void OnDestroy()
        {
            add?.Dispose();
            Unload();
        }

        async void Open(SongFolder chosen, bool toFix = false)
        {
            add?.Dispose();
            (add, fix) = (null, null);
            song = chosen;
            problem = "";
            (presses, melody) = (null, null);
            try
            {
                var loaded = await chosen.LoadSound(destroyCancellationToken);
                if (song != chosen)
                {
                    Destroy(loaded);
                    return;
                }
                sound = loaded;
                if (toFix && !Wordless) fix = new FixScreen(chosen, sound, clock, tickers, Restart);
                else Restart();
            }
            catch (IOException error)
            {
                Close();
                problem = error.Message;
            }
            catch (OperationCanceledException)
            {
            }
        }

        void Restart()
        {
            fix = null;
            var chart = Wordless ? Presses.ChartOf(song.Map, PlayerPrefs.GetString("level", "medium")) : null;
            level = chart?.level;
            presses = chart != null ? new Presses(song.Map, chart) : new Presses(song.Map);
            melody = chart != null ? new MelodyPlay(presses, chart.keys) : null;
            finished = pressed = false;
            clock.Play(sound, Math.Min(0, presses.Start - Lead));
        }

        void Close()
        {
            clock.Pause();
            Unload();
            add?.Dispose();
            (song, presses, melody, add, fix) = (null, null, null, null, null);
            ListSongs();
        }

        void Unload()
        {
            if (sound != null) Destroy(sound);
            sound = null;
        }

        void Update()
        {
            fix?.Update();
            if (presses == null || song == null) return;
            presses.Update(clock.Now);
            finished |= clock.Now > presses.End + 1.5 || !clock.Playing;
        }

        void OnGUI()
        {
            Begin();
            ReadKeys(Event.current);
            if (add != null) add.Draw();
            else if (song == null) DrawSongs();
            else if (fix != null) fix.Draw();
            else if (presses == null) Write(new Rect(0, 0, Wide, Tall), "Şarkı açılıyor", 44, Soft);
            else if (finished) DrawResult();
            else DrawPlay(clock.Now);
            DrawTop();
        }

        void ReadKeys(Event now)
        {
            if (now.keyCode == KeyCode.Escape && now.type == EventType.KeyDown && add is not { Working: true })
            {
                if (fix?.Cancel() != true) Close();
            }
            else if (fix != null)
            {
                fix.ReadKeys(now);
                return;
            }
            else if (song == null) return;
            else if (melody != null)
            {
                if (finished || !melody.ReadKeys(now, clock.Now)) return;
            }
            else if (now.keyCode == KeyCode.Space && now.type == EventType.KeyDown) Press(true);
            else if (now.keyCode == KeyCode.Space && now.type == EventType.KeyUp) Press(false);
            else return;
            now.Use();
        }

        void Press(bool down)
        {
            if (down == pressed || presses == null || finished) return;
            pressed = down;
            if (down) presses.Strike(clock.Now);
            else presses.Release(clock.Now);
        }

        void DrawTop()
        {
            var brand = new Rect(48, 32, 330, 48);
            Write(new Rect(brand.x, brand.y, 90, 48), "Prova", 32, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Write(new Rect(brand.x + Width("Prova ", 32, FontStyle.Bold), brand.y, 240, 48), "Voice Engine", 32, Red, TextAnchor.MiddleLeft, FontStyle.Bold);
            if (song != null || add != null)
            {
                if (GUI.Button(brand, GUIContent.none, GUIStyle.none)) Close();
                else if (song != null) Write(new Rect(0, 32, Wide, 48), song.Map.title, 28, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            }
            DrawVolume(new Rect(Wide - 398, 32, 350, 48));
        }

        void DrawVolume(Rect place)
        {
            Write(new Rect(place.x, place.y, 60, place.height), "Ses", 24, Ink, TextAnchor.MiddleLeft);
            var track = new Rect(place.x + 60, place.center.y - 4, 200, 8);
            var grab = new Rect(track.x - 10, place.y, track.width + 20, place.height);
            var mouse = Event.current;
            if (mouse.type == EventType.MouseDown && grab.Contains(mouse.mousePosition)) sliding = true;
            if (sliding && mouse.type is (EventType.MouseDown or EventType.MouseDrag))
            {
                clock.volume = Mathf.Clamp01((mouse.mousePosition.x - track.x) / track.width);
                mouse.Use();
            }
            if (sliding && mouse.rawType == EventType.MouseUp)
            {
                sliding = false;
                PlayerPrefs.SetFloat("volume", clock.volume);
                sampler.volume = clock.volume * clock.volume;
                if (!clock.Playing) sampler.Play();
            }
            var level = clock.volume;
            Fill(track, Edge);
            Fill(new Rect(track.x, track.y, track.width * level, track.height), Teal);
            Fill(new Rect(track.x + track.width * level - 7, place.center.y - 14, 14, 28), Ink);
            Write(new Rect(track.xMax + 20, place.y, 70, place.height), $"%{Mathf.RoundToInt(level * 100)}", 24, Ink, TextAnchor.MiddleLeft);
        }

        void DrawSongs()
        {
            var column = new Rect(Wide / 2 - 480, 190, 960, 780);
            Write(new Rect(column.x, column.y, column.width, 80), "Hangi şarkıyı deneyelim?", 50, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            if (Button(new Rect(column.xMax - 240, column.y + 4, 220, 72), "Şarkı ekle", Red))
            {
                add = new AddScreen(Own, made => Open(made, true));
                return;
            }
            if (problem != "") Write(new Rect(column.x, column.y + 86, column.width, 40), problem, 24, Scan, TextAnchor.MiddleLeft);
            if (songs.Count == 0)
            {
                Write(new Rect(column.x, column.y + 140, column.width, 40), "Hazır şarkı yok. Kendi şarkını ekleyebilirsin.", 26, Soft, TextAnchor.MiddleLeft);
                return;
            }
            var list = new Rect(column.x, column.y + 140, column.width, column.height - 140);
            scroll = GUI.BeginScrollView(list, scroll, new Rect(0, 0, list.width - 20, songs.Count * 100));
            for (var i = 0; i < songs.Count; i++)
            {
                var row = new Rect(0, i * 100, list.width - 20, 86);
                var mine = songs[i].Path.StartsWith(Own, StringComparison.Ordinal);
                var over = row.Contains(Event.current.mousePosition);
                Fill(row, over ? Edge : Panel);
                Write(new Rect(28, row.y, row.width - 160, row.height), songs[i].Map.title, 32, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                Write(new Rect(row.width - 128, row.y, 100, row.height), Clock(songs[i].Map.duration), 26, Soft, TextAnchor.MiddleRight);
                if (mine && !IsWordless(songs[i].Map) && Button(new Rect(row.width - 290, row.y + 16, 150, 54), "Düzelt", Ground, size: 22)) Open(songs[i], true);
                else if (GUI.Button(row, GUIContent.none, GUIStyle.none)) Open(songs[i]);
            }
            GUI.EndScrollView();
        }

        void DrawPlay(double now)
        {
            if (melody != null)
            {
                if (!DrawLevels()) DrawVerdict(melody.Draw(now), now);
                return;
            }
            var lines = song.Map.lines;
            var current = Array.FindIndex(lines, line => line.end + 0.25 > now);
            if (current >= 0)
            {
                DrawLine(current, 300, 84, now);
                if (current + 1 < lines.Length) Write(new Rect(0, 445, Wide, 60), Text(lines[current + 1]), 36, Dim);
            }
            DrawLane(now);
            DrawKey(now);
        }

        /// <summary>Zorluk düğmeleri; seçim değişince şarkıyı baştan başlatır ve true döner.</summary>
        bool DrawLevels()
        {
            var place = new Rect(48, 96, 130, 52);
            foreach (var chart in song.Map.charts)
            {
                var name = chart.level switch { "easy" => "Kolay", "medium" => "Orta", _ => "Zor" };
                if (chart.level == level)
                {
                    Fill(place, Ink);
                    Write(place, name, 24, Ground, TextAnchor.MiddleCenter, FontStyle.Bold);
                }
                else if (Button(place, name, Panel, size: 24))
                {
                    PlayerPrefs.SetString("level", chart.level);
                    Restart();
                    return true;
                }
                place.x += place.width + 4;
            }
            return false;
        }

        /// <summary>Satırı hece hece yazar; söylenen hece aydınlanır, altındaki çizgi hecenin süresi kadar dolar.</summary>
        void DrawLine(int index, float y, int size, double now)
        {
            var line = song.Map.lines[index];
            var full = Width(Text(line), size, FontStyle.Bold);
            if (full > Wide - 160)
            {
                size = (int)(size * (Wide - 160) / full);
                full = Width(Text(line), size, FontStyle.Bold);
            }
            var before = "";
            var press = presses.All.FirstOrDefault(each => each.Syllable == line.words[0].syllables[0]);
            var at = presses.All.TakeWhile(each => each != press).Count();
            foreach (var word in line.words)
            {
                foreach (var syllable in word.syllables)
                {
                    var x = (Wide - full) / 2 + Width(before, size, FontStyle.Bold);
                    before += syllable.text;
                    var span = (Wide - full) / 2 + Width(before, size, FontStyle.Bold) - x;
                    var mine = presses.All[at++];
                    var sung = now >= syllable.start;
                    Write(new Rect(x, y, span, size * 1.3f), syllable.text, size, Tint(mine, sung), TextAnchor.MiddleLeft, FontStyle.Bold);
                    if (!sung) continue;
                    var part = Mathf.Clamp01((float)((now - syllable.start) / syllable.Length));
                    Fill(new Rect(x, y + size * 1.36f, (span - 6) * part, 6), now < syllable.end ? Ink : Edge);
                }
                before += " ";
            }
        }

        /// <summary>Heceler sağdan akar, çizgiye değdiği an basılır; kutunun boyu hecenin süresidir.</summary>
        void DrawLane(double now)
        {
            var lane = new Rect(0, 590, Wide, 150);
            Fill(lane, Panel);
            var hit = Wide * HitLine;
            foreach (var press in presses.All)
            {
                var x = hit + (float)(press.Start - now) * LaneSpeed;
                if (x > Wide) break;
                var length = Mathf.Max(10, (float)press.Syllable.Length * LaneSpeed - 6);
                if (x + length < 0) continue;
                var box = new Rect(x, press.Holds ? lane.y + 35 : lane.y + 50, length, press.Holds ? 80 : 50);
                var color = press.Verdict == Verdict.Waiting ? press.Holds ? Soft : Dim : Tint(press, true);
                Fill(box, new Color(color.r, color.g, color.b, press.Verdict == Verdict.Waiting ? 0.9f : 0.35f));
                if (press.Held) Fill(new Rect(x, box.y, Mathf.Clamp((float)press.Filled(now) * LaneSpeed - 6, 0, length), box.height), Teal);
                Fill(new Rect(x, box.y, 5, box.height), press.Verdict == Verdict.Waiting ? Ink : color);
            }
            Fill(new Rect(hit - 3, lane.y - 16, 6, lane.height + 32), Red);
        }

        void DrawKey(double now)
        {
            var key = new Rect(Wide * HitLine - 170, 800, 340, 90);
            Fill(key, pressed ? Teal : Edge);
            Write(key, "Boşluk", 32, pressed ? Ground : Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var mouse = Event.current;
            if (mouse.type == EventType.MouseDown && key.Contains(mouse.mousePosition)) Press(true);
            if (mouse.rawType == EventType.MouseUp && !sliding) Press(false);
            DrawVerdict(new Rect(key.xMax + 50, key.y, 700, key.height), now);
        }

        void DrawVerdict(Rect place, double now)
        {
            if (presses.Last is not { } last || now - last.Start > 1.2) return;
            if (last != judged) (judged, verdict) = (last, Say(last));
            Write(place, verdict, 40, Tint(last, true), TextAnchor.MiddleLeft, FontStyle.Bold);
        }

        void DrawResult()
        {
            var hits = presses.All.Where(press => press.Verdict is Verdict.Perfect or Verdict.Early or Verdict.Late).ToList();
            Write(new Rect(0, 230, Wide, 90), $"{presses.All.Count} {(Wordless ? "notadan" : "heceden")} {hits.Count} tanesine {(Wordless ? "doğru " : "")}bastın", 56, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            if (hits.Count > 0)
            {
                var off = hits.Average(press => press.Off);
                var habit = Math.Abs(off) < 0.015 ? "Basışların ortalaması tam yerinde" : $"Ortalama {Math.Abs(off):0.00} saniye {(off < 0 ? "erken" : "geç")} basıyorsun";
                Write(new Rect(0, 330, Wide, 50), habit, 30, Soft);
            }
            var boxes = new List<(Verdict, string, Color)> { (Verdict.Perfect, "Tam", Teal), (Verdict.Early, "Erken", Ink), (Verdict.Late, "Geç", Ink), (Verdict.Missed, "Kaçan", Scan) };
            if (Wordless) boxes.Insert(3, (Verdict.WrongKey, "Yanlış tuş", Scan));
            for (var i = 0; i < boxes.Count; i++)
            {
                var box = new Rect(Wide / 2 - (boxes.Count * 245 - 20) / 2 + i * 245, 450, 225, 180);
                Fill(box, Panel);
                Write(new Rect(box.x, box.y + 24, box.width, 80), presses.Count(boxes[i].Item1).ToString(), 64, boxes[i].Item3, TextAnchor.MiddleCenter, FontStyle.Bold);
                Write(new Rect(box.x, box.y + 112, box.width, 44), boxes[i].Item2, 28, Soft);
            }
            if (Button(new Rect(Wide / 2 - 330, 720, 320, 84), "Yeniden çal", Red, size: 30)) Restart();
            else if (Button(new Rect(Wide / 2 + 10, 720, 320, 84), "Şarkılara dön", Edge, size: 30)) Close();
        }

        static string Say(Press press) => press.Verdict switch
        {
            Verdict.Perfect => "Tam",
            Verdict.Early => $"{-press.Off:0.00} saniye erken",
            Verdict.Late => $"{press.Off:0.00} saniye geç",
            Verdict.WrongKey => "Yanlış tuş",
            _ => "Kaçtı",
        };

        internal static Color Tint(Press press, bool sung) => press.Verdict switch
        {
            Verdict.Perfect => Teal,
            Verdict.Early or Verdict.Late => Ink,
            Verdict.Missed or Verdict.WrongKey => Scan,
            _ => sung ? Ink : Dim,
        };

        static string Text(SongMap.Line line) => string.Join(" ", line.words.Select(word => word.text));
        static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        /// <summary>Şarkı çalmıyorken seçilen ses yüksekliğini duyuran kısa akor.</summary>
        static AudioClip MakeChord()
        {
            const int rate = 44100;
            var wave = new float[(int)(rate * 0.6)];
            for (var i = 0; i < wave.Length; i++)
            {
                var at = i / (float)rate;
                var rise = Mathf.Min(1, at / 0.03f, (0.6f - at) / 0.25f);
                foreach (var pitch in new[] { 262, 330, 392 }) wave[i] += 0.18f * rise * Mathf.Sin(2 * Mathf.PI * pitch * at);
            }
            var clip = AudioClip.Create("chord", wave.Length, 1, rate, false);
            clip.SetData(wave, 0);
            return clip;
        }

        /// <summary>Hecenin başladığını duyuran kısa tık.</summary>
        static AudioClip MakeTick()
        {
            const int rate = 44100;
            var wave = new float[rate / 20];
            for (var i = 0; i < wave.Length; i++) wave[i] = 0.5f * Mathf.Sin(2 * Mathf.PI * 1900 * i / rate) * Mathf.Exp(-i / (rate * 0.008f));
            var clip = AudioClip.Create("tick", wave.Length, 1, rate, false);
            clip.SetData(wave, 0);
            return clip;
        }
    }
}
