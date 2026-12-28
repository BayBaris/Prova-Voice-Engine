using System;
using UnityEngine;

namespace ProvaVoice
{
    /// <summary>Şarkının haritası: vuruşlar ile satır, kelime ve heceler; sözsüz şarkıda sözün yerine notalar ve basışlar. Anlar saniyedir ve ses dosyasının ilk örneğinden sayılır.</summary>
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

        /// <summary>Şarkının bir bölümü; benzer bölümler aynı harfi taşır.</summary>
        [Serializable]
        public sealed class Section
        {
            public double start, end;
            public string kind;
        }

        /// <summary>O arada önde olan ses: drums, bass, vocals ya da other.</summary>
        [Serializable]
        public sealed class Lead
        {
            public double start, end;
            public string source;
        }

        [Serializable]
        public sealed class Note
        {
            public double start, end;
            public int pitch;
            /// <summary>Kaynağın şarkı boyunca gezdiği aralıkta notanın yeri, 0 ile 1 arası.</summary>
            public float height;
            public float power;
            /// <summary>Notanın başının ne kadar net duyulduğu, 0 ile 1 arası.</summary>
            public float trust;
            public string source;
            public bool lead, melody, @long;
        }

        /// <summary>Bir zorluğun basışları: easy, medium ya da hard.</summary>
        [Serializable]
        public sealed class Chart
        {
            public string level;
            /// <summary>Tuşların harfleri, soldan sağa.</summary>
            public string keys;
            public Press[] presses;
        }

        [Serializable]
        public sealed class Press
        {
            /// <summary>Basışın, notes içindeki sırası.</summary>
            public int note;
            /// <summary>Basılan tuşun, keys içindeki sırası.</summary>
            public int lane;
            /// <summary>end, start'tan büyükse tuş o ana kadar basılı tutulur.</summary>
            public double start, end;
        }

        public string format;
        public int version;
        public string id, title, artist, language;
        public double duration;
        public double[] beats;
        /// <summary>Sözler bir vuruşu kaça bölüyor.</summary>
        public int beatParts;
        public Line[] lines;

        /// <summary>Bu ve aşağıdakiler yalnız sözsüz şarkıda doludur, sözlü şarkıda dizileri boştur.</summary>
        public Note[] notes;
        public Chart[] charts;
        public Section[] sections;
        public Lead[] leads;
        /// <summary>Ölçü başları.</summary>
        public double[] bars;
        /// <summary>Ölçü kaç vuruş; ölçü bulunamadıysa 0.</summary>
        public int barSize;
        /// <summary>Vuruşların ne kadar düzenli duyulduğu, 0 ile 1 arası.</summary>
        public float beatTrust;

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
            // Sözlü haritada bu alanlar hiç yazılmaz.
            map.notes ??= Array.Empty<Note>();
            map.charts ??= Array.Empty<Chart>();
            map.sections ??= Array.Empty<Section>();
            map.leads ??= Array.Empty<Lead>();
            map.bars ??= Array.Empty<double>();
            return map;
        }

        /// <summary>Haritayı Read'in okuduğu metne çevirir.</summary>
        public string Write() => JsonUtility.ToJson(this);
    }
}
