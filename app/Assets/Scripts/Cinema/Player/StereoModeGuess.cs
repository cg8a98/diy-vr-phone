using System;
using System.Collections.Generic;

namespace DiyVr.Movies
{
    /// <summary>Guesses the 3D packing from a file name or title ("Movie.2012.HSBS.mkv" gives half side by side).</summary>
    public static class StereoModeGuess
    {
        /// <summary>
        /// Reads the name in words (split at anything that is not a letter or digit) and looks for the usual tags:
        /// SBS, HSBS, FSBS, OU, HOU, TAB, HTAB, TB, HTB, "half sbs", "top bottom", "over under".
        /// A bare "3D" with no layout is taken as half side by side, the most common 3D release format.
        /// No tag means 2D. Only a guess: the viewer can always change it.
        /// </summary>
        public static StereoMode FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return StereoMode.Mono2D;
            var words = new List<string>();
            var current = new System.Text.StringBuilder();
            foreach (char ch in name)
            {
                if (char.IsLetterOrDigit(ch)) current.Append(char.ToLowerInvariant(ch));
                else Flush(current, words);
            }
            Flush(current, words);

            bool sawThreeD = false;
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i];
                bool half = i > 0 && (words[i - 1] == "half" || words[i - 1] == "h");
                bool full = i > 0 && (words[i - 1] == "full" || words[i - 1] == "f");
                switch (w)
                {
                    case "hsbs": case "halfsbs": case "sbsh": return StereoMode.SideBySideHalf;
                    case "fsbs": case "fullsbs": return StereoMode.SideBySide;
                    case "sbs": case "sidebyside":
                        return half ? StereoMode.SideBySideHalf : StereoMode.SideBySide; // full vs half settled by Refine once the frame size is known
                    case "hou": case "htab": case "htb": case "halfou": case "halftab": case "halftb": return StereoMode.TopBottomHalf;
                    case "fou": case "fulltab": case "fullou": case "ftab": return StereoMode.TopBottom;
                    case "ou": case "tab": case "tb": case "overunder": case "topbottom":
                        return half ? StereoMode.TopBottomHalf : StereoMode.TopBottom;
                    case "half": case "h":
                        // "half" "side" "by" "side" / "half" "top" "bottom" / "half" "over" "under"
                        if (i + 3 < words.Count && words[i + 1] == "side" && words[i + 2] == "by") return StereoMode.SideBySideHalf;
                        if (i + 2 < words.Count && ((words[i + 1] == "top" && words[i + 2] == "bottom") || (words[i + 1] == "over" && words[i + 2] == "under")))
                            return StereoMode.TopBottomHalf;
                        break;
                    case "3d": sawThreeD = true; break;
                }
                if (w == "side" && i + 2 < words.Count && words[i + 1] == "by" && words[i + 2] == "side")
                    return half ? StereoMode.SideBySideHalf : StereoMode.SideBySide;
                if ((w == "top" && i + 1 < words.Count && words[i + 1] == "bottom") || (w == "over" && i + 1 < words.Count && words[i + 1] == "under"))
                    return half ? StereoMode.TopBottomHalf : StereoMode.TopBottom;
            }
            return sawThreeD ? StereoMode.SideBySideHalf : StereoMode.Mono2D;
        }

        /// <summary>
        /// Once the real frame size is known, picks full or half to match its shape: a side-by-side frame at least
        /// 2.9 times wider than tall holds two full pictures, a narrower one holds squeezed halves; a top-and-bottom
        /// frame taller than wide holds two full pictures. 2D stays 2D.
        /// </summary>
        public static StereoMode Refine(StereoMode mode, int frameWidth, int frameHeight)
        {
            if (frameWidth <= 0 || frameHeight <= 0) return mode;
            float aspect = (float)frameWidth / frameHeight;
            switch (mode)
            {
                case StereoMode.SideBySide:
                case StereoMode.SideBySideHalf:
                    return aspect >= 2.9f ? StereoMode.SideBySide : StereoMode.SideBySideHalf;
                case StereoMode.TopBottom:
                case StereoMode.TopBottomHalf:
                    return aspect <= 1.2f ? StereoMode.TopBottom : StereoMode.TopBottomHalf;
                default:
                    return mode;
            }
        }

        private static void Flush(System.Text.StringBuilder sb, List<string> words)
        {
            if (sb.Length == 0) return;
            words.Add(sb.ToString());
            sb.Length = 0;
        }
    }
}
