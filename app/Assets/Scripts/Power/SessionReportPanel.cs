using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Power
{
    /// <summary>The "Session report" panel: a few lines and a bar of heat steps over time. On the phone only.</summary>
    public sealed class SessionReportPanel
    {
        public const float BarHeight = 0.12f;
        private const int BarRows = 25; // 5 pixels per heat step, steps 0..5 (0 still shows a thin line)

        private readonly UiPanel _panel;
        private readonly UiLabel _time, _battery, _left, _temp, _tip;
        private readonly Texture2D _bar;
        private readonly Color32[] _pixels = new Color32[SessionStats.Capacity * BarRows];
        private readonly Material _material;

        public UiPanel Panel { get { return _panel; } }

        public SessionReportPanel(System.Action close)
        {
            _panel = UiPanel.Create("Session report", 0.9f);
            _panel.AddTitle("Session report");
            _time = _panel.AddLabel(" ");
            _battery = _panel.AddLabel(" ");
            _left = _panel.AddLabel(" ");
            _temp = _panel.AddLabel(" ");
            _panel.AddLabel("Heat steps, start to now (taller = hotter)", true);
            _panel.AddSpace(BarHeight + UiTheme.Gap);

            _bar = new Texture2D(SessionStats.Capacity, BarRows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Heat bar";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(_panel.transform, false);
            quad.transform.localScale = new Vector3(_panel.Width - UiTheme.Padding * 2f, BarHeight, 1f);
            quad.transform.localPosition = new Vector3(0f, -(_panel.Height - UiTheme.Padding - UiTheme.Gap - BarHeight * 0.5f), -0.003f);
            _material = new Material(Shader.Find("Sprites/Default")) { mainTexture = _bar };
            quad.GetComponent<MeshRenderer>().sharedMaterial = _material;

            _tip = _panel.AddLabel(" ", true);
            _panel.AddButton("Close", close);
            _panel.Finish();
        }

        public void Refresh(SessionStats stats, bool eco)
        {
            _time.Text = stats.TimeText();
            _battery.Text = stats.BatteryText();
            _left.Text = stats.LeftText();
            _temp.Text = stats.TemperatureText();
            _tip.Text = eco ? "Tip: turn the screen brightness down" : " ";

            var back = new Color32(40, 44, 52, 255);
            var calm = new Color32(80, 190, 120, 255);
            var warm = new Color32(235, 170, 50, 255);
            var hot = new Color32(225, 80, 60, 255);
            for (int x = 0; x < SessionStats.Capacity; x++)
            {
                int step = stats.Step(x);
                int top = x < stats.Count ? Mathf.Clamp(step * 5, 2, BarRows) : 0;
                Color32 c = step >= 4 ? hot : step >= 2 ? warm : calm;
                for (int y = 0; y < BarRows; y++) _pixels[y * SessionStats.Capacity + x] = y < top ? c : back;
            }
            _bar.SetPixels32(_pixels);
            _bar.Apply(false);
        }

        public void Dispose()
        {
            Destroy(_material);
            Destroy(_bar);
            Destroy(_panel.gameObject);
        }

        private static void Destroy(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
