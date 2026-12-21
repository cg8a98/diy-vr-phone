using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class NotificationTextTests
    {
        [Test]
        public void Clean_RemovesEmojiAndControlCharacters()
        {
            Assert.AreEqual("Hi there", NotificationText.Clean("Hi \U0001F600 there\u200b"));
            Assert.AreEqual("a b c", NotificationText.Clean("a\nb\t c"));
        }

        [Test]
        public void Clean_KeepsAccentsGreekCyrillicAndCurrency()
        {
            Assert.AreEqual("Caf\u00e9 \u00a3 \u20ac \u03a9 \u0416", NotificationText.Clean("Caf\u00e9 \u00a3 \u20ac \u03a9 \u0416"));
        }

        [Test]
        public void Clean_LoneSurrogateIsDroppedNotCrashing()
        {
            Assert.AreEqual("ab", NotificationText.Clean("a\ud83db"));
        }

        [Test]
        public void Clean_CjkIsDropped()
        {
            Assert.AreEqual("", NotificationText.Clean("\u4f60\u597d"));
        }

        [Test]
        public void Clean_NullAndEmpty()
        {
            Assert.AreEqual("", NotificationText.Clean(null));
            Assert.AreEqual("", NotificationText.Clean("   "));
        }

        [Test]
        public void Wrap_BreaksAtSpacesAndRespectsWidth()
        {
            var lines = NotificationText.Wrap("the quick brown fox jumps over the lazy dog", 15, 5);
            Assert.AreEqual(3, lines.Count);
            foreach (var l in lines) Assert.LessOrEqual(l.Length, 15);
            Assert.AreEqual("the quick brown", lines[0]);
        }

        [Test]
        public void Wrap_CutsWithEllipsisOnTheLastLine()
        {
            var lines = NotificationText.Wrap("one two three four five six seven eight nine ten", 12, 2);
            Assert.AreEqual(2, lines.Count);
            StringAssert.EndsWith("...", lines[1]);
            foreach (var l in lines) Assert.LessOrEqual(l.Length, 12);
        }

        [Test]
        public void Wrap_LongWordIsSplit()
        {
            var lines = NotificationText.Wrap(new string('x', 50), 10, 10);
            Assert.AreEqual(5, lines.Count);
            foreach (var l in lines) Assert.LessOrEqual(l.Length, 10);
        }

        [Test]
        public void Wrap_ShortTextIsOneLineWithoutEllipsis()
        {
            var lines = NotificationText.Wrap("short", 36, 3);
            Assert.AreEqual(1, lines.Count);
            Assert.AreEqual("short", lines[0]);
        }

        [Test]
        public void Wrap_EmptyGivesNoLines()
        {
            Assert.AreEqual(0, NotificationText.Wrap("\U0001F600", 36, 3).Count);
        }

        [Test]
        public void Wrap_TextOfExactlyMaxLinesIsNotCut()
        {
            var lines = NotificationText.Wrap("aaaa bbbb cccc", 4, 3);
            Assert.AreEqual(3, lines.Count);
            Assert.AreEqual("cccc", lines[2]);
        }

        [Test]
        public void Truncate_AddsEllipsisOnlyWhenNeeded()
        {
            Assert.AreEqual("short", NotificationText.Truncate("short", 10));
            string t = NotificationText.Truncate("a very long title indeed", 12);
            Assert.LessOrEqual(t.Length, 12);
            StringAssert.EndsWith("...", t);
        }
    }
}
