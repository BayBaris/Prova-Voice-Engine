using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ProvaVoice.Making;
using UnityEngine;
using static ProvaVoice.Demo.Drawing;

namespace ProvaVoice.Demo
{
    /// <summary>Oyuncunun kendi şarkısını eklediği ekran: dosya, söz ve motorun çalışması.</summary>
    sealed class AddScreen : IDisposable
    {
        static readonly string[] steps = { "Vokal ayrılıyor", "Davul ayrılıyor", "Harfler dinleniyor", "Heceler yerleştiriliyor" };

        readonly string root;
        readonly Action<SongFolder> finished;
        readonly CancellationTokenSource closed = new();
        CancellationTokenSource work;
        AudioClip clip;
        string file = "", title = "", artist = "", lyrics = "", problem = "", news = "";
        bool searching, opening;
        Vector2 scroll;
        volatile int step;
        volatile float part;

        /// <param name="root">Hazırlanan şarkıların yazılacağı klasör.</param>
        public AddScreen(string root, Action<SongFolder> finished) => (this.root, this.finished) = (root, finished);

        static string Models => Path.Combine(Application.streamingAssetsPath, "ProvaVoice");

        public bool Working => work != null;

        public void Dispose()
        {
            closed.Cancel();
            work?.Cancel();
            if (clip != null) UnityEngine.Object.Destroy(clip);
        }

        public void Draw()
        {
            if (Working) DrawWork();
            else DrawForm();
        }

        void DrawForm()
        {
            float left = Wide / 2 - 760, right = Wide / 2 - 160;
            Write(new Rect(left, 150, 500, 70), "Şarkını ekle", 56, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            if (Button(new Rect(left, 260, 520, 90), file == "" ? "Müzik dosyasını seç" : "Başka dosya seç", file == "" ? Red : Edge, !opening)) Choose();
            Write(new Rect(left, 358, 520, 40), opening ? "Dosya açılıyor" : file == "" ? "mp3, ogg ya da wav. Dosya bilgisayarından çıkmaz." : Path.GetFileName(file), 22, Soft, TextAnchor.MiddleLeft);
            Write(new Rect(left, 430, 520, 34), "Şarkı", 24, Soft, TextAnchor.MiddleLeft);
            title = Field(new Rect(left, 468, 520, 60), title);
            Write(new Rect(left, 548, 520, 34), "Söyleyen", 24, Soft, TextAnchor.MiddleLeft);
            artist = Field(new Rect(left, 586, 520, 60), artist);
            if (Button(new Rect(left, 670, 520, 70), searching ? "Aranıyor" : "Sözünü arşivde ara", Edge, clip != null && !searching && title.Trim() != "" && artist.Trim() != "")) Search();
            Write(new Rect(left, 750, 520, 90), news, 22, Soft, TextAnchor.UpperLeft, wrap: true);

            Write(new Rect(right, 160, 920, 50), "Şarkının sözleri", 30, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            lyrics = Area(new Rect(right, 220, 920, 620), lyrics, ref scroll);
            if (lyrics == "") Write(new Rect(right + 20, 234, 880, 80), "Söylendiği sırayla, her satıra bir dize. Nakarat her geldiğinde tekrar yazılır.", 24, Dim, TextAnchor.UpperLeft, wrap: true);
            if (Button(new Rect(right, 870, 380, 90), "Motor zamanlasın", Red, clip != null && lyrics.Trim() != "" && title.Trim() != "")) Make();
            Write(new Rect(right + 410, 870, 510, 90), problem, 24, Scan, TextAnchor.MiddleLeft, wrap: true);
        }

        void DrawWork()
        {
            var box = new Rect(Wide / 2 - 400, 380, 800, 12);
            Write(new Rect(0, 250, Wide, 90), steps[step], 56, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            Fill(box, Edge);
            Fill(new Rect(box.x, box.y, box.width * part, box.height), Teal);
            Write(new Rect(0, 410, Wide, 40), $"{step + 1}. adım, toplam {steps.Length}", 24, Soft);
            Write(new Rect(Wide / 2 - 400, 480, 800, 110), "Ekran kartın yalnız bu şarkı hazırlanırken çalışır, bitince durur. Hızlı bir kartta bir dakikadan kısa, yavaş bilgisayarda birkaç dakika sürer.", 24, Soft, TextAnchor.UpperCenter, wrap: true);
            if (Button(new Rect(Wide / 2 - 140, 640, 280, 76), work.IsCancellationRequested ? "Duruyor" : "Vazgeç", Edge, !work.IsCancellationRequested)) work.Cancel();
        }

        async void Choose()
        {
            var chosen = FileDialog.Open("Müzik dosyasını seç", "Müzik", "*.mp3;*.ogg;*.wav");
            if (chosen == null) return;
            (opening, problem) = (true, "");
            try
            {
                var loaded = await SongFolder.LoadSound(chosen, closed.Token);
                if (clip != null) UnityEngine.Object.Destroy(clip);
                (clip, file) = (loaded, chosen);
                (artist, title) = NamesOf(Path.GetFileNameWithoutExtension(chosen));
                news = "";
            }
            catch (IOException error)
            {
                problem = error.Message;
            }
            catch (OperationCanceledException)
            {
            }
            opening = false;
        }

        /// <summary>"Söyleyen - Şarkı (Official Video)" biçimindeki dosya adını ayırır.</summary>
        internal static (string Artist, string Title) NamesOf(string name)
        {
            name = Regex.Replace(name.Replace('_', ' '), @"\s*[(\[][^)\]]*[)\]]", "").Trim();
            var parts = Regex.Split(name, @"\s+[-–—]\s+");
            return parts.Length > 1 ? (parts[0].Trim(), string.Join(" ", parts.Skip(1)).Trim()) : ("", name);
        }

        async void Search()
        {
            (searching, news) = (true, "");
            try
            {
                var found = await LyricArchive.Find(title.Trim(), artist.Trim(), clip.length, closed.Token);
                if (found != null) (lyrics, news) = (found, "Söz bulundu. Şarkıyla aynı mı, bir göz at.");
                else news = "Arşivde yok. Sözü internette ya da videonun yorumlarında bulup yapıştırabilirsin.";
            }
            catch (IOException error)
            {
                news = error.Message;
            }
            catch (OperationCanceledException)
            {
            }
            searching = false;
        }

        async void Make()
        {
            if (!File.Exists(Path.Combine(Models, "vocals.onnx")))
            {
                problem = "Motorun modelleri yok. Önce motorun klasöründe models komutu çalıştırılmalı.";
                return;
            }
            var stop = work = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
            (step, part, problem) = (0, 0, "");
            try
            {
                var sides = Split(clip);
                var (rate, words, folder) = (clip.frequency, lyrics, Models);
                var made = await Task.Run(() =>
                {
                    using var models = new OnnxModels(folder);
                    return new SongMaker(models).Make(sides[0], sides[1], rate, words, Language.Of(words), (at, done) => (step, part) = ((int)at, done), stop.Token);
                });
                if (closed.IsCancellationRequested) return;
                finished(Save(made));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                problem = error is FormatException ? error.Message : "Motor çalışamadı: " + error.Message;
                Debug.LogException(error);
            }
            finally
            {
                work = null;
                stop.Dispose();
            }
        }

        static float[][] Split(AudioClip clip)
        {
            var all = new float[clip.samples * clip.channels];
            clip.GetData(all, 0);
            var sides = new[] { new float[clip.samples], new float[clip.samples] };
            for (var side = 0; side < 2; side++)
                for (var i = 0; i < clip.samples; i++) sides[side][i] = all[i * clip.channels + Math.Min(side, clip.channels - 1)];
            return sides;
        }

        SongFolder Save(MadeSong made)
        {
            var name = LyricArchive.Plain(title) is { Length: > 0 } plain ? plain : "song";
            var path = Enumerable.Range(1, 9999).Select(number => Path.Combine(root, number == 1 ? name : $"{name}-{number}")).First(each => !Directory.Exists(each));
            Directory.CreateDirectory(path);
            File.Copy(file, Path.Combine(path, "audio" + Path.GetExtension(file).ToLowerInvariant()));
            File.WriteAllText(Path.Combine(path, "map.json"), made.ToJson(Path.GetFileName(path), title.Trim(), artist.Trim()));
            return SongFolder.Open(path);
        }
    }
}
