using System;
using UnityEngine;
using DiyVr.Diagnostics;

namespace DiyVr.Thermal
{
    /// <summary>
    /// Reads the phone's heat sensors on a slow schedule: status every 2 s, headroom forecast and battery
    /// temperature every 10.5 s (Android answers NaN when asked more often than about every 10 s).
    /// No per-frame work and no per-frame JNI. Everything is unavailable outside an Android player.
    /// </summary>
    public sealed class ThermalSensors
    {
        public const double StatusPollSeconds = 2.0;
        public const double HeadroomPollSeconds = 10.5;
        /// <summary>Forecast horizon passed to getThermalHeadroom.</summary>
        public const int ForecastSeconds = 10;

        private readonly ThermalStatusReader _status = new ThermalStatusReader();
        private double _nextStatus, _nextSlow;
        private int _statusValue = -1;
        private float _headroomValue = float.NaN;
        private float _batteryValue = float.NaN;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _powerManager;
        private AndroidJavaObject _batteryFilter;
        private AndroidJavaObject _activity;
        private bool _headroomBroken, _batteryBroken, _androidInit;
        private int _sdk;
#endif

        public int Status { get { return _statusValue; } }
        /// <summary>Newest headroom forecast, NaN when unknown. Only meaningful right after <see cref="Poll"/> returned true.</summary>
        public float Headroom { get { return _headroomValue; } }
        public float BatteryC { get { return _batteryValue; } }

        /// <summary>
        /// Reads whatever is due at <paramref name="now"/>. Returns true when something was read;
        /// <paramref name="slowRead"/> is true when the headroom and battery were read too.
        /// </summary>
        public bool Poll(double now, out bool slowRead)
        {
            slowRead = false;
            if (now < _nextStatus) return false;
            _nextStatus = now + StatusPollSeconds;
            _statusValue = _status.Read();

            _headroomValue = float.NaN; // a value counts once; the logic remembers the last good one
            if (now >= _nextSlow)
            {
                _nextSlow = now + HeadroomPollSeconds;
                _headroomValue = ReadHeadroom();
                _batteryValue = ReadBattery();
                slowRead = true;
            }
            return true;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void InitAndroid()
        {
            _androidInit = true;
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                    _sdk = version.GetStatic<int>("SDK_INT");
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    _activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    _powerManager = _activity.Call<AndroidJavaObject>("getSystemService", "power");
                }
                _batteryFilter = new AndroidJavaObject("android.content.IntentFilter", "android.intent.action.BATTERY_CHANGED");
            }
            catch (Exception)
            {
                _headroomBroken = _batteryBroken = true;
            }
        }
#endif

        private float ReadHeadroom()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_androidInit) InitAndroid();
            if (_headroomBroken || _powerManager == null || _sdk < 30) return float.NaN;
            try
            {
                float v = _powerManager.Call<float>("getThermalHeadroom", ForecastSeconds);
                return v;
            }
            catch (Exception)
            {
                _headroomBroken = true;
                return float.NaN;
            }
#else
            return float.NaN;
#endif
        }

        private float ReadBattery()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_androidInit) InitAndroid();
            if (_batteryBroken || _activity == null || _batteryFilter == null) return float.NaN;
            try
            {
                // Sticky broadcast: registerReceiver(null, filter) just returns the last battery intent.
                using (var intent = _activity.Call<AndroidJavaObject>("registerReceiver", null, _batteryFilter))
                {
                    if (intent == null) return float.NaN;
                    int tenths = intent.Call<int>("getIntExtra", "temperature", int.MinValue);
                    return tenths == int.MinValue ? float.NaN : tenths / 10f;
                }
            }
            catch (Exception)
            {
                _batteryBroken = true;
                return float.NaN;
            }
#else
            return float.NaN;
#endif
        }
    }
}
