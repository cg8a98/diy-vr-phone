using DiyVr.PcVr;
using NUnit.Framework;

namespace DiyVr.Tests.PcVr
{
    public class PcVrStateMachineTests
    {
        [Test]
        public void StartsOff_WithReadableStatus()
        {
            var m = new PcVrStateMachine();
            Assert.AreEqual(PcVrState.Off, m.State);
            Assert.IsNotEmpty(m.Status);
        }

        [Test]
        public void Start_WithoutLibrary_IsUnavailable_AndStaysThere()
        {
            var m = new PcVrStateMachine();
            m.Start(false, 0f);
            Assert.AreEqual(PcVrState.Unavailable, m.State);
            Assert.IsFalse(m.IsActive);
            m.OnStreamingStarted(1f);
            m.OnHud(PcVrHud.Connecting, 1f);
            Assert.AreEqual(PcVrState.Unavailable, m.State);
            StringAssert.Contains("not available", m.Status);
        }

        [Test]
        public void Start_WithLibrary_Searches_ThenInfersWaitingForApproval()
        {
            var m = new PcVrStateMachine();
            m.Start(true, 100f);
            Assert.AreEqual(PcVrState.Searching, m.State);
            m.Tick(100f + PcVrStateMachine.ApprovalHintSeconds - 0.1f);
            Assert.AreEqual(PcVrState.Searching, m.State);
            m.Tick(100f + PcVrStateMachine.ApprovalHintSeconds);
            Assert.AreEqual(PcVrState.WaitingForApproval, m.State);
            StringAssert.Contains("Trust", m.Status);
        }

        [Test]
        public void FullHappyPath()
        {
            var m = new PcVrStateMachine();
            m.Start(true, 0f);
            m.OnHud(PcVrHud.Connecting, 1f);
            Assert.AreEqual(PcVrState.Connecting, m.State);
            m.OnStreamingStarted(2f);
            Assert.AreEqual(PcVrState.Streaming, m.State);
            m.OnStreamingStopped(3f);
            Assert.AreEqual(PcVrState.Lost, m.State);
            m.OnHud(PcVrHud.Searching, 4f);
            Assert.AreEqual(PcVrState.Searching, m.State);
        }

        [Test]
        public void ServerMessages_WhileStreaming_MeanLost()
        {
            foreach (PcVrHud h in new[] { PcVrHud.Disconnected, PcVrHud.Restarting, PcVrHud.Timeout, PcVrHud.NetworkError })
            {
                var m = new PcVrStateMachine();
                m.Start(true, 0f);
                m.OnStreamingStarted(1f);
                m.OnHud(h, 2f);
                Assert.AreEqual(PcVrState.Lost, m.State, h.ToString());
            }
        }

        [Test]
        public void ConnectingMessage_DoesNotDemoteStreaming()
        {
            var m = new PcVrStateMachine();
            m.Start(true, 0f);
            m.OnStreamingStarted(1f);
            m.OnHud(PcVrHud.Connecting, 2f);
            Assert.AreEqual(PcVrState.Streaming, m.State);
        }

        [Test]
        public void Tick_DoesNothingOutsideSearching()
        {
            var m = new PcVrStateMachine();
            m.Start(true, 0f);
            m.OnStreamingStarted(1f);
            m.Tick(1000f);
            Assert.AreEqual(PcVrState.Streaming, m.State);
        }

        [Test]
        public void Stop_GoesOff_FromAnywhere_AndEventsAreIgnoredAfter()
        {
            var m = new PcVrStateMachine();
            m.Start(true, 0f);
            m.OnStreamingStarted(1f);
            m.Stop();
            Assert.AreEqual(PcVrState.Off, m.State);
            m.OnStreamingStarted(2f);
            m.OnHud(PcVrHud.Connecting, 2f);
            Assert.AreEqual(PcVrState.Off, m.State);
        }

        [Test]
        public void Changed_FiresOncePerRealChange()
        {
            var m = new PcVrStateMachine();
            int n = 0;
            m.Changed += _ => n++;
            m.Start(true, 0f);
            m.OnHud(PcVrHud.Searching, 1f);
            m.OnStreamingStarted(2f);
            m.OnStreamingStarted(3f);
            Assert.AreEqual(2, n);
        }

        [Test]
        public void EveryStateHasAStatusText()
        {
            foreach (PcVrState s in System.Enum.GetValues(typeof(PcVrState)))
                Assert.IsNotEmpty(PcVrStateMachine.StatusFor(s), s.ToString());
        }

        [TestCase("Searching for streamer...\nAlvr v20", PcVrHud.Searching)]
        [TestCase("Successful connection!\nPlease wait...", PcVrHud.Connecting)]
        [TestCase("The stream will begin soon\nPlease wait...", PcVrHud.Connecting)]
        [TestCase("Cannot connect to the streamer.\nNetwork error.", PcVrHud.NetworkError)]
        [TestCase("The streamer is restarting\nPlease wait...", PcVrHud.Restarting)]
        [TestCase("The streamer has disconnected.", PcVrHud.Disconnected)]
        [TestCase("Connection timeout.", PcVrHud.Timeout)]
        [TestCase("something else", PcVrHud.Other)]
        [TestCase("", PcVrHud.Other)]
        public void HudText_IsClassified(string text, PcVrHud expected)
        {
            Assert.AreEqual(expected, PcVrHudClassifier.Classify(text));
        }
    }
}
