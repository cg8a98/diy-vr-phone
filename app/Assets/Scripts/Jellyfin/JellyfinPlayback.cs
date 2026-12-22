using System;
using DiyVr.Movies;
using UnityEngine;

namespace DiyVr.Jellyfin
{
    /// <summary>Asks the phone's decoder list which audio formats it can really decode (Android only; false elsewhere).</summary>
    public static class CodecProbe
    {
        private static bool _done, _ac3, _eac3;

        public static bool Ac3 { get { Probe(); return _ac3; } }
        public static bool Eac3 { get { Probe(); return _eac3; } }

        private static void Probe()
        {
            if (_done) return;
            _done = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var list = new AndroidJavaObject("android.media.MediaCodecList", 1)) // 1 = all codecs
                {
                    var infos = list.Call<AndroidJavaObject[]>("getCodecInfos");
                    foreach (var info in infos)
                    {
                        if (info.Call<bool>("isEncoder")) continue;
                        foreach (string t in info.Call<string[]>("getSupportedTypes"))
                        {
                            if (string.Equals(t, "audio/ac3", StringComparison.OrdinalIgnoreCase)) _ac3 = true;
                            else if (string.Equals(t, "audio/eac3", StringComparison.OrdinalIgnoreCase)) _eac3 = true;
                        }
                    }
                }
            }
            catch (Exception) { /* unknown: let the server convert the sound */ }
#endif
        }
    }

    /// <summary>
    /// Starts a film from the server and keeps the server told how far he got. Asks PlaybackInfo with the phone's profile, plays
    /// through <see cref="Cinema.Play"/> with the auth header (no token in the address), then reports start, progress (about
    /// every 10 s and on pause), stop, also when the app is paused or the film ends.
    /// </summary>
    public sealed class JellyfinPlayback : MonoBehaviour
    {
        public static JellyfinPlayback Instance { get; private set; }

        /// <summary>A plain sentence about what is going on (never holds an address or a token).</summary>
        public string Message { get; private set; } = string.Empty;
        public bool Busy { get; private set; }
        public ItemDto Current { get; private set; }
        public PlaybackPlan Plan { get; private set; }
        public bool ExternalSubtitlesAvailable { get { return _subtitleText != null; } }
        public bool ExternalSubtitlesOn { get; private set; }
        public readonly ProgressReporter Reporter = new ProgressReporter();

        private JellyfinService _svc;
        private TrackChoices _tracks;
        private int _defaultAudioPick;
        private bool _applyTracks;
        private string _subtitleText;
        private int _generation;

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void Init(JellyfinService service) { Instance = this; _svc = service; }

        public DeviceProfile MakeProfile()
        {
            return new DeviceProfile { PhoneDecodesAc3 = CodecProbe.Ac3, PhoneDecodesEac3 = CodecProbe.Eac3 };
        }

        /// <summary>Plays <paramref name="item"/> (a loaded detail with media sources). <paramref name="resume"/> starts at the saved position.</summary>
        public void Play(ItemDto item, TrackChoices tracks, bool resume)
        {
            if (_svc == null || !_svc.SignedIn || item == null) { Message = "Sign in first."; return; }
            if (Busy) return;
            EndCurrent();
            Busy = true;
            Message = "Asking the server...";
            int gen = ++_generation;
            _tracks = tracks ?? new TrackChoices();
            string sourceId = item.MediaSources != null && item.MediaSources.Count > 0 ? item.MediaSources[0].Id : null;
            var spec = _svc.Api.PlaybackInfo(item.Id, sourceId, _tracks.AudioStreamIndex, -1, MakeProfile());
            _svc.Send(spec, r =>
            {
                if (gen != _generation) return;
                Busy = false;
                if (!r.Ok)
                {
                    Message = r.Error != null ? "Could not reach the server." : "The server said no (" + r.Status + ").";
                    return;
                }
                var plan = _svc.Api.Decide(item.Id, JellyfinJson.ParsePlaybackInfo(r.Text));
                if (plan.Error != null) { Message = plan.Error; return; }
                Begin(item, plan, resume);
            });
        }

        private void Begin(ItemDto item, PlaybackPlan plan, bool resume)
        {
            double start = resume ? item.ResumeSeconds : 0;
            if (item.RuntimeSeconds > 0 && start > item.RuntimeSeconds - 30) start = 0;
            var headers = _svc.Api.PlayerHeaders(); // the auth header; the address carries no token (unless the server put an api key in a transcode address)
            string title = item.Type == "Episode" && !string.IsNullOrEmpty(item.SeriesName) ? item.SeriesName + " - " + item.Name : item.Name;
            if (!Cinema.Play(plan.Url, headers, title, JellyfinApi.StereoFor(item.Video3DFormat), start))
            {
                Message = _svc.Api.Redact(Cinema.Status);
                return;
            }
            Current = item; Plan = plan;
            Reporter.Begin(Cinema.PlayId);
            _applyTracks = true;
            _subtitleText = null; ExternalSubtitlesOn = false;
            _defaultAudioPick = 0;
            var def = TrackChoices.From(plan.Source);
            _defaultAudioPick = def.AudioPick;
            Message = "Playing";
            if (_tracks.SubtitleStreamIndex >= 0) FetchSubtitles(item.Id, plan.MediaSourceId, _tracks.SubtitleStreamIndex);
        }

        private void FetchSubtitles(string itemId, string sourceId, int streamIndex)
        {
            int gen = _generation;
            _svc.Send(_svc.Api.SubtitleFile(itemId, sourceId, streamIndex), r =>
            {
                if (gen != _generation || !r.Ok || string.IsNullOrEmpty(r.Text)) return;
                _subtitleText = r.Text;
                ExternalSubtitlesOn = true;
                Cinema.SetExternalSubtitles(_subtitleText);
            });
        }

        /// <summary>The cinema controls' subtitle button when the subtitles came from the server.</summary>
        public void ToggleExternalSubtitles()
        {
            if (_subtitleText == null) return;
            ExternalSubtitlesOn = !ExternalSubtitlesOn;
            Cinema.SetExternalSubtitles(ExternalSubtitlesOn ? _subtitleText : null);
        }

        private void Update()
        {
            if (Current == null || _svc == null) return;
            var state = Cinema.State;
            if (_applyTracks && state == CinemaState.Playing)
            {
                _applyTracks = false;
                if (Plan.Method != PlayMethod.Transcode && _tracks.Audio.Count > 1 && _tracks.AudioPick != _defaultAudioPick) Cinema.SelectAudioTrack(_tracks.AudioPick);
                if (_tracks.SubtitleStreamIndex < 0) Cinema.SelectSubtitleTrack(-1);
            }
            Report(Reporter.Update(Time.unscaledTime, state, Cinema.Position, Cinema.PlayId), state);
            if (Reporter.Stopped) Forget();
        }

        // The film is over or was replaced: nothing of it is reported or offered any more.
        private void Forget()
        {
            Current = null;
            _subtitleText = null;
            ExternalSubtitlesOn = false;
        }

        private void Report(ReportKind kind, CinemaState state)
        {
            if (kind == ReportKind.None || Current == null) return;
            var api = _svc.Api;
            int audio = _tracks != null ? _tracks.AudioStreamIndex : -1;
            int sub = _tracks != null ? _tracks.SubtitleStreamIndex : -1;
            string id = Current.Id, src = Plan.MediaSourceId, ps = Plan.PlaySessionId;
            switch (kind)
            {
                case ReportKind.Start:
                    _svc.Send(api.ReportStart(id, src, ps, Plan.Method, Cinema.Position, audio, sub), null);
                    break;
                case ReportKind.Progress:
                    _svc.Send(api.ReportProgress(id, src, ps, Plan.Method, Cinema.Position, state == CinemaState.Paused, audio, sub,
                        state == CinemaState.Paused ? "Pause" : "TimeUpdate"), null);
                    break;
                case ReportKind.Stop:
                    double pos = Reporter.EndedNaturally && Cinema.Duration > 0 ? Cinema.Duration : Reporter.LastPosition;
                    _svc.Send(api.ReportStopped(id, src, ps, Plan.Method, pos), null);
                    Forget();
                    break;
            }
        }

        private void EndCurrent()
        {
            if (Current != null) Report(Reporter.Close(), Cinema.State);
            Forget();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused || Current == null || _svc == null) return;
            ReportKind k = Reporter.Update(Time.unscaledTime, Cinema.State, Cinema.Position, Cinema.PlayId); // replaced? then this is a stop
            if (k != ReportKind.None) { Report(k, Cinema.State); return; }
            if (!Reporter.Stopped)
                Report(Reporter.Flush(Time.unscaledTime), Cinema.State == CinemaState.Playing ? CinemaState.Paused : Cinema.State);
        }

        private void OnApplicationQuit() { EndCurrent(); }
    }
}
