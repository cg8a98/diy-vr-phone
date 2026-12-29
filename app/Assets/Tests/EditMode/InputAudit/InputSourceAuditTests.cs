using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.InputAudit
{
    /// <summary>
    /// "One press, one action." Every script that reads the controller or a pinch must be on the lists below, with the
    /// text that shows how it stays out of other features' way. A new reader fails here until somebody has thought about
    /// the keyboard, app windows, the home menu, the update prompt, align mode and the cinema chord.
    /// </summary>
    public class InputSourceAuditTests
    {
        private struct Reader
        {
            public string Check; // must appear in the file
            public string Why;
            public Reader(string check, string why) { Check = check; Why = why; }
        }

        private static readonly Dictionary<string, Reader> Controller = new Dictionary<string, Reader>
        {
            { "App/GamepadControls.cs", new Reader("MaskOwned(", "main map: hidden while owned, A/B also for prompt, menu, UI; latched until let go") },
            { "Ui/UiInput.cs", new Reader("ControllerModal.IsOpen", "A and sticks on panels only while nobody owns the controller") },
            { "Home/HomeMenuController.cs", new Reader("ControllerModal.IsOpen", "B closes the menu only while nobody owns the controller") },
            { "Keyboard/VrKeyboardController.cs", new Reader("ControllerModal.Take", "owner: reads only while open, hands back when buttons are up") },
            { "Cinema/CinemaController.cs", new Reader("AcceptsChord", "L1+R1 chord, acts only as the sole owner") },
            { "AppWindows/WindowManager.cs", new Reader("ControllerModal.IsOwnedByOther", "nothing while another feature owns") },
            { "AppWindows/AppWindowTrial.cs", new Reader("ControllerModal.IsOwnedByOther", "nothing while another feature owns") },
            { "Room/Align/ScanAlignController.cs", new Reader("ControllerModal.IsOwnedByOther", "align mode owns; D-pad UP hold ignored while others own") },
            { "Room/RoomFrame/RoomFrameController.cs", new Reader("ControllerModal.IsOpen", "D-pad left/right only while nobody owns") },
            { "Room/ScanLoad/ScanLoadController.cs", new Reader("ControllerModal.BlocksHomeMenu", "START (normally off) not while START means something else") },
            { "Room/Accuracy/AccuracyController.cs", new Reader("ControllerModal.IsOpen", "A/B not while owned or the menu is open; claims A/B") },
            { "Experiments/PlaceObjects/PlaceObjectsController.cs", new Reader("ControllerModal.IsOpen", "D-pad DOWN only while nobody owns") },
            { "Experiments/FiveButton/FiveButtonTest.cs", new Reader("ControllerModal.IsOpen", "left stick click only while nobody owns") },
            { "PcVr/PcVrExit.cs", new Reader("ActionClaim.Claim(", "leave panel: claims A while open; A and START not while others have them") },
            { "PcVr/PcVrHost.cs", new Reader("!HomeMenu.IsOpen", "reads START only so the menu is not toggled twice") },
            { "BigScreen/BigScreenController.cs", new Reader("ControllerModal.IsOwnedByOther", "game mode owns everything; pointer mode owns only on the screen") },
            { "Updater/UpdatePrompt.cs", new Reader("Answerable(", "A/B only when nothing else could want them") },
            { "Power/PowerController.cs", new Reader("WakeGate", "holds the controller while dimmed, so the waking press does nothing else") },
            { "Eyes/App/EyeService.cs", new Reader("ControllerModal.Take", "dot screen only: owns the controller, B cancels") },
            { "Models/ModelViewer.cs", new Reader("ControllerModal.IsOwnedByOther", "A only held on its Move button; takes the sticks while moving") },
        };

        private static readonly Dictionary<string, Reader> Pinch = new Dictionary<string, Reader>
        {
            { "Ui/PinchFeed.cs", new Reader("PinchDetector", "shared feed, no actions") },
            { "Ui/UiInput.cs", new Reader("element", "acts only on the UI element the gaze is on") },
            { "Home/HomeMenuController.cs", new Reader("ControllerModal.IsOpen", "hold to open; a pinch used elsewhere is spent") },
            { "Keyboard/VrKeyboardController.cs", new Reader("IndexOf(", "acts only on the key the gaze is on") },
            { "AppWindows/WindowManager.cs", new Reader("VrKeyboard.IsOpen", "only on the window the gaze is on, not under keyboard or menu") },
            { "AppWindows/AppWindowTrial.cs", new Reader("HomeMenu.IsOpen", "tap only on the window, not under keyboard or menu") },
            { "Room/Accuracy/AccuracyController.cs", new Reader("ShortPinch", "short pinch only; not while owned, menu or UI") },
            { "Experiments/PlaceObjects/PlaceObjectsController.cs", new Reader("ShortPinch", "short pinch only; not while owned, menu, accuracy or UI") },
            { "Experiments/FiveButton/FiveButtonTest.cs", new Reader("PinchScorer", "not while owned or menu; a held miss is the menu's") },
            { "Models/ModelViewer.cs", new Reader("Part.Move.Gaze", "held on its Move button only, not while the menu is open") },
        };

        private static List<KeyValuePair<string, string>> Sources()
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Select(f => new KeyValuePair<string, string>(
                    f.Substring(root.Length + 1).Replace('\\', '/'), File.ReadAllText(f)))
                .ToList();
            Assert.Greater(files.Count, 50, "the scripts were not found");
            return files;
        }

        private static void Check(Dictionary<string, Reader> list, params string[] markers)
        {
            var found = new HashSet<string>();
            foreach (var file in Sources())
            {
                if (!markers.Any(m => file.Value.Contains(m))) continue;
                Reader reader;
                Assert.IsTrue(list.TryGetValue(file.Key, out reader),
                    file.Key + " reads input but is not on the reviewed list in InputSourceAuditTests. Make it ignore presses " +
                    "that belong to others (ControllerModal, HomeMenu.IsOpen, ActionClaim, ShortPinch), then add it with a reason.");
                StringAssert.Contains(reader.Check, file.Value, file.Key + " lost its check (" + reader.Why + ")");
                found.Add(file.Key);
            }
            CollectionAssert.AreEquivalent(list.Keys, found, "the reviewed list names files that no longer read input");
        }

        [Test]
        public void EveryControllerReader_IsReviewed()
        {
            Check(Controller, "Gamepad.current", "Gamepad.all");
        }

        [Test]
        public void EveryPinchReader_IsReviewed()
        {
            Check(Pinch, "PinchHeld;", "input.PinchHeld", "new PinchDetector", "new PinchFeed");
        }
    }
}
