using System.Collections.Generic;
using DiyVr.PcVr;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.PcVr
{
    public class PcVrGameModeTests
    {
        private sealed class Fake : IGameModeSwitch
        {
            public Fake(string name, bool on) { Name = name; IsOn = on; }
            public string Name { get; private set; }
            public bool IsOn { get; private set; }
            public int Sets;
            public void SetOn(bool on) { IsOn = on; Sets++; }
        }

        [Test]
        public void Enter_SwitchesEverythingOff_ExitRestoresExactly()
        {
            var cam = new Fake("camera", true);
            var hands = new Fake("hands", false); // was already off
            var planes = new Fake("planes", true);
            var mode = new PcVrGameMode(new IGameModeSwitch[] { cam, hands, planes });
            mode.Enter();
            Assert.IsFalse(cam.IsOn);
            Assert.IsFalse(hands.IsOn);
            Assert.IsFalse(planes.IsOn);
            Assert.AreEqual(0, hands.Sets, "a feature that was already off is left alone");
            mode.Exit();
            Assert.IsTrue(cam.IsOn);
            Assert.IsFalse(hands.IsOn, "a feature that was off before stays off");
            Assert.IsTrue(planes.IsOn);
        }

        [Test]
        public void EnterTwice_DoesNotForgetTheOriginalState()
        {
            var cam = new Fake("camera", true);
            var mode = new PcVrGameMode(new IGameModeSwitch[] { cam });
            mode.Enter();
            mode.Enter();
            mode.Exit();
            Assert.IsTrue(cam.IsOn);
        }

        [Test]
        public void ExitWithoutEnter_ChangesNothing()
        {
            var cam = new Fake("camera", false);
            new PcVrGameMode(new IGameModeSwitch[] { cam }).Exit();
            Assert.AreEqual(0, cam.Sets);
        }

        [Test]
        public void BehaviourSwitch_TogglesTheComponent_AndSurvivesAMissingOne()
        {
            var go = new GameObject("pcvr-test");
            try
            {
                var light = go.AddComponent<Light>();
                var present = new BehaviourSwitch<Light>("light", () => light);
                var missing = new BehaviourSwitch<Light>("none", () => null);
                var mode = new PcVrGameMode(new IGameModeSwitch[] { present, missing });
                mode.Enter();
                Assert.IsFalse(light.enabled);
                mode.Exit();
                Assert.IsTrue(light.enabled);
                Assert.IsFalse(missing.IsOn);
                Assert.DoesNotThrow(() => missing.SetOn(true));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void BehaviourSwitch_FeatureThatWasOff_StaysOff()
        {
            var go = new GameObject("pcvr-test2");
            try
            {
                var light = go.AddComponent<Light>();
                light.enabled = false;
                var mode = new PcVrGameMode(new List<IGameModeSwitch> { new BehaviourSwitch<Light>("light", () => light) });
                mode.Enter();
                mode.Exit();
                Assert.IsFalse(light.enabled);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
