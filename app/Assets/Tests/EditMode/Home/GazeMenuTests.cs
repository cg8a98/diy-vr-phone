using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Stereo;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Home
{
    /// <summary>
    /// 1.26: the test cube 1 m ahead had a collider and a Gazeable, the menu stands at 2 m, and the nearest hit won:
    /// the home menu could not be used. No test put anything between the head and a panel; these do.
    /// </summary>
    public class GazeMenuTests
    {
        private GameObject _head, _menuHost, _cube;
        private HomeMenuController _menu;
        private GazePointer _gaze;
        private int _chosen;

        [SetUp]
        public void SetUp()
        {
            DestroyAll();
            HomeMenu.Clear();
            _chosen = 0;
            HomeMenu.Register("a", "Alpha", HomeMenu.GroupView, 0, () => "On", () => _chosen++);
            _head = new GameObject("Head");
            _gaze = _head.AddComponent<GazePointer>();
            _menuHost = new GameObject("Menu");
            _menu = _menuHost.AddComponent<HomeMenuController>();
            _menu.head = _head.transform;
        }

        [TearDown]
        public void TearDown()
        {
            if (_cube != null) Object.DestroyImmediate(_cube);
            DestroyAll();
            HomeMenu.Clear();
        }

        private void DestroyAll()
        {
            foreach (var p in Object.FindObjectsByType<UiPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(p.gameObject);
            if (UiInput.Instance != null) Object.DestroyImmediate(UiInput.Instance.gameObject);
            if (_head != null) Object.DestroyImmediate(_head);
            if (_menuHost != null) Object.DestroyImmediate(_menuHost);
        }

        // Opens the menu, looks at its one tile and puts a gazeable cube on the line of sight, 1 m away.
        private UiListRow OpenAndLookAtTileThroughACube()
        {
            _menu.Open();
            UiListRow row = null;
            for (int i = 0; i < _menu.List.RowCount; i++)
            {
                UiListRow r = _menu.List.GetRow(i);
                if (r.gameObject.activeInHierarchy && r.BoundIndex == 1) row = r; // 0 is the group header
            }
            Assert.IsNotNull(row);
            _head.transform.rotation = Quaternion.LookRotation(row.transform.position - _head.transform.position);

            _cube = new GameObject("InTheWay");
            _cube.transform.position = _head.transform.position + _head.transform.forward;
            _cube.AddComponent<BoxCollider>().size = Vector3.one * 0.2f;
            _cube.AddComponent<Gazeable>().highlight = false;
            Physics.SyncTransforms();
            _gaze.Cast();
            return row;
        }

        [Test]
        public void TheMenuWinsOverACubeInFrontOfIt_AndTheReticleSitsOnTheRow()
        {
            UiListRow row = OpenAndLookAtTileThroughACube();
            Assert.AreSame(row.Gaze, _gaze.CurrentTarget);
            Assert.Greater(Vector3.Distance(_head.transform.position, _gaze.HitPoint), 1.5f);
        }

        [Test]
        public void ControllerA_ActivatesTheRowBehindTheCube()
        {
            OpenAndLookAtTileThroughACube();
            UiInput.EnsureExists().Apply(true, 0f, false, false, false);
            Assert.AreEqual(1, _chosen);
        }

        [Test]
        public void APinch_ActivatesTheRowBehindTheCube()
        {
            OpenAndLookAtTileThroughACube();
            UiInput input = UiInput.EnsureExists();
            input.Apply(false, 0f, true, true, false);
            input.Apply(false, 0f, false, false, true);
            Assert.AreEqual(1, _chosen);
        }

        [Test]
        public void WhereTheRayMissesTheUi_TheCubeIsStillTheTarget()
        {
            OpenAndLookAtTileThroughACube();
            _menu.Close();
            Physics.SyncTransforms();
            _gaze.Cast();
            Assert.AreSame(_cube.GetComponent<Gazeable>(), _gaze.CurrentTarget);
        }

        [Test]
        public void BetweenTwoPanels_TheNearestStillWins()
        {
            var far = UiPanel.Create("far", 1f);
            var near = UiPanel.Create("near", 1f);
            far.transform.position = new Vector3(0f, 0.02f, 2f);
            near.transform.position = new Vector3(0f, 0.02f, 1f);
            Physics.SyncTransforms();
            _gaze.Cast();
            Assert.AreEqual(1f, _gaze.HitPoint.z, 0.05f);
        }

        [Test]
        public void TheTestCube_HidesWhileAPanelIsShown_AndLeavesOtherHidingAlone()
        {
            var host = new GameObject("Content");
            var content = host.AddComponent<StereoTestContent>();
            content.head = _head.transform;
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(StereoTestContent).GetMethod("BuildCube", hidden).Invoke(content, new object[] { Shader.Find("DiyVr/StereoUnlit") });
            var cube = (GameObject)typeof(StereoTestContent).GetField("_cube", hidden).GetValue(content);
            _cube = cube;
            var renderer = cube.GetComponent<Renderer>();
            try
            {
                content.HideCubeWhileUi();
                Assert.IsFalse(renderer.forceRenderingOff);

                _menu.Open();
                content.HideCubeWhileUi();
                Assert.IsTrue(renderer.forceRenderingOff);

                renderer.enabled = false; // Home space hides it while the menu is open...
                _menu.Close();
                content.HideCubeWhileUi();
                Assert.IsFalse(renderer.forceRenderingOff);
                Assert.IsFalse(renderer.enabled, "...and it stays Home space's to switch back on");

                // Kept out of sight means not there for the gaze either.
                cube.AddComponent<BoxCollider>();
                _head.transform.rotation = Quaternion.identity;
                renderer.forceRenderingOff = true;
                Physics.SyncTransforms();
                _gaze.Cast();
                Assert.IsFalse(_gaze.HasHit && _gaze.HitPoint.z < 1.2f);
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
