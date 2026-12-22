using System;
using UnityEngine;

namespace DiyVr.Keyboard
{
    /// <summary>
    /// The keyboard in the headset, for any feature. Only one is open at a time. What is typed is handed to the caller and
    /// never logged or saved.
    /// <code>
    /// VrKeyboard.Open("Server address", "", new VrKeyboardOptions { Layout = VrKeyboardLayout.Address },
    ///     text => Connect(text), () => ShowPanelAgain());
    /// </code>
    /// </summary>
    public static class VrKeyboard
    {
        private static VrKeyboardController _controller;

        public static bool IsOpen { get { return _controller != null && _controller.Session != null; } }

        /// <summary>The object that draws the keyboard, or null before the first use (tests).</summary>
        public static VrKeyboardController Controller { get { return _controller; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _controller = null; }

        /// <summary>
        /// Opens the keyboard. An already open one is cancelled first (its <c>onCancel</c> runs). <paramref name="onDone"/>
        /// gets the final text; <paramref name="onKey"/>, if given, hears every edit as it happens.
        /// </summary>
        public static void Open(string title, string initialText, VrKeyboardOptions options, Action<string> onDone,
            Action onCancel = null, Action<VrKeyPress> onKey = null)
        {
            if (_controller == null)
            {
                var go = new GameObject("VrKeyboard");
                if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
                _controller = go.AddComponent<VrKeyboardController>();
            }
            _controller.Open(new KeyboardSession(title, initialText, options, onKey), onDone, onCancel);
        }

        /// <summary>Closes the keyboard as if Cancel was pressed. Does nothing when it is not open.</summary>
        public static void Close()
        {
            if (_controller != null) _controller.Cancel();
        }
    }
}
