using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using DiyVr.Movies;

namespace DiyVr.Jellyfin
{
    public enum QcState { Idle, CheckingEnabled, Disabled, Initiating, Waiting, Authorizing, Done, Expired, Failed }

    /// <summary>
    /// The Quick Connect sign-in as a state machine. The service feeds it the server's answers and does what it asks
    /// (<see cref="ShouldPoll"/>). Pure, so the tests can walk through every case.
    /// </summary>
    public sealed class QuickConnectFlow
    {
        public const double PollSeconds = 3.0;
        public const double LifetimeSeconds = 600.0;
        public const int MaxPollFailures = 5;

        public QcState State { get; private set; }
        public string Code { get; private set; }
        public string Secret { get; private set; }
        public string Error { get; private set; }

        private double _startedAt, _nextPoll;
        private int _pollFailures;

        public bool Finished { get { return State == QcState.Disabled || State == QcState.Done || State == QcState.Expired || State == QcState.Failed; } }

        public void Start(double now)
        {
            State = QcState.CheckingEnabled;
            Code = Secret = Error = null;
            _startedAt = now;
            _pollFailures = 0;
        }

        public void Cancel() { State = QcState.Idle; Code = Secret = null; }

        public void OnEnabled(bool enabled)
        {
            if (State != QcState.CheckingEnabled) return;
            if (enabled) State = QcState.Initiating;
            else { State = QcState.Disabled; Error = "Quick Connect is switched off on the server."; }
        }

        public void OnInitiated(string code, string secret, double now)
        {
            if (State != QcState.Initiating) return;
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(secret)) { OnFailed("The server gave no Quick Connect code."); return; }
            Code = code; Secret = secret;
            State = QcState.Waiting;
            _startedAt = now;
            _nextPoll = now + PollSeconds;
        }

        /// <summary>True when the service should ask the server whether the code was approved now.</summary>
        public bool ShouldPoll(double now)
        {
            if (State != QcState.Waiting || now < _nextPoll) return false;
            _nextPoll = now + PollSeconds;
            return true;
        }

        /// <summary>Call every frame: the code runs out after <see cref="LifetimeSeconds"/>.</summary>
        public void Tick(double now)
        {
            if (State == QcState.Waiting && now - _startedAt >= LifetimeSeconds) { State = QcState.Expired; Error = "The code ran out. Start again."; }
        }

        public void OnPolled(bool approved)
        {
            if (State != QcState.Waiting) return;
            _pollFailures = 0;
            if (approved) State = QcState.Authorizing;
        }

        /// <summary>The check failed. 401/404 means the server forgot the code (expired); anything else is retried a few times.</summary>
        public void OnPollFailed(long httpStatus)
        {
            if (State != QcState.Waiting) return;
            if (httpStatus == 401 || httpStatus == 404) { State = QcState.Expired; Error = "The code ran out. Start again."; return; }
            if (++_pollFailures >= MaxPollFailures) OnFailed("Lost contact with the server.");
        }

        /// <summary>The start answer was unusable (only while the code is being asked for).</summary>
        public void OnFailedIfInitiating(string message) { if (State == QcState.Initiating || State == QcState.CheckingEnabled) OnFailed(message); }

        /// <summary>The server refused to start Quick Connect (it is switched off).</summary>
        public void OnDisabledWhileInitiating() { if (State == QcState.Initiating) { State = QcState.Disabled; Error = "Quick Connect is switched off on the server."; } }

        public void OnAuthorized() { if (State == QcState.Authorizing) State = QcState.Done; }
        public void OnFailed(string message) { State = QcState.Failed; Error = message; }
    }

    public enum ReportKind { None, Start, Progress, Stop }

    /// <summary>
    /// Decides when to tell the server about playback: start once, progress about every 10 s while playing and straight away
    /// when pause/play changes, and stop once at the end. Pure: the caller passes the clock and the cinema's state.
    /// </summary>
    public sealed class ProgressReporter
    {
        public const double IntervalSeconds = 10.0;

        public bool Started { get; private set; }
        public bool Stopped { get; private set; }
        public bool LastPaused { get; private set; }
        /// <summary>The last position seen while playing or paused; used for the stop report (the player forgets it at the end).</summary>
        public double LastPosition { get; private set; }
        public bool EndedNaturally { get; private set; }

        private double _lastSent;
        private bool _armed;
        private int _playId;

        /// <summary>A new film is being opened.</summary>
        public void Begin(int playId = 0)
        {
            _playId = playId;
            Started = false; Stopped = false; LastPaused = false; LastPosition = 0; EndedNaturally = false;
            _armed = true;
        }

        public ReportKind Update(double now, CinemaState state, double position) { return Update(now, state, position, _playId); }

        /// <summary>
        /// <paramref name="playId"/> is the cinema's current play number. When it is not the number this film started with, another
        /// video (a local file, another film) replaced ours: the film is finished here with the LAST position it had, and nothing
        /// the new video does is ever reported as ours.
        /// </summary>
        public ReportKind Update(double now, CinemaState state, double position, int playId)
        {
            if (!_armed || Stopped) return ReportKind.None;
            if (playId != _playId) return Finish();
            bool active = state == CinemaState.Playing || state == CinemaState.Paused;
            if (active && position >= 0) LastPosition = position;

            if (!Started)
            {
                if (!active) return state == CinemaState.Error || state == CinemaState.Idle ? Finish() : ReportKind.None;
                Started = true;
                LastPaused = state == CinemaState.Paused;
                _lastSent = now;
                return ReportKind.Start;
            }
            if (state == CinemaState.Ended) { EndedNaturally = true; return Finish(); }
            if (state == CinemaState.Idle || state == CinemaState.Error) return Finish();
            if (!active) return ReportKind.None; // buffering: keep quiet
            bool paused = state == CinemaState.Paused;
            if (paused != LastPaused) { LastPaused = paused; _lastSent = now; return ReportKind.Progress; }
            if (!paused && now - _lastSent >= IntervalSeconds) { _lastSent = now; return ReportKind.Progress; }
            return ReportKind.None;
        }

        /// <summary>The app is being paused or closed: send one progress now (nothing if nothing started).</summary>
        public ReportKind Flush(double now)
        {
            if (!Started || Stopped) return ReportKind.None;
            _lastSent = now;
            return ReportKind.Progress;
        }

        /// <summary>The app is closing: stop report now.</summary>
        public ReportKind Close() { return Started && !Stopped ? Finish() : ReportKind.None; }

        private ReportKind Finish()
        {
            bool had = Started;
            Stopped = true;
            return had ? ReportKind.Stop : ReportKind.None;
        }
    }

    /// <summary>The paging bookkeeping of one long list: pages of about 50, the next page is asked for before the end is reached.</summary>
    public sealed class PagedItems
    {
        public const int PageSize = 50;
        public const int LookAhead = 12;

        public readonly List<ItemDto> Items = new List<ItemDto>();
        public int Total { get; private set; }
        public bool Loading { get; private set; }
        public bool Failed { get; private set; }
        public int Generation { get; private set; }
        public bool HasMore { get { return !Failed && (!_answered || Items.Count < Total); } }
        private bool _answered;
        public int Loaded { get { return Items.Count; } }

        /// <summary>Forget everything (a different folder). Late answers for the old list are ignored.</summary>
        public void Reset() { Items.Clear(); Total = 0; Loading = false; Failed = false; _answered = false; Generation++; }

        /// <summary>True when the row at <paramref name="lastVisibleIndex"/> is close enough to the end that the next page is due.</summary>
        public bool NeedsPage(int lastVisibleIndex)
        {
            return !Loading && HasMore && (Items.Count == 0 || lastVisibleIndex >= Items.Count - LookAhead);
        }

        /// <summary>Marks a page as asked for. Returns its start index.</summary>
        public int BeginLoad() { Loading = true; return Items.Count; }

        public bool AddPage(int generation, ItemsResult page)
        {
            if (generation != Generation) return false; // an old answer
            Loading = false;
            if (page == null) { Failed = true; return true; }
            if (page.StartIndex != Items.Count) { Failed = true; return true; } // out of order: stop instead of duplicating
            Items.AddRange(page.Items);
            _answered = true;
            Total = Math.Max(page.TotalRecordCount, Items.Count);
            if (page.Items.Count == 0) Total = Items.Count; // the server gave nothing more
            return true;
        }

        public void LoadFailed(int generation)
        {
            if (generation != Generation) return;
            Loading = false; Failed = true;
        }

        public void Retry() { Failed = false; }
    }

    /// <summary>Checks and tidies the server address the owner picked, found, or copied.</summary>
    public static class ServerAddress
    {
        public const int DefaultPort = 8096;

        /// <summary>Returns the clean base address ("http://192.168.1.5:8096"), or null and a plain-language reason.</summary>
        public static string Normalize(string input, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(input)) { error = "No address."; return null; }
            string s = input.Trim();
            int nl = s.IndexOfAny(new[] { '\r', '\n', ' ', '\t' });
            if (nl > 0) s = s.Substring(0, nl);
            bool hasScheme = s.IndexOf("://", StringComparison.Ordinal) > 0;
            string withScheme = hasScheme ? s : "http://" + s;
            Uri uri;
            if (!Uri.TryCreate(withScheme, UriKind.Absolute, out uri) || string.IsNullOrEmpty(uri.Host)) { error = "That does not look like a server address."; return null; }
            string scheme = uri.Scheme.ToLowerInvariant();
            if (scheme != "http" && scheme != "https") { error = "Only http and https addresses work."; return null; }
            if (!string.IsNullOrEmpty(uri.UserInfo)) { error = "The address must not contain a user name or password."; return null; }
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) { error = "Use just the server address, without anything after a ? or #."; return null; }
            string rule = LanUrlPolicy.Check(scheme + "://" + uri.Host);
            if (rule != null) { error = "Not allowed: " + rule + "."; return null; }

            var sb = new StringBuilder(scheme).Append("://");
            string host = uri.Host;
            if (host.Contains(":") && !host.StartsWith("[")) host = "[" + host + "]";
            sb.Append(host);
            bool explicitPort = !uri.IsDefaultPort || HasExplicitPort(withScheme);
            int port = uri.Port;
            if (!hasScheme && !HasExplicitPort(withScheme)) { port = DefaultPort; explicitPort = true; }
            if (explicitPort) sb.Append(':').Append(port.ToString(CultureInfo.InvariantCulture));
            string path = uri.AbsolutePath.TrimEnd('/');
            if (path.Length > 0) sb.Append(path);
            return sb.ToString();
        }

        private static bool HasExplicitPort(string url)
        {
            int start = url.IndexOf("://", StringComparison.Ordinal) + 3;
            int slash = url.IndexOf('/', start);
            string authority = slash < 0 ? url.Substring(start) : url.Substring(start, slash - start);
            int close = authority.LastIndexOf(']');
            int colon = authority.LastIndexOf(':');
            return colon > close && colon >= 0;
        }

        /// <summary>
        /// True when every address a name resolved to is a private one. Plain http must only reach the home network; the name
        /// is looked up by the transport and checked here (LanUrlPolicy alone accepts any DNS name).
        /// </summary>
        public static bool AllPrivate(IList<IPAddress> addresses)
        {
            if (addresses == null || addresses.Count == 0) return false;
            for (int i = 0; i < addresses.Count; i++) if (!LanUrlPolicy.IsPrivateAddress(addresses[i])) return false;
            return true;
        }

        /// <summary>The address a discovery reply names, checked (null when unusable or not on the home network).</summary>
        public static string FromDiscovery(DiscoveryReplyDto reply)
        {
            if (reply == null || string.IsNullOrEmpty(reply.Address)) return null;
            string err;
            string addr = Normalize(reply.Address, out err);
            if (addr == null) return null;
            Uri u;
            if (Uri.TryCreate(addr, UriKind.Absolute, out u) && u.Scheme == "http")
            {
                IPAddress ip;
                if (!IPAddress.TryParse(u.Host.Trim('[', ']'), out ip) || !LanUrlPolicy.IsPrivateAddress(ip)) return null;
            }
            return addr;
        }
    }

    /// <summary>Broadcast addresses for the discovery packet (pure maths; the service reads the phone's interfaces).</summary>
    public static class DiscoveryMath
    {
        public const int Port = 7359;
        public const string Question = "Who is JellyfinServer?";

        public static IPAddress BroadcastOf(IPAddress ip, IPAddress mask)
        {
            byte[] a = ip.GetAddressBytes(), m = mask.GetAddressBytes();
            if (a.Length != 4 || m.Length != 4) return null;
            var b = new byte[4];
            for (int i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~m[i]);
            return new IPAddress(b);
        }
    }

    /// <summary>Which keys are in the cache, least recently used first; tells which to drop when it is over its cap.</summary>
    public sealed class LruKeys
    {
        private readonly List<string> _order = new List<string>();
        public int Capacity { get; private set; }
        public int Count { get { return _order.Count; } }

        public LruKeys(int capacity) { Capacity = Math.Max(1, capacity); }
        public bool Contains(string key) { return _order.Contains(key); }

        /// <summary>Marks a key as just used (adds it). Returns the keys that must be dropped, or null.</summary>
        public List<string> Touch(string key)
        {
            _order.Remove(key);
            _order.Add(key);
            List<string> dropped = null;
            while (_order.Count > Capacity)
            {
                if (dropped == null) dropped = new List<string>();
                dropped.Add(_order[0]);
                _order.RemoveAt(0);
            }
            return dropped;
        }

        public void Remove(string key) { _order.Remove(key); }
        public void Clear() { _order.Clear(); }
    }

    /// <summary>Small text helpers for the panels.</summary>
    public static class JfText
    {
        /// <summary>"1:05:09" or "5:09".</summary>
        public static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            long s = (long)seconds;
            long h = s / 3600, m = (s / 60) % 60, sec = s % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + sec.ToString("00") : m + ":" + sec.ToString("00");
        }

        /// <summary>"1 h 45 min" for the item page.</summary>
        public static string Length(double seconds)
        {
            if (seconds <= 0) return string.Empty;
            long min = (long)Math.Round(seconds / 60.0);
            return min >= 60 ? (min / 60) + " h " + (min % 60) + " min" : min + " min";
        }

        /// <summary>Breaks text into at most <paramref name="maxLines"/> lines of at most <paramref name="width"/> characters; ends with "..." when cut.</summary>
        public static List<string> Wrap(string text, int width, int maxLines)
        {
            var lines = new List<string>();
            if (string.IsNullOrWhiteSpace(text) || width < 4 || maxLines < 1) return lines;
            string[] words = text.Replace('\r', ' ').Replace('\n', ' ').Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var line = new StringBuilder();
            bool cut = false;
            foreach (string w0 in words)
            {
                string w = w0.Length > width ? w0.Substring(0, width) : w0;
                if (line.Length > 0 && line.Length + 1 + w.Length > width)
                {
                    lines.Add(line.ToString());
                    line.Length = 0;
                    if (lines.Count == maxLines) { cut = true; break; }
                }
                if (line.Length > 0) line.Append(' ');
                line.Append(w);
            }
            if (!cut && line.Length > 0) lines.Add(line.ToString());
            if (cut)
            {
                string last = lines[lines.Count - 1];
                lines[lines.Count - 1] = (last.Length + 3 > width ? last.Substring(0, width - 3) : last) + "...";
            }
            return lines;
        }

        /// <summary>The year, length and kind on one line: "2019  -  1 h 45 min".</summary>
        public static string Facts(ItemDto item)
        {
            var parts = new List<string>();
            if (item.ProductionYear > 0) parts.Add(item.ProductionYear.ToString(CultureInfo.InvariantCulture));
            string len = Length(item.RuntimeSeconds);
            if (len.Length > 0) parts.Add(len);
            if (!string.IsNullOrEmpty(item.Video3DFormat)) parts.Add("3D");
            return string.Join("  -  ", parts.ToArray());
        }
    }

    /// <summary>Audio and subtitle choices of one film, taken from the server's stream list.</summary>
    public sealed class TrackChoices
    {
        public readonly List<MediaStreamDto> Audio = new List<MediaStreamDto>();
        /// <summary>Text subtitles only: pictures-based subtitles (PGS, DVD) cannot be drawn by the cinema.</summary>
        public readonly List<MediaStreamDto> Subtitles = new List<MediaStreamDto>();
        public int AudioPick;      // index into Audio
        public int SubtitlePick = -1; // index into Subtitles, -1 = off

        public static TrackChoices From(MediaSourceDto source)
        {
            var t = new TrackChoices();
            if (source == null || source.MediaStreams == null) return t;
            foreach (var s in source.MediaStreams)
            {
                if (s == null) continue;
                if (s.Type == "Audio") t.Audio.Add(s);
                else if (s.Type == "Subtitle" && s.IsTextSubtitleStream) t.Subtitles.Add(s);
            }
            for (int i = 0; i < t.Audio.Count; i++)
                if (t.Audio[i].Index == source.DefaultAudioStreamIndex) { t.AudioPick = i; break; }
            return t;
        }

        public void NextAudio() { if (Audio.Count > 0) AudioPick = (AudioPick + 1) % Audio.Count; }
        public void NextSubtitle() { SubtitlePick = SubtitlePick + 1 >= Subtitles.Count ? -1 : SubtitlePick + 1; }

        public int AudioStreamIndex { get { return Audio.Count > 0 ? Audio[AudioPick].Index : -1; } }
        public int SubtitleStreamIndex { get { return SubtitlePick >= 0 && SubtitlePick < Subtitles.Count ? Subtitles[SubtitlePick].Index : -1; } }

        public string AudioLabel() { return Audio.Count == 0 ? "Sound: default" : "Sound: " + Describe(Audio[AudioPick]); }
        public string SubtitleLabel() { return Subtitles.Count == 0 ? "Subtitles: none available" : SubtitlePick < 0 ? "Subtitles: off" : "Subtitles: " + Describe(Subtitles[SubtitlePick]); }

        public static string Describe(MediaStreamDto s)
        {
            if (!string.IsNullOrEmpty(s.DisplayTitle)) return s.DisplayTitle;
            if (!string.IsNullOrEmpty(s.Title)) return s.Title;
            if (!string.IsNullOrEmpty(s.Language)) return s.Language;
            return "Track " + s.Index;
        }
    }
}
