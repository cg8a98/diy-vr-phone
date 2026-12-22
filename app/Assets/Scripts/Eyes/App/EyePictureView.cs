using System;
using UnityEngine;

namespace DiyVr.Eyes.App
{
    /// <summary>
    /// One live eye picture with the found pupil outlined, in a texture that is updated in place. Lives only while the
    /// eye panel is open; nothing is ever saved.
    /// </summary>
    public sealed class EyePictureView
    {
        static readonly Color32 Outline = new Color32(60, 255, 90, 255);
        static readonly Color32 Empty = new Color32(20, 20, 24, 255);

        readonly GameObject quad;
        readonly Material material;
        Texture2D texture;
        Color32[] pixels;

        public Texture2D Texture => texture;

        public EyePictureView(Transform parent, Vector3 localPosition, float width, float height)
        {
            quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Eye picture";
            EyeDots.Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPosition;
            quad.transform.localScale = new Vector3(width, height, 1);
            material = new Material(Shader.Find("Sprites/Default"));
            quad.GetComponent<MeshRenderer>().sharedMaterial = material;
            Clear();
        }

        void Size(int width, int height)
        {
            if (texture != null && texture.width == width && texture.height == height) return;
            EyeDots.Destroy(texture);
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            pixels = new Color32[width * height];
            material.mainTexture = texture;
        }

        public void Clear()
        {
            Size(4, 3);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Empty;
            Upload();
        }

        public void Show(byte[] gray, int width, int height, in PupilResult pupil)
        {
            int step = width > 400 ? 2 : 1;
            Size(width / step, height / step);
            Paint(gray, width, height, step, pupil, pixels);
            Upload();
        }

        void Upload()
        {
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        /// <summary>Grey picture (top row first) to texture pixels (bottom row first), with the outline.</summary>
        public static void Paint(byte[] gray, int width, int height, int step, in PupilResult pupil, Color32[] into)
        {
            int w = width / step, h = height / step;
            for (int y = 0; y < h; y++)
            {
                int from = y * step * width, to = (h - 1 - y) * w;
                for (int x = 0; x < w; x++)
                {
                    byte v = gray[from + x * step];
                    into[to + x] = new Color32(v, v, v, 255);
                }
            }
            if (!pupil.Found) return;
            double cos = Math.Cos(pupil.Angle), sin = Math.Sin(pupil.Angle);
            for (int i = 0; i < 180; i++)
            {
                double a = i * Math.PI / 90, u = pupil.Major * Math.Cos(a), v = pupil.Minor * Math.Sin(a);
                Dot(into, w, h, (int)Math.Round((pupil.X + u * cos - v * sin) / step),
                    (int)Math.Round((pupil.Y + u * sin + v * cos) / step));
            }
            for (int d = -4; d <= 4; d++)
            {
                Dot(into, w, h, (int)Math.Round(pupil.X / step) + d, (int)Math.Round(pupil.Y / step));
                Dot(into, w, h, (int)Math.Round(pupil.X / step), (int)Math.Round(pupil.Y / step) + d);
            }
        }

        static void Dot(Color32[] into, int w, int h, int x, int y)
        {
            if (x >= 0 && x < w && y >= 0 && y < h) into[(h - 1 - y) * w + x] = Outline;
        }

        public void Dispose()
        {
            EyeDots.Destroy(texture);
            texture = null;
            EyeDots.Destroy(material);
            EyeDots.Destroy(quad);
        }
    }
}
