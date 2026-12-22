using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Movies
{
    public enum TrackKind { Audio, Subtitle }

    /// <summary>One selectable audio or subtitle track.</summary>
    public struct MediaTrack
    {
        public TrackKind Kind;
        /// <summary>Position in its own list; pass this to SelectAudioTrack / SelectSubtitleTrack.</summary>
        public int Index;
        public string Language;
        public string Label;
        public string Detail;
        public bool Selected;

        public string DisplayName
        {
            get
            {
                string name = !string.IsNullOrEmpty(Label) ? Label : !string.IsNullOrEmpty(Language) ? Language : "Track " + (Index + 1);
                return string.IsNullOrEmpty(Detail) ? name : name + " (" + Detail + ")";
            }
        }
    }

    /// <summary>What to play.</summary>
    public struct PlayRequest
    {
        /// <summary>http(s) address, HLS .m3u8 address, content:// or file:// address.</summary>
        public string Url;
        public string Headers;     // "Name: value" lines, see HeaderCodec
        public string Title;
        public double StartSeconds;
    }

    /// <summary>
    /// A video player that produces a texture. Implementations: ExoPlayerBackend (phone hardware decoder through a
    /// SurfaceTexture, the real one) and UnityVideoBackend (fallback). Everything is called from Unity's main thread.
    /// </summary>
    public interface ICinemaPlayer : IDisposable
    {
        string BackendName { get; }
        CinemaState State { get; }
        /// <summary>A readable sentence about what is happening, or what went wrong.</summary>
        string Status { get; }
        double PositionSeconds { get; }
        double DurationSeconds { get; }
        double BufferedSeconds { get; }
        /// <summary>The video picture, or null before the first frame. Do not destroy it.</summary>
        Texture VideoTexture { get; }
        int VideoWidth { get; }
        int VideoHeight { get; }
        /// <summary>Picture width / height including non-square pixels (1.777 for normal HD).</summary>
        float VideoAspect { get; }
        /// <summary>Bumps whenever VideoTexture was replaced (new size).</summary>
        int TextureVersion { get; }
        IReadOnlyList<MediaTrack> AudioTracks { get; }
        IReadOnlyList<MediaTrack> SubtitleTracks { get; }
        /// <summary>The subtitle line to show right now (empty = none).</summary>
        string CurrentSubtitle { get; }

        event Action<CinemaState> StateChanged;
        event Action Ended;
        event Action<string> Error;

        void Open(PlayRequest request);
        void Play();
        void Pause();
        void Seek(double seconds);
        void Stop();
        void SelectAudioTrack(int index);
        /// <summary>-1 turns subtitles off.</summary>
        void SelectSubtitleTrack(int index);
        /// <summary>Call once per frame.</summary>
        void Tick();
    }
}
