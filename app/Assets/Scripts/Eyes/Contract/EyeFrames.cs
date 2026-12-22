namespace DiyVr.Eyes
{
    public enum EyeSide { Left = 0, Right = 1 }

    /// <summary>One grey picture of one eye. The buffer is reused: read it before asking for the next one.</summary>
    public struct EyeFrame
    {
        public byte[] Gray;      // Height rows of Stride bytes, top row first, 0 = black
        public int Width, Height, Stride;
        public double Time;      // seconds, same clock for both eyes, when the picture was taken (best estimate)
        public long Number;      // goes up by one for each new picture
    }

    /// <summary>
    /// Where eye pictures come from: the USB infrared cameras, or drawn test eyes. Pictures stay in memory only: never
    /// saved, logged or sent anywhere.
    /// </summary>
    public interface IEyeFrameSource
    {
        void Start();
        void Stop();
        bool Running { get; }

        /// <summary>One readable line for the owner, e.g. "No eye cameras found".</summary>
        string Status { get; }

        /// <summary>True when there is a picture newer than <paramref name="lastNumber"/>. Call from the main thread.</summary>
        bool TryGetLatest(EyeSide side, long lastNumber, ref EyeFrame frame);
    }
}
