using System.Collections.Generic;
using System.Linq;
using DiyVr.Keyboard;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Keyboard
{
    public class KeyboardLogicTests
    {
        private const string Emoji = "\ud83d\ude00"; // one character, two UTF-16 units

        private static KeyboardSession Session(VrKeyboardOptions o = null, string text = null, List<VrKeyPress> log = null)
        {
            return new KeyboardSession("t", text, o, log == null ? (System.Action<VrKeyPress>)null : log.Add);
        }

        private static KeyDef Ch(string c) { return new KeyDef(KeyType.Char, 1f, c); }

        [Test]
        public void Cursor_InsertsAndDeletesInTheMiddle()
        {
            var b = new TextBuffer("helo");
            b.Left();
            b.Insert("l");
            Assert.AreEqual("hello", b.Text);
            Assert.AreEqual(4, b.Cursor);
            b.Backspace();
            Assert.AreEqual("helo", b.Text);
            while (b.Left()) { }
            Assert.IsFalse(b.Backspace(), "nothing left of the start");
            while (b.Right()) { }
            Assert.AreEqual(4, b.Cursor);
        }

        [Test]
        public void SurrogatePairs_AreOneCharacter()
        {
            var b = new TextBuffer("a" + Emoji + "b", 3);
            Assert.AreEqual(3, b.Length);
            Assert.AreEqual(string.Empty, b.Insert("c"), "full");
            b.Left();
            b.Left();
            Assert.AreEqual(1, b.Cursor, "stepped over the whole pair");
            b.Right();
            Assert.AreEqual(3, b.Cursor);
            b.Backspace();
            Assert.AreEqual("ab", b.Text);
            Assert.AreEqual("a", new TextBuffer("a\ud83d").Text, "half a pair is dropped");
        }

        [Test]
        public void MaxLength_AndControlCharacters()
        {
            var b = new TextBuffer(null, 4);
            Assert.AreEqual("ab", b.Insert("a\r\n\tb"));
            Assert.AreEqual("cd", b.Insert("cdefg"));
            Assert.AreEqual("abcd", b.Text);
        }

        [Test]
        public void Display_ShowsCursor_Dots_AndAWindowAroundTheCursor()
        {
            var b = new TextBuffer("abc");
            b.Left();
            Assert.AreEqual("ab|c", b.Display(false, 20));
            Assert.AreEqual("\u2022\u2022|\u2022", b.Display(true, 20));
            var longText = new TextBuffer(string.Concat(Enumerable.Repeat(Emoji, 30)));
            string shown = longText.Display(false, 10);
            Assert.IsTrue(shown.EndsWith("|"));
            Assert.AreEqual(9 * 2 + 1, shown.Length, "nine whole emoji and the cursor");
            while (longText.Left()) { }
            Assert.IsTrue(longText.Display(false, 10).StartsWith("|"));
        }

        [Test]
        public void Shift_IsOneLetter_ThenCaps_ThenOff()
        {
            var s = Session();
            var shift = new KeyDef(KeyType.Shift);
            s.Press(shift);
            s.Press(Ch("\u00f1"));
            s.Press(Ch("a"));
            s.Press(shift);
            s.Press(shift);
            Assert.AreEqual(ShiftState.Locked, s.Shift);
            s.Press(Ch("b"));
            s.Press(Ch("\u00fc"));
            s.Press(shift);
            s.Press(Ch("c"));
            Assert.AreEqual("\u00d1aB\u00dcc", s.Buffer.Text);
        }

        [Test]
        public void Spanish_AndGerman_LettersAreAllThere()
        {
            var all = string.Concat(new[] { KeyboardPage.Letters, KeyboardPage.Accents }
                .SelectMany(p => KeyboardLayouts.Rows(VrKeyboardLayout.Text, p, false))
                .SelectMany(r => r).Select(k => k.Value ?? string.Empty));
            foreach (char c in "\u00e1\u00e9\u00ed\u00f3\u00fa\u00f1\u00fc\u00f6\u00e4\u00df\u00bf\u00a1abcdefghijklmnopqrstuvwxyz0123456789")
                Assert.IsTrue(all.IndexOf(c) >= 0, "missing " + c);
        }

        [Test]
        public void LiveTyping_HearsEveryEdit_AndClearIsBackspaces()
        {
            var log = new List<VrKeyPress>();
            var s = Session(null, "ab", log);
            s.Press(Ch("c"));
            s.Press(new KeyDef(KeyType.Left));
            s.Press(new KeyDef(KeyType.Clear));
            Assert.AreEqual(string.Empty, s.Buffer.Text);
            CollectionAssert.AreEqual(
                new[] { VrKeyKind.Text, VrKeyKind.Left, VrKeyKind.Right, VrKeyKind.Backspace, VrKeyKind.Backspace, VrKeyKind.Backspace },
                log.Select(k => k.Kind).ToArray());
            Assert.AreEqual("c", log[0].Text);
        }

        [Test]
        public void Numeric_TakesOnlyNumberCharacters()
        {
            var s = Session(new VrKeyboardOptions { Layout = VrKeyboardLayout.Numeric });
            s.Type("a192.168b:80 ");
            Assert.AreEqual("192.168:80", s.Buffer.Text);
        }

        [Test]
        public void Layout_KeysAreAtLeastThreeDegrees_DoNotOverlap_AndStayAbove40DegreesDown()
        {
            Vector3 position; Quaternion rotation;
            KeyboardGeometry.Pose(Vector3.zero, Vector3.forward, out position, out rotation);
            Assert.AreEqual(KeyboardGeometry.Distance, position.magnitude, 1e-4f);
            Assert.Less(position.y, 0f);
            Assert.Less(Vector3.Angle(rotation * Vector3.forward, position), 0.1f, "faces the eyes");

            var panel = new Rect(-KeyboardGeometry.Width * 0.5f, -KeyboardGeometry.Height * 0.5f, KeyboardGeometry.Width, KeyboardGeometry.Height);
            foreach (VrKeyboardLayout layout in new[] { VrKeyboardLayout.Text, VrKeyboardLayout.Numeric, VrKeyboardLayout.Address })
                foreach (KeyboardPage page in new[] { KeyboardPage.Letters, KeyboardPage.Symbols, KeyboardPage.Accents })
                {
                    var keys = KeyboardGeometry.Place(KeyboardLayouts.Rows(layout, page, true));
                    var rects = keys.Select(k => k.Rect).ToList();
                    rects.Add(KeyboardGeometry.Field(keys));
                    for (int i = 0; i < rects.Count; i++)
                    {
                        Rect r = rects[i];
                        Assert.IsTrue(panel.Contains(r.min) && panel.Contains(r.max), "outside the panel");
                        for (int j = i + 1; j < rects.Count; j++) Assert.IsFalse(r.Overlaps(rects[j]), layout + " " + page + " " + i + "/" + j);

                        System.Func<float, float, Vector3> at = (x, y) => position + rotation * new Vector3(x, y, 0f);
                        Assert.GreaterOrEqual(Vector3.Angle(at(r.xMin, r.center.y), at(r.xMax, r.center.y)), 3f);
                        Assert.GreaterOrEqual(Vector3.Angle(at(r.center.x, r.yMin), at(r.center.x, r.yMax)), 3f);
                        Vector3 bottom = at(r.center.x, r.yMin);
                        float down = Mathf.Atan2(-bottom.y, new Vector2(bottom.x, bottom.z).magnitude) * Mathf.Rad2Deg;
                        Assert.Less(down, 40f);
                        Assert.Greater(down, 0f, "below eye level");
                    }
                }
        }

        [Test]
        public void Dpad_WrapsInRows_AndKeepsItsColumnBetweenRowsOfDifferentLength()
        {
            var keys = KeyboardGeometry.Place(KeyboardLayouts.Rows(VrKeyboardLayout.Text, KeyboardPage.Letters, false));
            var nav = new KeyNavigator();
            System.Func<string, int> find = c => keys.FindIndex(k => k.Def.Value == c);

            int q = find("q");
            int left = nav.Move(keys, q, NavDirection.Left);
            Assert.AreEqual(find("@"), left, "wraps to the end of the row");
            Assert.AreEqual(q, nav.Move(keys, left, NavDirection.Right));

            // Down from p: ñ-row, shift row, control row, the field row (one key), the digits and back.
            int i = find("p");
            nav.Reset();
            for (int step = 0; step < 6; step++) i = nav.Move(keys, i, NavDirection.Down);
            Assert.AreEqual(find("p"), i, "the remembered column survives short rows");

            i = find("p");
            nav.Reset();
            for (int step = 0; step < 3; step++) i = nav.Move(keys, i, NavDirection.Up);
            Assert.AreEqual(KeyType.Done, keys[i].Def.Type, "up from the top wraps to the bottom row");

            for (int k = 0; k < keys.Count; k++)
                foreach (NavDirection d in new[] { NavDirection.Left, NavDirection.Right, NavDirection.Up, NavDirection.Down })
                {
                    nav.Reset();
                    Assert.That(nav.Move(keys, k, d), Is.InRange(0, keys.Count - 1));
                }
            nav.Reset();
            Assert.That(nav.Move(keys, -1, NavDirection.Left), Is.InRange(0, keys.Count - 1));
        }

        [Test]
        public void Repeat_WaitsThenRepeats()
        {
            var r = new KeyRepeat();
            r.Start(10f);
            Assert.IsFalse(r.Tick(10.4f));
            Assert.IsTrue(r.Tick(10.51f));
            Assert.IsFalse(r.Tick(10.55f));
            Assert.IsTrue(r.Tick(10.61f));
        }
    }
}
