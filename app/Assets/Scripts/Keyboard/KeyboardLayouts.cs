using System.Collections.Generic;

namespace DiyVr.Keyboard
{
    /// <summary>Which keyboard a caller wants.</summary>
    public enum VrKeyboardLayout { Text, Numeric, Address }

    public enum KeyboardPage { Letters, Symbols, Accents }

    public enum KeyType { Char, Shift, Backspace, Space, Left, Right, Clear, Paste, Show, Done, Cancel, Symbols, Accents, Letters }

    /// <summary>One key of a layout. <see cref="Units"/> is its width in key pitches.</summary>
    public struct KeyDef
    {
        public KeyType Type;
        public string Value;   // the character of a Char key
        public float Units;

        public KeyDef(KeyType type, float units = 1f, string value = null) { Type = type; Units = units; Value = value; }

        /// <summary>Keys that act again and again while held.</summary>
        public bool Repeats { get { return Type == KeyType.Backspace || Type == KeyType.Left || Type == KeyType.Right; } }
    }

    /// <summary>
    /// The key rows, top to bottom. Row 0 is the row of the text field: it only holds the keys right of the field (show,
    /// clear). Pure.
    /// </summary>
    public static class KeyboardLayouts
    {
        public const float WidthUnits = 11f;

        public static List<KeyDef[]> Rows(VrKeyboardLayout layout, KeyboardPage page, bool password)
        {
            var rows = new List<KeyDef[]>();
            rows.Add(password
                ? new[] { new KeyDef(KeyType.Show, 1.25f), new KeyDef(KeyType.Clear, 1.25f) }
                : new[] { new KeyDef(KeyType.Clear, 1.25f) });

            if (layout == VrKeyboardLayout.Numeric) { Numeric(rows); return rows; }

            var digits = Chars("1234567890");
            digits.Add(new KeyDef(KeyType.Backspace));
            rows.Add(digits.ToArray());

            bool address = layout == VrKeyboardLayout.Address;
            if (page == KeyboardPage.Letters)
            {
                rows.Add(Chars("qwertyuiop" + (address ? ":" : "@")).ToArray());
                rows.Add(Chars("asdfghjkl\u00f1-").ToArray()); // ñ
                var last = Chars("zxcvbnm" + (address ? "_./" : ",.'"));
                last.Insert(0, new KeyDef(KeyType.Shift));
                rows.Add(last.ToArray());
            }
            else if (page == KeyboardPage.Symbols)
            {
                rows.Add(Chars("!@#$%^&*()=").ToArray());
                rows.Add(Chars("-_+[]{}\\|;:").ToArray());
                rows.Add(Chars("'\"<>?/,.`~\u20ac").ToArray()); // €
            }
            else
            {
                rows.Add(Chars("\u00e1\u00e9\u00ed\u00f3\u00fa\u00fc\u00f6\u00e4\u00f1\u00df\u00e7").ToArray()); // á é í ó ú ü ö ä ñ ß ç
                rows.Add(Chars("\u00bf\u00a1\u00ab\u00bb\u00b0\u00a7\u00a3\u20ac\u2026\u00b7\u2013").ToArray()); // ¿ ¡ « » ° § £ € … · –
                var last = Chars("\u00e0\u00e8\u00ec\u00f2\u00f9\u00e2\u00ea\u00ee\u00f4\u00fb"); // à è ì ò ù â ê î ô û
                last.Insert(0, new KeyDef(KeyType.Shift));
                rows.Add(last.ToArray());
            }

            rows.Add(new[]
            {
                new KeyDef(KeyType.Cancel, 1.5f),
                page == KeyboardPage.Symbols ? new KeyDef(KeyType.Letters) : new KeyDef(KeyType.Symbols),
                page == KeyboardPage.Accents ? new KeyDef(KeyType.Letters) : new KeyDef(KeyType.Accents),
                new KeyDef(KeyType.Left),
                new KeyDef(KeyType.Space, 2.5f),
                new KeyDef(KeyType.Right),
                new KeyDef(KeyType.Paste, 1.25f),
                new KeyDef(KeyType.Done, 1.75f),
            });
            return rows;
        }

        private static void Numeric(List<KeyDef[]> rows)
        {
            const float u = 1.5f;
            KeyType[] side = { KeyType.Backspace, KeyType.Left, KeyType.Right };
            string[] digits = { "123", "456", "789" };
            for (int r = 0; r < 3; r++)
            {
                var row = new List<KeyDef>();
                foreach (char c in digits[r]) row.Add(new KeyDef(KeyType.Char, u, c.ToString()));
                row.Add(new KeyDef(side[r], u));
                rows.Add(row.ToArray());
            }
            var last = new List<KeyDef>();
            foreach (char c in ".0-:") last.Add(new KeyDef(KeyType.Char, u, c.ToString()));
            rows.Add(last.ToArray());
            rows.Add(new[] { new KeyDef(KeyType.Cancel, 2f), new KeyDef(KeyType.Paste, 2f), new KeyDef(KeyType.Done, 2f) });
        }

        private static List<KeyDef> Chars(string s)
        {
            var list = new List<KeyDef>(s.Length + 1);
            foreach (char c in s) list.Add(new KeyDef(KeyType.Char, 1f, c.ToString()));
            return list;
        }
    }
}
