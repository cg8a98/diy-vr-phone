using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>The phone side of the trial (Shizuku, the shell service, the picture). A fake one is used in tests.</summary>
    public interface IAppWindowHost
    {
        string ShizukuState();
        void RequestPermission();
        void BindService();
        void UnbindService();
        /// <summary>none, binding, connected or lost.</summary>
        string ServiceState();
        /// <summary>Starts the picture surface on the render thread.</summary>
        void StartRender();
        void UpdateRender();
        void StopRender();
        bool GlReady { get; }
        string GlError { get; }
        int FramesDrawn { get; }
        Texture Picture { get; }
        void BeginCreateDisplay(int w, int h, int dpi);
        void BeginStartApp(string packagesCsv);
        void BeginTouch(int action, float x, float y);
        void BeginKey(int keyCode);
        void ReleaseDisplay();
        /// <summary>The next step report from the shell side, or an empty string.</summary>
        string PollResult();
        string ServiceInfo();
    }
}
