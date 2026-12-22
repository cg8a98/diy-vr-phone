using System;

namespace DiyVr.Keyboard
{
    public enum VrKeyKind { Text, Backspace, Left, Right }

    /// <summary>One edit, for callers that type live into something else (see <c>onKey</c> of <see cref="VrKeyboard.Open"/>).</summary>
    public struct VrKeyPress
    {
        public VrKeyKind Kind;
        /// <summary>The inserted text (only for <see cref="VrKeyKind.Text"/>; a paste gives more than one character).</summary>
        public string Text;
    }

    public sealed class VrKeyboardOptions
    {
        /// <summary>Shows dots and a "show" key.</summary>
        public bool Password;
        /// <summary>
        /// The keys go to something that may already hold text (an app window): backspace and the arrows are reported to
        /// <c>onKey</c> even when the keyboard's own field has nothing left to change.
        /// </summary>
        public bool RemoteTarget;
        public VrKeyboardLayout Layout = VrKeyboardLayout.Text;
        /// <summary>0 = <see cref="TextBuffer.DefaultMaxLength"/>.</summary>
        public int MaxLength;
    }

    public enum ShiftState { Off, Once, Locked }

    /// <summary>What one opening of the keyboard holds and what each key does. Pure.</summary>
    public sealed class KeyboardSession
    {
        private const string NumericChars = "0123456789.-:";

        public readonly string Title;
        public readonly VrKeyboardOptions Options;
        public readonly TextBuffer Buffer;
        public ShiftState Shift { get; private set; }
        public KeyboardPage Page { get; private set; }
        public bool ShowPassword { get; private set; }
        /// <summary>True when the dots are showing instead of the text.</summary>
        public bool Masked { get { return Options.Password && !ShowPassword; } }

        private readonly Action<VrKeyPress> _onKey;

        public KeyboardSession(string title, string initialText, VrKeyboardOptions options, Action<VrKeyPress> onKey = null)
        {
            Title = title ?? string.Empty;
            Options = options ?? new VrKeyboardOptions();
            Buffer = new TextBuffer(initialText, Options.MaxLength);
            _onKey = onKey;
        }

        /// <summary>The character a key types now (shift or caps make letters capital).</summary>
        public string CharOf(KeyDef key)
        {
            if (key.Value == null) return string.Empty;
            return Shift == ShiftState.Off ? key.Value : key.Value.ToUpperInvariant();
        }

        /// <summary>
        /// Applies a key. Done, Cancel and Paste are not handled here (they need the outside world). Returns true when the
        /// keys themselves changed (page or shift), so they must be drawn again.
        /// </summary>
        public bool Press(KeyDef key)
        {
            switch (key.Type)
            {
                case KeyType.Char:
                    Type(CharOf(key));
                    if (Shift != ShiftState.Once) return false;
                    Shift = ShiftState.Off;
                    return true;
                case KeyType.Space: Type(" "); return false;
                case KeyType.Backspace: Backspace(); return false;
                case KeyType.Left: MoveLeft(); return false;
                case KeyType.Right: MoveRight(); return false;
                case KeyType.Clear:
                    while (Buffer.Right()) Emit(VrKeyKind.Right, null);
                    while (Buffer.Backspace()) Emit(VrKeyKind.Backspace, null);
                    return false;
                case KeyType.Shift: Shift = (ShiftState)(((int)Shift + 1) % 3); return true;
                case KeyType.Show: ShowPassword = !ShowPassword; return true;
                case KeyType.Symbols: Page = KeyboardPage.Symbols; return true;
                case KeyType.Accents: Page = KeyboardPage.Accents; return true;
                case KeyType.Letters: Page = KeyboardPage.Letters; return true;
                default: return false;
            }
        }

        /// <summary>Text from a key, the clipboard or a real keyboard. A numeric keyboard only takes number characters.</summary>
        public void Type(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (Options.Layout == VrKeyboardLayout.Numeric)
            {
                var keep = new System.Text.StringBuilder(s.Length);
                foreach (char c in s) if (NumericChars.IndexOf(c) >= 0) keep.Append(c);
                s = keep.ToString();
            }
            string added = Buffer.Insert(s);
            if (added.Length > 0) Emit(VrKeyKind.Text, added);
        }

        public void Backspace()
        {
            if (Buffer.Backspace() || Options.RemoteTarget) Emit(VrKeyKind.Backspace, null);
        }

        private void MoveLeft() { if (Buffer.Left() || Options.RemoteTarget) Emit(VrKeyKind.Left, null); }

        private void MoveRight() { if (Buffer.Right() || Options.RemoteTarget) Emit(VrKeyKind.Right, null); }

        private void Emit(VrKeyKind kind, string text)
        {
            if (_onKey == null) return;
            try { _onKey(new VrKeyPress { Kind = kind, Text = text }); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("Keyboard callback failed: " + e.GetType().Name); } // never the text
        }
    }
}
