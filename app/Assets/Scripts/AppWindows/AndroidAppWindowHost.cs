using System;
using DiyVr.Movies;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>The real host: talks to com.diyvr.appwindows.AppWindowHost on the phone. Every call is guarded, none throws.</summary>
    public sealed class AndroidAppWindowHost : IAppWindowHost
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _java;
        private int _slot = -1;
        private Texture2D _texture;
        private int _textureVersion = -1;
        private string _error = string.Empty;

        private AndroidJavaObject Java
        {
            get
            {
                if (_java != null) return _java;
                try
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        _java = new AndroidJavaObject("com.diyvr.appwindows.AppWindowHost", activity);
                }
                catch (Exception e) { _error = "the Java side did not start: " + e.Message; }
                return _java;
            }
        }

        private T Call<T>(string name, T fallback, params object[] args)
        {
            try { var j = Java; return j == null ? fallback : j.Call<T>(name, args); }
            catch (Exception e) { _error = name + ": " + e.Message; return fallback; }
        }

        private void CallVoid(string name, params object[] args)
        {
            try { var j = Java; if (j != null) j.Call(name, args); }
            catch (Exception e) { _error = name + ": " + e.Message; }
        }

        public string ShizukuState() { return Call("shizukuState", string.Empty); }
        public void RequestPermission() { CallVoid("requestPermission"); }
        public void BindService() { CallVoid("bindService"); }
        public void UnbindService() { CallVoid("unbindService"); }
        public string ServiceState() { return Call("serviceState", "none"); }
        public bool GlReady { get { return Call("isGlReady", false); } }
        public string GlError { get { string e = Call("getGlError", string.Empty); return string.IsNullOrEmpty(e) ? _error : e; } }
        public int FramesDrawn { get { return Call("framesDrawn", 0); } }
        public void BeginCreateDisplay(int w, int h, int dpi) { CallVoid("beginCreateDisplay", w, h, dpi); }
        public void BeginStartApp(string csv) { CallVoid("beginStartApp", csv); }
        public void BeginTouch(int action, float x, float y) { CallVoid("beginTouch", action, x, y); }
        public void BeginKey(int keyCode) { CallVoid("beginKey", keyCode); }
        public void ReleaseDisplay() { CallVoid("releaseDisplay"); }
        public string PollResult() { return Call("pollResult", string.Empty); }
        public string ServiceInfo() { return Call("serviceInfo", string.Empty); }

        public void StartRender()
        {
            var j = Java;
            if (j == null || _slot >= 0) return;
            _slot = RenderThreadBridge.Register(j);
            if (_slot < 0) { _error = "no free render slot"; return; }
            RenderThreadBridge.IssueSlot(_slot, RenderThreadBridge.EventInit);
        }

        public void UpdateRender()
        {
            if (_slot < 0) return;
            RenderThreadBridge.IssueSlot(_slot, RenderThreadBridge.EventUpdate);
            int version = Call("getTextureVersion", 0);
            if (version == _textureVersion) return;
            int id = Call("getTextureId", 0), w = Call("getTextureWidth", 0), h = Call("getTextureHeight", 0);
            if (id == 0 || w <= 0 || h <= 0) return;
            _textureVersion = version;
            // The Java side makes a new GL texture on every resize; Unity wraps it again (the old wrapper goes with Destroy).
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            _texture = Texture2D.CreateExternalTexture(w, h, TextureFormat.RGBA32, false, true, (IntPtr)id);
            _texture.wrapMode = TextureWrapMode.Clamp;
        }

        public void StopRender()
        {
            if (_slot >= 0) RenderThreadBridge.IssueSlot(_slot, RenderThreadBridge.EventRelease);
            _slot = -1;
            _textureVersion = -1;
            if (_texture != null) { UnityEngine.Object.Destroy(_texture); _texture = null; }
        }

        public Texture Picture { get { return _texture; } }
#else
        public string ShizukuState() { return string.Empty; }
        public void RequestPermission() { }
        public void BindService() { }
        public void UnbindService() { }
        public string ServiceState() { return "none"; }
        public bool GlReady { get { return false; } }
        public string GlError { get { return "app windows only work on the phone"; } }
        public int FramesDrawn { get { return 0; } }
        public void BeginCreateDisplay(int w, int h, int dpi) { }
        public void BeginStartApp(string csv) { }
        public void BeginTouch(int action, float x, float y) { }
        public void BeginKey(int keyCode) { }
        public void ReleaseDisplay() { }
        public string PollResult() { return string.Empty; }
        public string ServiceInfo() { return string.Empty; }
        public void StartRender() { }
        public void UpdateRender() { }
        public void StopRender() { }
        public Texture Picture { get { return null; } }
#endif
    }
}
