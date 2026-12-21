using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Sizes (metres, for a panel 2 m away) and colours of the VR UI. Chosen for a low-resolution phone headset:
    /// big text (body about 2 degrees tall), strong contrast, thick highlight. Change here to restyle everything.
    /// </summary>
    public static class UiTheme
    {
        /// <summary>Comfortable panel distance, same as the lens tool panel.</summary>
        public const float PanelDistance = 2.0f;

        /// <summary>Height of a button / list row.</summary>
        public const float RowHeight = 0.18f;
        public const float Gap = 0.03f;
        public const float Padding = 0.06f;

        /// <summary>Text height (em) in metres at <see cref="PanelDistance"/>. Body is about 2 degrees.</summary>
        public const float BodyEm = 0.07f;
        public const float SmallEm = 0.055f;
        public const float TitleEm = 0.1f;

        /// <summary>Glyph resolution of the dynamic font. About the number of screen pixels the text covers, so it stays crisp.</summary>
        public const int FontSize = 56;
        /// <summary>TextMesh draws a glyph (fontSize px) at fontSize * characterSize * 0.1 metres.</summary>
        public const float TextMeshUnitsPerPixel = 0.1f;

        /// <summary>Average glyph width as a fraction of the em height (used to cut text that would not fit).</summary>
        public const float GlyphWidthFactor = 0.55f;

        /// <summary>Layers in front of the panel (more negative = nearer the viewer).</summary>
        public const float OutlineZ = -0.006f;
        public const float FaceZ = -0.012f;
        public const float TextZ = -0.02f;
        public const float ColliderDepth = 0.02f;
        public const float OutlineThickness = 0.012f;

        public static readonly Color PanelColor = new Color(0.04f, 0.05f, 0.09f, 1f);
        public static readonly Color FaceColor = new Color(0.13f, 0.16f, 0.26f, 1f);
        public static readonly Color FaceGazed = new Color(0.12f, 0.45f, 0.85f, 1f);
        public static readonly Color FacePressed = new Color(0.95f, 0.75f, 0.1f, 1f);
        public static readonly Color FaceDisabled = new Color(0.1f, 0.1f, 0.12f, 1f);
        public static readonly Color FaceHeader = new Color(0.04f, 0.05f, 0.09f, 1f);
        public static readonly Color OutlineColor = new Color(1f, 1f, 1f, 1f);
        public static readonly Color TextColor = new Color(1f, 1f, 1f, 1f);
        public static readonly Color TextDim = new Color(0.72f, 0.78f, 0.9f, 1f);
        public static readonly Color TextDisabled = new Color(0.45f, 0.45f, 0.5f, 1f);
        public static readonly Color HeaderText = new Color(1f, 0.82f, 0.25f, 1f);
        public static readonly Color OnColor = new Color(0.2f, 0.85f, 0.4f, 1f);
        public static readonly Color OffColor = new Color(0.6f, 0.62f, 0.7f, 1f);
        public static readonly Color TrackColor = new Color(0.25f, 0.3f, 0.45f, 1f);
        public static readonly Color FillColor = new Color(0.25f, 0.65f, 1f, 1f);

        /// <summary>characterSize that makes a TextMesh of <see cref="FontSize"/> draw an em of <paramref name="emMetres"/>.</summary>
        public static float CharacterSize(float emMetres)
        {
            return emMetres / (FontSize * TextMeshUnitsPerPixel);
        }
    }
}
