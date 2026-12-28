using UnityEngine;

namespace ProvaVoice.Demo
{
    /// <summary>Ekranların ortak kalemi: renkler, yazı, kutu ve düğme. Pencere en az 1720x1080 birimdir, büyük pencerede birim büyür.</summary>
    static class Drawing
    {
        public const float Tall = 1080;
        const float Least = 1720;

        public static readonly Color Ground = Shade(0x0D0F14), Panel = Shade(0x151922), Edge = Shade(0x2B313D), Ink = Shade(0xF2F0EB),
            Soft = Shade(0xAEB3BE), Dim = Shade(0x6D7584), Red = Shade(0xD72638), Scan = Shade(0xFF9AA5), Teal = Shade(0x2EC4B6);

        static GUIStyle text, field;

        /// <summary>Pencerenin o anki genişliği.</summary>
        public static float Wide { get; private set; }

        /// <summary>Her OnGUI'nin başında ölçeği kurar ve zemini boyar.</summary>
        public static void Begin()
        {
            var scale = Mathf.Min(Screen.height / Tall, Screen.width / Least);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            Wide = Screen.width / scale;
            text ??= new GUIStyle(GUI.skin.label) { wordWrap = false, padding = new RectOffset(), margin = new RectOffset(), clipping = TextClipping.Overflow };
            if (field == null)
            {
                field = new GUIStyle(GUI.skin.label) { fontSize = 26, padding = new RectOffset(18, 18, 14, 14) };
                foreach (var look in new[] { field.normal, field.hover, field.focused, field.active }) look.textColor = Ink;
            }
            GUI.skin.settings.cursorColor = Ink;
            GUI.skin.settings.selectionColor = new Color(Teal.r, Teal.g, Teal.b, 0.4f);
            Fill(new Rect(0, 0, Wide, Screen.height / scale), Ground);
        }

        public static float Width(string words, int size, FontStyle weight = FontStyle.Normal)
        {
            text.fontSize = size;
            text.fontStyle = weight;
            // Sondaki boşluk ölçüye girmediği için bir harfle birlikte ölçülür.
            return text.CalcSize(new GUIContent(words + "|")).x - text.CalcSize(new GUIContent("|")).x;
        }

        public static void Write(Rect place, string words, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter, FontStyle weight = FontStyle.Normal, bool wrap = false)
        {
            text.fontSize = size;
            text.fontStyle = weight;
            text.alignment = anchor;
            text.wordWrap = wrap;
            text.normal.textColor = text.hover.textColor = color;
            GUI.Label(place, words, text);
        }

        public static bool Button(Rect place, string words, Color color, bool ready = true, int size = 26)
        {
            var over = ready && place.Contains(Event.current.mousePosition);
            Fill(place, over ? Color.Lerp(color, Ink, 0.12f) : ready ? color : Panel);
            Write(place, words, size, ready ? Ink : Dim, TextAnchor.MiddleCenter, FontStyle.Bold);
            return GUI.Button(place, GUIContent.none, GUIStyle.none) && ready;
        }

        public static string Field(Rect place, string words)
        {
            Fill(place, Panel);
            field.wordWrap = false;
            field.alignment = TextAnchor.MiddleLeft;
            return GUI.TextField(place, words, field);
        }

        /// <summary>Çok satırlı yazı kutusu; metin uzayınca kendi içinde kayar.</summary>
        public static string Area(Rect place, string words, ref Vector2 scroll)
        {
            Fill(place, Panel);
            field.wordWrap = true;
            field.alignment = TextAnchor.UpperLeft;
            var inside = new Rect(0, 0, place.width - 20, 0);
            inside.height = Mathf.Max(place.height, field.CalcHeight(new GUIContent(words + "\n"), inside.width));
            scroll = GUI.BeginScrollView(place, scroll, inside);
            words = GUI.TextArea(inside, words, field);
            GUI.EndScrollView();
            return words;
        }

        public static void Fill(Rect place, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.color = color;
            GUI.DrawTexture(place, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static Color Shade(int code) => new Color32((byte)(code >> 16), (byte)(code >> 8), (byte)code, 255);
    }
}
