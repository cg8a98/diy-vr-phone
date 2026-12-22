using System;
using DiyVr.Movies;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>One window's picture on Unity's side.</summary>
    public interface IWindowPicture
    {
        Texture Picture { get; }
        bool Ready { get; }
        string Error { get; }
        int Frames { get; }
        void Update();
        void Release();
    }

    /// <summary>The phone side of the windows (Shizuku, the shell service, the app list). A fake one is used in tests.</summary>
    public interface IWindowBackend
    {
        string ShizukuState();
        void RequestPermission();
        void BindService();
        void UnbindService();
        /// <summary>none, binding, connected or lost.</summary>
        string ServiceState();
        /// <summary>The next answer "window|op|text", or an empty string.</summary>
        string PollResult();
        IWindowPicture CreatePicture();
        void Open(int id, IWindowPicture picture);
        void StartApp(int id, string package);
        void Touch(int id, int action, float x, float y);
        void Key(int id, int keyCode);
        void Text(int id, string text);
        void Close(int id);
        void Probe(int id);
        /// <summary>One "package TAB label" line per launchable app. Never log it.</summary>
        string ListApps();
        /// <summary>Square icon, or null.</summary>
        Texture2D Icon(string package, int size, Color32 background);
    }

    /// <summary>The real backend: com.diyvr.appwindows on the phone. Every call is guarded, none throws.</summary>
    public sealed class AndroidWindowBackend : IWindowBackend
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _host, _activity;

        private AndroidJavaObject Activity
        {
            get
            {
                if (_activity == null)
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                        _activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                return _activity;
            }
        }

        private T Call<T>(string name, T fallback, params object[] args)
        {
            try
            {
                if (_host == null) _host = new AndroidJavaObject("com.diyvr.appwindows.WindowsHost", Activity);
                return _host.Call<T>(name, args);
            }
            catch (Exception) { return fallback; }
        }

        private void CallVoid(string name, params object[] args)
        {
            try
            {
                if (_host == null) _host = new AndroidJavaObject("com.diyvr.appwindows.WindowsHost", Activity);
                _host.Call(name, args);
            }
            catch (Exception) { }
        }

        public string ShizukuState() { return Call("shizukuState", string.Empty); }
        public void RequestPermission() { CallVoid("requestPermission"); }
        public void BindService() { CallVoid("bindService"); }
        public void UnbindService() { CallVoid("unbindService"); }
        public string ServiceState() { return Call("serviceState", "none"); }
        public string PollResult() { return Call("pollResult", string.Empty); }
        public void Open(int id, IWindowPicture picture)
        {
            var p = picture as AndroidPicture;
            if (p != null && p.Java != null) CallVoid("open", id, p.Java, WindowMath.PixelWidth, WindowMath.PixelHeight, WindowMath.Dpi);
        }
        public void StartApp(int id, string package) { CallVoid("startApp", id, package); }
        public void Touch(int id, int action, float x, float y) { CallVoid("touch", id, action, x, y); }
        public void Key(int id, int keyCode) { CallVoid("key", id, keyCode); }
        public void Text(int id, string text) { CallVoid("text", id, text); }
        public void Close(int id) { CallVoid("close", id); }
        public void Probe(int id) { CallVoid("probe", id); }

        public IWindowPicture CreatePicture() { return new AndroidPicture(); }

        /// <summary>A picture of another size (the big screen), and its Java render source.</summary>
        public static IWindowPicture CreatePicture(int width, int height) { return new AndroidPicture(width, height); }
        public static AndroidJavaObject JavaSurface(IWindowPicture picture) { var p = picture as AndroidPicture; return p == null ? null : p.Java; }

        public string ListApps()
        {
            try
            {
                using (var c = new AndroidJavaClass("com.diyvr.appwindows.AppCatalog"))
                    return c.CallStatic<string>("list", Activity);
            }
            catch (Exception) { return string.Empty; }
        }

        public Texture2D Icon(string package, int size, Color32 bg)
        {
            try
            {
                int argb = unchecked((int)0xFF000000) | (bg.r << 16) | (bg.g << 8) | bg.b;
                using (var c = new AndroidJavaClass("com.diyvr.appwindows.AppCatalog"))
                {
                    sbyte[] data = c.CallStatic<sbyte[]>("icon", Activity, package, size, argb);
                    if (data == null || data.Length != size * size * 4) return null;
                    var bytes = new byte[data.Length];
                    Buffer.BlockCopy(data, 0, bytes, 0, data.Length);
                    var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                    t.LoadRawTextureData(bytes);
                    t.Apply(false, true);
                    return t;
                }
            }
            catch (Exception) { return null; }
        }

        private sealed class AndroidPicture : IWindowPicture
        {
            public AndroidJavaObject Java;
            private int _slot = -1;
            private Texture2D _texture;
            private string _error = string.Empty;
            private bool _ready;
            private int _frames;
            private float _nextCheck;

            public readonly int W, H;

            public AndroidPicture(int w = WindowMath.PixelWidth, int h = WindowMath.PixelHeight)
            {
                W = w;
                H = h;
                try
                {
                    Java = new AndroidJavaObject("com.diyvr.appwindows.WindowSurface", w, h);
                    _slot = RenderThreadBridge.Register(Java);
                    if (_slot < 0) _error = "no free picture slot";
                    else RenderThreadBridge.IssueSlot(_slot, RenderThreadBridge.EventInit);
                }
                catch (Exception e) { _error = e.Message; }
            }

            public Texture Picture { get { return _texture; } }
            public bool Ready { get { return _ready; } }
            public string Error { get { return _error; } }
            public int Frames { get { return _frames; } }

            public void Update()
            {
                if (_slot < 0) return;
                RenderThreadBridge.IssueSlot(_slot, RenderThreadBridge.EventUpdate);
                // JNI calls allocate, so ask twice a second at most and stop once everything is known.
                if ((_texture != null && _frames > 0) || Time.unscaledTime < _nextCheck) return;
                _nextCheck = Time.unscaledTime + 0.25f;
                try
                {
                    _ready = Java.Call<bool>("isReady");
                    if (!_ready) { _error = Java.Call<string>("getError"); return; }
                    _frames = Java.Call<int>("getFrames");
                    int id = Java.Call<int>("getTextureId");
                    if (_texture == null && id != 0)
                    {
                        _texture = Texture2D.CreateExternalTexture(W, H, TextureFormat.RGBA32, false, true, (IntPtr)id);
                        _texture.wrapMode = TextureWrapMode.Clamp;
                    }
                }
                catch (Exception e) { _error = e.Message; }
            }

            public void Release()
            {
                if (_slot >= 0) RenderThreadBridge.IssueSlot(_slot, RenderThreadBridge.EventRelease);
                _slot = -1;
                if (_texture != null) { UnityEngine.Object.Destroy(_texture); _texture = null; }
            }
        }
#else
        public string ShizukuState() { return string.Empty; }
        public void RequestPermission() { }
        public void BindService() { }
        public void UnbindService() { }
        public string ServiceState() { return "none"; }
        public string PollResult() { return string.Empty; }
        public IWindowPicture CreatePicture() { return null; }
        public void Open(int id, IWindowPicture picture) { }
        public void StartApp(int id, string package) { }
        public void Touch(int id, int action, float x, float y) { }
        public void Key(int id, int keyCode) { }
        public void Text(int id, string text) { }
        public void Close(int id) { }
        public void Probe(int id) { }
        public string ListApps() { return string.Empty; }
        public Texture2D Icon(string package, int size, Color32 background) { return null; }
#endif
    }
}
