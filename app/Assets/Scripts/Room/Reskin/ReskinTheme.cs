using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Colours and pattern numbers of one theme. Pure data plus <see cref="Apply"/>.</summary>
    public sealed class ReskinTheme
    {
        public string Name;
        public Color Floor, Wall, Up, Line, Fog;
        /// <summary>Pattern cells per metre.</summary>
        public float Scale;
        /// <summary>Line width as a fraction of a cell (0..0.5).</summary>
        public float LineWidth;
        /// <summary>True for a brick pattern, false for a square grid.</summary>
        public bool Brick;
        /// <summary>How much each cell differs in brightness (0..1).</summary>
        public float Variation;
        public float FogStart, FogEnd;
        /// <summary>Colour of the floating collectibles.</summary>
        public Color Collectible;

        public static readonly ReskinTheme[] All =
        {
            new ReskinTheme
            {
                Name = "Neon grid",
                Floor = new Color(0.02f, 0.03f, 0.10f), Wall = new Color(0.06f, 0.02f, 0.14f), Up = new Color(0.03f, 0.08f, 0.16f),
                Line = new Color(0.1f, 0.9f, 1f), Fog = new Color(0.01f, 0.0f, 0.04f),
                Scale = 2f, LineWidth = 0.035f, Brick = false, Variation = 0.0f, FogStart = 2.5f, FogEnd = 9f,
                Collectible = new Color(1f, 0.2f, 0.8f)
            },
            new ReskinTheme
            {
                Name = "Jungle temple",
                Floor = new Color(0.20f, 0.24f, 0.12f), Wall = new Color(0.32f, 0.30f, 0.20f), Up = new Color(0.16f, 0.30f, 0.14f),
                Line = new Color(0.07f, 0.09f, 0.05f), Fog = new Color(0.10f, 0.20f, 0.12f),
                Scale = 1.6f, LineWidth = 0.06f, Brick = true, Variation = 0.45f, FogStart = 2f, FogEnd = 8f,
                Collectible = new Color(1f, 0.85f, 0.2f)
            }
        };

        public static int Count { get { return All.Length; } }

        /// <summary>Theme for any index (wraps, also for negative numbers).</summary>
        public static ReskinTheme Get(int index)
        {
            int i = ((index % All.Length) + All.Length) % All.Length;
            return All[i];
        }

        public static int Next(int index)
        {
            return (((index % All.Length) + All.Length) % All.Length + 1) % All.Length;
        }

        private static readonly int FloorId = Shader.PropertyToID("_Floor");
        private static readonly int WallId = Shader.PropertyToID("_Wall");
        private static readonly int UpId = Shader.PropertyToID("_Up");
        private static readonly int LineId = Shader.PropertyToID("_Line");
        private static readonly int FogId = Shader.PropertyToID("_Fog");
        private static readonly int ParamsId = Shader.PropertyToID("_Params");
        private static readonly int FogParamsId = Shader.PropertyToID("_FogParams");

        /// <summary>Writes the theme into a material that uses the DiyVr/ReskinTheme shader. <paramref name="floorY"/> is the world height of the floor.</summary>
        public void Apply(Material m, float floorY)
        {
            if (m == null) return;
            m.SetColor(FloorId, Floor);
            m.SetColor(WallId, Wall);
            m.SetColor(UpId, Up);
            m.SetColor(LineId, Line);
            m.SetColor(FogId, Fog);
            m.SetVector(ParamsId, new Vector4(Scale, LineWidth, Brick ? 1f : 0f, Variation));
            m.SetVector(FogParamsId, new Vector4(FogStart, FogEnd, floorY, 0f));
        }

        /// <summary>Only the floor height (cheap; call when the scan has been moved).</summary>
        public void ApplyFloor(Material m, float floorY)
        {
            if (m == null) return;
            m.SetVector(FogParamsId, new Vector4(FogStart, FogEnd, floorY, 0f));
        }
    }
}
