using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class NotificationWireTests
    {
        private const string F = "\u001f";
        private const string R = "\u001e";

        [Test]
        public void ParsesPostAndRemove()
        {
            string wire = "P" + F + "k1" + F + "com.chat" + F + "Chat" + F + "Anna" + F + "Hi" + F + "123456" + F + "16" + F + "1"
                          + R + "R" + F + "k1";
            var list = NotificationWire.Parse(wire);
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(NotificationOp.Post, list[0].Op);
            Assert.AreEqual("k1", list[0].Item.Key);
            Assert.AreEqual("Chat", list[0].Item.AppName);
            Assert.AreEqual(123456L, list[0].Item.TimeMs);
            Assert.AreEqual(16, list[0].Item.Flags);
            Assert.AreEqual(NotificationOp.Remove, list[1].Op);
        }

        [Test]
        public void SeedOp_Parses()
        {
            string wire = "S" + F + "k" + F + "p" + F + "A" + F + "t" + F + "x" + F + "1" + F + "0" + F + "1";
            Assert.AreEqual(NotificationOp.Seed, NotificationWire.Parse(wire)[0].Op);
        }

        [Test]
        public void BadRecordsAreSkipped()
        {
            string good = "R" + F + "k";
            var list = NotificationWire.Parse("garbage" + R + "Z" + F + "k" + R + "P" + F + "k" + R + good + R + "");
            Assert.AreEqual(1, list.Count);
        }

        [Test]
        public void EmptyAndNull_GiveNothing()
        {
            Assert.AreEqual(0, NotificationWire.Parse(null).Count);
            Assert.AreEqual(0, NotificationWire.Parse("").Count);
        }

        [Test]
        public void BadVisibilityNumber_IsTreatedAsPrivate()
        {
            string wire = "P" + F + "k" + F + "p" + F + "A" + F + "t" + F + "x" + F + "1" + F + "0" + F + "oops";
            Assert.AreEqual(NotificationItem.VisibilityPrivate, NotificationWire.Parse(wire)[0].Item.Visibility);
        }
    }
}
