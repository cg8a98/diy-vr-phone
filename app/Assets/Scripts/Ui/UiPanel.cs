using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// A world-space panel. Its origin is the top centre; widgets are added top to bottom with the Add... methods and then
    /// <see cref="Finish"/> sizes the background to what was added. Place it with <see cref="PlaceInFront"/>; it stays where it was
    /// put (it is not parented to the head).
    /// <code>
    /// var panel = UiPanel.Create("Settings", 1.9f);
    /// panel.AddTitle("Settings");
    /// panel.AddToggle("Sound", true, on => Debug.Log(on));
    /// panel.AddSlider("Volume", 0, 10, 1, 5, v => Debug.Log(v));
    /// panel.AddButton("Close", panel.Hide);
    /// panel.Finish();
    /// panel.PlaceInFront(head.position, head.forward);
    /// </code>
    /// </summary>
    public sealed class UiPanel : MonoBehaviour
    {
        private const float ListMargin = UiTheme.RowHeight * 0.5f;

        public float Width { get; private set; }
        public float Height { get; private set; }
        public string Title { get; private set; }
        public IReadOnlyList<UiElement> Elements { get { return _elements; } }
        public bool IsShown { get { return gameObject.activeSelf; } }

        private readonly List<UiElement> _elements = new List<UiElement>();
        private MeshRenderer _background;
        private BoxCollider _collider;
        private float _cursor; // distance used from the top, metres
        private int _column;

        /// <summary>Creates a hidden-by-nothing panel (visible) at the origin. Make sure <see cref="UiInput"/> exists so it can be used.</summary>
        public static UiPanel Create(string name, float width)
        {
            var go = new GameObject("UiPanel " + name);
            var p = go.AddComponent<UiPanel>();
            p.Width = width;
            p.Title = name;
            p._cursor = UiTheme.Padding;
            p._background = UiVisuals.MakeQuad("Background", go.transform, new Vector2(width, 0.1f), Vector3.zero, UiTheme.PanelColor);
            p._collider = go.AddComponent<BoxCollider>(); // blocks the gaze ray so nothing behind the panel can be targeted through it
            p.Resize(UiTheme.Padding * 2f);
            go.AddComponent<DiyVr.Interaction.GazeUi>(); // wins the gaze ray over things in front of the panel
            DiyVr.Core.UiOnScreen.Register(go);
            UiInput.EnsureExists();
            return p;
        }

        public void Show() { gameObject.SetActive(true); }
        public void Hide() { gameObject.SetActive(false); }

        /// <summary>Puts the panel upright, <paramref name="distance"/> in front of the head and a little below eye level, facing the head.</summary>
        public void PlaceInFront(Vector3 headPosition, Vector3 headForward, float distance = UiTheme.PanelDistance)
        {
            Vector3 centre = UiPlacement.Position(headPosition, headForward, distance);
            transform.SetPositionAndRotation(centre + Vector3.up * (Height * 0.5f), UiPlacement.Rotation(headForward));
        }

        public UiLabel AddTitle(string text)
        {
            var l = NewLabel("Title", UiTheme.TitleEm, TextAnchor.MiddleCenter, UiTheme.HeaderText, UiTheme.TitleEm * 1.5f);
            l.Text = text;
            return l;
        }

        public UiLabel AddLabel(string text, bool small = false)
        {
            float em = small ? UiTheme.SmallEm : UiTheme.BodyEm;
            var l = NewLabel("Label", em, TextAnchor.MiddleCenter, small ? UiTheme.TextDim : UiTheme.TextColor, em * 1.6f);
            l.Text = text;
            return l;
        }

        /// <summary>A button. With <paramref name="columns"/> &gt; 1 several buttons share a row: pass column 0, 1, ... in order.</summary>
        public UiButton AddButton(string text, Action onClick, int columns = 1, int column = 0)
        {
            Vector2 size; Vector3 pos;
            NextCell(columns, column, UiTheme.RowHeight, out size, out pos);
            var b = UiButton.Create(transform, "Button " + text, text, size, pos);
            b.Owner = this;
            if (onClick != null) b.Clicked += onClick;
            _elements.Add(b);
            return b;
        }

        public UiToggle AddToggle(string text, bool value, Action<bool> onChanged, int columns = 1, int column = 0)
        {
            Vector2 size; Vector3 pos;
            NextCell(columns, column, UiTheme.RowHeight, out size, out pos);
            var t = UiToggle.Create(transform, "Toggle " + text, text, value, size, pos);
            t.Owner = this;
            if (onChanged != null) t.Changed += onChanged;
            _elements.Add(t);
            return t;
        }

        public UiSlider AddSlider(string text, float min, float max, float step, float value, Action<float> onChanged)
        {
            Vector2 size; Vector3 pos;
            NextCell(1, 0, UiTheme.RowHeight, out size, out pos);
            var s = UiSlider.Create(transform, size.x, text, min, max, step, value, pos);
            if (onChanged != null) s.Changed += onChanged;
            s.Minus.Owner = this; s.Plus.Owner = this; s.Track.Owner = this;
            _elements.Add(s.Minus); _elements.Add(s.Track); _elements.Add(s.Plus);
            return s;
        }

        /// <summary>A scrolling list with <paramref name="visibleRows"/> rows on screen. Set <see cref="UiList.Bind"/> and <see cref="UiList.SetCount"/>.</summary>
        public UiList AddList(int visibleRows, Action<int, UiListRow> bind, Action<int> onSelected)
        {
            float width = Width - UiTheme.Padding * 2f;
            float height = UiTheme.RowHeight * Mathf.Max(1, visibleRows);
            EndRow();
            // Half a row of free space above and below: a row that is half scrolled out of view sticks out that far.
            _cursor += ListMargin;
            var l = UiList.Create(transform, width, visibleRows, new Vector3(0f, -_cursor, 0f));
            l.Bind = bind;
            if (onSelected != null) l.Selected += onSelected;
            for (int i = 0; i < l.RowCount; i++) { l.GetRow(i).Owner = this; _elements.Add(l.GetRow(i)); }
            _cursor += height + ListMargin + UiTheme.Gap;
            Resize(_cursor + UiTheme.Padding - UiTheme.Gap);
            return l;
        }

        /// <summary>Empty vertical space.</summary>
        public void AddSpace(float metres)
        {
            EndRow();
            _cursor += metres;
            Resize(_cursor + UiTheme.Padding);
        }

        /// <summary>Sizes the background to the content. Call after the last Add... (and before <see cref="PlaceInFront"/>).</summary>
        public void Finish()
        {
            EndRow();
            Resize(_cursor + UiTheme.Padding - UiTheme.Gap);
        }

        /// <summary>The panel's pieces (rows, buttons) that exist in the list, for tests and for input.</summary>
        public int ElementCount { get { return _elements.Count; } }

        private UiLabel NewLabel(string name, float em, TextAnchor anchor, Color color, float height)
        {
            EndRow();
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -(_cursor + height * 0.5f), 0f);
            var l = go.AddComponent<UiLabel>();
            l.Build(Width - UiTheme.Padding * 2f, em, anchor, color);
            _cursor += height + UiTheme.Gap;
            Resize(_cursor + UiTheme.Padding - UiTheme.Gap);
            return l;
        }

        // Cell n of a row of `columns` equal buttons. The cursor moves down after the last column.
        private void NextCell(int columns, int column, float height, out Vector2 size, out Vector3 pos)
        {
            if (columns < 1) columns = 1;
            if (column < 0 || column >= columns) column = 0;
            if (column == 0 && _column != 0) EndRow();
            float inner = Width - UiTheme.Padding * 2f;
            float cellW = (inner - UiTheme.Gap * (columns - 1)) / columns;
            size = new Vector2(cellW, height);
            float x = -inner * 0.5f + cellW * 0.5f + column * (cellW + UiTheme.Gap);
            pos = new Vector3(x, -(_cursor + height * 0.5f), 0f);
            if (column == columns - 1) { _cursor += height + UiTheme.Gap; _column = 0; }
            else _column = column + 1;
            Resize(_cursor + UiTheme.Padding - UiTheme.Gap + (_column != 0 ? height + UiTheme.Gap : 0f));
        }

        // A half-filled row of buttons ends here (the next widget starts below it).
        private void EndRow()
        {
            if (_column == 0) return;
            _cursor += UiTheme.RowHeight + UiTheme.Gap;
            _column = 0;
        }

        private void Resize(float height)
        {
            Height = Mathf.Max(height, UiTheme.Padding * 2f);
            _background.transform.localScale = new Vector3(Width, Height, 1f);
            _background.transform.localPosition = new Vector3(0f, -Height * 0.5f, 0f);
            _collider.size = new Vector3(Width, Height, UiTheme.ColliderDepth);
            _collider.center = new Vector3(0f, -Height * 0.5f, 0f);
        }
    }
}
