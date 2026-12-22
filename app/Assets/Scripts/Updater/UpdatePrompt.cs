using System;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Stereo;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DiyVr.Updater
{
    /// <summary>
    /// The head-locked update prompt (world-space canvas 1.9 m ahead, in front of the 2.0 m panels).
    /// While it is showing, <see cref="IsOpen"/> is true and GamepadControls hands A/B to it instead of
    /// the lens tool / cube actions. A = install, B = later, one finger tap on the screen = install. See <see cref="Answerable"/> for who wins.
    /// </summary>
    public sealed class UpdatePrompt : MonoBehaviour
    {
        /// <summary>True while the prompt is on screen. Checked by GamepadControls so A/B are not used twice.</summary>
        public static bool IsOpen { get; private set; }

        private const float Distance = 1.9f;
        private const float Width = 1.3f;
        private const float Height = 0.45f;

        public event Action InstallPressed;
        public event Action LaterPressed;

        private GameObject _panel;
        private Text _label;
        private string _text = string.Empty;
        private string _shownText;
        private bool _shownWait;
        private bool _buttonsActive;
        private readonly PromptButtons _buttons = new PromptButtons();
        private readonly PromptTap _tap = new PromptTap();

        /// <summary>Shows the prompt. <paramref name="buttonsActive"/> false while downloading (status text only).</summary>
        public void Show(string text, bool buttonsActive)
        {
            _text = text;
            _buttonsActive = buttonsActive;
            IsOpen = true;
            _shownText = null; // shown again by the next Update
            if (_label != null) _label.text = _text;
        }

        public void Hide()
        {
            IsOpen = false;
            _buttons.Update(false, false, false, 0f);
            _tap.Reset();
            if (_panel != null) _panel.SetActive(false);
        }

        private void Update()
        {
            if (!IsOpen) return;
            EnsurePanel();
            if (_panel != null)
            {
                if (!_panel.activeSelf) _panel.SetActive(true);
            }
            var pad = Gamepad.current;
            // L1 + R1 held is the cinema chord: its A / B are not ours, even before the cinema has taken the controller.
            bool chord = pad != null && pad.leftShoulder.isPressed && pad.rightShoulder.isPressed;
            bool answerable = Answerable(_buttonsActive, chord);
            if (_label != null)
            {
                // Only on a change: setting it, and joining the two lines, every frame cost garbage and a text rebuild.
                bool wait = _buttonsActive && !answerable;
                if (!ReferenceEquals(_shownText, _text) || wait != _shownWait)
                {
                    _shownText = _text;
                    _shownWait = wait;
                    _label.text = wait ? _text + "\n" + WaitText : _text;
                }
            }

            PromptAnswer answer = _buttons.Update(answerable && pad != null,
                pad != null && pad.buttonSouth.isPressed, pad != null && pad.buttonEast.isPressed, Time.unscaledDeltaTime);
            if (answer == PromptAnswer.Install) { Fire(InstallPressed); return; }
            if (answer == PromptAnswer.Later) { Fire(LaterPressed); return; }

            var screen = Touchscreen.current;
            if (screen == null || !_buttonsActive || GestureArbiter.Shared.LensToolOpen) { _tap.Reset(); return; }
            int down = 0;
            bool began = false;
            for (int i = 0; i < screen.touches.Count; i++)
            {
                if (screen.touches[i].press.isPressed) down++;
                if (screen.touches[i].press.wasPressedThisFrame) began = true;
            }
            if (_tap.Update(began, down, Time.unscaledDeltaTime)) Fire(InstallPressed);
        }

        public const string WaitText = "(First close the menu or keyboard and look away from windows and buttons.)";

        /// <summary>
        /// The prompt is last in line: it takes A and B only when nothing else could want them (no feature holds the
        /// controller, no home menu, no accuracy check, gaze not on a button, cinema chord not held). It never takes the
        /// controller itself, so everything else keeps working until it is answered.
        /// </summary>
        public static bool Answerable(bool buttonsActive, bool chordHeld)
        {
            return buttonsActive && !chordHeld && !ControllerModal.IsOpen && !HomeMenu.IsOpen && !ActionClaim.Claimed
                   && !UiInput.GazeOnUi;
        }

        private static void Fire(Action a) { if (a != null) a(); }

        private void EnsurePanel()
        {
            if (_panel != null) return;
            var rig = FindFirstObjectByType<StereoRig>();
            if (rig == null) return;

            _panel = new GameObject("UpdatePromptPanel");
            _panel.transform.SetParent(rig.transform, false);
            _panel.transform.localPosition = new Vector3(0f, 0f, Distance);
            var canvas = _panel.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;
            var rt = _panel.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1000f, 1000f * Height / Width);
            rt.localScale = Vector3.one * (Width / 1000f);

            var bg = new GameObject("Background");
            bg.transform.SetParent(_panel.transform, false);
            bg.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f);
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one; bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

            var tx = new GameObject("Text");
            tx.transform.SetParent(_panel.transform, false);
            _label = tx.AddComponent<Text>();
            _label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _label.fontSize = 34;
            _label.color = Color.white;
            _label.alignment = TextAnchor.MiddleCenter;
            _label.horizontalOverflow = HorizontalWrapMode.Wrap;
            _label.verticalOverflow = VerticalWrapMode.Overflow;
            var txRt = tx.GetComponent<RectTransform>();
            txRt.anchorMin = Vector2.zero; txRt.anchorMax = Vector2.one;
            txRt.offsetMin = new Vector2(30f, 15f); txRt.offsetMax = new Vector2(-30f, -15f);
        }

        private void OnDestroy()
        {
            IsOpen = false;
            if (_panel != null) Destroy(_panel);
        }
    }
}
