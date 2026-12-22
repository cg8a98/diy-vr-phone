using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Eyes.App
{
    /// <summary>The calibration dot and one line of help, fixed to the head.</summary>
    public sealed class EyeDots
    {
        public const float Distance = 2f, DotDegrees = 1.4f;

        readonly GameObject root;
        readonly Transform dot;
        readonly Material outer, inner;

        public GameObject Root => root;
        public Transform Dot => dot;

        public EyeDots(Transform head)
        {
            root = new GameObject("EyeDots");
            root.transform.SetParent(head, false);
            float size = 2 * Distance * Mathf.Tan(DotDegrees * 0.5f * Mathf.Deg2Rad);
            outer = Flat(Color.white, 4000);
            inner = Flat(new Color(0.9f, 0.2f, 0.1f), 4001);
            dot = Quad("Dot", root.transform, size, outer);
            Quad("Centre", dot, 0.35f, inner).localPosition = new Vector3(0, 0, -0.001f);
            var help = UiPanel.Create("Eye help", 1.7f);
            help.AddLabel("Keep your head still. Look at the dot. B cancels.", true);
            help.Finish();
            help.transform.SetParent(root.transform, false);
            help.transform.localPosition = GazeAssist.Local(0, -16) * Distance;
            help.transform.localRotation = Quaternion.LookRotation(GazeAssist.Local(0, -16));
        }

        public void Show(float yaw, float pitch)
        {
            var direction = GazeAssist.Local(yaw, pitch);
            dot.localPosition = direction * Distance;
            dot.localRotation = Quaternion.LookRotation(direction);
        }

        public void Dispose()
        {
            Destroy(root);
            Destroy(outer);
            Destroy(inner);
        }

        static Material Flat(Color color, int queue) =>
            new Material(Shader.Find("Sprites/Default")) { color = color, renderQueue = queue };

        static Transform Quad(string name, Transform parent, float size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(size, size, 1);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        internal static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
