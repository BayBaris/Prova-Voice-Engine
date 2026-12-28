using System;
using UnityEngine;

namespace ProvaVoice
{
    /// <summary>Şarkının haritası: vuruşlar, satırlar, kelimeler ve heceler. Anlar saniyedir ve ses dosyasının ilk örneğinden sayılır.</summary>
    [Serializable]
    public sealed class SongMap
    {
        const string Kind = "song-map";
        const int Newest = 1;

        [Serializable]
        public sealed class Line
        {
            public double start, end;
            public Word[] words;
            /// <summary>Motor bu satırı net duyamadı, dinlenip düzeltilmesi iyi olur.</summary>
            public bool doubtful;
        }

        [Serializable]
        public sealed class Word
        {
            public string text;
            public double start, end;
            /// <summary>Kelimenin ne kadar net duyulduğu, 0 ile 1 arası.</summary>
            public float trust;
            public Syllable[] syllables;
        }

        [Serializable]
        public sealed class Syllable
        {
            public string text;
            public double start, end;

            /// <summary>Hecenin süresi; hangi uzunluğun basılı tutulacağına oyun karar verir.</summary>
            public double Length => end - start;
        }

        public string format;
        public int version;
        public string id, title, artist, language;
        public double duration;
        public double[] beats;
        /// <summary>Sözler bir vuruşu kaça bölüyor.</summary>
        public int beatParts;
        public Line[] lines;

        /// <summary>map.json metnini okur; biçimi tanımazsa FormatException verir.</summary>
        public static SongMap Read(string json)
        {
            SongMap map;
            try
            {
                map = JsonUtility.FromJson<SongMap>(json);
            }
            catch (ArgumentException error)
            {
                throw new FormatException("Harita okunamadı, dosya bozuk.", error);
            }
            if (map == null || map.format != Kind) throw new FormatException("Bu dosya bir şarkı haritası değil.");
            if (map.version != Newest) throw new FormatException($"Haritanın sürümü {map.version}, bu paket {Newest} sürümünü okuyor.");
            return map;
        }

        /// <summary>Haritayı Read'in okuduğu metne çevirir.</summary>
        public string Write() => JsonUtility.ToJson(this);
    }
}
