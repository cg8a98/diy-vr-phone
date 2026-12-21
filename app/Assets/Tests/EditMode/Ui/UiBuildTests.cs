using System.Collections.Generic;
using DiyVr.Interaction;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests.Ui
{
    /// <summary>
    /// Builds the real panel objects (not just the maths): an earlier feature shipped broken because nothing ran the
    /// scene-building code. Everything here goes through the public API a feature would use.
    /// </summary>
    public class UiBuildTests
    {
        private UiPanel _panel;

        [TearDown]
        public void TearDown()
        {
            if (_panel != null) Object.DestroyImmediate(_panel.gameObject);
            if (UiInput.Instance != null) Object.DestroyImmediate(UiInput.Instance.gameObject);
        }

        private UiPanel BuildSample(out UiList list, out UiToggle toggle, out UiSlider slider, out UiButton button, List<string> log)
        {
            var p = UiPanel.Create("Test", 1.9f);
            p.AddTitle("Test panel");
            toggle = p.AddToggle("Sound", false, on => log.Add("toggle " + on));
            slider = p.AddSlider("Volume", 0f, 10f, 1f, 5f, v => log.Add("slider " + v));
            list = p.AddList(5, (i, row) => { row.SetContent("Item " + i, "status " + i, i % 10 == 0, true); log.Add("bind " + i); }, i => log.Add("select " + i));
            p.AddLabel("hint", true);
            button = p.AddButton("OK", () => log.Add("ok"), 2, 0);
            p.AddButton("Cancel", () => log.Add("cancel"), 2, 1);
            p.Finish();
            return p;
        }

        [Test]
        public void Panel_BuildsEveryWidget_WithoutErrors()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            var log = new List<string>();
            _panel = BuildSample(out list, out toggle, out slider, out button, log);
            list.SetCount(300);

            Assert.IsNotNull(UiInput.Instance, "the panel makes sure the input object exists");
            // toggle + slider (minus, track, plus) + list pool (6) + two buttons
            Assert.AreEqual(1 + 3 + 6 + 2, _panel.ElementCount);
            foreach (var e in _panel.Elements)
            {
                Assert.IsNotNull(e.GetComponent<Gazeable>(), e.name + " is not gazeable");
                Assert.IsNotNull(e.GetComponent<BoxCollider>(), e.name + " has no collider");
                Assert.IsFalse(e.Gaze.highlight, "elements draw their own highlight");
            }
            foreach (var t in _panel.GetComponentsInChildren<TextMesh>(true))
            {
                var mr = t.GetComponent<MeshRenderer>();
                Assert.IsNotNull(mr, "text renderer on " + t.name);
                Assert.IsNotNull(mr.sharedMaterial, "text material on " + t.name);
                Assert.AreEqual(UiTheme.FontSize, t.fontSize);
            }
            Assert.IsNotNull(_panel.GetComponent<BoxCollider>(), "the panel blocks the gaze ray");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Panel_EverythingFitsInsideTheBackground_AndNothingOverlaps()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            _panel = BuildSample(out list, out toggle, out slider, out button, new List<string>());
            list.SetCount(300);
            var rects = new List<Rect>();
            foreach (var e in _panel.Elements)
            {
                if (!e.gameObject.activeInHierarchy) continue;
                Vector3 p = _panel.transform.InverseTransformPoint(e.transform.position);
                var r = new Rect(p.x - e.Size.x * 0.5f, p.y - e.Size.y * 0.5f, e.Size.x, e.Size.y);
                Assert.GreaterOrEqual(r.xMin, -_panel.Width * 0.5f - 1e-4f, e.name);
                Assert.LessOrEqual(r.xMax, _panel.Width * 0.5f + 1e-4f, e.name);
                Assert.LessOrEqual(r.yMax, 1e-4f, e.name + " sticks out above the panel");
                Assert.GreaterOrEqual(r.yMin, -_panel.Height - 1e-4f, e.name + " sticks out below the panel");
                foreach (var other in rects)
                    Assert.IsFalse(r.Overlaps(other), e.name + " overlaps another element");
                rects.Add(r);
            }
        }

        [Test]
        public void List_With500Entries_KeepsSixRows_AndReusesThem()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            var log = new List<string>();
            _panel = BuildSample(out list, out toggle, out slider, out button, log);
            list.SetCount(500);

            var rows = _panel.GetComponentsInChildren<UiListRow>(true);
            Assert.AreEqual(6, rows.Length);
            Assert.AreEqual(6, list.RowCount);

            log.Clear();
            list.ScrollBy(0.3f);  // less than a row: nothing new to bind
            Assert.AreEqual(0, log.Count, "scrolling inside a row rebinds nothing");
            list.ScrollBy(1f);    // a new row enters at the bottom (and the top one leaves)
            Assert.LessOrEqual(log.Count, 1);
            log.Clear();
            list.ScrollBy(250f);
            Assert.LessOrEqual(log.Count, 6, "never more binds than rows");
            Assert.AreEqual(6, _panel.GetComponentsInChildren<UiListRow>(true).Length, "no row objects were added");

            // every shown row holds the item the model says
            for (int s = 0; s < list.RowCount; s++)
            {
                var row = list.GetRow(s);
                if (!row.gameObject.activeSelf) continue;
                Assert.AreEqual(list.Model.IndexForSlot(s), row.BoundIndex);
                StringAssert.StartsWith("Item " + row.BoundIndex, row.Text);
            }
        }

        [Test]
        public void List_ScrollLimits_AndDragFollowTheHand()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            _panel = BuildSample(out list, out toggle, out slider, out button, new List<string>());
            list.SetCount(40);
            Assert.IsFalse(list.ScrollBy(-5f));
            Assert.IsTrue(list.DragBy(UiTheme.RowHeight * 2f), "hand up two row heights = content up two rows");
            Assert.AreEqual(2f, list.Model.Offset, 1e-4f);
            list.ScrollBy(1000f);
            Assert.AreEqual(35f, list.Model.Offset);
            Assert.IsFalse(list.DragBy(1f));
        }

        [Test]
        public void List_SelectingARow_ReportsTheItemIndex_AndHeadersAreNotSelectable()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            var log = new List<string>();
            _panel = BuildSample(out list, out toggle, out slider, out button, log);
            list.SetCount(30);
            list.ScrollBy(3f);
            log.Clear();
            UiListRow row = null, header = null;
            for (int s = 0; s < list.RowCount; s++)
            {
                var r = list.GetRow(s);
                if (!r.gameObject.activeSelf) continue;
                if (r.BoundIndex == 4) row = r;
                if (r.BoundIndex % 10 == 0 && r.BoundIndex >= 0) header = r;
            }
            Assert.IsNotNull(row);
            row.Activate(Vector3.zero);
            CollectionAssert.Contains(log, "select 4");
            log.Clear();
            list.ScrollToShow(10);
            for (int s = 0; s < list.RowCount; s++)
                if (list.GetRow(s).BoundIndex == 10) header = list.GetRow(s);
            Assert.IsNotNull(header);
            Assert.IsTrue(header.IsHeader);
            Assert.IsFalse(header.Interactable);
            header.Activate(Vector3.zero);
            CollectionAssert.DoesNotContain(log, "select 10");
            Assert.IsFalse(header.Collider.enabled, "the gaze passes through a header");
        }

        [Test]
        public void ButtonToggleSlider_React_ToSelection()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            var log = new List<string>();
            _panel = BuildSample(out list, out toggle, out slider, out button, log);

            button.Activate(Vector3.zero);
            CollectionAssert.Contains(log, "ok");

            toggle.Activate(Vector3.zero);
            Assert.IsTrue(toggle.Value);
            toggle.Activate(Vector3.zero);
            Assert.IsFalse(toggle.Value);
            CollectionAssert.AreEqual(new[] { "ok", "toggle True", "toggle False" }, log);

            log.Clear();
            slider.Plus.Activate(Vector3.zero);
            slider.Plus.Activate(Vector3.zero);
            slider.Minus.Activate(Vector3.zero);
            Assert.AreEqual(6f, slider.Value);
            CollectionAssert.AreEqual(new[] { "slider 6", "slider 7", "slider 6" }, log);
            slider.SetValue(99f, true);
            Assert.AreEqual(10f, slider.Value);
        }

        [Test]
        public void SliderTrack_SetsTheValueFromWhereYouLook()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            _panel = BuildSample(out list, out toggle, out slider, out button, new List<string>());
            Transform t = slider.Track.transform;
            float w = slider.Track.Size.x;
            slider.Track.Activate(t.TransformPoint(new Vector3(-w * 0.5f, 0f, 0f)));
            Assert.AreEqual(0f, slider.Value);
            slider.Track.Drag(t.TransformPoint(new Vector3(w * 0.5f, 0f, 0f)), 0.1f);
            Assert.AreEqual(10f, slider.Value);
            slider.Track.Drag(t.TransformPoint(Vector3.zero), 0.1f);
            Assert.AreEqual(5f, slider.Value);
            Assert.IsTrue(slider.Track.CanDrag);
        }

        [Test]
        public void Gaze_HighlightsTheElement_AndGreyedOutOnesCannotBeSelected()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            var log = new List<string>();
            _panel = BuildSample(out list, out toggle, out slider, out button, log);

            Assert.IsFalse(button.Outline.gameObject.activeSelf);
            button.Gaze.GazeEnter();
            Assert.IsTrue(button.IsGazed);
            Assert.IsTrue(button.Outline.gameObject.activeSelf, "a gazed element gets the bright outline");
            button.Gaze.GazeExit();
            Assert.IsFalse(button.Outline.gameObject.activeSelf);

            button.Interactable = false;
            Assert.IsFalse(button.Collider.enabled);
            button.Activate(Vector3.zero);
            CollectionAssert.DoesNotContain(log, "ok");
        }

        [Test]
        public void LongText_IsCutToTheBox()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            _panel = BuildSample(out list, out toggle, out slider, out button, new List<string>());
            button.Text = new string('x', 200);
            Assert.Less(button.MainText.text.Length, 60);
            StringAssert.EndsWith("...", button.MainText.text);
        }

        [Test]
        public void Panel_PlacesItselfInFront_AndHideShowWork()
        {
            UiList list; UiToggle toggle; UiSlider slider; UiButton button;
            _panel = BuildSample(out list, out toggle, out slider, out button, new List<string>());
            _panel.PlaceInFront(new Vector3(0f, 1.5f, 0f), Vector3.forward);
            Vector3 centre = _panel.transform.position + Vector3.down * (_panel.Height * 0.5f);
            Assert.AreEqual(UiTheme.PanelDistance, centre.z, 1e-3f);
            Assert.AreEqual(1.5f - UiPlacement.DropBelowEye, centre.y, 1e-3f);
            _panel.Hide();
            Assert.IsFalse(_panel.IsShown);
            Assert.IsFalse(list.gameObject.activeInHierarchy);
            _panel.Show();
            Assert.IsTrue(_panel.IsShown);
        }
    }
}
