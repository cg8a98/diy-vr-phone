using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Models;
using DiyVr.Power;
using DiyVr.Ui;
using GLTFast;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests.ModelViewing
{
    /// <summary>Builds the real panels and loads generated parts into the scene.</summary>
    public class ModelViewerTests
    {
        private sealed class FakePicker : IModelPicker
        {
            public byte[] Data;
            private int _state = ModelPicker.Idle;
            public bool Start(string destPath, long maxBytes, out string error)
            {
                error = null;
                File.WriteAllBytes(destPath, Data);
                _state = ModelPicker.Done;
                return true;
            }
            public int State() { return _state; }
            public string PickedName() { return "corner.stl"; }
            public string Error() { return ""; }
            public void Reset() { _state = ModelPicker.Idle; }
        }

        private string _dir;
        private ModelViewer _viewer;
        private FakePicker _picker;
        private GameObject _head;
        private bool _blocked;

        [SetUp]
        public void SetUp()
        {
            HomeMenu.Clear();
            BusyRegistry.Clear();
            _blocked = false;
            _dir = TestShapes.TempDir();
            _head = new GameObject("head");
            _head.transform.position = new Vector3(0f, 1.6f, 0f);
            _picker = new FakePicker { Data = TestShapes.Binary(TestShapes.Corner) };
            _viewer = ModelViewer.Create(new ModelStore(_dir), _picker);
            _viewer.Head = () => _head.transform;
            _viewer.Blocked = () => _blocked;
            _viewer.DeferAgent = new UninterruptedDeferAgent();
        }

        [TearDown]
        public void TearDown()
        {
            _viewer.Teardown();
            Object.DestroyImmediate(_viewer.gameObject);
            Object.DestroyImmediate(_head);
            if (UiInput.Instance != null) Object.DestroyImmediate(UiInput.Instance.gameObject);
            Directory.Delete(_dir, true);
            HomeMenu.Clear();
        }

        private void RunUntilLoaded()
        {
            var watch = Stopwatch.StartNew();
            while (_viewer.Loading)
            {
                Assert.Less(watch.Elapsed.TotalSeconds, 20, "loading timed out");
                Thread.Sleep(5);
                _viewer.RunUpdate(0.02f);
            }
        }

        private void Press(UiElement button) { button.Activate(Vector3.zero); }

        private void AddFromPhone()
        {
            _viewer.Open();
            Press(_viewer.Library.PickButton);
            _viewer.RunUpdate(0.02f);
            RunUntilLoaded();
            Assert.IsNotNull(_viewer.Model, _viewer.Message);
        }

        // Every button and line of both panels is shown in full.
        private void AssertNothingCut()
        {
            foreach (var panel in new[] { _viewer.Library.Panel, _viewer.Part.Panel })
            {
                foreach (var e in panel.GetComponentsInChildren<UiButton>(true)) Assert.AreEqual(e.Text, e.MainText.text);
                foreach (var l in panel.GetComponentsInChildren<UiLabel>(true)) Assert.AreEqual(l.Text, l.MainText.text);
            }
        }

        private Bounds Shown() { return _viewer.Model.Content.GetComponentInChildren<MeshRenderer>().bounds; }

        [Test]
        public void PickShowsThePart_AtRealSize_AndTheButtonsWork()
        {
            AddFromPhone();
            Assert.IsTrue(_viewer.Part.Panel.IsShown);
            Assert.IsFalse(_viewer.Library.Panel.IsShown);
            Assert.IsFalse(BusyRegistry.Any);
            Assert.AreEqual("10 x 30 x 20 mm", _viewer.Part.Size.Text);
            Assert.AreEqual("", _viewer.Part.Note.Text);
            Assert.AreEqual("Part at real size", _viewer.Status);
            Assert.AreEqual(0.020f, Shown().size.y, 1e-5f, "Y is up, as in SolidWorks");
            Assert.AreEqual(_viewer.Root.position.y, Shown().min.y, 1e-4f, "stands on its lowest point");
            Assert.AreEqual(1f, _viewer.Root.position.z, 1e-4f, "about 1 m ahead");
            Assert.Less(_viewer.Part.Panel.transform.position.x, -0.8f, "the panel stands aside");

            Press(_viewer.Part.Units[(int)StlUnit.Inch]);
            Assert.AreEqual("254 x 762 x 508 mm", _viewer.Part.Size.Text);
            Press(_viewer.Part.Units[(int)StlUnit.Millimetre]);
            Press(_viewer.Part.Scales[2]);
            Assert.AreEqual(0.040f, Shown().size.y, 1e-5f);
            Assert.AreEqual("NOT real size (2:1)", _viewer.Part.Note.Text);
            Assert.AreEqual("10 x 30 x 20 mm", _viewer.Part.Size.Text, "the size stays the real one");
            Press(_viewer.Part.TurnRight);
            Assert.AreEqual(15f, _viewer.Root.eulerAngles.y, 1e-3f);
            Press(_viewer.Part.Tip);
            Assert.AreEqual("10 x 20 x 30 mm", _viewer.Part.Size.Text);
            Assert.AreEqual(_viewer.Root.position.y, Shown().min.y, 1e-4f);
            Press(_viewer.Part.Reset);
            Assert.AreEqual(ModelUnits.RealSize, _viewer.Ratio);
            Assert.AreEqual(0, _viewer.TipSteps);
            Assert.AreEqual(0f, _viewer.Root.eulerAngles.y, 1e-3f);

            Press(_viewer.Part.Ruler);
            Transform ruler = _viewer.Root.Find("Ruler");
            Assert.AreEqual(0.1f, ruler.GetComponent<MeshRenderer>().bounds.size.x, 0.0015f);
            Press(_viewer.Part.SeeThrough);
            Press(_viewer.Part.Colour);
            Assert.Less(_viewer.Model.Material.color.a, 1f);
            Press(_viewer.Part.Surface); // no planes here: says so, moves nothing
            StringAssert.Contains("No table", _viewer.Part.Message.Text);
            AssertNothingCut();
            foreach (var unit in _viewer.Part.Units) { Press(unit); AssertNothingCut(); }
            foreach (var scale in _viewer.Part.Scales) { Press(scale); AssertNothingCut(); }
            Press(_viewer.Part.Ruler);
            AssertNothingCut();
        }

        [Test]
        public void Move_FollowsTheHead_AndLetsGoOfTheController()
        {
            AddFromPhone();
            Vector3 before = _viewer.Root.position;
            _viewer.Grab();
            Assert.IsTrue(ControllerModal.IsOwnedBy(_viewer));
            _viewer.Drag(0f);
            Assert.Less((before - _viewer.Root.position).magnitude, 1e-4f, "no jump");
            _head.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            _viewer.Drag(0f);
            Assert.Greater(_viewer.Root.position.x, 0.9f);
            _viewer.RunUpdate(0.02f); // nothing held
            Assert.IsFalse(_viewer.Moving);
            Assert.IsFalse(ControllerModal.IsOwnedBy(_viewer));
        }

        [Test]
        public void HiddenDuringFilmsAndGames_AndBack()
        {
            AddFromPhone();
            _blocked = true;
            _viewer.RunUpdate(0.02f);
            Assert.IsFalse(_viewer.Root.gameObject.activeSelf);
            Assert.IsFalse(_viewer.Part.Panel.IsShown);
            Assert.AreEqual("Paused", _viewer.Status);
            _blocked = false;
            _viewer.RunUpdate(0.02f);
            Assert.IsTrue(_viewer.Root.gameObject.activeSelf);
            Assert.IsTrue(_viewer.Part.Panel.IsShown);
        }

        [Test]
        public void Delete_AsksOnce()
        {
            AddFromPhone();
            Press(_viewer.Part.Remove);
            Assert.IsNull(_viewer.Model);
            Assert.IsTrue(_viewer.Library.Panel.IsShown);
            Press(_viewer.Library.DeleteButton);
            Assert.AreEqual("Really delete?", _viewer.Library.DeleteButton.Text);
            AssertNothingCut();
            Assert.AreEqual(1, new ModelStore(_dir).List().Count);
            Press(_viewer.Library.DeleteButton);
            Assert.AreEqual(0, new ModelStore(_dir).List().Count);
            Assert.IsFalse(_viewer.Library.OpenButton.Interactable);
        }

        [Test]
        public void BrokenFile_SaysWhy()
        {
            _picker.Data = TestShapes.Bytes("solid x\nfacet\n");
            _viewer.Open();
            Press(_viewer.Library.PickButton);
            _viewer.RunUpdate(0.02f);
            RunUntilLoaded();
            Assert.IsNull(_viewer.Model);
            StringAssert.Contains("cut short", _viewer.Library.Message.Text);
            AssertNothingCut();
            Assert.IsFalse(BusyRegistry.Any);
        }

        [Test]
        public void UnitAndTip_AreRememberedPerModel_ScaleIsNot()
        {
            AddFromPhone();
            Press(_viewer.Part.Units[(int)StlUnit.Centimetre]);
            Press(_viewer.Part.Tip);
            Press(_viewer.Part.Scales[2]);
            Press(_viewer.Part.Remove);
            Press(_viewer.Library.OpenButton);
            RunUntilLoaded();
            Assert.AreEqual((int)StlUnit.Centimetre, _viewer.Unit);
            Assert.AreEqual(1, _viewer.TipSteps);
            Assert.AreEqual(ModelUnits.RealSize, _viewer.Ratio);
            Assert.AreEqual("100 x 200 x 300 mm", _viewer.Part.Size.Text);
        }

        [UnityTest]
        public IEnumerator Teardown_WhileAGlbIsBuilding_FreesItWhenItArrives()
        {
            var build = new TaskCompletionSource<LoadedModel>();
            bool started = false;
            _viewer.BuildGlb = bytes => { started = true; return build.Task; };
            _picker.Data = TestShapes.Glb();
            _viewer.Open();
            Press(_viewer.Library.PickButton);
            var watch = Stopwatch.StartNew();
            while (!started)
            {
                Assert.Less(watch.Elapsed.TotalSeconds, 20, "reading timed out");
                Thread.Sleep(5);
                _viewer.RunUpdate(0.02f);
            }
            _viewer.Teardown();
            var content = new GameObject("late part");
            build.SetResult(new LoadedModel { Content = content });
            while (content != null)
            {
                Assert.Less(watch.Elapsed.TotalSeconds, 40, "the late model was not freed");
                yield return null;
            }
            Assert.IsNull(_viewer.Model);
        }

        [UnityTest]
        public IEnumerator Glb_IsShownInMetres_WithOurMaterial()
        {
            var task = ModelScene.BuildGlbAsync(TestShapes.Glb(), new UninterruptedDeferAgent());
            var watch = Stopwatch.StartNew();
            while (!task.IsCompleted)
            {
                Assert.Less(watch.Elapsed.TotalSeconds, 60, "loading timed out");
                yield return null;
            }
            LoadedModel model = task.Result;
            Assert.IsNull(model.Error, model.Error);
            Assert.AreEqual(1, model.Triangles);
            Assert.Less((model.Size - new Vector3(2f, 1f, 0f)).magnitude, 1e-4f, "size in metres");
            Assert.Less((model.Centre - new Vector3(-1f, 0.5f, 0f)).magnitude, 1e-4f, "glTF x is Unity -x");
            Assert.AreEqual(ModelLook.ShaderName, model.Content.GetComponentInChildren<MeshRenderer>().sharedMaterial.shader.name);
            model.Unload();
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Tile_RegistersWithShortStatus()
        {
            DiyVr.Models.Models.Register();
            HomeEntry tile = HomeMenu.Find(DiyVr.Models.Models.TileId);
            Assert.AreEqual("3D models", tile.Title);
            Assert.LessOrEqual(tile.StatusText().Length, 19);
            Assert.LessOrEqual(_viewer.Status.Length, 19);
            AddFromPhone();
            foreach (var scale in _viewer.Part.Scales)
            {
                Press(scale);
                Assert.LessOrEqual(_viewer.Status.Length, 19);
            }
        }
    }
}
