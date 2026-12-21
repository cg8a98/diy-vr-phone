using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Pure scroll maths for a list that shows <see cref="VisibleRows"/> rows of a (possibly very long) list.
    /// <see cref="Offset"/> is in rows (fractional while scrolling). Only <see cref="PoolSize"/> row objects exist; item i
    /// always uses pool slot i % PoolSize, so scrolling by less than a row rebinds nothing and scrolling further rebinds
    /// only the rows that entered.
    /// </summary>
    public sealed class ListScrollModel
    {
        public int Count { get; private set; }
        public int VisibleRows { get; private set; }
        public float Offset { get; private set; }

        public ListScrollModel(int visibleRows)
        {
            VisibleRows = Mathf.Max(1, visibleRows);
        }

        /// <summary>Number of row objects needed: one more than visible, for the row that is entering at the edge.</summary>
        public int PoolSize { get { return VisibleRows + 1; } }

        /// <summary>Largest offset: the last item sits on the bottom row. 0 when everything fits.</summary>
        public float MaxOffset { get { return Count > VisibleRows ? Count - VisibleRows : 0f; } }

        /// <summary>Index of the first item that is at least partly in view.</summary>
        public int FirstIndex { get { return Mathf.FloorToInt(Offset + 1e-4f); } }

        public bool CanScroll { get { return Count > VisibleRows; } }

        public void SetCount(int count)
        {
            Count = Mathf.Max(0, count);
            Offset = Mathf.Clamp(Offset, 0f, MaxOffset);
        }

        /// <summary>Sets the offset, clamped to 0..MaxOffset (NaN is ignored). Returns true if it changed.</summary>
        public bool SetOffset(float offset)
        {
            if (float.IsNaN(offset)) return false;
            float o = Mathf.Clamp(offset, 0f, MaxOffset);
            if (Mathf.Approximately(o, Offset)) return false;
            Offset = o;
            return true;
        }

        /// <summary>Scrolls by <paramref name="rows"/> (positive = towards the end of the list). Returns true if it moved.</summary>
        public bool ScrollBy(float rows) { return SetOffset(Offset + rows); }

        /// <summary>Scrolls so that item <paramref name="index"/> is fully in view, moving as little as possible.</summary>
        public void ScrollToShow(int index)
        {
            if (index < 0 || index >= Count) return;
            if (index < Offset) SetOffset(index);
            else if (index + 1 > Offset + VisibleRows) SetOffset(index + 1 - VisibleRows);
        }

        /// <summary>The pool slot item <paramref name="index"/> uses.</summary>
        public int SlotFor(int index) { return index % PoolSize; }

        /// <summary>The item index shown by pool slot <paramref name="slot"/> right now, or -1 when that slot has nothing to show.</summary>
        public int IndexForSlot(int slot)
        {
            int first = FirstIndex;
            int pool = PoolSize;
            int i = first + ((slot - first) % pool + pool) % pool;
            return i >= 0 && i < Count ? i : -1;
        }

        /// <summary>Distance of item <paramref name="index"/>'s top edge below the list's top edge, in rows (negative = above).</summary>
        public float RowTop(int index) { return index - Offset; }

        /// <summary>True when the row's centre is inside the list area (half-hidden rows at an edge are hidden, so nothing sticks out).</summary>
        public bool IsRowShown(int index)
        {
            if (index < 0 || index >= Count) return false;
            float centre = RowTop(index) + 0.5f;
            return centre >= 0f && centre <= VisibleRows;
        }

        /// <summary>0..1 position of the scrollbar thumb's top and its size (fraction of the track).</summary>
        public void Thumb(out float top, out float size)
        {
            if (!CanScroll) { top = 0f; size = 1f; return; }
            size = Mathf.Clamp01((float)VisibleRows / Count);
            float room = 1f - size;
            top = MaxOffset > 0f ? room * (Offset / MaxOffset) : 0f;
        }
    }
}
