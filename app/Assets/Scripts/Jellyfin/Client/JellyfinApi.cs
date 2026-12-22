using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DiyVr.Movies;

namespace DiyVr.Jellyfin
{
    /// <summary>One request, described but not sent (the transport sends it). Url is absolute.</summary>
    public struct HttpSpec
    {
        public string Method;
        public string Url;
        public string Body;   // JSON text or null
        public bool Auth;     // true = add the Authorization header
    }

    /// <summary>Who we say we are to the server. DeviceId is made once and kept.</summary>
    public sealed class ClientIdentity
    {
        public string Client = "DIY VR Headset";
        public string Device = "Phone";
        public string DeviceId = "";
        public string Version = "1.0";
    }

    public enum PlayMethod { DirectPlay, DirectStream, Transcode }

    /// <summary>The decision about how to play one film.</summary>
    public sealed class PlaybackPlan
    {
        public string Url;               // may hold an api_key: never show or log it
        public PlayMethod Method;
        public string MediaSourceId;
        public string PlaySessionId;
        public string Error;             // non-null = cannot play
        public MediaSourceDto Source;
    }

    /// <summary>
    /// Builds every request the app sends to a Jellyfin server and decides how to play from the answer. Pure: no network,
    /// no Unity. Written from the public REST API documentation (api.jellyfin.org). The documentation site could not be
    /// reached while writing this, so the paths follow the stable 10.9/10.10 API as known and are marked in the PR as
    /// "to confirm on the real server".
    /// </summary>
    public sealed class JellyfinApi
    {
        public const int DefaultPage = 50;
        public const long TicksPerSecond = 10000000L;

        public string BaseUrl { get; private set; }
        public ClientIdentity Identity { get; private set; }
        public string Token;
        public string UserId;

        public JellyfinApi(string baseUrl, ClientIdentity identity)
        {
            BaseUrl = (baseUrl ?? string.Empty).TrimEnd('/');
            Identity = identity ?? new ClientIdentity();
        }

        // ---- header ---------------------------------------------------------------------------------------------

        /// <summary>
        /// Value of the Authorization header: <c>MediaBrowser Client="..", Device="..", DeviceId="..", Version="..", Token=".."</c>.
        /// Token is left out before sign-in. Quotes and line breaks in the values are removed.
        /// </summary>
        public string AuthHeader()
        {
            var sb = new StringBuilder("MediaBrowser Client=\"");
            sb.Append(Clean(Identity.Client)).Append("\", Device=\"").Append(Clean(Identity.Device));
            sb.Append("\", DeviceId=\"").Append(Clean(Identity.DeviceId)).Append("\", Version=\"").Append(Clean(Identity.Version)).Append('"');
            if (!string.IsNullOrEmpty(Token)) sb.Append(", Token=\"").Append(Clean(Token)).Append('"');
            return sb.ToString();
        }

        /// <summary>The headers to hand to the cinema player (it sends them with every request).</summary>
        public Dictionary<string, string> PlayerHeaders()
        {
            return new Dictionary<string, string> { { "Authorization", AuthHeader() } };
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\"", "").Replace("\r", "").Replace("\n", "").Trim();
        }

        // ---- plain helpers --------------------------------------------------------------------------------------

        public static string Esc(string s) { return Uri.EscapeDataString(s ?? string.Empty); }

        public static long ToTicks(double seconds) { return seconds <= 0 ? 0 : (long)(seconds * TicksPerSecond); }

        /// <summary>Makes a server-relative path absolute. Already-absolute addresses stay as they are.</summary>
        public string Absolute(string pathOrUrl)
        {
            if (string.IsNullOrEmpty(pathOrUrl)) return BaseUrl;
            if (pathOrUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || pathOrUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return pathOrUrl;
            return BaseUrl + (pathOrUrl.StartsWith("/") ? "" : "/") + pathOrUrl;
        }

        private HttpSpec Get(string path, bool auth = true) { return new HttpSpec { Method = "GET", Url = BaseUrl + path, Auth = auth }; }
        private HttpSpec Post(string path, string body, bool auth = true) { return new HttpSpec { Method = "POST", Url = BaseUrl + path, Body = body ?? "{}", Auth = auth }; }

        // ---- server and sign-in ---------------------------------------------------------------------------------

        public HttpSpec PublicInfo() { return Get("/System/Info/Public", false); }
        public HttpSpec QuickConnectEnabled() { return Get("/QuickConnect/Enabled", false); }
        public HttpSpec QuickConnectInitiate() { return Post("/QuickConnect/Initiate", null, true); }
        public HttpSpec QuickConnectCheck(string secret) { return Get("/QuickConnect/Connect?secret=" + Esc(secret), true); }
        public HttpSpec AuthenticateWithQuickConnect(string secret) { return Post("/Users/AuthenticateWithQuickConnect", "{\"Secret\":\"" + JsonText.Escape(secret) + "\"}", true); }
        /// <summary>Ends this session on the server (the token stops working).</summary>
        public HttpSpec Logout() { return Post("/Sessions/Logout", null, true); }

        // ---- browsing -------------------------------------------------------------------------------------------

        public const string ListFields = "ProductionYear,RunTimeTicks,ChildCount";
        public const string DetailFields = "Overview,MediaSources,MediaStreams,ProductionYear,RunTimeTicks";

        /// <summary>The user's libraries ("views"). Newer path first; <paramref name="legacy"/> is the pre-10.9 path.</summary>
        public HttpSpec Views(bool legacy = false)
        {
            return legacy ? Get("/Users/" + Esc(UserId) + "/Views") : Get("/UserViews?userId=" + Esc(UserId));
        }

        /// <summary>Children of a library, folder, series or season, one page.</summary>
        public HttpSpec Children(string parentId, int startIndex, int limit = DefaultPage, string sortBy = "SortName")
        {
            return Get("/Items?userId=" + Esc(UserId) + "&parentId=" + Esc(parentId) + PageQuery(startIndex, limit) +
                       "&sortBy=" + Esc(sortBy) + "&sortOrder=Ascending&fields=" + ListFields);
        }

        /// <summary>Films, series and episodes whose name matches, across every library, one page.</summary>
        public HttpSpec Search(string term, int startIndex, int limit = DefaultPage)
        {
            return Get("/Items?userId=" + Esc(UserId) + "&recursive=true&searchTerm=" + Esc(term) +
                       "&includeItemTypes=Movie,Series,Episode,Video" + PageQuery(startIndex, limit) + "&fields=" + ListFields);
        }

        /// <summary>Films and episodes the user started but did not finish, most recent first.</summary>
        public HttpSpec ContinueWatching(int startIndex, int limit = DefaultPage)
        {
            return Get("/Items?userId=" + Esc(UserId) + "&recursive=true&filters=IsResumable&includeItemTypes=Movie,Episode,Video" +
                       PageQuery(startIndex, limit) + "&sortBy=DatePlayed&sortOrder=Descending&fields=" + ListFields);
        }

        public HttpSpec NextUp(int startIndex, int limit = DefaultPage)
        {
            return Get("/Shows/NextUp?userId=" + Esc(UserId) + PageQuery(startIndex, limit) + "&fields=" + ListFields);
        }

        /// <summary>One item with everything the item page needs (overview, audio and subtitle streams).</summary>
        public HttpSpec ItemDetail(string itemId)
        {
            return Get("/Items?userId=" + Esc(UserId) + "&ids=" + Esc(itemId) + "&fields=" + DetailFields);
        }

        private static string PageQuery(int start, int limit)
        {
            return "&startIndex=" + Math.Max(0, start).ToString(CultureInfo.InvariantCulture) + "&limit=" + Math.Max(1, limit).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Small poster. The tag lets the server answer from its cache.</summary>
        public HttpSpec Poster(ItemDto item, int maxWidth = 240)
        {
            string tag = item.HasPoster ? "&tag=" + Esc(item.ImageTags.Primary) : string.Empty;
            return Get("/Items/" + Esc(item.Id) + "/Images/Primary?maxWidth=" + maxWidth + "&quality=70" + tag, true);
        }

        // ---- playback -------------------------------------------------------------------------------------------

        /// <summary>Asks the server how this film can be played on the phone. The body carries the device profile.</summary>
        public HttpSpec PlaybackInfo(string itemId, string mediaSourceId, int audioStreamIndex, int subtitleStreamIndex, DeviceProfile profile)
        {
            var sb = new StringBuilder("{");
            sb.Append("\"UserId\":\"").Append(JsonText.Escape(UserId)).Append("\",");
            if (!string.IsNullOrEmpty(mediaSourceId)) sb.Append("\"MediaSourceId\":\"").Append(JsonText.Escape(mediaSourceId)).Append("\",");
            if (audioStreamIndex >= 0) sb.Append("\"AudioStreamIndex\":").Append(audioStreamIndex).Append(',');
            sb.Append("\"SubtitleStreamIndex\":").Append(subtitleStreamIndex).Append(','); // -1 = none (we show subtitles ourselves)
            sb.Append("\"MaxStreamingBitrate\":").Append(profile.MaxBitrate).Append(',');
            sb.Append("\"EnableDirectPlay\":true,\"EnableDirectStream\":true,\"EnableTranscoding\":true,");
            sb.Append("\"AllowVideoStreamCopy\":true,\"AllowAudioStreamCopy\":true,\"AutoOpenLiveStream\":false,");
            sb.Append("\"DeviceProfile\":").Append(profile.ToJson()).Append('}');
            return Post("/Items/" + Esc(itemId) + "/PlaybackInfo", sb.ToString());
        }

        /// <summary>Address of the original file (direct play). The auth header goes along, so no token is in the address.</summary>
        public string DirectUrl(string itemId, string mediaSourceId, string playSessionId)
        {
            string u = BaseUrl + "/Videos/" + Esc(itemId) + "/stream?static=true&mediaSourceId=" + Esc(mediaSourceId) + "&deviceId=" + Esc(Identity.DeviceId);
            if (!string.IsNullOrEmpty(playSessionId)) u += "&playSessionId=" + Esc(playSessionId);
            return u;
        }

        /// <summary>A text subtitle as srt (the cinema reads srt and vtt).</summary>
        public HttpSpec SubtitleFile(string itemId, string mediaSourceId, int streamIndex)
        {
            return Get("/Videos/" + Esc(itemId) + "/" + Esc(mediaSourceId) + "/Subtitles/" + streamIndex + "/Stream.srt");
        }

        /// <summary>Chooses how to play from the server's PlaybackInfo answer: direct play first, then the HLS transcode.</summary>
        public PlaybackPlan Decide(string itemId, PlaybackInfoResult info)
        {
            var plan = new PlaybackPlan();
            if (info == null) { plan.Error = "The server's answer could not be read."; return plan; }
            if (!string.IsNullOrEmpty(info.ErrorCode))
            {
                plan.Error = info.ErrorCode == "NoCompatibleStream" ? "The server has no way to play this film on the phone." : "The server refused: " + info.ErrorCode;
                return plan;
            }
            MediaSourceDto src = info.MediaSources != null && info.MediaSources.Count > 0 ? info.MediaSources[0] : null;
            if (src == null || string.IsNullOrEmpty(src.Id)) { plan.Error = "The server found no file for this film."; return plan; }
            plan.Source = src;
            plan.MediaSourceId = src.Id;
            plan.PlaySessionId = info.PlaySessionId;
            if (src.SupportsDirectPlay)
            {
                plan.Method = PlayMethod.DirectPlay;
                plan.Url = DirectUrl(itemId, src.Id, info.PlaySessionId);
            }
            else if (!string.IsNullOrEmpty(src.TranscodingUrl))
            {
                plan.Method = PlayMethod.Transcode;
                plan.Url = Absolute(src.TranscodingUrl);
            }
            else if (src.SupportsDirectStream)
            {
                plan.Method = PlayMethod.DirectStream;
                plan.Url = DirectUrl(itemId, src.Id, info.PlaySessionId);
            }
            else plan.Error = "The server cannot play this film on the phone.";
            return plan;
        }

        /// <summary>The cinema's 3D mode for the item's Video3DFormat, or null when the server has none (then the cinema guesses).</summary>
        public static StereoMode? StereoFor(string video3DFormat)
        {
            switch (video3DFormat)
            {
                case "HalfSideBySide": return StereoMode.SideBySideHalf;
                case "FullSideBySide": return StereoMode.SideBySide;
                case "HalfTopAndBottom": return StereoMode.TopBottomHalf;
                case "FullTopAndBottom": return StereoMode.TopBottom;
                default: return null;
            }
        }

        // ---- reports (so resume works on his other devices) ------------------------------------------------------

        public HttpSpec ReportStart(string itemId, string mediaSourceId, string playSessionId, PlayMethod method, double positionSeconds, int audioIndex, int subtitleIndex)
        {
            return Post("/Sessions/Playing", ReportBody(itemId, mediaSourceId, playSessionId, method, positionSeconds, false, audioIndex, subtitleIndex, null));
        }

        public HttpSpec ReportProgress(string itemId, string mediaSourceId, string playSessionId, PlayMethod method, double positionSeconds, bool paused, int audioIndex, int subtitleIndex, string eventName = "TimeUpdate")
        {
            return Post("/Sessions/Playing/Progress", ReportBody(itemId, mediaSourceId, playSessionId, method, positionSeconds, paused, audioIndex, subtitleIndex, eventName));
        }

        public HttpSpec ReportStopped(string itemId, string mediaSourceId, string playSessionId, PlayMethod method, double positionSeconds)
        {
            return Post("/Sessions/Playing/Stopped", ReportBody(itemId, mediaSourceId, playSessionId, method, positionSeconds, false, -1, -1, null));
        }

        private static string ReportBody(string itemId, string mediaSourceId, string playSessionId, PlayMethod method, double pos, bool paused, int audio, int sub, string eventName)
        {
            var sb = new StringBuilder("{");
            sb.Append("\"ItemId\":\"").Append(JsonText.Escape(itemId)).Append("\",");
            sb.Append("\"MediaSourceId\":\"").Append(JsonText.Escape(mediaSourceId)).Append("\",");
            sb.Append("\"PlaySessionId\":\"").Append(JsonText.Escape(playSessionId)).Append("\",");
            sb.Append("\"PositionTicks\":").Append(ToTicks(pos).ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"IsPaused\":").Append(paused ? "true" : "false").Append(',');
            sb.Append("\"IsMuted\":false,\"CanSeek\":true,");
            sb.Append("\"PlayMethod\":\"").Append(method == PlayMethod.DirectPlay ? "DirectPlay" : method == PlayMethod.DirectStream ? "DirectStream" : "Transcode").Append('"');
            if (audio >= 0) sb.Append(",\"AudioStreamIndex\":").Append(audio);
            if (sub >= -1) sb.Append(",\"SubtitleStreamIndex\":").Append(sub);
            if (eventName != null) sb.Append(",\"EventName\":\"").Append(eventName).Append('"');
            sb.Append('}');
            return sb.ToString();
        }

        // ---- secrets --------------------------------------------------------------------------------------------

        /// <summary>
        /// Removes anything that looks like a token or api key from text that may be shown or logged: the api_key / ApiKey /
        /// Token / X-Emby-Token values, and the value of the stored token itself.
        /// </summary>
        public string Redact(string text)
        {
            return Redactor.Clean(text, Token);
        }
    }

    public static class Redactor
    {
        private static readonly string[] Keys = { "api_key=", "ApiKey=", "X-Emby-Token=", "Token=\"", "Token=" };

        public static string Clean(string text, string knownToken)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
            if (!string.IsNullOrEmpty(knownToken)) text = text.Replace(knownToken, "***");
            foreach (string key in Keys)
            {
                int from = 0;
                while (true)
                {
                    int i = text.IndexOf(key, from, StringComparison.OrdinalIgnoreCase);
                    if (i < 0) break;
                    int start = i + key.Length;
                    int end = start;
                    while (end < text.Length && "&\"' \r\n,".IndexOf(text[end]) < 0) end++;
                    if (end > start && text.Substring(start, end - start) != "***") text = text.Substring(0, start) + "***" + text.Substring(end);
                    from = start + 3;
                    if (from >= text.Length) break;
                }
            }
            return text;
        }
    }

    public static class JsonText
    {
        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// What this phone can play, in the server's DeviceProfile format. Video: H.264, HEVC, VP9, AV1 up to 4K (8-bit H.264;
    /// the phone's decoder does not do 10-bit H.264). Audio: AAC, MP3, Opus, Vorbis, FLAC always; AC3 and EAC3 only when the
    /// phone reports a decoder for them, otherwise the server converts the sound (the picture stays untouched).
    /// Fallback: HLS with H.264 and AAC (the server copies the picture when it can).
    /// </summary>
    public sealed class DeviceProfile
    {
        public bool PhoneDecodesAc3;
        public bool PhoneDecodesEac3;
        public int MaxBitrate = 120000000;

        public string AudioCodecs()
        {
            string s = "aac,mp3,opus,vorbis,flac";
            if (PhoneDecodesAc3) s += ",ac3";
            if (PhoneDecodesEac3) s += ",eac3";
            return s;
        }

        public string ToJson()
        {
            string audio = AudioCodecs();
            var sb = new StringBuilder();
            sb.Append("{\"Name\":\"DIY VR phone\",\"MaxStreamingBitrate\":").Append(MaxBitrate);
            sb.Append(",\"MaxStaticBitrate\":").Append(MaxBitrate * 2L);
            sb.Append(",\"MusicStreamingTranscodingBitrate\":192000");
            sb.Append(",\"DirectPlayProfiles\":[{\"Type\":\"Video\",\"Container\":\"mp4,m4v,mkv,webm,mov,ts\",\"VideoCodec\":\"h264,hevc,vp9,av1\",\"AudioCodec\":\"").Append(audio).Append("\"}]");
            sb.Append(",\"TranscodingProfiles\":[{\"Type\":\"Video\",\"Container\":\"ts\",\"Protocol\":\"hls\",\"Context\":\"Streaming\",\"VideoCodec\":\"h264\",\"AudioCodec\":\"aac\",\"MaxAudioChannels\":\"6\",\"MinSegments\":1,\"BreakOnNonKeyFrames\":true,\"CopyTimestamps\":false,\"EnableSubtitlesInManifest\":false}]");
            sb.Append(",\"CodecProfiles\":[");
            sb.Append("{\"Type\":\"Video\",\"Codec\":\"h264\",\"Conditions\":[");
            sb.Append("{\"Condition\":\"LessThanEqual\",\"Property\":\"VideoBitDepth\",\"Value\":\"8\",\"IsRequired\":false},");
            sb.Append("{\"Condition\":\"LessThanEqual\",\"Property\":\"VideoLevel\",\"Value\":\"52\",\"IsRequired\":false}]},");
            sb.Append("{\"Type\":\"Video\",\"Conditions\":[");
            sb.Append("{\"Condition\":\"LessThanEqual\",\"Property\":\"Width\",\"Value\":\"4096\",\"IsRequired\":false},");
            sb.Append("{\"Condition\":\"LessThanEqual\",\"Property\":\"Height\",\"Value\":\"2304\",\"IsRequired\":false}]},");
            sb.Append("{\"Type\":\"VideoAudio\",\"Conditions\":[{\"Condition\":\"LessThanEqual\",\"Property\":\"AudioChannels\",\"Value\":\"8\",\"IsRequired\":false}]}");
            sb.Append("]");
            // Text subtitles are fetched by the app and drawn by the cinema, so the server must not burn them in.
            sb.Append(",\"SubtitleProfiles\":[{\"Format\":\"srt\",\"Method\":\"External\"},{\"Format\":\"subrip\",\"Method\":\"External\"},{\"Format\":\"vtt\",\"Method\":\"External\"},{\"Format\":\"webvtt\",\"Method\":\"External\"}]");
            sb.Append('}');
            return sb.ToString();
        }
    }
}
