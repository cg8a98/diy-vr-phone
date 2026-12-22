using System.Collections.Generic;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Keyboard;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests.Keyboard
{
    /// <summary>Builds the real keyboard objects and drives them through the public API.</summary>
    public class KeyboardBuildTests
    {
        [TearDown]
        public void TearDown()
        {
            if (VrKeyboard.Controller != null) Object.DestroyImmediate(VrKeyboard.Controller.gameObject);
            if (KeyboardBootstrap.ResultPanel != null) Object.DestroyImmediate(KeyboardBootstrap.ResultPanel.gameObject);
            if (UiInput.Instance != null) Object.DestroyImmediate(UiInput.Instance.gameObject);
            HomeMenu.Clear();
        }

        private static int Find(KeyType type, string value = null)
        {
            var keys = VrKeyboard.Controller.View.Keys;
            int i = keys.FindIndex(k => k.Def.Type == type && (value == null || k.Def.Value == value));
            Assert.GreaterOrEqual(i, 0, type + " " + value);
            return i;
        }

        private static void Press(KeyType type, string value = null) { VrKeyboard.Controller.PressKey(Find(type, value)); }

        [Test]
        public void Open_TypeAndDone()
        {
            string done = null;
            VrKeyboard.Open("Name", "a", null, t => done = t);
            Assert.IsTrue(VrKeyboard.IsOpen);
            Assert.IsTrue(ControllerModal.IsOpen);
            var view = VrKeyboard.Controller.View;
            var materials = new HashSet<Material>();
            for (int i = 0; i < view.Keys.Count; i++)
            {
                Assert.IsNotNull(view.GazeOf(i));
                Assert.IsNotNull(view.TextOf(i).GetComponent<MeshRenderer>().sharedMaterial);
                materials.Add(view.RendererOf(i).sharedMaterial);
                Assert.AreEqual(i, view.IndexOf(view.GazeOf(i)));
            }
            Assert.LessOrEqual(materials.Count, view.MaterialCount, "keys share materials");

            Press(KeyType.Shift);
            Assert.AreEqual("B", view.TextOf(Find(KeyType.Char, "b")).text);
            Press(KeyType.Char, "b");
            VrKeyboard.Controller.TextInput('!');
            VrKeyboard.Controller.TextInput('\b'); // control characters come through the key events instead
            Press(KeyType.Accents);
            Press(KeyType.Char, "\u00df");
            Press(KeyType.Symbols);
            Press(KeyType.Char, "#");
            Press(KeyType.Letters);
            VrKeyboard.Controller.RunUpdate(1f);
            Assert.AreEqual("aB!\u00df#|", view.FieldText.text);
            Press(KeyType.Done);

            Assert.AreEqual("aB!\u00df#", done);
            Assert.IsFalse(VrKeyboard.IsOpen);
            VrKeyboard.Controller.RunUpdate(2f);
            Assert.IsFalse(ControllerModal.IsOpen, "controller handed back");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void SecondOpen_CancelsTheFirst_AndCloseCancels()
        {
            var log = new List<string>();
            VrKeyboard.Open("one", "", null, t => log.Add("done1"), () => log.Add("cancel1"));
            VrKeyboard.Open("two", "secret", new VrKeyboardOptions { Password = true }, t => log.Add("done2"), () => log.Add("cancel2"));
            CollectionAssert.AreEqual(new[] { "cancel1" }, log);
            var view = VrKeyboard.Controller.View;
            Assert.IsFalse(view.FieldText.text.Contains("secret"));
            Press(KeyType.Show);
            Assert.AreEqual("secret|", view.FieldText.text);
            VrKeyboard.Close();
            VrKeyboard.Close();
            CollectionAssert.AreEqual(new[] { "cancel1", "cancel2" }, log);
            Assert.IsFalse(view.gameObject.activeSelf);
        }

        [Test]
        public void KeyboardOpenedWhileAnotherOwnedTheControllerLeavesNobodyHoldingIt()
        {
            var feature = new object();
            ControllerModal.Take(feature);
            VrKeyboard.Open("a", "", null, t => { });
            ControllerModal.Release(feature); // lets go while the keyboard is open
            VrKeyboard.Close();
            VrKeyboard.Controller.RunUpdate(1f);
            Assert.IsFalse(ControllerModal.IsOpen);
        }

        [Test]
        public void NumericKeyboard_Builds()
        {
            VrKeyboard.Open("Port", "", new VrKeyboardOptions { Layout = VrKeyboardLayout.Numeric, MaxLength = 2 }, t => { });
            Press(KeyType.Char, "8");
            Press(KeyType.Char, "0");
            Press(KeyType.Char, "9");
            Assert.AreEqual("80", VrKeyboard.Controller.Session.Buffer.Text);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Tile_OpensTheKeyboard_AndShowsTheTextOnDone()
        {
            KeyboardBootstrap.RegisterTiles();
            HomeMenu.Find("tools.keyboard").Select();
            Assert.IsTrue(VrKeyboard.IsOpen);
            Press(KeyType.Char, "h");
            Press(KeyType.Char, "i");
            Press(KeyType.Done);
            Assert.IsTrue(KeyboardBootstrap.ResultPanel.IsShown);
            bool found = false;
            foreach (var t in KeyboardBootstrap.ResultPanel.GetComponentsInChildren<TextMesh>())
                if (t.text == "hi") found = true;
            Assert.IsTrue(found);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
