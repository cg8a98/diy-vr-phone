using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>One row of a <see cref="UiList"/>: a main text on the left, a smaller secondary text on the right, or a header.</summary>
    public sealed class UiListRow : UiElement
    {
        private TextMesh _second;
        private string _secondShown;
        private string _secondFull = string.Empty;
        private bool _header;

        /// <summary>The list item this row currently shows, or -1.</summary>
        public int BoundIndex { get; internal set; } = -1;
        public bool IsHeader { get { return _header; } }
        public TextMesh SecondText { get { return _second; } }

        protected override float TextWidth { get { return Size.x * 0.56f - UiTheme.Padding; } }
        protected override Color RestFace { get { return _header ? UiTheme.FaceHeader : UiTheme.FaceColor; } }
        protected override Color DisabledFace { get { return _header ? UiTheme.FaceHeader : UiTheme.FaceDisabled; } }
        protected override Color TextFor(bool interactable)
        {
            if (_header) return UiTheme.HeaderText;
            return interactable ? UiTheme.TextColor : UiTheme.TextDisabled;
        }

        internal static UiListRow Create(Transform parent, UiList list, Vector2 size)
        {
            var go = new GameObject("Row");
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<UiListRow>();
            r.List = list;
            r.Build(size, TextAnchor.MiddleLeft, UiTheme.BodyEm);
            r._second = UiVisuals.MakeText("Second", go.transform, new Vector3(size.x * 0.5f - UiTheme.Padding, 0f, UiTheme.TextZ), UiTheme.SmallEm, TextAnchor.MiddleRight, UiTheme.TextDim);
            return r;
        }

        /// <summary>Sets what the row shows. A header is a small yellow group title that cannot be selected; <paramref name="enabled"/> false greys the row out.</summary>
        public void SetContent(string main, string secondary, bool header, bool enabled)
        {
            _header = header;
            Interactable = enabled && !header;
            Text = main;
            _secondFull = secondary ?? string.Empty;
            int max = UiTextFit.MaxChars(Size.x * 0.38f - UiTheme.Padding, UiTheme.SmallEm);
            UiVisuals.SetText(_second, ref _secondShown, UiTextFit.Fit(_secondFull, max));
            _second.color = header ? UiTheme.HeaderText : Interactable ? UiTheme.TextDim : UiTheme.TextDisabled;
            ApplyState();
        }

        /// <summary>Changes only the secondary text (a status that changed), leaving everything else alone.</summary>
        public void SetSecondary(string secondary)
        {
            _secondFull = secondary ?? string.Empty;
            int max = UiTextFit.MaxChars(Size.x * 0.38f - UiTheme.Padding, UiTheme.SmallEm);
            UiVisuals.SetText(_second, ref _secondShown, UiTextFit.Fit(_secondFull, max));
        }

        protected override void OnActivate(Vector3 worldHit)
        {
            if (List != null) List.RaiseSelected(BoundIndex);
        }
    }

    /// <summary>
    /// A scrolling list for hundreds of entries. Only <c>visibleRows + 1</c> row objects exist and they are reused while scrolling;
    /// <see cref="Bind"/> is called when a row starts showing a different item (and for every shown row on <see cref="Refresh"/>).
    /// Scroll with the controller stick (done by <see cref="UiInput"/>), by pinch-and-drag on the list, or from code with
    /// <see cref="ScrollBy"/>. Selecting a row raises <see cref="Selected"/> with the item index.
    /// </summary>
    public sealed class UiList : MonoBehaviour
    {
        private static readonly List<UiList> Instances = new List<UiList>();
        /// <summary>Every enabled list (used to pick the one the stick scrolls).</summary>
        public static IReadOnlyList<UiList> All { get { return Instances; } }

        public const float ScrollBarWidth = 0.03f;

        /// <summary>Called when a row must show item <c>index</c>: fill it with <see cref="UiListRow.SetContent"/>.</summary>
        public Action<int, UiListRow> Bind;
        /// <summary>An item was selected (controller A or pinch).</summary>
        public event Action<int> Selected;

        public ListScrollModel Model { get; private set; }
        public float Width { get; private set; }
        public float Height { get; private set; }
        public int RowCount { get { return _rows.Length; } }
        public UiListRow GetRow(int slot) { return _rows[slot]; }

        private UiListRow[] _rows;
        private float _rowHeight;
        private MeshRenderer _thumb;
        private bool _dirty = true;

        internal static UiList Create(Transform parent, float width, int visibleRows, Vector3 localPos)
        {
            var go = new GameObject("List");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<UiList>();
            l.Build(width, visibleRows);
            return l;
        }

        private void Build(float width, int visibleRows)
        {
            Model = new ListScrollModel(visibleRows);
            _rowHeight = UiTheme.RowHeight;
            Width = width;
            Height = _rowHeight * Model.VisibleRows;
            float rowsWidth = width - ScrollBarWidth - UiTheme.Gap;
            _rows = new UiListRow[Model.PoolSize];
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i] = UiListRow.Create(transform, this, new Vector2(rowsWidth, _rowHeight - UiTheme.Gap * 0.5f));
                _rows[i].gameObject.SetActive(false);
            }
            float barX = width * 0.5f - ScrollBarWidth * 0.5f;
            UiVisuals.MakeQuad("Scrollbar", transform, new Vector2(ScrollBarWidth, Height), new Vector3(barX, -Height * 0.5f, UiTheme.FaceZ), UiTheme.TrackColor);
            _thumb = UiVisuals.MakeQuad("Thumb", transform, new Vector2(ScrollBarWidth, Height), new Vector3(barX, -Height * 0.5f, UiTheme.TextZ), UiTheme.FillColor);
            Layout();
        }

        /// <summary>Sets the number of items and keeps the scroll position when possible.</summary>
        public void SetCount(int count)
        {
            Model.SetCount(count);
            _dirty = true;
            Layout();
        }

        /// <summary>Rebinds every shown row (call after the data behind the list changed).</summary>
        public void Refresh()
        {
            _dirty = true;
            Layout();
        }

        /// <summary>Scrolls by a number of rows (positive = towards the end). Returns true when it moved.</summary>
        public bool ScrollBy(float rows)
        {
            if (!Model.ScrollBy(rows)) return false;
            Layout();
            return true;
        }

        /// <summary>A pinch drag moved the hand <paramref name="metres"/> up: the content follows the hand, so the offset grows.</summary>
        public bool DragBy(float metres)
        {
            return ScrollBy(metres / _rowHeight);
        }

        public void ScrollToShow(int index)
        {
            Model.ScrollToShow(index);
            Layout();
        }

        internal void RaiseSelected(int index)
        {
            if (index < 0 || index >= Model.Count) return;
            if (Selected != null) Selected(index);
        }

        private void Layout()
        {
            if (_rows == null) return;
            float x = -(ScrollBarWidth + UiTheme.Gap) * 0.5f;
            for (int slot = 0; slot < _rows.Length; slot++)
            {
                int idx = Model.IndexForSlot(slot);
                var row = _rows[slot];
                bool show = idx >= 0 && Model.IsRowShown(idx);
                if (!show)
                {
                    if (row.gameObject.activeSelf) row.gameObject.SetActive(false);
                    row.BoundIndex = -1;
                    continue;
                }
                if (!row.gameObject.activeSelf) row.gameObject.SetActive(true);
                row.transform.localPosition = new Vector3(x, -(Model.RowTop(idx) + 0.5f) * _rowHeight, 0f);
                if (row.BoundIndex != idx || _dirty)
                {
                    row.BoundIndex = idx;
                    if (Bind != null) Bind(idx, row);
                }
            }
            _dirty = false;

            float top, size;
            Model.Thumb(out top, out size);
            _thumb.gameObject.SetActive(Model.CanScroll);
            _thumb.transform.localScale = new Vector3(ScrollBarWidth, Height * size, 1f);
            _thumb.transform.localPosition = new Vector3(Width * 0.5f - ScrollBarWidth * 0.5f, -(top + size * 0.5f) * Height, UiTheme.TextZ);
        }

        private void OnEnable() { if (!Instances.Contains(this)) Instances.Add(this); }
        private void OnDisable() { Instances.Remove(this); }
    }
}
