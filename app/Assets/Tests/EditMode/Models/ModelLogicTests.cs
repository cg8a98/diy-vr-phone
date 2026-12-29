using System;
using System.IO;
using DiyVr.Models;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.ModelViewing
{
    public class ModelLogicTests
    {
        private string _dir;

        [SetUp]
        public void SetUp() { _dir = TestShapes.TempDir(); }

        [TearDown]
        public void TearDown() { Directory.Delete(_dir, true); }

        private static void Near(Vector3 expected, Vector3 actual)
        {
            Assert.Less((expected - actual).magnitude, 1e-4f, "expected " + expected.ToString("F4") + " was " + actual.ToString("F4"));
        }

        [Test]
        public void Units_AndSizeText()
        {
            Assert.AreEqual(0.001f, ModelUnits.MetresPer(StlUnit.Millimetre));
            Assert.AreEqual(0.01f, ModelUnits.MetresPer(StlUnit.Centimetre));
            Assert.AreEqual(0.0254f, ModelUnits.MetresPer(StlUnit.Inch));
            Assert.AreEqual(1f, ModelUnits.MetresPer(StlUnit.Metre));
            // width x depth x height
            Assert.AreEqual("142 x 78 x 60 mm", ModelUnits.SizeText(new Vector3(0.142f, 0.060f, 0.078f)));
            Assert.AreEqual("2.5 x 1500 x 10 mm", ModelUnits.SizeText(new Vector3(0.0025f, 0.010f, 1.5f)));
            Assert.AreEqual("", ModelUnits.ScaleNote(ModelUnits.RealSize));
            Assert.AreEqual("NOT real size (2:1)", ModelUnits.ScaleNote(2));
            Assert.AreEqual(1f, ModelUnits.Ratios[ModelUnits.RealSize]);
        }

        [Test]
        public void Tip_StandsUpAPartSavedWithZUp_AndGltfFacesTheViewer()
        {
            Quaternion tip = ModelPose.Orientation(1, false);
            // A Z-up part (its front is -Y) arrives with its up towards the viewer and its front underneath.
            Near(Vector3.up, tip * StlParser.ToUnity(0, 0, 1));
            Near(Vector3.back, tip * StlParser.ToUnity(0, -1, 0));
            Near(Vector3.forward, ModelPose.Orientation(4, false) * Vector3.forward);
            Near(Vector3.back, ModelPose.Orientation(0, true) * Vector3.forward);
            Near(new Vector3(10, 30, 20), ModelPose.RotatedSize(new Vector3(10, 20, 30), tip));
        }

        [Test]
        public void Placement_StandsOnItsLowestPoint_BelowTheEyes()
        {
            var head = new Vector3(0f, 1.6f, 0f);
            float yaw;
            Vector3 p = ModelPose.Place(head, new Vector3(1f, -0.5f, 0f), new Vector3(0.14f, 0.06f, 0.08f), out yaw);
            Assert.AreEqual(90f, yaw, 1e-3f);
            Near(new Vector3(1f, 1.2f, 0f), p);
            // A tall part stands lower, a deep one further away.
            p = ModelPose.Place(head, Vector3.forward, new Vector3(0.5f, 0.8f, 2f), out yaw);
            Near(new Vector3(0f, 1.6f - 0.95f, 1.6f), p);
            // The mesh stands on the root and is centred over it, also when turned and scaled.
            Near(new Vector3(0f, 0.5f, 0f), ModelPose.ContentOffset(Vector3.zero, 0.001f, Quaternion.identity, 1f));
            Near(new Vector3(2f, 0.5f - 1f, 0f), ModelPose.ContentOffset(new Vector3(1f, 0.5f, 0f), 2f, Quaternion.Euler(0, 180, 0), 1f));
        }

        [Test]
        public void Follow_KeepsTheGrabbedAngle_AndSurfaceIsTheHighestBelowTheEyes()
        {
            var head = new Vector3(0f, 1.6f, 0f);
            Near(head + Vector3.forward, ModelPose.Follow(head, Vector3.forward, 1f, 0f, 0f));
            Near(head + Vector3.right * 2f, ModelPose.Follow(head, Vector3.right, 2f, 0f, 0f));
            Near(head + Vector3.forward * ModelPose.MaxMoveDistance, ModelPose.Follow(head, Vector3.forward, 50f, 0f, 0f));
            float y;
            Assert.IsTrue(ModelPose.BestSurface(new[] { 0f, 0.75f, 2.4f }, 1.6f, out y));
            Assert.AreEqual(0.75f, y);
            Assert.IsFalse(ModelPose.BestSurface(new float[0], 1.6f, out y));
        }

        [Test]
        public void GlbThatPointsElsewhere_IsRefused()
        {
            Assert.IsNull(GlbCheck.Problem(TestShapes.Glb()));
            Assert.IsNull(GlbCheck.Problem(TestShapes.Glb("\"images\":[{\"uri\":\"data:image/png;base64,AA==\"}],")));
            Assert.IsNotNull(GlbCheck.Problem(TestShapes.Glb("\"images\":[{\"uri\":\"https://example.com/a.png\"}],")));
            Assert.IsNotNull(GlbCheck.Problem(TestShapes.Glb("\"images\":[{\"\\u0075ri\" : \"a.png\"}],")));
            Assert.IsNotNull(GlbCheck.Problem(new byte[] { (byte)'g', (byte)'l', (byte)'T', (byte)'F' }));
        }

        private ModelEntry Import(ModelStore store, string name, byte[] data)
        {
            store.PrepareIncoming();
            File.WriteAllBytes(store.IncomingPath, data);
            ModelEntry entry;
            string error;
            Assert.IsTrue(store.TryImport(name, out entry, out error), error);
            return entry;
        }

        [Test]
        public void Store_KeepsTheLastTen_ByContent_NewestFirst()
        {
            var time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var store = new ModelStore(_dir, () => time = time.AddMinutes(1));
            byte[] stl = TestShapes.Binary(TestShapes.Corner);
            for (int i = 0; i < 12; i++) Import(store, "part" + i + ".STL", stl);
            var list = store.List();
            Assert.AreEqual(ModelStore.Keep, list.Count);
            Assert.AreEqual("part11", list[0].Name);
            Assert.AreEqual("part2", list[9].Name);

            Assert.IsTrue(Import(store, "part5.stl", TestShapes.Glb()).IsGlb, "the content decides, not the name");
            store.Touch(list[9].Path);
            Assert.AreEqual("part2", store.List()[0].Name);
            Assert.IsTrue(store.Delete(list[9].Path));
            Assert.AreEqual(ModelStore.Keep - 1, store.List().FindAll(e => e.Name != "part2").Count);
            Assert.IsFalse(store.Delete(Path.Combine(_dir, "..", "something")));
        }

        [Test]
        public void Store_SideFile_GoesWithItsModel()
        {
            var time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var store = new ModelStore(_dir, () => time = time.AddMinutes(1));
            byte[] stl = TestShapes.Binary(TestShapes.Corner);
            StlUnit unit;
            int tip;
            ModelEntry a = Import(store, "a.stl", stl);
            store.SaveView(a.Path, StlUnit.Inch, 3);
            Import(store, "a.stl", stl);
            store.LoadView(a.Path, out unit, out tip);
            Assert.AreEqual(StlUnit.Inch, unit, "a new export of the same part keeps it");
            Assert.AreEqual(3, tip);

            Import(store, "a.glb", TestShapes.Glb());
            Assert.IsFalse(File.Exists(a.Path + ModelStore.ViewEnding), "other format");

            ModelEntry b = Import(store, "b.stl", stl);
            store.SaveView(b.Path, StlUnit.Metre, 1);
            Assert.IsTrue(store.Delete(b.Path));
            Assert.IsFalse(File.Exists(b.Path + ModelStore.ViewEnding), "deleted");

            ModelEntry c = Import(store, "c.stl", stl);
            store.SaveView(c.Path, StlUnit.Metre, 1);
            for (int i = 0; i < ModelStore.Keep; i++) Import(store, "new" + i, stl);
            Assert.IsFalse(File.Exists(c.Path), "trimmed");
            Assert.IsFalse(File.Exists(c.Path + ModelStore.ViewEnding), "trimmed with it");

            File.WriteAllText(store.List()[0].Path + ModelStore.ViewEnding, "nonsense");
            store.LoadView(store.List()[0].Path, out unit, out tip);
            Assert.AreEqual(StlUnit.Millimetre, unit);
            Assert.AreEqual(0, tip);
        }

        [Test]
        public void Store_RefusesOtherFiles_AndMakesNamesSafe()
        {
            var store = new ModelStore(_dir);
            store.PrepareIncoming();
            File.WriteAllText(store.IncomingPath, "not a model");
            ModelEntry entry;
            string error;
            Assert.IsFalse(store.TryImport("a.stl", out entry, out error));
            Assert.IsNotNull(error);
            Assert.IsFalse(File.Exists(store.IncomingPath));
            Assert.IsFalse(store.TryImport("a.stl", out entry, out error), "nothing copied");
            Assert.AreEqual("evil", ModelStore.SafeName("../../evil.glb"));
            Assert.AreEqual("a_b v2", ModelStore.SafeName("a:b v2.stl"));
            Assert.AreEqual("model", ModelStore.SafeName(null));
            Assert.AreEqual(40, ModelStore.SafeName(new string('x', 90)).Length);
        }
    }
}
