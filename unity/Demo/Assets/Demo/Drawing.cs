using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
        static Material brush;
        static float scale;

        /// <summary>Pencerenin o anki genişliği.</summary>
        public static float Wide { get; private set; }

        /// <summary>Her OnGUI'nin başında ölçeği kurar ve zemini boyar.</summary>
        public static void Begin()
        {
            scale = Mathf.Min(Screen.height / Tall, Screen.width / Least);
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

        /// <summary>Uçları yuvarlak kutu; kare verilirse daire olur.</summary>
        public static void Pill(Rect place, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(place, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, Mathf.Min(place.width, place.height) / 2);
        }

        /// <summary>Noktalardan geçen kalın çizgiyi tek seferde çizer; kenarları bir ekran noktası boyunca saydamlaşır.</summary>
        /// <param name="edge">Rengin değiştiği yer; solu before, sağı after ile boyanır.</param>
        public static void Curve(List<Vector2> points, float thick, float edge, Color before, Color after)
        {
            if (points.Count < 2 || Event.current.type != EventType.Repaint) return;
            if (brush == null) brush = MakeBrush();
            brush.SetPass(0);
            float soft = 1 / scale, inner = (thick - soft) / 2, outer = inner + soft;
            GL.Begin(GL.QUADS);
            var side = SideOf(points, 0);
            for (var i = 1; i < points.Count; i++)
            {
                var (from, to, next) = (points[i - 1], points[i], SideOf(points, i));
                var color = from.x + to.x < edge * 2 ? before : after;
                var clear = new Color(color.r, color.g, color.b, 0);
                Band(from + side * outer, to + next * outer, clear, from + side * inner, to + next * inner, color);
                Band(from + side * inner, to + next * inner, color, from - side * inner, to - next * inner, color);
                Band(from - side * inner, to - next * inner, color, from - side * outer, to - next * outer, clear);
                side = next;
            }
            GL.End();
        }

        static void Band(Vector2 a, Vector2 b, Color upper, Vector2 c, Vector2 d, Color lower)
        {
            GL.Color(upper);
            GL.Vertex(a);
            GL.Vertex(b);
            GL.Color(lower);
            GL.Vertex(d);
            GL.Vertex(c);
        }

        /// <summary>Çizginin o noktadaki yanı: iki komşusunun arasındaki yöne dik.</summary>
        internal static Vector2 SideOf(List<Vector2> points, int at)
        {
            var way = (points[Mathf.Min(at + 1, points.Count - 1)] - points[Mathf.Max(at - 1, 0)]).normalized;
            return new Vector2(-way.y, way.x);
        }

        static Material MakeBrush()
        {
            var made = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            made.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            made.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            made.SetInt("_Cull", (int)CullMode.Off);
            made.SetInt("_ZWrite", 0);
            made.SetInt("_ZTest", (int)CompareFunction.Always);
            return made;
        }

        static Color Shade(int code) => new Color32((byte)(code >> 16), (byte)(code >> 8), (byte)code, 255);
    }
}
