using DiyVr.AppWindows;
using UnityEngine;

namespace DiyVr.BigScreen
{
    /// <summary>What the big screen needs from the phone, so tests can use a fake.</summary>
    public interface IBigScreenBackend
    {
        void RequestPermission();
        void BindService();
        /// <summary>Answers to calls made from now on start with this number: "session|op|wire".</summary>
        void SetSession(int session);
        string ServiceState();
        string PollResult();
        IWindowPicture CreatePicture();
        void Open(IWindowPicture picture);
        void StartApp(string package);
        void Touch(int action, float x, float y);
        void Back();
        void PadOpen();
        void Pad(PadState state);
        void PadClose();
        void Probe();
        void Close();
        string ListApps();
    }

    /// <summary>The phone side, com.diyvr.appwindows.BigScreenHost. Sending the controller state makes no garbage.</summary>
    public sealed class AndroidBigScreenBackend : IBigScreenBackend
    {
        private readonly AndroidWindowBackend _apps = new AndroidWindowBackend();
        public string ListApps() { return _apps.ListApps(); }
        public void RequestPermission() { _apps.RequestPermission(); }
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _host;
        private System.IntPtr _pad;
        private readonly jvalue[] _args = new jvalue[8];

        private AndroidJavaObject Host
        {
            get
            {
                if (_host == null)
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                        _host = new AndroidJavaObject("com.diyvr.appwindows.BigScreenHost", player.GetStatic<AndroidJavaObject>("currentActivity"));
                    _pad = AndroidJNIHelper.GetMethodID(_host.GetRawClass(), "pad", "(IIIIIIII)V", false);
                }
                return _host;
            }
        }

        private void Call(string method, params object[] args)
        {
            try { Host.Call(method, args); }
            catch (System.Exception e) { Debug.LogWarning("Big screen " + method + ": " + e.Message); }
        }

        private string Text(string method, string fallback)
        {
            try { return Host.Call<string>(method); }
            catch (System.Exception) { return fallback; }
        }

        public void BindService() { Call("bindService"); }
        public void SetSession(int session) { Call("setSession", session); }
        public string ServiceState() { return Text("serviceState", "lost"); }
        public string PollResult() { return Text("pollResult", string.Empty); }
        public IWindowPicture CreatePicture() { return AndroidWindowBackend.CreatePicture(BigScreenGeometry.PixelWidth, BigScreenGeometry.PixelHeight); }
        public void Open(IWindowPicture picture) { Call("open", AndroidWindowBackend.JavaSurface(picture)); }
        public void StartApp(string package) { Call("startApp", package); }
        public void Touch(int action, float x, float y) { Call("touch", action, x, y); }
        public void Back() { Call("back"); }
        public void PadOpen() { Call("padOpen"); }
        public void PadClose() { Call("padClose"); }
        public void Probe() { Call("probe"); }
        public void Close() { Call("close"); }

        public void Pad(PadState s)
        {
            if (_host == null) return;
            _args[0].i = s.Buttons; _args[1].i = s.Hat; _args[2].i = s.Lx; _args[3].i = s.Ly;
            _args[4].i = s.Rx; _args[5].i = s.Ry; _args[6].i = s.Lt; _args[7].i = s.Rt;
            AndroidJNI.CallVoidMethod(_host.GetRawObject(), _pad, _args);
        }
#else
        public void BindService() { }
        public void SetSession(int session) { }
        public string ServiceState() { return "none"; }
        public string PollResult() { return string.Empty; }
        public IWindowPicture CreatePicture() { return null; }
        public void Open(IWindowPicture picture) { }
        public void StartApp(string package) { }
        public void Touch(int action, float x, float y) { }
        public void Back() { }
        public void PadOpen() { }
        public void Pad(PadState state) { }
        public void PadClose() { }
        public void Probe() { }
        public void Close() { }
#endif
    }
}
