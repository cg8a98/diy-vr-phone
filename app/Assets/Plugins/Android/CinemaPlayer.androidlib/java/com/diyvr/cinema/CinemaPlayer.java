package com.diyvr.cinema;

import android.app.Activity;
import android.content.Context;
import android.net.Uri;
import android.os.Handler;
import android.os.Looper;
import android.view.Surface;

import androidx.annotation.OptIn;
import androidx.media3.common.C;
import androidx.media3.common.AudioAttributes;
import androidx.media3.common.Format;
import androidx.media3.common.MediaItem;
import androidx.media3.common.PlaybackException;
import androidx.media3.common.Player;
import androidx.media3.common.TrackSelectionOverride;
import androidx.media3.common.Tracks;
import androidx.media3.common.VideoSize;
import androidx.media3.common.text.Cue;
import androidx.media3.common.text.CueGroup;
import androidx.media3.common.util.UnstableApi;
import androidx.media3.datasource.DataSource;
import androidx.media3.datasource.DefaultDataSource;
import androidx.media3.datasource.DefaultHttpDataSource;
import androidx.media3.exoplayer.DefaultRenderersFactory;
import androidx.media3.exoplayer.ExoPlayer;
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/**
 * Thin wrapper around AndroidX Media3 ExoPlayer (Apache 2.0) for the cinema. Unity talks to it through
 * AndroidJavaObject. ExoPlayer is only touched on the Android main thread; Unity reads the volatile snapshot fields,
 * which a 4 Hz tick keeps fresh. The video goes decoder -> SurfaceTexture (GlBlitter, render thread) -> Unity texture.
 */
@OptIn(markerClass = UnstableApi.class)
public final class CinemaPlayer {
    // Mirrors Player.STATE_* so the Unity side needs no Media3 knowledge.
    public static final int STATE_IDLE = 1;
    public static final int STATE_BUFFERING = 2;
    public static final int STATE_READY = 3;
    public static final int STATE_ENDED = 4;

    private final Context context;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final GlBlitter blitter = new GlBlitter();
    private ExoPlayer player;
    private Surface surface;

    private final List<int[]> audioMap = new ArrayList<>();
    private final List<int[]> textMap = new ArrayList<>();

    private volatile int exoState = STATE_IDLE;
    private volatile boolean playWhenReady;
    private volatile long positionMs;
    private volatile long durationMs;
    private volatile long bufferedMs;
    private volatile int videoWidth;
    private volatile int videoHeight;
    private volatile float videoAspect = 1.7777f;
    private volatile String error = "";
    private volatile int errorRevision;
    private volatile String cue = "";
    private volatile int cueRevision;
    private volatile String tracks = "";
    private volatile int tracksRevision;
    private volatile boolean glReady;
    private volatile String glError = "";
    private volatile boolean disposed;

    private final Runnable tick = new Runnable() {
        @Override
        public void run() {
            if (player != null) {
                positionMs = player.getCurrentPosition();
                long d = player.getDuration();
                durationMs = d == C.TIME_UNSET ? 0 : d;
                bufferedMs = player.getBufferedPosition();
            }
            if (!disposed) {
                main.postDelayed(this, 250);
            }
        }
    };

    public CinemaPlayer(Activity activity) {
        context = activity.getApplicationContext();
        main.post(tick);
    }

    // ---- render thread (called through GL.IssuePluginEvent) -------------------------------------------------

    /** Render thread: creates the SurfaceTexture and hands its Surface to the player. */
    public void renderInit() {
        try {
            String problem = blitter.init(main);
            if (problem != null) {
                glError = problem;
                return;
            }
            glReady = true;
            main.post(new Runnable() {
                @Override
                public void run() {
                    surface = blitter.getSurface();
                    applySurface();
                }
            });
        } catch (Throwable t) {
            glError = "render thread setup failed: " + t;
        }
    }

    /** Render thread, once per Unity frame: picks up a new video frame if there is one. */
    public void renderUpdate() {
        try {
            if (!glReady || disposed) {
                return;
            }
            if (videoWidth > 0 && videoHeight > 0) {
                blitter.setOutputSize(videoWidth, videoHeight);
            }
            blitter.drawIfNewFrame();
        } catch (Throwable t) {
            glError = "render thread update failed: " + t;
        }
    }

    /** Render thread: frees the GL objects. */
    public void renderRelease() {
        try {
            blitter.release();
        } catch (Throwable t) {
            glError = "render thread release failed: " + t;
        }
        glReady = false;
    }

    // ---- Unity main thread ------------------------------------------------------------------------------------

    /** headers: lines of "Name: value". startMs: where to begin. */
    public void open(final String url, final String headers, final long startMs) {
        main.post(new Runnable() {
            @Override
            public void run() {
                try {
                    openOnMain(url, headers, startMs);
                } catch (Throwable t) {
                    setError("could not start the player: " + t);
                }
            }
        });
    }

    private void openOnMain(String url, String headers, long startMs) {
        releasePlayer();
        error = "";
        cue = "";
        cueRevision++;
        tracks = "";
        tracksRevision++;
        videoWidth = 0;
        videoHeight = 0;
        positionMs = 0;
        durationMs = 0;
        bufferedMs = 0;

        Map<String, String> map = new HashMap<>();
        if (headers != null) {
            for (String line : headers.split("\n")) {
                int colon = line.indexOf(':');
                if (colon > 0) {
                    map.put(line.substring(0, colon).trim(), line.substring(colon + 1).trim());
                }
            }
        }
        DefaultHttpDataSource.Factory http = new DefaultHttpDataSource.Factory()
                .setDefaultRequestProperties(map)
                .setAllowCrossProtocolRedirects(false)
                .setConnectTimeoutMs(15000)
                .setReadTimeoutMs(20000);
        final DefaultDataSource.Factory base = new DefaultDataSource.Factory(context, http);
        DataSource.Factory guarded = new DataSource.Factory() {
            @Override
            public DataSource createDataSource() {
                return new GuardedDataSource(base.createDataSource());
            }
        };

        DefaultRenderersFactory renderers = new DefaultRenderersFactory(context)
                .setEnableDecoderFallback(true)
                .setExtensionRendererMode(DefaultRenderersFactory.EXTENSION_RENDERER_MODE_OFF);
        player = new ExoPlayer.Builder(context, renderers)
                .setMediaSourceFactory(new DefaultMediaSourceFactory(guarded))
                .setHandleAudioBecomingNoisy(true)
                .build();
        // true = ExoPlayer asks Android for audio focus, pauses when another app takes it and when it is lost.
        player.setAudioAttributes(new AudioAttributes.Builder()
                .setUsage(C.USAGE_MEDIA).setContentType(C.AUDIO_CONTENT_TYPE_MOVIE).build(), true);
        player.addListener(new Player.Listener() {
            @Override
            public void onPlaybackStateChanged(int state) {
                exoState = state;
            }

            @Override
            public void onPlayWhenReadyChanged(boolean ready, int reason) {
                playWhenReady = ready;
            }

            @Override
            public void onPlayerError(PlaybackException e) {
                setError(e.getErrorCodeName() + ": " + e.getMessage());
            }

            @Override
            public void onVideoSizeChanged(VideoSize size) {
                int w = size.width;
                int h = size.height;
                if (size.unappliedRotationDegrees == 90 || size.unappliedRotationDegrees == 270) {
                    int t = w; w = h; h = t;
                }
                videoAspect = h > 0 ? (w * (size.pixelWidthHeightRatio > 0 ? size.pixelWidthHeightRatio : 1f)) / h : 1.7777f;
                videoWidth = w;
                videoHeight = h;
            }

            @Override
            public void onCues(CueGroup group) {
                StringBuilder sb = new StringBuilder();
                for (Cue c : group.cues) {
                    if (c.text != null) {
                        if (sb.length() > 0) sb.append('\n');
                        sb.append(c.text.toString());
                    }
                }
                cue = sb.toString();
                cueRevision++;
            }

            @Override
            public void onTracksChanged(Tracks t) {
                publishTracks(t);
            }
        });
        applySurface();
        player.setMediaItem(MediaItem.fromUri(Uri.parse(url)), Math.max(0, startMs));
        player.prepare();
        player.setPlayWhenReady(true);
        playWhenReady = true;
    }

    private void applySurface() {
        if (player != null && surface != null) {
            player.setVideoSurface(surface);
        }
    }

    private void setError(String message) {
        error = message == null ? "unknown error" : message;
        errorRevision++;
    }

    public void play() { main.post(new Runnable() { public void run() { if (player != null) { player.play(); playWhenReady = true; } } }); }
    public void pause() { main.post(new Runnable() { public void run() { if (player != null) { player.pause(); playWhenReady = false; } } }); }

    public void seekTo(final long ms) {
        main.post(new Runnable() { public void run() { if (player != null) player.seekTo(Math.max(0, ms)); } });
    }

    public void stop() {
        main.post(new Runnable() { public void run() { releasePlayer(); exoState = STATE_IDLE; } });
    }

    /** index = position in the audio list from getTracks(). */
    public void selectAudio(final int index) {
        main.post(new Runnable() {
            public void run() {
                if (player == null || index < 0 || index >= audioMap.size()) return;
                override(audioMap.get(index), C.TRACK_TYPE_AUDIO);
            }
        });
    }

    /** index = position in the subtitle list; -1 switches subtitles off. */
    public void selectText(final int index) {
        main.post(new Runnable() {
            public void run() {
                if (player == null) return;
                if (index < 0 || index >= textMap.size()) {
                    player.setTrackSelectionParameters(player.getTrackSelectionParameters().buildUpon()
                            .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true).build());
                    cue = "";
                    cueRevision++;
                    return;
                }
                override(textMap.get(index), C.TRACK_TYPE_TEXT);
            }
        });
    }

    private void override(int[] where, int type) {
        List<Tracks.Group> groups = player.getCurrentTracks().getGroups();
        if (where[0] >= groups.size()) return;
        Tracks.Group g = groups.get(where[0]);
        player.setTrackSelectionParameters(player.getTrackSelectionParameters().buildUpon()
                .setTrackTypeDisabled(type, false)
                .setOverrideForType(new TrackSelectionOverride(g.getMediaTrackGroup(), where[1])).build());
    }

    private void publishTracks(Tracks t) {
        audioMap.clear();
        textMap.clear();
        StringBuilder sb = new StringBuilder();
        List<Tracks.Group> groups = t.getGroups();
        for (int gi = 0; gi < groups.size(); gi++) {
            Tracks.Group g = groups.get(gi);
            int type = g.getType();
            if (type != C.TRACK_TYPE_AUDIO && type != C.TRACK_TYPE_TEXT) continue;
            for (int ti = 0; ti < g.length; ti++) {
                if (!g.isTrackSupported(ti)) continue;
                Format f = g.getTrackFormat(ti);
                boolean audio = type == C.TRACK_TYPE_AUDIO;
                List<int[]> map = audio ? audioMap : textMap;
                map.add(new int[] {gi, ti});
                String label = f.label != null ? f.label : "";
                String lang = f.language != null ? f.language : "";
                String detail = audio
                        ? (f.sampleMimeType != null ? f.sampleMimeType.replace("audio/", "") : "") + (f.channelCount > 0 ? " " + f.channelCount + "ch" : "")
                        : "";
                sb.append(audio ? 'A' : 'T').append('\t').append(map.size() - 1).append('\t')
                        .append(g.isTrackSelected(ti) ? 1 : 0).append('\t')
                        .append(clean(lang)).append('\t').append(clean(label)).append('\t').append(clean(detail)).append('\n');
            }
        }
        tracks = sb.toString();
        tracksRevision++;
    }

    private static String clean(String s) {
        return s.replace('\t', ' ').replace('\n', ' ');
    }

    private void releasePlayer() {
        if (player != null) {
            player.release();
            player = null;
        }
    }

    /** Frees the player (not the GL objects; those go with renderRelease on the render thread). */
    public void dispose() {
        disposed = true;
        main.post(new Runnable() { public void run() { releasePlayer(); main.removeCallbacksAndMessages(null); } });
    }

    // ---- snapshot, read by Unity ------------------------------------------------------------------------------
    public int getExoState() { return exoState; }
    public boolean getPlayWhenReady() { return playWhenReady; }
    public long getPositionMs() { return positionMs; }
    public long getDurationMs() { return durationMs; }
    public long getBufferedMs() { return bufferedMs; }
    public int getVideoWidth() { return videoWidth; }
    public int getVideoHeight() { return videoHeight; }
    public float getVideoAspect() { return videoAspect; }
    public String getError() { return error; }
    public int getErrorRevision() { return errorRevision; }
    public String getCue() { return cue; }
    public int getCueRevision() { return cueRevision; }
    public String getTracks() { return tracks; }
    public int getTracksRevision() { return tracksRevision; }
    public boolean isGlReady() { return glReady; }
    public String getGlError() { return glError; }
    public int getTextureId() { return blitter.getOutTexture(); }
    public int getTextureWidth() { return blitter.getOutWidth(); }
    public int getTextureHeight() { return blitter.getOutHeight(); }
    public int getTextureVersion() { return blitter.getTextureVersion(); }
}
