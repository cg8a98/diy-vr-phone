using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Jellyfin
{
    // Plain data classes that JsonUtility fills from the server's JSON. Field names are the server's (PascalCase) on
    // purpose. A field the server leaves out simply keeps its default (0, false, "" or an empty list), so parsing never fails
    // because something is missing. Based on the public Jellyfin REST API (BaseItemDto, MediaSourceInfo, ...).

    [Serializable] public class ImageTagsDto { public string Primary; }
    [Serializable] public class UserDataDto { public long PlaybackPositionTicks; public bool Played; }

    [Serializable]
    public class MediaStreamDto
    {
        public int Index;
        public string Type;            // "Video", "Audio", "Subtitle"
        public string Codec;
        public string Language;
        public string DisplayTitle;
        public string Title;
        public bool IsExternal;
        public bool IsDefault;
        public bool IsTextSubtitleStream;
        public string DeliveryMethod;  // "External", "Embed", "Hls", "Encode", "Drop"
        public int Channels;
    }

    [Serializable]
    public class MediaSourceDto
    {
        public string Id;
        public string Container;
        public long RunTimeTicks;
        public bool SupportsDirectPlay;
        public bool SupportsDirectStream;
        public bool SupportsTranscoding;
        public string TranscodingUrl;
        public string TranscodingSubProtocol;
        public int DefaultAudioStreamIndex;
        public int DefaultSubtitleStreamIndex;
        public List<MediaStreamDto> MediaStreams = new List<MediaStreamDto>();
    }

    [Serializable]
    public class ItemDto
    {
        public string Id;
        public string Name;
        public string Type;            // Movie, Series, Season, Episode, Folder, CollectionFolder, BoxSet ...
        public string SeriesName;
        public string SeasonName;
        public string CollectionType;
        public string Overview;
        public int ProductionYear;
        public int IndexNumber;
        public int ParentIndexNumber;
        public int ChildCount;
        public long RunTimeTicks;
        public bool IsFolder;
        public string Video3DFormat;   // HalfSideBySide, FullSideBySide, HalfTopAndBottom, FullTopAndBottom, MVC
        public ImageTagsDto ImageTags = new ImageTagsDto();
        public UserDataDto UserData = new UserDataDto();
        public List<MediaSourceDto> MediaSources = new List<MediaSourceDto>();

        public double RuntimeSeconds { get { return RunTimeTicks / 1e7; } }
        public double ResumeSeconds { get { return UserData != null ? UserData.PlaybackPositionTicks / 1e7 : 0; } }
        public bool IsPlayable { get { return Type == "Movie" || Type == "Episode" || Type == "Video" || Type == "MusicVideo"; } }
        public bool HasPoster { get { return ImageTags != null && !string.IsNullOrEmpty(ImageTags.Primary); } }

        /// <summary>What a list row shows as its main text.</summary>
        public string DisplayName
        {
            get
            {
                string name = string.IsNullOrEmpty(Name) ? "(no name)" : Name;
                if (Type == "Episode" && IndexNumber > 0) return IndexNumber + ". " + name;
                if (Type == "Season" && !string.IsNullOrEmpty(Name)) return name;
                return name;
            }
        }
    }

    [Serializable]
    public class ItemsResult
    {
        public List<ItemDto> Items = new List<ItemDto>();
        public int TotalRecordCount;
        public int StartIndex;
    }

    [Serializable]
    public class PlaybackInfoResult
    {
        public string PlaySessionId;
        public string ErrorCode;
        public List<MediaSourceDto> MediaSources = new List<MediaSourceDto>();
    }

    [Serializable] public class PublicInfoDto { public string ServerName; public string Version; public string Id; public string ProductName; }
    [Serializable] public class UserDto { public string Id; public string Name; }
    [Serializable] public class AuthResultDto { public string AccessToken; public string ServerId; public UserDto User = new UserDto(); }
    [Serializable] public class QuickConnectDto { public string Secret; public string Code; public bool Authenticated; }
    [Serializable] public class DiscoveryReplyDto { public string Address; public string Id; public string Name; public string EndpointAddress; }

    /// <summary>Turns server text into the classes above. Every method returns null on text that is not the expected JSON.</summary>
    public static class JellyfinJson
    {
        public static ItemsResult ParseItems(string json)
        {
            var r = From<ItemsResult>(json);
            if (r == null) return null;
            if (r.Items == null) r.Items = new List<ItemDto>();
            for (int i = r.Items.Count - 1; i >= 0; i--) if (r.Items[i] == null || string.IsNullOrEmpty(r.Items[i].Id)) r.Items.RemoveAt(i);
            if (r.TotalRecordCount < r.StartIndex + r.Items.Count) r.TotalRecordCount = r.StartIndex + r.Items.Count;
            return r;
        }

        public static PlaybackInfoResult ParsePlaybackInfo(string json) { return From<PlaybackInfoResult>(json); }
        public static PublicInfoDto ParsePublicInfo(string json) { return From<PublicInfoDto>(json); }
        public static QuickConnectDto ParseQuickConnect(string json) { return From<QuickConnectDto>(json); }
        public static DiscoveryReplyDto ParseDiscovery(string json) { return From<DiscoveryReplyDto>(json); }

        public static AuthResultDto ParseAuth(string json)
        {
            var r = From<AuthResultDto>(json);
            if (r == null || string.IsNullOrEmpty(r.AccessToken)) return null;
            if (r.User == null) r.User = new UserDto();
            return r;
        }

        /// <summary>"true" or "false" (the Quick Connect enabled answer).</summary>
        public static bool? ParseBool(string json)
        {
            if (json == null) return null;
            string t = json.Trim().ToLowerInvariant();
            if (t == "true") return true;
            if (t == "false") return false;
            return null;
        }

        private static T From<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            string t = json.TrimStart();
            if (t.Length == 0 || t[0] != '{') return null;
            try { return JsonUtility.FromJson<T>(json); }
            catch (Exception) { return null; }
        }
    }
}
