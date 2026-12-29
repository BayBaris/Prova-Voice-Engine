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
    /// <summary>Oyuncunun kendi şarkısını eklediği ekran: dosya, varsa söz ve motorun çalışması.</summary>
    sealed class AddScreen : IDisposable
    {
        readonly string root;
        readonly Action<SongFolder> finished;
        readonly CancellationTokenSource closed = new();
        CancellationTokenSource work;
        AudioClip clip;
        string file = "", title = "", artist = "", lyrics = "", found = "", asked = "", problem = "", news = "";
        bool searching, opening, worded;
        Vector2 scroll;
        volatile MakingStep step;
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
            if (Button(new Rect(left, 670, 520, 70), searching ? "Aranıyor" : "Sözünü arşivde ara", Edge, clip != null && !searching && Preparation.Named(title, artist))) Search();
            Write(new Rect(left, 750, 520, 90), news, 22, Soft, TextAnchor.UpperLeft, wrap: true);

            Write(new Rect(right, 160, 920, 50), "Şarkının sözleri", 30, Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            lyrics = Area(new Rect(right, 220, 920, 620), lyrics, ref scroll);
            if (lyrics == "") Write(new Rect(right + 20, 234, 880, 80), "Söylendiği sırayla, her satıra bir dize. Nakarat her geldiğinde tekrar yazılır. Şarkının sözü yoksa boş bırak.", 24, Dim, TextAnchor.UpperLeft, wrap: true);
            var sung = Preparation.Worded(lyrics);
            var ready = clip != null && !opening && (sung ? title.Trim() != "" : !searching);
            if (Button(new Rect(right, 870, 380, 90), sung ? "Motor zamanlasın" : "Notalarla hazırla", Red, ready)) Make();
            var beside = new Rect(right + 410, 870, 510, 90);
            if (problem != "") Write(beside, problem, 24, Scan, TextAnchor.MiddleLeft, wrap: true);
            else if (clip != null && !sung) Write(beside, searching || Preparation.AsksFirst(lyrics, title, artist, asked) ? "Önce sözü arşivde aranır. Bulunursa kutuya gelir, yoksa oyunda notalara basılır." : "Söz kutusu boş, oyunda melodinin notalarına basılır.", 24, Soft, TextAnchor.MiddleLeft, wrap: true);
        }

        void DrawWork()
        {
            var box = new Rect(Wide / 2 - 400, 380, 800, 12);
            var (place, count, name) = Preparation.At(worded, step);
            Write(new Rect(0, 250, Wide, 90), name, 56, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            Fill(box, Edge);
            Fill(new Rect(box.x, box.y, box.width * part, box.height), Teal);
            Write(new Rect(0, 410, Wide, 40), $"{place}. adım, toplam {count}", 24, Soft);
            Write(new Rect(Wide / 2 - 400, 480, 800, 110), "Ekran kartın yalnız bu şarkı hazırlanırken çalışır, bitince durur. " + (worded ? "Hızlı bir kartta bir dakikadan kısa, yavaş bilgisayarda birkaç dakika sürer." : "Dört dakikalık bir şarkı hızlı bir kartta yaklaşık bir dakika, kartsız bilgisayarda yaklaşık yedi dakika sürer."), 24, Soft, TextAnchor.UpperCenter, wrap: true);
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
                (news, asked) = ("", "");
                // Arşivden gelen söz eski şarkınındır, elle yazılan durur.
                if (lyrics == found) lyrics = "";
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

        async Awaitable<Answer> Ask()
        {
            var (chosen, before, wanted) = (clip, lyrics, Preparation.Wanted(title, artist));
            (searching, news) = (true, "");
            var answer = Answer.Stopped;
            try
            {
                var text = await LyricArchive.Find(title.Trim(), artist.Trim(), clip.length, closed.Token);
                if (clip == chosen) answer = text != null ? Answer.Found : Answer.Absent;
                // Arama sürerken elle yazılan sözün üstüne yazılmaz.
                if (answer == Answer.Found && lyrics != before) answer = Answer.Stopped;
                if (answer == Answer.Found) (lyrics, found) = (text, text);
            }
            catch (Exception error) when (error is IOException or ArgumentException)
            {
                if (clip == chosen) answer = Answer.Unreachable;
            }
            catch (OperationCanceledException)
            {
            }
            searching = false;
            if (answer == Answer.Stopped) return answer;
            asked = wanted;
            news = answer switch
            {
                Answer.Found => "Söz bulundu. Şarkıyla aynı mı, bir göz at.",
                Answer.Absent => "Arşivde yok. Sözü internette ya da videonun yorumlarında bulup yapıştırabilirsin.",
                _ => "Söz arşivine ulaşılamadı. Sözü kendin yapıştırabilir ya da şarkıyı notalarla hazırlayabilirsin.",
            };
            return answer;
        }

        async void Search() => await Ask();

        async void Make()
        {
            problem = "";
            if (Preparation.AsksFirst(lyrics, title, artist, asked) && !Preparation.GoesOn(await Ask(), lyrics) || opening) return;
            worded = Preparation.Worded(lyrics);
            var language = worded ? Language.Of(lyrics) : null;
            if ((problem = Preparation.Missing(Models, SongMaker.ModelsFor(language))) != "") return;
            var stop = work = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
            (step, part) = (MakingStep.Vocals, 0);
            try
            {
                var sides = Split(clip);
                var (rate, words, folder) = (clip.frequency, lyrics, Models);
                var made = await Task.Run(() =>
                {
                    using var models = new OnnxModels(folder);
                    var maker = new SongMaker(models);
                    void Show(MakingStep at, float done) => (step, part) = (at, done);
                    return language != null ? maker.Make(sides[0], sides[1], rate, words, language, Show, stop.Token) : maker.MakeWordless(sides[0], sides[1], rate, Show, stop.Token);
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
            var called = title.Trim() != "" ? title.Trim() : Path.GetFileNameWithoutExtension(file);
            var name = LyricArchive.Plain(called) is { Length: > 0 } plain ? plain : "song";
            var path = Enumerable.Range(1, 9999).Select(number => Path.Combine(root, number == 1 ? name : $"{name}-{number}")).First(each => !Directory.Exists(each));
            Directory.CreateDirectory(path);
            File.Copy(file, Path.Combine(path, "audio" + Path.GetExtension(file).ToLowerInvariant()));
            File.WriteAllText(Path.Combine(path, "map.json"), made.ToJson(Path.GetFileName(path), called, artist.Trim()));
            return SongFolder.Open(path);
        }
    }
}
