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
            foreach (var panel in new[] { ui.ConnectPanel, ui.CodePanel, ui.BrowsePanel, ui.ItemPanel, _root.GetComponent<CinemaControls>().Panel })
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
            string all = string.Join("|", names);
            foreach (string need in new[] { "-30 s", "-10 s", "+10 s", "+30 s", "Recentre", "Stop", "Close", "Smaller", "Bigger", "Closer", "Farther", "Swap eyes", "Sound", "Subtitles" })
                StringAssert.Contains(need, all);
        }
    }
}
