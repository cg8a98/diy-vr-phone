package com.diyvr.pcvr;

import android.graphics.SurfaceTexture;
import android.media.MediaCodec;
import android.media.MediaFormat;
import android.opengl.GLES11Ext;
import android.opengl.GLES20;
import android.opengl.GLES30;
import android.os.Handler;
import android.os.HandlerThread;
import android.view.Surface;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.FloatBuffer;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * The PC's video: MediaCodec decodes onto a SurfaceTexture; each new picture is drawn once into one of three ordinary RGBA
 * textures that Unity shows. Three, and never the one shown last, so Unity can pair a picture with the head pose it was
 * rendered for without it being overwritten while still on screen. The presentation time carries the frame's timestamp.
 *
 * render*() run on UNITY'S RENDER THREAD (GL context current), everything that touches GL state saves and restores it
 * (same rules as the cinema's GlBlitter). configure/stopCodec: Unity main thread. queueInput/takeDecodedUs: feeder thread.
 */
public final class PcVrVideoDecoder {
    private static final int SLOTS = 3;
    private static final String VERTEX =
            "#version 300 es\n"
            + "layout(location=0) in vec2 aPos;\n"
            + "uniform mat4 uMatrix;\n"
            + "out vec2 vUv;\n"
            + "void main() {\n"
            + "  vUv = (uMatrix * vec4(aPos * 0.5 + 0.5, 0.0, 1.0)).xy;\n"
            + "  gl_Position = vec4(aPos, 0.0, 1.0);\n"
            + "}\n";
    private static final String FRAGMENT =
            "#version 300 es\n"
            + "#extension GL_OES_EGL_image_external_essl3 : require\n"
            + "precision mediump float;\n"
            + "uniform samplerExternalOES uVideo;\n"
            + "in vec2 vUv;\n"
            + "out vec4 outColor;\n"
            + "void main() { outColor = texture(uVideo, vUv); }\n";

    private static final int GL_TEXTURE_BINDING_EXTERNAL_OES = 0x8D67;
    private static final int GL_VERTEX_ARRAY_BINDING = 0x85B5;
    private static final int GL_DRAW_FRAMEBUFFER_BINDING = 0x8CA6;
    private static final int GL_READ_FRAMEBUFFER_BINDING = 0x8CAA;
    private static final int GL_SAMPLER_BINDING = 0x8919;
    private static final int GL_PIXEL_UNPACK_BUFFER_BINDING = 0x88EF;

    private final int width;
    private final int height;
    private final float[] matrix = new float[16];
    private final int[] one = new int[1];
    private final int[] viewport = new int[4];
    private final boolean[] mask = new boolean[4];
    private final int[] textures = new int[SLOTS];
    private int oesTexture, program, matrixLocation, vao, vbo, fbo;
    private int shown = -1;
    private SurfaceTexture surfaceTexture;
    private volatile Surface surface;
    private final AtomicInteger framesPending = new AtomicInteger();
    private HandlerThread callbackThread;
    private Handler handler;

    /** (timestamp in microseconds << 2) | slot of the newest drawn picture, or -1. */
    private volatile long published = -1;
    private volatile String error = "";
    private volatile int errorCount;

    private volatile MediaCodec codec;
    private final LinkedBlockingQueue<Integer> freeInputs = new LinkedBlockingQueue<>();
    private final ConcurrentLinkedQueue<Long> decoded = new ConcurrentLinkedQueue<>();
    private final Object codecLock = new Object();

    // Saved GL state.
    private int sDrawFbo, sReadFbo, sProgram, sActive, sTex2d, sTexExternal, sVao, sArray, sSampler, sUnpack;
    private boolean sBlend, sDepth, sCull, sScissor, sStencil;

    public PcVrVideoDecoder(int width, int height) {
        this.width = width;
        this.height = height;
        callbackThread = new HandlerThread("PcVrVideo");
        callbackThread.start();
        handler = new Handler(callbackThread.getLooper());
    }

    public boolean isReady() { return surface != null; }
    public long getPublished() { return published; }
    public int getTextureId(int slot) { return slot >= 0 && slot < SLOTS ? textures[slot] : 0; }
    public String getError() { return error; }
    public int getErrorCount() { return errorCount; }

    private void fail(String message) {
        error = message;
        errorCount++;
    }

    // ---- render thread ------------------------------------------------------------------------------------------

    public void renderInit() {
        try {
            save();
            try {
                GLES20.glGenTextures(1, one, 0);
                oesTexture = one[0];
                GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
                GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, oesTexture);
                parameters(GLES11Ext.GL_TEXTURE_EXTERNAL_OES);
                for (int i = 0; i < SLOTS; i++) {
                    GLES20.glGenTextures(1, one, 0);
                    textures[i] = one[0];
                    GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, textures[i]);
                    GLES30.glTexImage2D(GLES20.GL_TEXTURE_2D, 0, GLES30.GL_RGBA8, width, height, 0, GLES20.GL_RGBA,
                            GLES20.GL_UNSIGNED_BYTE, null);
                    parameters(GLES20.GL_TEXTURE_2D);
                }
                program = link();
                if (program == 0) {
                    fail("video shader did not compile");
                    return;
                }
                matrixLocation = GLES20.glGetUniformLocation(program, "uMatrix");
                float[] quad = {-1f, -1f, 1f, -1f, -1f, 1f, 1f, 1f};
                FloatBuffer fb = ByteBuffer.allocateDirect(quad.length * 4).order(ByteOrder.nativeOrder()).asFloatBuffer();
                fb.put(quad).position(0);
                GLES30.glGenVertexArrays(1, one, 0);
                vao = one[0];
                GLES20.glGenBuffers(1, one, 0);
                vbo = one[0];
                GLES30.glBindVertexArray(vao);
                GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, vbo);
                GLES20.glBufferData(GLES20.GL_ARRAY_BUFFER, quad.length * 4, fb, GLES20.GL_STATIC_DRAW);
                GLES20.glEnableVertexAttribArray(0);
                GLES20.glVertexAttribPointer(0, 2, GLES20.GL_FLOAT, false, 0, 0);
                GLES20.glGenFramebuffers(1, one, 0);
                fbo = one[0];

                surfaceTexture = new SurfaceTexture(oesTexture);
                surfaceTexture.setDefaultBufferSize(width, height);
                surfaceTexture.setOnFrameAvailableListener(new SurfaceTexture.OnFrameAvailableListener() {
                    @Override
                    public void onFrameAvailable(SurfaceTexture st) {
                        framesPending.incrementAndGet();
                    }
                }, handler);
                surface = new Surface(surfaceTexture);
            } finally {
                restore();
            }
        } catch (Throwable t) {
            fail("video setup failed: " + t);
        }
    }

    /** Once per Unity frame. Older pictures are skipped: SurfaceTexture hands over the newest one. */
    public void renderUpdate() {
        try {
            if (surface == null || framesPending.getAndSet(0) == 0) {
                return;
            }
            save();
            try {
                GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
                surfaceTexture.updateTexImage();
                surfaceTexture.getTransformMatrix(matrix);
                long us = surfaceTexture.getTimestamp() / 1000L;
                int slot = (shown + 1) % SLOTS;
                GLES20.glDisable(GLES20.GL_BLEND);
                GLES20.glDisable(GLES20.GL_DEPTH_TEST);
                GLES20.glDisable(GLES20.GL_CULL_FACE);
                GLES20.glDisable(GLES20.GL_SCISSOR_TEST);
                GLES20.glDisable(GLES20.GL_STENCIL_TEST);
                GLES20.glColorMask(true, true, true, true);
                GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, fbo);
                GLES20.glFramebufferTexture2D(GLES20.GL_FRAMEBUFFER, GLES20.GL_COLOR_ATTACHMENT0, GLES20.GL_TEXTURE_2D,
                        textures[slot], 0);
                GLES20.glViewport(0, 0, width, height);
                GLES20.glUseProgram(program);
                GLES20.glUniformMatrix4fv(matrixLocation, 1, false, matrix, 0);
                GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, oesTexture);
                GLES30.glBindVertexArray(vao);
                GLES20.glDrawArrays(GLES20.GL_TRIANGLE_STRIP, 0, 4);
                shown = slot;
                published = (us << 2) | slot;
            } finally {
                restore();
            }
        } catch (Throwable t) {
            fail("video drawing failed: " + t);
        }
    }

    public void renderRelease() {
        try {
            if (surface != null) {
                surface.release();
                surface = null;
            }
            if (surfaceTexture != null) {
                surfaceTexture.setOnFrameAvailableListener(null);
                surfaceTexture.release();
                surfaceTexture = null;
            }
            save();
            try {
                for (int i = 0; i < SLOTS; i++) {
                    deleteTexture(textures[i]);
                    textures[i] = 0;
                }
                deleteTexture(oesTexture);
                one[0] = fbo;
                GLES20.glDeleteFramebuffers(1, one, 0);
                one[0] = vbo;
                GLES20.glDeleteBuffers(1, one, 0);
                one[0] = vao;
                GLES30.glDeleteVertexArrays(1, one, 0);
                GLES20.glDeleteProgram(program);
                oesTexture = fbo = vbo = vao = program = 0;
            } finally {
                restore();
            }
        } catch (Throwable t) {
            fail("video release failed: " + t);
        } finally {
            if (callbackThread != null) {
                callbackThread.quitSafely();
                callbackThread = null;
            }
        }
    }

    private void deleteTexture(int texture) {
        one[0] = texture;
        GLES20.glDeleteTextures(1, one, 0); // 0 is silently ignored
    }

    private static void parameters(int target) {
        GLES20.glTexParameteri(target, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR);
        GLES20.glTexParameteri(target, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR);
        GLES20.glTexParameteri(target, GLES20.GL_TEXTURE_WRAP_S, GLES20.GL_CLAMP_TO_EDGE);
        GLES20.glTexParameteri(target, GLES20.GL_TEXTURE_WRAP_T, GLES20.GL_CLAMP_TO_EDGE);
    }

    private int get(int name) {
        GLES20.glGetIntegerv(name, one, 0);
        return one[0];
    }

    private void save() {
        sDrawFbo = get(GL_DRAW_FRAMEBUFFER_BINDING);
        sReadFbo = get(GL_READ_FRAMEBUFFER_BINDING);
        sProgram = get(GLES20.GL_CURRENT_PROGRAM);
        sActive = get(GLES20.GL_ACTIVE_TEXTURE);
        GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
        sTex2d = get(GLES20.GL_TEXTURE_BINDING_2D);
        sTexExternal = get(GL_TEXTURE_BINDING_EXTERNAL_OES);
        sSampler = get(GL_SAMPLER_BINDING);
        GLES30.glBindSampler(0, 0); // Unity's sampler object would override the video texture's settings (reads black)
        sUnpack = get(GL_PIXEL_UNPACK_BUFFER_BINDING);
        GLES20.glBindBuffer(GLES30.GL_PIXEL_UNPACK_BUFFER, 0);
        GLES20.glActiveTexture(sActive);
        sVao = get(GL_VERTEX_ARRAY_BINDING);
        sArray = get(GLES20.GL_ARRAY_BUFFER_BINDING);
        GLES20.glGetIntegerv(GLES20.GL_VIEWPORT, viewport, 0);
        GLES20.glGetBooleanv(GLES20.GL_COLOR_WRITEMASK, mask, 0);
        sBlend = GLES20.glIsEnabled(GLES20.GL_BLEND);
        sDepth = GLES20.glIsEnabled(GLES20.GL_DEPTH_TEST);
        sCull = GLES20.glIsEnabled(GLES20.GL_CULL_FACE);
        sScissor = GLES20.glIsEnabled(GLES20.GL_SCISSOR_TEST);
        sStencil = GLES20.glIsEnabled(GLES20.GL_STENCIL_TEST);
    }

    private void restore() {
        GLES30.glBindVertexArray(sVao);
        GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, sArray);
        GLES20.glBindBuffer(GLES30.GL_PIXEL_UNPACK_BUFFER, sUnpack);
        GLES30.glBindSampler(0, sSampler);
        GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
        GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, sTex2d);
        GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, sTexExternal);
        GLES20.glActiveTexture(sActive);
        GLES20.glUseProgram(sProgram);
        GLES30.glBindFramebuffer(GLES30.GL_DRAW_FRAMEBUFFER, sDrawFbo);
        GLES30.glBindFramebuffer(GLES30.GL_READ_FRAMEBUFFER, sReadFbo);
        GLES20.glViewport(viewport[0], viewport[1], viewport[2], viewport[3]);
        GLES20.glColorMask(mask[0], mask[1], mask[2], mask[3]);
        set(GLES20.GL_BLEND, sBlend);
        set(GLES20.GL_DEPTH_TEST, sDepth);
        set(GLES20.GL_CULL_FACE, sCull);
        set(GLES20.GL_SCISSOR_TEST, sScissor);
        set(GLES20.GL_STENCIL_TEST, sStencil);
    }

    private static void set(int cap, boolean on) {
        if (on) GLES20.glEnable(cap); else GLES20.glDisable(cap);
    }

    private static int link() {
        int v = compile(GLES20.GL_VERTEX_SHADER, VERTEX);
        int f = compile(GLES20.GL_FRAGMENT_SHADER, FRAGMENT);
        if (v == 0 || f == 0) return 0;
        int p = GLES20.glCreateProgram();
        GLES20.glAttachShader(p, v);
        GLES20.glAttachShader(p, f);
        GLES20.glLinkProgram(p);
        int[] ok = new int[1];
        GLES20.glGetProgramiv(p, GLES20.GL_LINK_STATUS, ok, 0);
        GLES20.glDeleteShader(v);
        GLES20.glDeleteShader(f);
        if (ok[0] != 0) return p;
        GLES20.glDeleteProgram(p);
        return 0;
    }

    private static int compile(int type, String source) {
        int s = GLES20.glCreateShader(type);
        GLES20.glShaderSource(s, source);
        GLES20.glCompileShader(s);
        int[] ok = new int[1];
        GLES20.glGetShaderiv(s, GLES20.GL_COMPILE_STATUS, ok, 0);
        if (ok[0] != 0) return s;
        GLES20.glDeleteShader(s);
        return 0;
    }

    // ---- codec ----------------------------------------------------------------------------------------------------

    /** Main thread, once isReady(). Returns an error text, or null on success. */
    public String configure(String mime, byte[] setup) {
        stopCodec();
        MediaCodec c = null;
        try {
            Surface target = surface;
            if (target == null) return "no video surface";
            c = MediaCodec.createDecoderByType(mime);
            MediaFormat format = MediaFormat.createVideoFormat(mime, width, height);
            format.setByteBuffer("csd-0", ByteBuffer.wrap(setup));
            format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 4 * 1024 * 1024);
            format.setInteger("low-latency", 1); // MediaFormat.KEY_LOW_LATENCY (Android 11+); ignored elsewhere
            format.setInteger("vendor.qti-ext-dec-low-latency.enable", 1);
            format.setInteger("priority", 0); // real time
            format.setInteger("operating-rate", Short.MAX_VALUE);
            c.setCallback(new MediaCodec.Callback() {
                @Override
                public void onInputBufferAvailable(MediaCodec mc, int index) {
                    if (mc == codec) freeInputs.add(index);
                }

                @Override
                public void onOutputBufferAvailable(MediaCodec mc, int index, MediaCodec.BufferInfo info) {
                    synchronized (codecLock) {
                        if (mc != codec) return;
                        try {
                            // The render timestamp becomes the SurfaceTexture's timestamp: it identifies the frame.
                            mc.releaseOutputBuffer(index, info.presentationTimeUs * 1000L);
                            decoded.add(info.presentationTimeUs);
                        } catch (IllegalStateException e) {
                            fail("decoder output: " + e.getMessage());
                        }
                    }
                }

                @Override
                public void onError(MediaCodec mc, MediaCodec.CodecException e) {
                    if (mc == codec) fail("decoder: " + e.getDiagnosticInfo());
                }

                @Override
                public void onOutputFormatChanged(MediaCodec mc, MediaFormat f) {
                }
            }, handler);
            c.configure(format, target, null, 0);
            codec = c; // before start: the callbacks check it
            c.start();
            return null;
        } catch (Throwable t) {
            codec = null;
            if (c != null) c.release();
            return "decoder could not start: " + t;
        }
    }

    /** Feeder thread. 0 = queued, 1 = no free input buffer yet (try again), 2 = failed. */
    public int queueInput(ByteBuffer data, int size, long timestampUs) {
        try {
            Integer index = freeInputs.poll(5, TimeUnit.MILLISECONDS);
            if (index == null) return 1;
            synchronized (codecLock) {
                MediaCodec c = codec;
                if (c == null) return 2;
                ByteBuffer input = c.getInputBuffer(index);
                if (input == null || input.capacity() < size) {
                    freeInputs.add(index);
                    return 2;
                }
                data.position(0);
                data.limit(size);
                input.clear();
                input.put(data);
                data.clear();
                c.queueInputBuffer(index, 0, size, timestampUs, 0);
                return 0;
            }
        } catch (InterruptedException e) {
            return 1;
        } catch (Throwable t) {
            fail("decoder input: " + t);
            return 2;
        }
    }

    /** Feeder thread: the next decoded frame's timestamp in microseconds, or -1. */
    public long takeDecodedUs() {
        Long us = decoded.poll();
        return us == null ? -1 : us;
    }

    public void stopCodec() {
        MediaCodec c;
        synchronized (codecLock) {
            c = codec;
            codec = null;
        }
        freeInputs.clear();
        decoded.clear();
        if (c != null) {
            try {
                c.stop();
            } catch (IllegalStateException ignored) {
                // already in the error state
            }
            c.release();
        }
    }
}
