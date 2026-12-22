using System.Collections.Generic;
using DiyVr.Home;
using DiyVr.Hands;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class ReskinSceneTests
    {
        private sealed class FakeCamera : IReskinCamera
        {
            public bool Manual;
            public bool ShownByOther;
            public bool ManualOn { get { return Manual; } }
            public bool Visible { get { return Manual || ShownByOther; } }
            public void SetManual(bool on) { Manual = on; }
        }

        private readonly List<Object> _junk = new List<Object>();
        private Shader _shader;

        [SetUp]
        public void SetUp() { _shader = Resources.Load<Shader>("ReskinTheme"); }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _junk) if (o != null) Object.DestroyImmediate(o);
            _junk.Clear();
        }

        private GameObject MakeScan(out Material[] originals, out MeshRenderer[] renderers, int parts = 2)
        {
            var root = new GameObject("Scan");
            _junk.Add(root);
            originals = new Material[parts];
            renderers = new MeshRenderer[parts];
            for (int i = 0; i < parts; i++)
            {
                var child = new GameObject("part" + i);
                child.transform.SetParent(root.transform, false);
                var mesh = new Mesh();
                mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                mesh.triangles = new[] { 0, 1, 2 };
                _junk.Add(mesh);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = child.AddComponent<MeshRenderer>();
                originals[i] = new Material(_shader);
                _junk.Add(originals[i]);
                r.sharedMaterial = originals[i];
                renderers[i] = r;
            }
            return root;
        }

        [Test]
        public void ThemeShader_IsFoundInResources()
        {
            Assert.IsNotNull(_shader, "Resources/ReskinTheme.shader");
            Assert.AreEqual("DiyVr/ReskinTheme", _shader.name);
        }

        [Test]
        public void Swap_PutsTheThemeOnEveryMeshAndRestoresTheSameObjects()
        {
            Material[] originals; MeshRenderer[] rs;
            GameObject scan = MakeScan(out originals, out rs);
            Vector3 pos = new Vector3(1f, 2f, 3f);
            scan.transform.position = pos;
            var themed = new Material(_shader);
            _junk.Add(themed);
            var swap = new ReskinMaterialSwap();
            Assert.AreEqual(2, swap.Apply(scan, themed));
            Assert.AreSame(themed, rs[0].sharedMaterial);
            Assert.AreSame(themed, rs[1].sharedMaterial);
            swap.Restore();
            Assert.AreSame(originals[0], rs[0].sharedMaterial);
            Assert.AreSame(originals[1], rs[1].sharedMaterial);
            Assert.AreEqual(1, rs[0].sharedMaterials.Length);
            Assert.AreEqual(pos, scan.transform.position);
            Assert.IsFalse(swap.Active);
        }

        [Test]
        public void Swap_KeepsSubmeshCount_AndSurvivesDestroyedRenderer()
        {
            Material[] originals; MeshRenderer[] rs;
            GameObject scan = MakeScan(out originals, out rs);
            var extra = new Material(_shader);
            _junk.Add(extra);
            rs[0].sharedMaterials = new[] { originals[0], extra };
            var themed = new Material(_shader);
            _junk.Add(themed);
            var swap = new ReskinMaterialSwap();
            swap.Apply(scan, themed);
            Assert.AreEqual(2, rs[0].sharedMaterials.Length);
            Object.DestroyImmediate(rs[1].gameObject);
            Assert.DoesNotThrow(swap.Restore);
            Assert.AreSame(originals[0], rs[0].sharedMaterials[0]);
            Assert.AreSame(extra, rs[0].sharedMaterials[1]);
        }

        [Test]
        public void Swap_HiddenScanAndMovedScanKeepTheirOwnState()
        {
            Material[] originals; MeshRenderer[] rs;
            GameObject scan = MakeScan(out originals, out rs);
            var themed = new Material(_shader);
            _junk.Add(themed);
            var swap = new ReskinMaterialSwap();
            swap.Apply(scan, themed);
            scan.SetActive(false);
            scan.transform.SetPositionAndRotation(new Vector3(5, 0, 5), Quaternion.Euler(0, 30, 0));
            swap.Restore();
            Assert.IsFalse(scan.activeSelf);
            Assert.AreEqual(new Vector3(5, 0, 5), scan.transform.position);
            Assert.AreSame(originals[1], rs[1].sharedMaterial);
        }

        [Test]
        public void Scene_BuildsOneGemPerSpotAndDisposes()
        {
            var spots = new[] { new Vector3(0, 1, 0), new Vector3(1, 1.2f, 0), new Vector3(2, 1.4f, 0) };
            ReskinScene scene = ReskinScene.Build(spots, _shader, Color.cyan);
            Assert.AreEqual(3, scene.Count);
            Assert.AreEqual(3, scene.Root.transform.childCount);
            Assert.IsNotNull(scene.Item(0).GetComponent<MeshRenderer>().sharedMaterial);
            scene.Pop(1, 0f);
            scene.Animate(PopDone);
            Assert.IsFalse(scene.Item(1).gameObject.activeSelf, "popped gem is gone");
            Assert.IsTrue(scene.Item(0).gameObject.activeSelf);
            GameObject root = scene.Root;
            scene.Dispose();
            Assert.IsTrue(root == null);
        }

        private const float PopDone = ReskinScene.PopSeconds + 0.1f;

        [Test]
        public void Run_StartCollectFinishStop_RestoresEverything()
        {
            Material[] originals; MeshRenderer[] rs;
            GameObject scan = MakeScan(out originals, out rs);
            var cam = new FakeCamera { Manual = true };
            var run = new ReskinRun(cam);
            var spots = new[] { new Vector3(0, 1, 0), new Vector3(2, 1, 0) };
            string err = run.Start(scan, spots, _shader, _shader, ReskinTheme.Get(0), 0f);
            Assert.IsNull(err);
            Assert.IsTrue(run.IsActive);
            Assert.IsFalse(cam.Manual, "camera view off while running");
            Assert.AreNotSame(originals[0], rs[0].sharedMaterial);

            var actors = new[] { new Vector3(0.1f, 1f, 0f) };
            run.Tick(0.5f, 0.5f, actors, 1, scan, true);
            Assert.AreEqual(1, run.Game.CollectedCount);
            actors[0] = new Vector3(2f, 1f, 0.1f);
            run.Tick(0.5f, 1f, actors, 1, scan, true);
            Assert.AreEqual(ReskinState.Finished, run.Game.State);
            Assert.IsTrue(run.IsActive, "stays themed until switched off");

            run.Stop();
            Assert.IsFalse(run.IsActive);
            Assert.AreSame(originals[0], rs[0].sharedMaterial);
            Assert.AreSame(originals[1], rs[1].sharedMaterial);
            Assert.IsTrue(cam.Manual, "camera view back as it was");
            Assert.IsTrue(run.Scene == null && run.Material == null);
        }

        [Test]
        public void Run_CameraThatWasOffStaysOff()
        {
            Material[] o; MeshRenderer[] r;
            GameObject scan = MakeScan(out o, out r);
            var cam = new FakeCamera();
            var run = new ReskinRun(cam);
            run.Start(scan, new[] { Vector3.up }, _shader, _shader, ReskinTheme.Get(1), 0f);
            run.Stop();
            Assert.IsFalse(cam.Manual);
        }

        [Test]
        public void Run_PausesWhileTheCameraViewShows_AndResumes()
        {
            Material[] o; MeshRenderer[] r;
            GameObject scan = MakeScan(out o, out r);
            var cam = new FakeCamera();
            var run = new ReskinRun(cam);
            run.Start(scan, new[] { Vector3.up }, _shader, _shader, ReskinTheme.Get(0), 0f);
            var actors = new[] { Vector3.up };
            cam.ShownByOther = true; // tracking lost
            run.Tick(1f, 1f, actors, 1, scan, true);
            Assert.IsTrue(run.IsPaused);
            Assert.AreEqual(0, run.Game.CollectedCount);
            Assert.AreEqual(0f, run.Game.Elapsed);
            Assert.IsFalse(run.Scene.Root.activeSelf);
            cam.ShownByOther = false;
            run.Tick(1f, 2f, actors, 1, scan, true);
            Assert.IsFalse(run.IsPaused);
            Assert.AreEqual(1, run.Game.CollectedCount);
            run.Stop();
        }

        [Test]
        public void Run_ScanDisappearsOrChanges_StopsAndRestores()
        {
            Material[] o; MeshRenderer[] r;
            GameObject scan = MakeScan(out o, out r);
            var run = new ReskinRun(new FakeCamera());
            run.Start(scan, new[] { new Vector3(9, 9, 9) }, _shader, _shader, ReskinTheme.Get(0), 0f);
            Object.DestroyImmediate(scan); // scan unloaded
            Assert.DoesNotThrow(() => run.Tick(0.1f, 0.1f, new Vector3[1], 1, null, true));
            Assert.IsFalse(run.IsActive);
            StringAssert.Contains("scan", run.EndReason);

            Material[] o2; MeshRenderer[] r2;
            GameObject scan2 = MakeScan(out o2, out r2);
            run.Start(scan2, new[] { new Vector3(9, 9, 9) }, _shader, _shader, ReskinTheme.Get(0), 0f);
            GameObject other = MakeScan(out o, out r);
            run.Tick(0.1f, 0.1f, new Vector3[1], 1, other, true);
            Assert.IsFalse(run.IsActive, "different scan loaded");
            Assert.AreSame(o2[0], r2[0].sharedMaterial);

            run.Start(scan2, new[] { new Vector3(9, 9, 9) }, _shader, _shader, ReskinTheme.Get(0), 0f);
            run.Tick(0.1f, 0.1f, new Vector3[1], 1, scan2, false);
            Assert.IsFalse(run.IsActive, "boundary no longer ready");
            Assert.AreSame(o2[1], r2[1].sharedMaterial);
        }

        [Test]
        public void Run_RefusesWithoutScanSpotsOrShader_AndChangesNothing()
        {
            Material[] o; MeshRenderer[] r;
            GameObject scan = MakeScan(out o, out r);
            var run = new ReskinRun(new FakeCamera());
            Assert.AreEqual("Load and align a scan first", run.Start(null, new[] { Vector3.up }, _shader, _shader, ReskinTheme.Get(0), 0f));
            Assert.IsNotNull(run.Start(scan, new List<Vector3>(), _shader, _shader, ReskinTheme.Get(0), 0f));
            Assert.IsNotNull(run.Start(scan, new[] { Vector3.up }, null, _shader, ReskinTheme.Get(0), 0f));
            Assert.IsFalse(run.IsActive);
            Assert.AreSame(o[0], r[0].sharedMaterial);
        }

        [Test]
        public void Run_ThemeChangeWhileRunningUpdatesTheMaterial()
        {
            Material[] o; MeshRenderer[] r;
            GameObject scan = MakeScan(out o, out r);
            var run = new ReskinRun(new FakeCamera());
            run.Start(scan, new[] { Vector3.up }, _shader, _shader, ReskinTheme.Get(0), 0f);
            Color before = run.Material.GetColor("_Line");
            run.SetTheme(ReskinTheme.Get(1), 0.5f);
            Assert.AreNotEqual(before, run.Material.GetColor("_Line"));
            Assert.AreEqual(0.5f, run.Material.GetVector("_FogParams").z, 1e-4f);
            run.Stop();
        }

        [Test]
        public void HandPoints_ProjectFiveWorldPointsPerHand()
        {
            var lm = new Vector3[HandPose.LandmarkCount];
            for (int i = 0; i < lm.Length; i++) lm[i] = new Vector3(0.5f + i * 0.005f, 0.5f + i * 0.005f, 0f);
            var pose = new HandPose(lm, HandSide.Right, 0.9f);
            var frame = new HandFrameInfo
            {
                Intrinsics = new HandIntrinsics(1000f, 1000f, 640f, 360f, 1280f, 720f),
                CameraPosition = new Vector3(0, 1.5f, 0),
                CameraRotation = Quaternion.identity
            };
            var pts = new List<Vector3>();
            Assert.AreEqual(5, ReskinHandPoints.AddHand(pose, frame, pts));
            Assert.AreEqual(5, pts.Count);
            for (int i = 0; i < pts.Count; i++) Assert.Greater(pts[i].z, 0.1f, "in front of the camera");
            Assert.AreEqual(0, ReskinHandPoints.AddHand(null, frame, pts));
        }

        [Test]
        public void Tiles_AreRegisteredInTheRoomGroupWithDistinctOrders()
        {
            HomeMenu.Clear();
            ReskinBootstrap.RegisterTiles();
            ReskinBootstrap.RegisterTiles();
            HomeEntry tile = HomeMenu.Find("room.reskin");
            HomeEntry theme = HomeMenu.Find("room.reskin.theme");
            Assert.IsNotNull(tile);
            Assert.IsNotNull(theme);
            Assert.AreEqual(HomeMenu.GroupRoom, tile.Group);
            Assert.AreEqual("Re-skin my room", tile.Title);
            Assert.AreEqual("Load and align a scan first", tile.StatusText());
            Assert.AreEqual(ReskinTheme.Get(RoomReskin.ThemeIndex).Name, theme.StatusText());
            tile.Select(); // no controller: nothing happens, nothing throws
            Assert.IsFalse(RoomReskin.IsOn);
            HomeMenu.Clear();
        }
    }
}
