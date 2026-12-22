using System.Text;

namespace DiyVr.Keyboard
{
    /// <summary>
    /// One line of text with a cursor. Pure. A surrogate pair (an emoji, say) counts as one character: the cursor never
    /// lands inside it, backspace removes both halves and the maximum length counts it once. What is typed is kept in memory
    /// only: nothing here logs or saves it.
    /// </summary>
    public sealed class TextBuffer
    {
        public const int DefaultMaxLength = 500;
        public const char CursorChar = '|';
        public const char PasswordChar = '\u2022';

        private readonly StringBuilder _text = new StringBuilder();

        /// <summary>Index into <see cref="Text"/> (UTF-16), always on a character boundary.</summary>
        public int Cursor { get; private set; }
        public int MaxLength { get; private set; }
        /// <summary>Characters as a person counts them.</summary>
        public int Length { get; private set; }
        public string Text { get { return _text.ToString(); } }

        public TextBuffer(string initial = null, int maxLength = 0)
        {
            MaxLength = maxLength > 0 ? maxLength : DefaultMaxLength;
            Insert(initial);
        }

        /// <summary>
        /// Puts the usable characters of <paramref name="s"/> in at the cursor, as far as the maximum length allows. Control
        /// characters (new lines, tabs) and unpaired surrogates are dropped. Returns what was actually inserted.
        /// </summary>
        public string Insert(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var add = new StringBuilder(s.Length);
            int count = 0;
            for (int i = 0; i < s.Length && Length + count < MaxLength; i++)
            {
                char c = s[i];
                if (char.IsControl(c)) continue;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= s.Length || !char.IsLowSurrogate(s[i + 1])) continue;
                    add.Append(c).Append(s[++i]);
                }
                else if (char.IsLowSurrogate(c)) continue;
                else add.Append(c);
                count++;
            }
            if (count == 0) return string.Empty;
            string done = add.ToString();
            _text.Insert(Cursor, done);
            Cursor += done.Length;
            Length += count;
            return done;
        }

        /// <summary>Removes the character left of the cursor. False at the start.</summary>
        public bool Backspace()
        {
            if (Cursor == 0) return false;
            int w = WidthBefore(Cursor);
            _text.Remove(Cursor - w, w);
            Cursor -= w;
            Length--;
            return true;
        }

        public bool Left()
        {
            if (Cursor == 0) return false;
            Cursor -= WidthBefore(Cursor);
            return true;
        }

        public bool Right()
        {
            if (Cursor >= _text.Length) return false;
            Cursor += char.IsHighSurrogate(_text[Cursor]) && Cursor + 1 < _text.Length ? 2 : 1;
            return true;
        }

        public void Clear()
        {
            _text.Length = 0;
            Cursor = 0;
            Length = 0;
        }

        private int WidthBefore(int index)
        {
            return index >= 2 && char.IsLowSurrogate(_text[index - 1]) && char.IsHighSurrogate(_text[index - 2]) ? 2 : 1;
        }

        /// <summary>
        /// What the text field shows: the text (dots when <paramref name="masked"/>) with the cursor mark, cut to
        /// <paramref name="maxChars"/> characters around the cursor when it does not fit.
        /// </summary>
        public string Display(bool masked, int maxChars)
        {
            // One UTF-16 pair or char per entry, so cutting never splits a character.
            var cells = new System.Collections.Generic.List<string>(Length + 1);
            int cursorCell = 0;
            for (int i = 0; i < _text.Length;)
            {
                if (i == Cursor) cursorCell = cells.Count;
                int w = char.IsHighSurrogate(_text[i]) && i + 1 < _text.Length ? 2 : 1;
                cells.Add(masked ? PasswordChar.ToString() : _text.ToString(i, w));
                i += w;
            }
            if (Cursor == _text.Length) cursorCell = cells.Count;
            cells.Insert(cursorCell, CursorChar.ToString());

            if (maxChars < 2) maxChars = 2;
            int start = 0, count = cells.Count;
            if (count > maxChars)
            {
                start = cursorCell - maxChars * 2 / 3;
                if (start > count - maxChars) start = count - maxChars;
                if (start < 0) start = 0;
                count = maxChars;
            }
            var sb = new StringBuilder();
            for (int i = start; i < start + count; i++) sb.Append(cells[i]);
            return sb.ToString();
        }
    }
}
