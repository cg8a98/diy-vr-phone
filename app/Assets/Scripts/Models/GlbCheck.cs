using System;
using System.Text;

namespace DiyVr.Models
{
    /// <summary>
    /// A .glb may point at files elsewhere, also on the internet. A model must never make the phone contact anyone, so
    /// only files that carry everything inside are loaded. Pure.
    /// </summary>
    public static class GlbCheck
    {
        /// <summary>Null when the file is fine, else why not.</summary>
        public static string Problem(byte[] glb)
        {
            if (!ModelStore.IsGlb(glb) || glb.Length < 20) return "Not a .glb file.";
            long length = BitConverter.ToUInt32(glb, 12);
            if (BitConverter.ToUInt32(glb, 16) != 0x4E4F534Au || length > glb.Length - 20) return "The .glb file is cut short or damaged.";
            string json = Encoding.UTF8.GetString(glb, 20, (int)length);
            int i = 0;
            while (i < json.Length)
            {
                if (json[i] != '"') { i++; continue; }
                if (ReadString(json, ref i) != "uri") continue;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i >= json.Length || json[i] != ':') continue;
                i++;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i >= json.Length || json[i] != '"' || !ReadString(json, ref i).StartsWith("data:", StringComparison.Ordinal))
                    return "This .glb needs other files. Save it as one .glb.";
            }
            return null;
        }

        // Reads the JSON string that starts at json[i] and leaves i after it.
        private static string ReadString(string json, ref int i)
        {
            var sb = new StringBuilder();
            for (i++; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"') { i++; break; }
                if (c == '\\' && i + 1 < json.Length)
                {
                    c = json[++i];
                    int code;
                    if (c == 'u' && i + 4 < json.Length &&
                        int.TryParse(json.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                    {
                        c = (char)code;
                        i += 4;
                    }
                }
                if (sb.Length < 16) sb.Append(c); // only "uri" and "data:" matter
            }
            return sb.ToString();
        }
    }
}
