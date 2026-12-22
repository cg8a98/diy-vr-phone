namespace DiyVr.Eyes.App
{
    public enum EyeRun { Off, Running, PausedHeat, PausedPc }

    /// <summary>
    /// When eye tracking may use power. PC game mode: paused (the streamed game takes no eye input and needs the phone
    /// for the video). Heat step 2 and up, a film playing or a PC game
    /// on the big screen: 30 pictures a second. Last heat step: paused.
    /// </summary>
    public static class EyePolicy
    {
        public const float SlowRate = 30f;
        public const int SlowFromHeatStep = 2, OffFromHeatStep = 4;

        public static EyeRun Decide(bool on, int heatStep, bool pcMode, bool filmPlaying, out float maxRate)
        {
            maxRate = heatStep >= SlowFromHeatStep || filmPlaying ? SlowRate : 0;
            if (!on) return EyeRun.Off;
            if (pcMode) return EyeRun.PausedPc;
            return heatStep >= OffFromHeatStep ? EyeRun.PausedHeat : EyeRun.Running;
        }
    }
}
