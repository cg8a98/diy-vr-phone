using System.IO;
using DiyVr.Home;
using DiyVr.Jellyfin;
using DiyVr.Movies;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests.Jellyfin
{
    /// <summary>Builds the real panels and the bootstrap (scene-building code must run in a test, not only the maths).</summary>
    public class JellyfinBuildTests
    {
        private GameObject _root;
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "jf-build-" + System.Guid.NewGuid().ToString("N"));
            HomeMenu.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (UiInput.Instance != null) Object.DestroyImmediate(UiInput.Instance.gameObject);
            HomeMenu.Clear();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void Install_MakesObjects_AndRegistersTheThreeTiles()
        {
            _root = JellyfinBootstrap.Install(_dir);
            Assert.IsNotNull(_root.GetComponent<JellyfinService>());
            Assert.IsNotNull(_root.GetComponent<JellyfinPlayback>());
            Assert.IsNotNull(_root.GetComponent<JellyfinUi>());
            Assert.IsNotNull(_root.GetComponent<CinemaControls>());
            foreach (string id in new[] { JellyfinBootstrap.TileJellyfin, JellyfinBootstrap.TileFile, JellyfinBootstrap.TileControls })
            {
                var e = HomeMenu.Find(id);
                Assert.IsNotNull(e, id);
                Assert.AreEqual(HomeMenu.GroupApps, e.Group);
                Assert.IsNotNull(e.StatusText());
            }
            Assert.AreEqual("Movies (Jellyfin)", HomeMenu.Find(JellyfinBootstrap.TileJellyfin).Title);
            Assert.AreEqual("Not connected", HomeMenu.Find(JellyfinBootstrap.TileJellyfin).StatusText());
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Install_Twice_DoesNotDuplicate()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var again = JellyfinBootstrap.Install(_dir);
            Assert.AreSame(_root, again);
        }

        [Test]
        public void EveryPanel_Builds_WithGazeableElements()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var ui = _root.GetComponent<JellyfinUi>();
            ui.BuildPanels();
            _root.GetComponent<CinemaControls>().Build();
            foreach (var panel in new[] { ui.ConnectPanel, ui.CodePanel, ui.BrowsePanel, ui.ItemPanel, _root.GetComponent<CinemaControls>().Panel, _root.GetComponent<CinemaControls>().PicturePanel })
            {
                Assert.IsNotNull(panel);
                Assert.IsFalse(panel.IsShown, panel.Title + " starts hidden");
                Assert.Greater(panel.ElementCount, 0, panel.Title);
                Assert.Greater(panel.Height, 0.2f, panel.Title);
                foreach (var e in panel.Elements) Assert.IsNotNull(e.GetComponent<DiyVr.Interaction.Gazeable>(), e.name);
            }
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ConnectAndCodePanels_CanBeShown_WithoutAServer()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var ui = _root.GetComponent<JellyfinUi>();
            ui.Open(); // no server remembered: the server list
            Assert.IsTrue(ui.ConnectPanel.IsShown);
            Assert.IsFalse(ui.BrowsePanel.IsShown);
            ui.Close();
            Assert.IsFalse(ui.IsOpen);
        }

        [Test]
        public void APcGamePicture_HidesBrowserAndControls_AndBringsThemBack()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var ui = _root.GetComponent<JellyfinUi>();
            var c = _root.GetComponent<CinemaControls>();
            ui.Open();
            c.Show(false);
            try
            {
                DiyVr.Core.PcPicture.Shown = true;
                ui.RunUpdate();
                c.RunUpdate();
                Assert.IsFalse(ui.IsOpen);
                Assert.IsFalse(c.IsShown);
                DiyVr.Core.PcPicture.Shown = false;
                ui.RunUpdate();
                c.RunUpdate();
                Assert.IsTrue(ui.ConnectPanel.IsShown);
                Assert.IsTrue(c.Panel.IsShown);
            }
            finally { DiyVr.Core.PcPicture.Shown = false; }
        }

        [Test]
        public void Controls_ShowAndRefresh_WithoutACinema()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var c = _root.GetComponent<CinemaControls>();
            c.Show(false);
            Assert.IsTrue(c.IsShown);
            c.Refresh(true);
            c.Toggle();
            Assert.IsFalse(c.IsShown);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Controls_ShowOneButtonPerJob()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var c = _root.GetComponent<CinemaControls>();
            c.Build();
            var names = new System.Collections.Generic.List<string>();
            foreach (var e in c.Panel.Elements) names.Add(e.name);
            foreach (var e in c.PicturePanel.Elements) names.Add(e.name);
            string all = string.Join("|", names);
            foreach (string need in new[] { "-30 s", "-10 s", "+10 s", "+30 s", "Recentre", "Stop", "Close", "Smaller", "Bigger", "Closer", "Farther", "Swap eyes", "Sound", "Subtitles", "Picture...", "Back" })
                StringAssert.Contains(need, all);
        }

        [Test]
        public void Controls_FitASeatedPerson_SmallCloseAndTilted()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var c = _root.GetComponent<CinemaControls>();
            c.Build();
            foreach (var panel in new[] { c.Panel, c.PicturePanel })
            {
                float world = ControlsLogic.WorldHeight(panel.Height);
                Assert.LessOrEqual(world, ControlsLogic.MaxHeight, panel.Title + " is too tall");
                Assert.LessOrEqual(ControlsLogic.BottomDrop(panel.Height), ControlsLogic.MaxBottomDrop, panel.Title + " reaches too far down");
                Assert.AreEqual(ControlsLogic.RootScale, panel.transform.localScale.x, 1e-4f);

                // where it really hangs for a head at the origin looking along +Z
                Vector3 pos; Quaternion rot;
                CinemaControls.PlacementFor(panel, Vector3.zero, Vector3.forward, out pos, out rot);
                Vector3 bottom = pos + rot * (Vector3.down * world);
                Assert.GreaterOrEqual(bottom.y, -ControlsLogic.MaxBottomDrop, panel.Title + " lower edge");
                Assert.Less(pos.y, 0f, "the whole panel hangs below eye level");
                Vector3 normalToEye = rot * Vector3.back; // the face looks along -Z
                Assert.Greater(normalToEye.y, 0.2f, "tilted up towards the eyes");
                Assert.Greater(Vector3.Dot(normalToEye, (Vector3.zero - (pos + rot * (Vector3.down * world * 0.5f))).normalized), 0.95f, "faces the eyes");

                // every button is a big enough target (degrees as seen from the panel's distance)
                float degrees = Mathf.Atan2(UiTheme.RowHeight * ControlsLogic.RootScale, ControlsLogic.Distance) * Mathf.Rad2Deg;
                Assert.GreaterOrEqual(degrees, 3f);
            }
        }

        [Test]
        public void ItemPoster_StaysVisible_WhenTheDetailsArrive()
        {
            _root = JellyfinBootstrap.Install(_dir);
            var ui = _root.GetComponent<JellyfinUi>();
            ui.BuildPanels();
            var tex = new Texture2D(2, 2);
            try
            {
                var item = new ItemDto { Id = "x", Name = "Film", Type = "Movie" };
                ui.HidePoster();
                ui.FillItem(item, false);          // item opened: brief data
                ui.ApplyPoster(tex);               // the poster is quick (cached)
                Assert.IsTrue(ui.PosterVisible);
                ui.FillItem(item, true);           // the details arrive afterwards
                Assert.IsTrue(ui.PosterVisible, "details must not hide the poster");
                ui.HidePoster();                   // a new item is opened
                Assert.IsFalse(ui.PosterVisible);
            }
            finally { Object.DestroyImmediate(tex); }
        }
    }
}
