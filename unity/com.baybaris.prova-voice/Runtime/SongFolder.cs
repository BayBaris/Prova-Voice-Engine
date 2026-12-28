using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace ProvaVoice
{
    /// <summary>Diskteki bir şarkı klasörü: map.json ve yanındaki ses (audio.ogg, audio.mp3 ya da audio.wav).</summary>
    public sealed class SongFolder
    {
        const string MapFile = "map.json";
        static readonly (string Name, AudioType Type)[] sounds = { ("audio.ogg", AudioType.OGGVORBIS), ("audio.mp3", AudioType.MPEG), ("audio.wav", AudioType.WAV) };

        SongFolder(string path, SongMap map)
        {
            Path = path;
            Map = map;
        }

        public string Path { get; }
        public SongMap Map { get; }

        /// <summary>Verilen klasörün içindeki şarkılar, adlarına göre sıralı. Okunamayan şarkı atlanır ve uyarı olarak yazılır.</summary>
        public static List<SongFolder> List(string root)
        {
            var found = new List<SongFolder>();
            if (!Directory.Exists(root)) return found;
            foreach (var path in Directory.GetDirectories(root).Where(HasSong))
            {
                try
                {
                    found.Add(Open(path));
                }
                catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
                {
                    Debug.LogWarning($"{path}: {error.Message}");
                }
            }
            return found.OrderBy(song => song.Map.title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static SongFolder Open(string path) => new(path, SongMap.Read(File.ReadAllText(System.IO.Path.Combine(path, MapFile))));

        /// <summary>Düzeltilen haritayı yerine yazar.</summary>
        public void Save() => File.WriteAllText(System.IO.Path.Combine(Path, MapFile), Map.Write());

        /// <summary>Şarkının sesini açar; dosya okunamazsa IOException verir.</summary>
        public Awaitable<AudioClip> LoadSound(CancellationToken stop = default) => LoadSound(SoundOf(Path), stop);

        /// <summary>Verilen ogg, mp3 ya da wav dosyasını açar; dosya okunamazsa IOException verir.</summary>
        public static async Awaitable<AudioClip> LoadSound(string file, CancellationToken stop = default)
        {
            var type = sounds.FirstOrDefault(sound => file.EndsWith(System.IO.Path.GetExtension(sound.Name), StringComparison.OrdinalIgnoreCase)).Type;
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(System.IO.Path.GetFullPath(file)).AbsoluteUri, type);
            _ = request.SendWebRequest();
            while (!request.isDone) await Awaitable.NextFrameAsync(stop);
            var clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
            if (clip == null || clip.samples == 0) throw new IOException($"{System.IO.Path.GetFileName(file)} açılamadı.");
            clip.name = System.IO.Path.GetFileNameWithoutExtension(file);
            return clip;
        }

        static string SoundOf(string path) => sounds.Select(sound => System.IO.Path.Combine(path, sound.Name)).FirstOrDefault(File.Exists);

        static bool HasSong(string path) => File.Exists(System.IO.Path.Combine(path, MapFile)) && SoundOf(path) != null;
    }
}
