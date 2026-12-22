using System;
using System.Collections.Generic;

namespace DiyVr.Eyes.Cameras
{
    /// <summary>What can tell one camera from another.</summary>
    public struct CameraIdentity
    {
        public string Name;    // /dev/bus/usb/001/005, changes at every replug
        public string Model;   // vendor:product
        public string Port;    // "1-1.2", often not readable on Android
        public string Serial;  // often empty or the same for both
    }

    /// <summary>
    /// Which camera is the left eye. The best key both cameras differ in is used: USB port, then serial number, then
    /// model. Without any, the order in which the phone numbered them is used (lower number = left), which can change
    /// after replugging; <see cref="Swap"/> fixes that.
    /// </summary>
    [Serializable]
    public sealed class SideMemory
    {
        public string leftKey = "", rightKey = "";
        public bool swapped;

        public static string[] Keys(CameraIdentity c) => new[]
        {
            string.IsNullOrEmpty(c.Port) ? "" : "port:" + c.Port,
            string.IsNullOrEmpty(c.Serial) ? "" : "serial:" + c.Serial,
            string.IsNullOrEmpty(c.Model) ? "" : "model:" + c.Model,
        };

        /// <summary>The side of each camera (at most two, in the given order).</summary>
        public EyeSide[] Assign(IList<CameraIdentity> cameras)
        {
            if (cameras.Count == 0) return new EyeSide[0];
            if (cameras.Count == 1) return new[] { Remembered(cameras[0]) ?? EyeSide.Left };

            EyeSide? a = Remembered(cameras[0]), b = Remembered(cameras[1]);
            EyeSide first;
            if (a.HasValue && a != b) first = a.Value;
            else if (b.HasValue && a != b) first = Other(b.Value);
            else
            {
                bool inOrder = string.CompareOrdinal(cameras[0].Name, cameras[1].Name) <= 0;
                first = inOrder != swapped ? EyeSide.Left : EyeSide.Right;
            }
            return new[] { first, Other(first) };
        }

        /// <summary>Exchange left and right and remember it, for the cameras that are plugged in now.</summary>
        public void Swap(IList<CameraIdentity> cameras)
        {
            var sides = Assign(cameras);
            swapped = !swapped;
            leftKey = rightKey = "";
            if (cameras.Count == 0) return;
            // Which kind of key tells them apart? With one camera, the most exact one it has.
            var first = Keys(cameras[0]);
            var second = cameras.Count > 1 ? Keys(cameras[1]) : null;
            for (int k = 0; k < first.Length; k++)
            {
                if (first[k] == "" || (second != null && (second[k] == "" || second[k] == first[k]))) continue;
                if (sides[0] == EyeSide.Left) { rightKey = first[k]; leftKey = second != null ? second[k] : ""; }
                else { leftKey = first[k]; rightKey = second != null ? second[k] : ""; }
                return;
            }
        }

        EyeSide? Remembered(CameraIdentity c)
        {
            foreach (var key in Keys(c))
            {
                if (key == "") continue;
                if (key == leftKey) return EyeSide.Left;
                if (key == rightKey) return EyeSide.Right;
            }
            return null;
        }

        static EyeSide Other(EyeSide s) => s == EyeSide.Left ? EyeSide.Right : EyeSide.Left;
    }
}
