using UnityEngine;

namespace SpaceGame.Unity
{
    /// <summary>Shared paper-and-ink palette and flat, high contrast controls.</summary>
    internal static class PaperUI
    {
        public static Color Ink => new Color(0.10f, 0.16f, 0.24f);
        public static Color Blue => new Color(0.12f, 0.34f, 0.75f);
        public static Color Paper => new Color(0.96f, 0.97f, 0.99f);
        public static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
        public static GUIStyle Text(int size, bool bold = false, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                alignment = anchor, wordWrap = true };
            style.normal.textColor = Ink;
            return style;
        }
        public static GUIStyle Button(int size)
        {
            var style = new GUIStyle(GUI.skin.button) { fontSize = size, fontStyle = FontStyle.Bold,
                padding = new RectOffset(8, 8, 4, 4) };
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused })
            {
                state.background = Texture2D.whiteTexture;
                state.textColor = Ink;
            }
            return style;
        }
        public static bool Action(Rect rect, string text, GUIStyle style, bool primary = false)
        {
            var old = GUI.backgroundColor;
            GUI.backgroundColor = primary ? Blue : new Color(0.88f, 0.92f, 0.98f);
            var oldText = style.normal.textColor;
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused })
                state.textColor = primary ? Color.white : Ink;
            bool pressed = GUI.Button(rect, text, style);
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused }) state.textColor = oldText;
            GUI.backgroundColor = old;
            return pressed;
        }
    }
}
