using NUnit.Framework;
using DiyVr.Ui;

namespace DiyVr.Tests.Ui
{
    public class ListScrollModelTests
    {
        [Test]
        public void PoolIsOneMoreThanVisible()
        {
            Assert.AreEqual(6, new ListScrollModel(5).PoolSize);
            Assert.AreEqual(2, new ListScrollModel(0).PoolSize, "visible rows are at least 1");
        }

        [Test]
        public void ScrollLimits_StopAtTopAndAtLastRow()
        {
            var m = new ListScrollModel(5);
            m.SetCount(300);
            Assert.AreEqual(295f, m.MaxOffset);
            Assert.IsFalse(m.ScrollBy(-3f), "already at the top");
            Assert.AreEqual(0f, m.Offset);
            m.ScrollBy(10000f);
            Assert.AreEqual(295f, m.Offset);
            Assert.IsFalse(m.ScrollBy(1f), "already at the end");
            m.SetOffset(-5f);
            Assert.AreEqual(0f, m.Offset);
            Assert.IsFalse(m.SetOffset(float.NaN));
        }

        [Test]
        public void ShortList_DoesNotScroll()
        {
            var m = new ListScrollModel(5);
            m.SetCount(3);
            Assert.IsFalse(m.CanScroll);
            Assert.AreEqual(0f, m.MaxOffset);
            Assert.IsFalse(m.ScrollBy(2f));
        }

        [Test]
        public void ShrinkingTheList_PullsTheOffsetBack()
        {
            var m = new ListScrollModel(5);
            m.SetCount(100);
            m.SetOffset(90f);
            m.SetCount(20);
            Assert.AreEqual(15f, m.Offset);
        }

        [Test]
        public void EverySlotShowsADifferentItem_AndTheWindowIsCovered()
        {
            var m = new ListScrollModel(5);
            m.SetCount(500);
            foreach (float offset in new[] { 0f, 0.4f, 1f, 7.5f, 123.99f, 495f })
            {
                m.SetOffset(offset);
                var seen = new System.Collections.Generic.HashSet<int>();
                for (int s = 0; s < m.PoolSize; s++)
                {
                    int i = m.IndexForSlot(s);
                    if (i < 0) { Assert.GreaterOrEqual(m.FirstIndex + 5, m.Count - 1, "only slots past the end are empty"); continue; }
                    Assert.GreaterOrEqual(i, m.FirstIndex, "offset " + offset);
                    Assert.Less(i, m.FirstIndex + m.PoolSize);
                    Assert.AreEqual(s, m.SlotFor(i), "an item must keep its slot");
                    Assert.IsTrue(seen.Add(i), "two slots show the same item");
                }
            }
        }

        [Test]
        public void ScrollingByOneRow_ChangesTheItemOfExactlyOneSlot()
        {
            var m = new ListScrollModel(5);
            m.SetCount(500);
            m.SetOffset(50f);
            var before = new int[m.PoolSize];
            for (int s = 0; s < before.Length; s++) before[s] = m.IndexForSlot(s);
            m.ScrollBy(1f);
            int changed = 0;
            for (int s = 0; s < before.Length; s++) if (m.IndexForSlot(s) != before[s]) changed++;
            Assert.AreEqual(1, changed);
        }

        [Test]
        public void Slots_PastTheEnd_AreEmpty()
        {
            var m = new ListScrollModel(5);
            m.SetCount(7);
            m.SetOffset(2f); // shows items 2..6, the 6th pool slot would be item 7
            int empty = 0;
            for (int s = 0; s < m.PoolSize; s++) if (m.IndexForSlot(s) < 0) empty++;
            Assert.AreEqual(1, empty);
        }

        [Test]
        public void RowsHalfOutsideTheViewport_AreHidden()
        {
            var m = new ListScrollModel(5);
            m.SetCount(50);
            m.SetOffset(10.6f);
            Assert.IsFalse(m.IsRowShown(10), "its centre is above the top edge");
            Assert.IsTrue(m.IsRowShown(11));
            Assert.IsTrue(m.IsRowShown(15), "centre inside the bottom edge");
            Assert.IsFalse(m.IsRowShown(16));
            Assert.IsFalse(m.IsRowShown(-1));
            Assert.IsFalse(m.IsRowShown(50));
        }

        [Test]
        public void ScrollToShow_MovesAsLittleAsPossible()
        {
            var m = new ListScrollModel(5);
            m.SetCount(100);
            m.ScrollToShow(3);
            Assert.AreEqual(0f, m.Offset);
            m.ScrollToShow(20);
            Assert.AreEqual(16f, m.Offset);
            m.ScrollToShow(18);
            Assert.AreEqual(16f, m.Offset);
            m.ScrollToShow(2);
            Assert.AreEqual(2f, m.Offset);
        }

        [Test]
        public void Thumb_FillsTheTrackWhenNothingScrolls_AndReachesTheBottomAtTheEnd()
        {
            var m = new ListScrollModel(5);
            float top, size;
            m.SetCount(3);
            m.Thumb(out top, out size);
            Assert.AreEqual(1f, size); Assert.AreEqual(0f, top);
            m.SetCount(50);
            m.SetOffset(m.MaxOffset);
            m.Thumb(out top, out size);
            Assert.AreEqual(0.1f, size, 1e-5f);
            Assert.AreEqual(1f, top + size, 1e-5f);
        }
    }
}
