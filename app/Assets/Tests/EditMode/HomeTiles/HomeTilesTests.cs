using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using DiyVr.AppWindows;
using DiyVr.Home;
using DiyVr.HomeSpaceFeature;
using DiyVr.Keyboard;
using DiyVr.Notifications;
using DiyVr.PcVr;
using DiyVr.Power;
using DiyVr.Room;
using DiyVr.Thermal;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.HomeTiles
{
    /// <summary>Every real home menu tile together: they register, ids are unique, and titles and status texts fit.</summary>
    public class HomeTilesTests
    {
        private static void RegisterEverything()
        {
            HomeRegistrations.RegisterBuiltIns();
            BoundaryBootstrap.RegisterTiles();
            DepthBootstrap.RegisterTiles();
            ReskinBootstrap.RegisterTiles();
            NotificationBootstrap.RegisterTiles();
            ThermalGovernorBootstrap.RegisterTiles();
            AppWindowsBootstrap.Register();
            HomeSpaceBootstrap.RegisterTiles();
            PcVrHost.RegisterTile();
            PowerBootstrap.RegisterTiles();
            KeyboardBootstrap.RegisterTiles();
        }

        [SetUp]
        public void SetUp() { HomeMenu.Clear(); }

        [TearDown]
        public void TearDown() { HomeMenu.Clear(); }

        /// <summary>Puts each (title, status) pair on a real list row of the home panel and checks nothing was cut.</summary>
        private static void AssertFits(List<KeyValuePair<string, string>> pairs)
        {
            UiPanel panel = UiPanel.Create("Home fit", HomeMenuController.PanelWidth);
            try
            {
                UiList list = panel.AddList(pairs.Count, (i, row) => row.SetContent(pairs[i].Key, pairs[i].Value, false, true), null);
                list.SetCount(pairs.Count);
                int seen = 0;
                for (int slot = 0; slot < list.RowCount; slot++)
                {
                    UiListRow row = list.GetRow(slot);
                    if (row.BoundIndex < 0) continue;
                    seen++;
                    var pair = pairs[row.BoundIndex];
                    Assert.AreEqual(pair.Key, row.MainText.text, "title cut");
                    Assert.AreEqual(pair.Value, row.SecondText.text, "status cut on " + pair.Key);
                }
                Assert.AreEqual(pairs.Count, seen);
            }
            finally { Object.DestroyImmediate(panel.gameObject); }
        }

        [Test]
        public void EveryRealTile_FitsItsRow()
        {
            RegisterEverything();
            var pairs = new List<KeyValuePair<string, string>>();
            foreach (var e in HomeMenu.Entries) pairs.Add(new KeyValuePair<string, string>(e.Title, e.StatusText()));
            AssertFits(pairs);
        }

        [Test]
        public void StatusTextsThatOnlyHappenOnThePhone_FitToo()
        {
            var texts = new List<string>
            {
                "Needs a scan", "OFF, no wall", "On, not ready", "On, something close", "Loaded", "Not locked",
                "needs Shizuku", "start Shizuku", "needs permission", "step 5 failed", "10/10 collected", "Off", "On, paused", "Stopped (error)",
            };
            for (int bits = 0; bits < 32; bits++)
                texts.Add(VrNotifications.BuildShortStatus((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0, (bits & 16) != 0, DndState.Failed));
            for (int level = 0; level <= 4; level++) texts.Add(ThermalGovernor.BuildShortStatus(true, false, level));
            texts.Add(ThermalGovernor.BuildShortStatus(true, true, 0));
            texts.Add(ThermalGovernor.HalfRateShortStatus);
            texts.Add("On, dim screen");
            foreach (string s in new[] { RoomReskin.NotReadyText, "3/10 collected (paused, camera view)", "Done: 10/10 in 59:59", "Re-skin stopped: the scan changed",
                         "No free floor spots found for the collectibles", "The scan has no meshes to re-skin", "Re-skin: theme shader missing" })
                texts.Add(ReskinBootstrap.TileText(s));

            foreach (PcVrState s in System.Enum.GetValues(typeof(PcVrState)))
            {
                texts.Add(PcVrMode.ShortFor(s));
                texts.Add(PcVrMode.ShortFor(s, true));
            }

            var pairs = new List<KeyValuePair<string, string>>();
            foreach (string t in texts) pairs.Add(new KeyValuePair<string, string>("Tile", t));
            AssertFits(pairs);
        }

        [Test]
        public void TileIds_AreUniqueInTheSource_AndTitlesAreShortEnough()
        {
            // Read from the source, so tiles of features this test does not reference are covered too.
            var call = new Regex("HomeMenu\\.Register\\(\\s*(?:\"(?<id>[^\"]+)\"|(?<name>\\w+))\\s*,\\s*\"(?<title>[^\"]*)\"");
            var ids = new HashSet<string>();
            var titles = new List<KeyValuePair<string, string>>();
            foreach (string path in Directory.GetFiles(Path.Combine(Application.dataPath, "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(path);
                foreach (Match m in call.Matches(source))
                {
                    int lineStart = source.LastIndexOf('\n', m.Index) + 1;
                    if (source.Substring(lineStart, m.Index - lineStart).TrimStart().StartsWith("//")) continue; // an example in a comment
                    string id = m.Groups["id"].Value;
                    if (id.Length == 0)
                        id = Regex.Match(source, "const string " + m.Groups["name"].Value + "\\s*=\\s*\"([^\"]+)\"").Groups[1].Value;
                    Assert.IsNotEmpty(id, path);
                    Assert.IsTrue(ids.Add(id), "two tiles use the id " + id);
                    titles.Add(new KeyValuePair<string, string>(m.Groups["title"].Value, ""));
                }
            }

            RegisterEverything();
            foreach (var e in HomeMenu.Entries) Assert.IsTrue(ids.Contains(e.Id), "not found in the source: " + e.Id);
            AssertFits(titles);
        }

        [Test]
        public void GroupsAreInOrder_AndSafetyComesFirstInRoom()
        {
            RegisterEverything();
            var room = new List<string>();
            var view = new List<string>();
            foreach (var e in HomeMenu.Entries)
            {
                if (e.Group == HomeMenu.GroupRoom) room.Add(e.Id);
                if (e.Group == HomeMenu.GroupView) view.Add(e.Id);
            }
            Assert.AreEqual("room.boundary", room[0]);
            Assert.AreEqual("room.testcube", room[room.Count - 1]);
            CollectionAssert.AreEqual(new[] { "view.camera", "view.peek", "view.notifications", "view.notifications.hidetext", "view.overlay", "view.planes" }, view);
            Assert.IsNotNull(HomeMenu.Find("tools.heat"));
        }
    }
}
