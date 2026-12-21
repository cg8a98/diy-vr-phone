using System.Collections.Generic;
using DiyVr.Notifications;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests
{
    public class ToastBuilderTests
    {
        [Test]
        public void Layout_CleansWrapsAndCuts()
        {
            var item = N.Item("k", "Anna \U0001F600 Smith", new string('w', 10) + " " + new string('x', 200));
            var layout = ToastLayout.From(item);
            Assert.AreEqual("Anna Smith", layout.Title);
            Assert.AreEqual(ToastLayout.BodyLines, layout.Body.Count);
            StringAssert.EndsWith("...", layout.Body[layout.Body.Count - 1]);
            foreach (var line in layout.Body) Assert.LessOrEqual(line.Length, ToastLayout.BodyChars);
        }

        [Test]
        public void Layout_HiddenShowsOnlyAppAndGenericLine()
        {
            var raw = N.Item("k", "Bank", "secret");
            raw.Visibility = NotificationItem.VisibilityPrivate;
            var item = NotificationFilter.ApplyPrivacy(raw);
            var layout = ToastLayout.From(item);
            Assert.AreEqual("Chat", layout.App);
            Assert.AreEqual("", layout.Title);
            Assert.AreEqual(1, layout.Body.Count);
            Assert.AreEqual(ToastLayout.HiddenBody, layout.Body[0]);
        }

        [Test]
        public void Layout_AppNameFallsBackToPackage_AndNullIsSafe()
        {
            var item = N.Item("k"); item.AppName = "";
            Assert.AreEqual("com.chat", ToastLayout.From(item).App);
            Assert.AreEqual("", ToastLayout.From(null).App);
        }

        [Test]
        public void Layout_OnlyEmoji_GivesNoBodyAndNoCrash()
        {
            var layout = ToastLayout.From(N.Item("k", "\U0001F600", "\U0001F680\U0001F680"));
            Assert.AreEqual("", layout.Title);
            Assert.AreEqual(0, layout.Body.Count);
        }

        [Test]
        public void Build_MakesPanelWithTextAndCard()
        {
            var owned = new List<Material>();
            GameObject go = null;
            try
            {
                go = ToastBuilder.Build(ToastLayout.From(N.Item("k", "Anna", "Hello there, how are you today?")), null, owned);
                Assert.IsNotNull(go);
                Assert.IsNotNull(go.transform.Find("Card"));
                Assert.IsNotNull(go.transform.Find("App"));
                Assert.IsNotNull(go.transform.Find("Title"));
                Assert.IsNotNull(go.transform.Find("Body 0"));
                Assert.IsNull(go.transform.Find("Icon"));
                Assert.AreEqual("Anna", go.transform.Find("Title").GetComponent<TextMesh>().text);
                Assert.IsNull(go.transform.Find("Card").GetComponent<Collider>(), "display only: no collider");
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                foreach (var m in owned) if (m != null) Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void Build_WithIcon_AddsIconQuad()
        {
            var owned = new List<Material>();
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            GameObject go = null;
            try
            {
                go = ToastBuilder.Build(ToastLayout.From(N.Item("k")), tex, owned);
                Assert.IsNotNull(go.transform.Find("Icon"));
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                foreach (var m in owned) if (m != null) Object.DestroyImmediate(m);
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void Build_UnusualText_DoesNotLogOrThrow()
        {
            var owned = new List<Material>();
            GameObject go = null;
            try
            {
                go = ToastBuilder.Build(ToastLayout.From(N.Item("k", "\u0000\u0001 <b>bold</b> \\n", "line1\nline2\u202e\ud83d")), null, owned);
                Assert.IsNotNull(go);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                foreach (var m in owned) if (m != null) Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void Height_GrowsWithLines()
        {
            var one = ToastLayout.From(N.Item("k", "", "short"));
            var many = ToastLayout.From(N.Item("k", "T", new string('a', 400)));
            Assert.Greater(ToastBuilder.HeightFor(many), ToastBuilder.HeightFor(one));
        }
    }
}
