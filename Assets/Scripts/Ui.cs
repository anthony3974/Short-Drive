using UnityEngine;

namespace ShortDrive
{
    /// <summary>The few things the on-screen menus are drawn from: rounded boxes and text with a soft shadow.</summary>
    public static class Ui
    {
        static GUIStyle label;

        public static void Fill(Rect rect, Color colour)
        {
            GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        public static void Round(Rect rect, Color colour, float radius)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, colour, Vector4.zero,
                new Vector4(radius, radius, radius, radius));
        }

        public static void Text(Rect rect, string text, float size, TextAnchor anchor, Color colour, bool shadow = true)
        {
            label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = true, clipping = TextClipping.Overflow };
            label.fontSize = Mathf.RoundToInt(size);
            label.alignment = anchor;
            if (shadow)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.7f * colour.a);
                GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), text, label);
            }
            GUI.color = colour;
            GUI.Label(rect, text, label);
            GUI.color = Color.white;
        }

        /// <summary>A small round-cornered button, in the style of the on-screen controls.</summary>
        public static void Button(Rect rect, string text, float size, bool held)
        {
            Round(rect, held ? new Color(1f, 0.8f, 0.35f, 0.6f) : new Color(0f, 0f, 0f, 0.3f), rect.height * 0.5f);
            Text(rect, text, size, TextAnchor.MiddleCenter, Color.white);
        }
    }
}
