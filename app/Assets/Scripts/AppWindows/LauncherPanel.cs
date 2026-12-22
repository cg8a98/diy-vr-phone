using System;
using System.Collections.Generic;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>The list of the phone's apps. Icons are loaded one per frame, only for rows on screen.</summary>
    public sealed class LauncherPanel : MonoBehaviour
    {
        private const int Rows = 6, IconPixels = 64;
        private const float IconSize = 0.08f;
        public const string Help = "Banking and copy-protected video apps show black.";

        public UiPanel Panel { get; private set; }
        public UiList List { get; private set; }
        private IWindowBackend _backend;
        private Action<string> _open;
        private UiLabel _status;
        private List<AppEntry> _apps = new List<AppEntry>();
        private readonly Dictionary<string, Texture2D> _icons = new Dictionary<string, Texture2D>();
        private readonly Dictionary<UiListRow, MeshRenderer> _rowIcons = new Dictionary<UiListRow, MeshRenderer>();

        public static LauncherPanel Create(IWindowBackend backend, Action<string> open, Action closeAll)
        {
            var panel = UiPanel.Create("Phone apps", 1.1f);
            var l = panel.gameObject.AddComponent<LauncherPanel>();
            l.Panel = panel;
            l._backend = backend;
            l._open = open;
            panel.AddTitle("Phone apps");
            l._status = panel.AddLabel(" ", true);
            l.List = panel.AddList(Rows, l.Bind, l.Select);
            panel.AddLabel(Help, true);
            panel.AddButton("Close all windows", closeAll, 2, 0);
            panel.AddButton("Hide", panel.Hide, 2, 1);
            panel.Finish();
            return l;
        }

        public string StatusText { set { if (_status != null) _status.Text = value; } }
        public int Count { get { return _apps.Count; } }

        public void SetApps(List<AppEntry> apps)
        {
            _apps = apps;
            List.SetCount(apps.Count);
            List.Refresh();
        }

        private void Bind(int index, UiListRow row)
        {
            if (index < 0 || index >= _apps.Count) return;
            // The leading spaces leave room for the icon.
            row.SetContent("        " + _apps[index].Label, string.Empty, false, true);
        }

        private void Select(int index)
        {
            if (index >= 0 && index < _apps.Count) _open(_apps[index].Package);
        }

        private void LateUpdate()
        {
            bool loaded = false;
            for (int slot = 0; slot < List.RowCount; slot++)
            {
                UiListRow row = List.GetRow(slot);
                int i = row.BoundIndex;
                if (i < 0 || i >= _apps.Count) continue;
                Texture2D icon;
                if (!_icons.TryGetValue(_apps[i].Package, out icon))
                {
                    if (loaded) continue;
                    loaded = true;
                    icon = _backend.Icon(_apps[i].Package, IconPixels, UiTheme.FaceColor);
                    _icons[_apps[i].Package] = icon;
                }
                MeshRenderer quad;
                if (!_rowIcons.TryGetValue(row, out quad))
                {
                    quad = UiVisuals.MakeQuad("Icon", row.transform, new Vector2(IconSize, IconSize),
                        new Vector3(-row.Size.x * 0.5f + IconSize * 0.5f + 0.02f, 0f, UiTheme.TextZ), Color.white);
                    _rowIcons[row] = quad;
                }
                bool show = icon != null;
                if (quad.gameObject.activeSelf != show) quad.gameObject.SetActive(show);
                if (show && quad.sharedMaterial.mainTexture != icon) quad.sharedMaterial.mainTexture = icon;
            }
        }

        private void OnDestroy()
        {
            foreach (var t in _icons.Values)
                if (t != null) { if (Application.isPlaying) Destroy(t); else DestroyImmediate(t); }
            _icons.Clear();
        }
    }
}
