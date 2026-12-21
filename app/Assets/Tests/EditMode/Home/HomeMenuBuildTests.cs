using DiyVr.Experiments.PlaceObjects;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Room;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests.Home
{
    /// <summary>Builds the real menu (panel, list, buttons) and the built-in tiles, and drives it the way the controller would.</summary>
    public class HomeMenuBuildTests
    {
        private GameObject _host;

        [SetUp]
        public void SetUp() { HomeMenu.Clear(); }

        [TearDown]
        public void TearDown()
        {
            if (_host != null) Object.DestroyImmediate(_host);
            var leftover = Object.FindFirstObjectByType<HomeMenuController>();
            if (leftover != null) Object.DestroyImmediate(leftover.gameObject);
            if (UiInput.Instance != null) Object.DestroyImmediate(UiInput.Instance.gameObject);
            HomeMenu.Clear();
            HomeMenu.ErrorHandler = null;
            ScanLoadController.StartButtonEnabled = true;
        }

        private HomeMenuController NewMenu()
        {
            _host = new GameObject("HomeMenuTest");
            return _host.AddComponent<HomeMenuController>();
        }

        [Test]
        public void Build_MakesThePanel_WithListAndButtons_AndNoErrors()
        {
            HomeMenu.Register("a", "Alpha", HomeMenu.GroupView, 0, () => "On", null);
            var m = NewMenu();
            m.Build();
            Assert.IsNotNull(m.Panel);
            Assert.IsNotNull(m.List);
            Assert.IsFalse(m.Panel.IsShown, "built hidden");
            Assert.IsFalse(m.IsOpen);
            Assert.AreEqual(HomeMenuController.VisibleRows + 1, m.List.RowCount);
            // recentre + close buttons exist
            int buttons = 0;
            foreach (var e in m.Panel.Elements) if (e is UiButton) buttons++;
            Assert.AreEqual(2, buttons);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void OpenAndClose_ShowTheMenuInFront_AndFlipTheSharedFlag()
        {
            HomeMenu.Register("a", "Alpha", HomeMenu.GroupView, 0, () => "On", null);
            var m = NewMenu();
            m.Open();
            Assert.IsTrue(m.IsOpen);
            Assert.IsTrue(HomeMenu.IsOpen, "other input code reads this to leave A and B alone");
            Assert.IsTrue(m.Panel.IsShown);
            m.Close();
            Assert.IsFalse(m.IsOpen);
            Assert.IsFalse(HomeMenu.IsOpen);
            Assert.IsFalse(m.Panel.IsShown);
            m.Close(); // closing twice is harmless
        }

        [Test]
        public void StartRequest_OpensAndCloses_ThroughTheUpdateLoop()
        {
            var m = NewMenu();
            HomeMenu.RequestToggle();
            m.RunUpdate();
            Assert.IsTrue(m.IsOpen);
            HomeMenu.RequestToggle();
            m.RunUpdate();
            Assert.IsFalse(m.IsOpen);
        }

        [Test]
        public void ClosedMenu_ListensForThePinch_BeforeItWasEverOpened()
        {
            var m = NewMenu();
            Assert.IsTrue(UiInput.Instance == null); // Unity's ==: an earlier test's destroyed object counts as none
            m.RunUpdate();
            Assert.IsTrue(UiInput.Instance != null, "without it a held pinch cannot open the menu until START was used once");
            Assert.IsFalse(m.IsOpen);
        }

        [Test]
        public void PlacingCubes_IsOffUntilItsTileIsSelected()
        {
            Assert.IsFalse(PlaceObjectsController.IsOn, "or the pinch that opens the menu would also drop a cube");
            PlaceObjectsController.Toggle();
            Assert.IsTrue(PlaceObjectsController.IsOn);
            PlaceObjectsController.Toggle();
            Assert.IsFalse(PlaceObjectsController.IsOn);
        }

        [Test]
        public void ListShowsHeadersAndTiles_AndSelectingATileRunsItsAction()
        {
            int ran = 0;
            HomeMenu.Register("v", "Camera view", HomeMenu.GroupView, 0, () => "Off", () => ran++);
            HomeMenu.Register("t", "Lens tool", HomeMenu.GroupTools, 0, () => "Closed", () => ran += 10, true);
            var m = NewMenu();
            m.Open();
            Assert.AreEqual(4, m.RowItemCount, "two group titles and two tiles");

            UiListRow camera = null, lens = null, header = null;
            for (int s = 0; s < m.List.RowCount; s++)
            {
                var r = m.List.GetRow(s);
                if (!r.gameObject.activeSelf) continue;
                if (r.Text == "Camera view") camera = r;
                if (r.Text == "Lens tool") lens = r;
                if (r.Text == HomeMenu.GroupView) header = r;
            }
            Assert.IsNotNull(camera); Assert.IsNotNull(lens); Assert.IsNotNull(header);
            Assert.AreEqual("Off", camera.SecondText.text);
            Assert.IsTrue(header.IsHeader);

            camera.Activate(Vector3.zero);
            Assert.AreEqual(1, ran);
            Assert.IsTrue(m.IsOpen, "this tile keeps the menu open");

            header.Activate(Vector3.zero);
            Assert.AreEqual(1, ran, "a header does nothing");

            lens.Activate(Vector3.zero);
            Assert.AreEqual(11, ran);
            Assert.IsFalse(m.IsOpen, "this tile closes the menu");
        }

        [Test]
        public void StatusText_FollowsTheFeature()
        {
            bool on = false;
            HomeMenu.Register("v", "Camera view", HomeMenu.GroupView, 0, () => on ? "On" : "Off", () => on = !on);
            var m = NewMenu();
            m.Open();
            UiListRow row = null;
            for (int s = 0; s < m.List.RowCount; s++)
                if (m.List.GetRow(s).Text == "Camera view") row = m.List.GetRow(s);
            row.Activate(Vector3.zero);
            m.RunUpdate(); // refreshes the status text after a selection
            Assert.AreEqual("On", row.SecondText.text);
        }

        [Test]
        public void ANewTileRegisteredWhileOpen_AppearsWithoutReopening()
        {
            HomeMenu.Register("a", "Alpha", HomeMenu.GroupView, 0, null, null);
            var m = NewMenu();
            m.Open();
            Assert.AreEqual(2, m.RowItemCount);
            HomeMenu.Register("b", "Beta", HomeMenu.GroupApps, 0, null, null);
            m.RunUpdate();
            Assert.AreEqual(4, m.RowItemCount);
        }

        [Test]
        public void ManyTiles_StillUseOnlySixRowObjects_AndScrollWithinLimits()
        {
            for (int i = 0; i < 300; i++) HomeMenu.Register("id" + i, "Tile " + i, HomeMenu.GroupApps, i, () => "x", null);
            var m = NewMenu();
            m.Open();
            Assert.AreEqual(301, m.RowItemCount);
            Assert.AreEqual(6, m.Panel.GetComponentsInChildren<UiListRow>(true).Length);
            m.List.ScrollBy(100000f);
            Assert.AreEqual(m.List.Model.MaxOffset, m.List.Model.Offset);
            Assert.AreEqual(296f, m.List.Model.MaxOffset);
            m.Close();
            m.Open();
            Assert.AreEqual(0f, m.List.Model.Offset, "opening again starts at the top");
        }

        [Test]
        public void RecentreMovesTheOpenPanel_InFrontOfTheHead()
        {
            var cam = new GameObject("TestHead");
            try
            {
                cam.transform.position = new Vector3(0f, 1.5f, 0f);
                var m = NewMenu();
                m.head = cam.transform;
                m.Open();
                Vector3 first = m.Panel.transform.position;
                cam.transform.position = new Vector3(5f, 1.5f, 0f);
                Assert.AreEqual(first, m.Panel.transform.position, "it stays where it was put");
                m.Recentre();
                Assert.AreEqual(5f, m.Panel.transform.position.x, 1e-3f);
            }
            finally { Object.DestroyImmediate(cam); }
        }

        [Test]
        public void Install_RegistersTheBuiltInTiles_TakesSTARTAway_AndEveryTileSurvivesAMissingFeature()
        {
            var m = HomeBootstrap.Install();
            Assert.IsNotNull(m);
            Assert.IsFalse(ScanLoadController.StartButtonEnabled, "START belongs to the menu now");
            string[] ids =
            {
                "view.camera", "view.overlay", "view.planes", "scan.pick", "scan.visible", "scan.align",
                "room.show", "room.recalibrate", "room.testcube", "tools.lens", "tools.fivebutton", "tools.placecubes", "tools.clearcubes",
            };
            foreach (var id in ids) Assert.IsNotNull(HomeMenu.Find(id), id);
            Assert.AreEqual(ids.Length, HomeMenu.Entries.Count);

            // No features exist in this test scene: every status and every action must still be safe.
            foreach (var e in HomeMenu.Entries)
            {
                Assert.AreEqual(HomeRegistrations.NotAvailable, e.StatusText(), e.Id);
                Assert.DoesNotThrow(() => e.Select(), e.Id);
            }
            Assert.AreSame(m, HomeBootstrap.Install(), "installing twice makes one menu");
            Assert.AreEqual(ids.Length, HomeMenu.Entries.Count, "registering twice replaces, never duplicates");

            m.Open();
            Assert.IsTrue(m.IsOpen);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void CubeText_IsCachedPerCount()
        {
            Assert.AreEqual("1 placed", HomeRegistrations.CubeText(1));
            Assert.AreEqual("3 placed", HomeRegistrations.CubeText(3));
            Assert.AreSame(HomeRegistrations.CubeText(3), HomeRegistrations.CubeText(3));
        }
    }
}
