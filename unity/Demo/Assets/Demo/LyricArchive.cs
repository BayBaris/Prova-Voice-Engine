using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace ProvaVoice.Demo
{
    /// <summary>Şarkının sözünü LRCLIB arşivinde arar; zamanlarına güvenilmediği için yalnız metni alır.</summary>
    static class LyricArchive
    {
        [Serializable]
        sealed class Hits
        {
            public Hit[] all;
        }

        [Serializable]
        sealed class Hit
        {
            public string trackName, artistName, plainLyrics;
            public float duration;
        }

        /// <summary>Süresi en yakın kaydın sözü; arşivde yoksa null. Arşive ulaşılamazsa IOException verir.</summary>
        public static async Awaitable<string> Find(string title, string artist, float duration, CancellationToken stop)
        {
            var address = $"https://lrclib.net/api/search?track_name={UnityWebRequest.EscapeURL(title)}&artist_name={UnityWebRequest.EscapeURL(artist)}";
            using var request = UnityWebRequest.Get(address);
            request.timeout = 20;
            _ = request.SendWebRequest();
            while (!request.isDone) await Awaitable.NextFrameAsync(stop);
            if (request.result != UnityWebRequest.Result.Success) throw new IOException("Söz arşivine ulaşılamadı. Sözü kendin yapıştırabilirsin.");
            return Pick(request.downloadHandler.text, title, artist, duration);
        }

        internal static string Pick(string json, string title, string artist, float duration) =>
            (JsonUtility.FromJson<Hits>("{\"all\":" + json + "}").all ?? Array.Empty<Hit>())
            .Where(hit => !string.IsNullOrWhiteSpace(hit.plainLyrics) && Alike(hit.trackName, title) && Alike(hit.artistName, artist))
            .OrderBy(hit => Math.Abs(hit.duration - duration)).FirstOrDefault()?.plainLyrics;

        static bool Alike(string a, string b)
        {
            (a, b) = (Plain(a), Plain(b));
            return a != "" && b != "" && (a.Contains(b) || b.Contains(a));
        }

        /// <summary>Yalnız ASCII harf ve rakam bırakır; ç ile c, ı ile i aynı sayılır.</summary>
        public static string Plain(string text)
        {
            var made = new StringBuilder();
            foreach (var letter in text.Replace('ı', 'i').Replace('İ', 'i').ToLowerInvariant().Normalize(NormalizationForm.FormD))
                if (letter < 128 && char.IsLetterOrDigit(letter)) made.Append(letter);
                else if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark && made.Length > 0 && made[^1] != '-') made.Append('-');
            return made.ToString().Trim('-');
        }
    }
}
