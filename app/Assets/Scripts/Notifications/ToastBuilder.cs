using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Notifications
{
    /// <summary>What a toast says, already cleaned, wrapped and cut. Pure.</summary>
    public sealed class ToastLayout
    {
        public const int AppChars = 30;
        public const int TitleChars = 32;
        public const int BodyChars = 36;
        public const int BodyLines = 3;
        public const string HiddenBody = "New notification";

        public string App = string.Empty;
        public string Title = string.Empty;
        public readonly List<string> Body = new List<string>();

        public static ToastLayout From(NotificationItem item)
        {
            var layout = new ToastLayout();
            if (item == null) return layout;
            layout.App = NotificationText.Truncate(item.AppName, AppChars);
            if (layout.App.Length == 0) layout.App = NotificationText.Truncate(item.Package, AppChars);
            if (item.Hidden)
            {
                layout.Body.Add(HiddenBody);
                return layout;
            }
            layout.Title = NotificationText.Truncate(item.Title, TitleChars);
            layout.Body.AddRange(NotificationText.Wrap(item.Text, BodyChars, BodyLines));
            return layout;
        }
    }

    /// <summary>
    /// Builds the toast panel as plain objects (a dark card, an optional icon, three kinds of text). Only building, no
    /// logic, so an EditMode test can run it. The panel is centred on its own origin, facing +Z.
    /// </summary>
    public static class ToastBuilder
    {
        public const float Width = 0.9f;
        public const float Padding = 0.04f;
        public const float AppLineHeight = 0.045f;
        public const float TitleLineHeight = 0.06f;
        public const float BodyLineHeight = 0.052f;
        public const float IconSize = 0.05f;
        // TextMesh: characterSize * fontSize / 10 is about the line height in metres at scale 1 (tuned on the phone).
        private const int FontSize = 64;
        private const float CharacterPerLine = 0.0078f;

        public static readonly Color CardColor = new Color(0.07f, 0.08f, 0.11f, 1f);
        public static readonly Color AppColor = new Color(0.62f, 0.75f, 1f, 1f);
        public static readonly Color TitleColor = Color.white;
        public static readonly Color BodyColor = new Color(0.86f, 0.88f, 0.92f, 1f);

        /// <summary>Panel height for a layout.</summary>
        public static float HeightFor(ToastLayout layout)
        {
            float h = Padding * 2f + AppLineHeight;
            if (layout.Title.Length > 0) h += TitleLineHeight;
            h += layout.Body.Count * BodyLineHeight;
            return h;
        }

        /// <summary>Builds the panel. The materials created are added to owned so the caller can destroy them.</summary>
        public static GameObject Build(ToastLayout layout, Texture2D icon, List<Material> owned)
        {
            var root = new GameObject("Notification Toast");
            float height = HeightFor(layout);

            Quad(root.transform, "Card", new Vector3(0f, 0f, 0.01f), new Vector2(Width, height), CardColor, null, owned, false);

            float left = -Width * 0.5f + Padding;
            float y = height * 0.5f - Padding;

            float appX = left;
            if (icon != null)
            {
                Quad(root.transform, "Icon", new Vector3(left + IconSize * 0.5f, y - AppLineHeight * 0.5f, 0f),
                    new Vector2(IconSize, IconSize), Color.white, icon, owned, true);
                appX += IconSize + 0.015f;
            }
            Text(root.transform, "App", layout.App, new Vector3(appX, y - AppLineHeight * 0.5f, 0f), AppColor, AppLineHeight, Width - Padding * 2f - (appX - left));
            y -= AppLineHeight;

            if (layout.Title.Length > 0)
            {
                Text(root.transform, "Title", layout.Title, new Vector3(left, y - TitleLineHeight * 0.5f, 0f), TitleColor, TitleLineHeight, Width - Padding * 2f);
                y -= TitleLineHeight;
            }
            for (int i = 0; i < layout.Body.Count; i++)
            {
                Text(root.transform, "Body " + i, layout.Body[i], new Vector3(left, y - BodyLineHeight * 0.5f, 0f), BodyColor, BodyLineHeight, Width - Padding * 2f);
                y -= BodyLineHeight;
            }
            return root;
        }

        private static void Quad(Transform parent, string name, Vector3 pos, Vector2 size, Color color, Texture2D tex, List<Material> owned, bool alpha)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            DestroyNow(go.GetComponent<Collider>());
            var mr = go.GetComponent<MeshRenderer>();
            Shader shader = alpha ? Shader.Find("Sprites/Default") : Shader.Find("DiyVr/StereoUnlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader) { name = "Toast " + name, color = color };
            if (tex != null) mat.mainTexture = tex;
            owned.Add(mat);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static void Text(Transform parent, string name, string text, Vector3 pos, Color color, float lineHeight, float maxWidth)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            // TextMesh requires a MeshRenderer and adds one itself; AddComponent<MeshRenderer>() would return null.
            var mr = go.GetComponent<MeshRenderer>();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = font;
            tm.fontSize = FontSize;
            tm.characterSize = CharacterPerLine * (lineHeight / BodyLineHeight);
            tm.anchor = TextAnchor.MiddleLeft;
            tm.alignment = TextAlignment.Left;
            tm.color = color;
            tm.richText = false; // phone text must not be read as markup
            tm.text = text;
            mr.sharedMaterial = font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // Wrapping is by character count; if the real glyphs are wider than the card, shrink the line to fit.
            float w = mr.bounds.size.x;
            if (w > maxWidth && w > 0f) go.transform.localScale = Vector3.one * (maxWidth / w);
        }

        private static void DestroyNow(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
