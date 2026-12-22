package com.diyvr.cinema;

import android.graphics.SurfaceTexture;
import android.opengl.GLES11Ext;
import android.opengl.GLES20;
import android.opengl.GLES30;
import android.os.Handler;
import android.view.Surface;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.FloatBuffer;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * Everything here runs on UNITY'S RENDER THREAD (called from a GL.IssuePluginEvent callback), where Unity's OpenGL ES 3
 * context is current. The hardware decoder writes frames into a SurfaceTexture (an "external" OES texture); each new
 * frame is drawn once into an ordinary RGBA texture that Unity wraps with Texture2D.CreateExternalTexture. No frame
 * ever goes through the CPU.
 *
 * Unity, ARCore and MediaPipe share this context and Unity caches GL state, so every piece of state touched here is
 * saved first and put back afterwards.
 */
public final class GlBlitter {
    private static final String VERTEX =
            "#version 300 es\n"
            + "layout(location=0) in vec2 aPos;\n"
            + "uniform mat4 uMatrix;\n"
            + "out vec2 vUv;\n"
            + "void main() {\n"
            + "  vec2 uv = aPos * 0.5 + 0.5;\n"
            + "  vUv = (uMatrix * vec4(uv, 0.0, 1.0)).xy;\n"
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

    private final AtomicBoolean frameAvailable = new AtomicBoolean(false);
    private final float[] matrix = new float[16];
    private final int[] ints = new int[4];
    private final boolean[] colorMask = new boolean[4];

    private int oesTexture;
    private int program;
    private int matrixLocation;
    private int vao;
    private int vbo;
    private int fbo;
    private volatile int outTexture;
    private int staleTexture;
    private volatile int outWidth;
    private volatile int outHeight;
    private volatile int textureVersion;
    private SurfaceTexture surfaceTexture;
    private Surface surface;

    public Surface getSurface() { return surface; }
    public int getOutTexture() { return outTexture; }
    public int getOutWidth() { return outWidth; }
    public int getOutHeight() { return outHeight; }
    public int getTextureVersion() { return textureVersion; }
    public boolean isReady() { return surface != null; }

    /** Creates the GL objects and the SurfaceTexture. Returns an error text, or null on success. */
    public String init(Handler handler) {
        State saved = State.save(this);
        try {
            GLES20.glGetError();
            int[] tex = new int[1];
            GLES20.glGenTextures(1, tex, 0);
            oesTexture = tex[0];
            GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
            GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, oesTexture);
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR);
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR);
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_WRAP_S, GLES20.GL_CLAMP_TO_EDGE);
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_WRAP_T, GLES20.GL_CLAMP_TO_EDGE);

            program = link(VERTEX, FRAGMENT);
            if (program == 0) {
                return "video shader did not compile";
            }
            matrixLocation = GLES20.glGetUniformLocation(program, "uMatrix");

            float[] quad = {-1f, -1f, 1f, -1f, -1f, 1f, 1f, 1f};
            FloatBuffer fb = ByteBuffer.allocateDirect(quad.length * 4).order(ByteOrder.nativeOrder()).asFloatBuffer();
            fb.put(quad).position(0);
            GLES30.glGenVertexArrays(1, ints, 0);
            vao = ints[0];
            GLES20.glGenBuffers(1, ints, 0);
            vbo = ints[0];
            GLES30.glBindVertexArray(vao);
            GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, vbo);
            GLES20.glBufferData(GLES20.GL_ARRAY_BUFFER, quad.length * 4, fb, GLES20.GL_STATIC_DRAW);
            GLES20.glEnableVertexAttribArray(0);
            GLES20.glVertexAttribPointer(0, 2, GLES20.GL_FLOAT, false, 0, 0);

            GLES20.glGenFramebuffers(1, ints, 0);
            fbo = ints[0];

            surfaceTexture = new SurfaceTexture(oesTexture);
            surfaceTexture.setDefaultBufferSize(1920, 1080);
            surfaceTexture.setOnFrameAvailableListener(new SurfaceTexture.OnFrameAvailableListener() {
                @Override
                public void onFrameAvailable(SurfaceTexture st) {
                    frameAvailable.set(true);
                }
            }, handler);
            surface = new Surface(surfaceTexture);
            return null;
        } catch (RuntimeException e) {
            return "video GL setup failed: " + e.getMessage();
        } finally {
            saved.restore(this);
        }
    }

    /** Makes the output texture the given size (a new texture, so the C# side wraps it again). */
    public void setOutputSize(int width, int height) {
        width = Math.max(16, Math.min(width, 4096));
        height = Math.max(16, Math.min(height, 4096));
        if (width == outWidth && height == outHeight && outTexture != 0) {
            return;
        }
        State saved = State.save(this);
        try {
            if (staleTexture != 0) {
                ints[0] = staleTexture;
                GLES20.glDeleteTextures(1, ints, 0); // the one from two resizes ago; Unity switched away long since
            }
            staleTexture = outTexture;
            GLES20.glGenTextures(1, ints, 0);
            outTexture = ints[0];
            GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
            GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, outTexture);
            GLES30.glTexImage2D(GLES20.GL_TEXTURE_2D, 0, GLES30.GL_RGBA8, width, height, 0, GLES20.GL_RGBA,
                    GLES20.GL_UNSIGNED_BYTE, null);
            GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR);
            GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR);
            GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_WRAP_S, GLES20.GL_CLAMP_TO_EDGE);
            GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_WRAP_T, GLES20.GL_CLAMP_TO_EDGE);
            GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, fbo);
            GLES20.glFramebufferTexture2D(GLES20.GL_FRAMEBUFFER, GLES20.GL_COLOR_ATTACHMENT0, GLES20.GL_TEXTURE_2D,
                    outTexture, 0);
            outWidth = width;
            outHeight = height;
            textureVersion = textureVersion + 1;
            if (surfaceTexture != null) {
                surfaceTexture.setDefaultBufferSize(width, height);
            }
        } finally {
            saved.restore(this);
        }
    }

    /** Draws the newest decoded frame into the output texture. Returns true when there was a new frame. */
    public boolean drawIfNewFrame() {
        if (surfaceTexture == null || outTexture == 0 || !frameAvailable.getAndSet(false)) {
            return false;
        }
        State saved = State.save(this);
        try {
            // updateTexImage binds to whichever unit is active, so choose unit 0 first (the one that is restored).
            GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
            surfaceTexture.updateTexImage();
            surfaceTexture.getTransformMatrix(matrix);

            GLES20.glDisable(GLES20.GL_BLEND);
            GLES20.glDisable(GLES20.GL_DEPTH_TEST);
            GLES20.glDisable(GLES20.GL_CULL_FACE);
            GLES20.glDisable(GLES20.GL_SCISSOR_TEST);
            GLES20.glDisable(GLES20.GL_STENCIL_TEST);
            GLES20.glColorMask(true, true, true, true);
            GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, fbo);
            GLES20.glViewport(0, 0, outWidth, outHeight);
            GLES20.glUseProgram(program);
            GLES20.glUniformMatrix4fv(matrixLocation, 1, false, matrix, 0);
            GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, oesTexture);
            GLES30.glBindVertexArray(vao);
            GLES20.glDrawArrays(GLES20.GL_TRIANGLE_STRIP, 0, 4);
            return true;
        } finally {
            saved.restore(this);
        }
    }

    public void release() {
        if (surface != null) {
            surface.release();
            surface = null;
        }
        if (surfaceTexture != null) {
            surfaceTexture.setOnFrameAvailableListener(null);
            surfaceTexture.release();
            surfaceTexture = null;
        }
        State saved = State.save(this);
        try {
            deleteTexture(oesTexture);
            deleteTexture(outTexture);
            deleteTexture(staleTexture);
            oesTexture = outTexture = staleTexture = 0;
            if (fbo != 0) {
                ints[0] = fbo;
                GLES20.glDeleteFramebuffers(1, ints, 0);
                fbo = 0;
            }
            if (vbo != 0) {
                ints[0] = vbo;
                GLES20.glDeleteBuffers(1, ints, 0);
                vbo = 0;
            }
            if (vao != 0) {
                ints[0] = vao;
                GLES30.glDeleteVertexArrays(1, ints, 0);
                vao = 0;
            }
            if (program != 0) {
                GLES20.glDeleteProgram(program);
                program = 0;
            }
        } finally {
            saved.restore(this);
        }
    }

    private void deleteTexture(int tex) {
        if (tex != 0) {
            ints[0] = tex;
            GLES20.glDeleteTextures(1, ints, 0);
        }
    }

    private static int link(String vertexSource, String fragmentSource) {
        int v = compile(GLES20.GL_VERTEX_SHADER, vertexSource);
        int f = compile(GLES20.GL_FRAGMENT_SHADER, fragmentSource);
        if (v == 0 || f == 0) {
            return 0;
        }
        int p = GLES20.glCreateProgram();
        GLES20.glAttachShader(p, v);
        GLES20.glAttachShader(p, f);
        GLES20.glLinkProgram(p);
        int[] ok = new int[1];
        GLES20.glGetProgramiv(p, GLES20.GL_LINK_STATUS, ok, 0);
        GLES20.glDeleteShader(v);
        GLES20.glDeleteShader(f);
        if (ok[0] == 0) {
            GLES20.glDeleteProgram(p);
            return 0;
        }
        return p;
    }

    private static int compile(int type, String source) {
        int s = GLES20.glCreateShader(type);
        GLES20.glShaderSource(s, source);
        GLES20.glCompileShader(s);
        int[] ok = new int[1];
        GLES20.glGetShaderiv(s, GLES20.GL_COMPILE_STATUS, ok, 0);
        if (ok[0] == 0) {
            GLES20.glDeleteShader(s);
            return 0;
        }
        return s;
    }

    /** The GL state this class touches, saved before and restored after every call. */
    private static final class State {
        int drawFbo, readFbo, program, activeTexture, tex2d, texExternal, vao, arrayBuffer, sampler, unpackBuffer;
        final int[] viewport = new int[4];
        final boolean[] mask = new boolean[4];
        boolean blend, depth, cull, scissor, stencil;

        static State save(GlBlitter g) {
            State s = new State();
            int[] a = g.ints;
            GLES20.glGetIntegerv(GL_DRAW_FRAMEBUFFER_BINDING, a, 0); s.drawFbo = a[0];
            GLES20.glGetIntegerv(GL_READ_FRAMEBUFFER_BINDING, a, 0); s.readFbo = a[0];
            GLES20.glGetIntegerv(GLES20.GL_CURRENT_PROGRAM, a, 0); s.program = a[0];
            GLES20.glGetIntegerv(GLES20.GL_ACTIVE_TEXTURE, a, 0); s.activeTexture = a[0];
            GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
            GLES20.glGetIntegerv(GLES20.GL_TEXTURE_BINDING_2D, a, 0); s.tex2d = a[0];
            GLES20.glGetIntegerv(GL_TEXTURE_BINDING_EXTERNAL_OES, a, 0); s.texExternal = a[0];
            // Unity leaves its own sampler object on the unit. It overrides the texture's settings, and one with mipmaps or
            // repeat makes an external (video) texture read as black.
            GLES20.glGetIntegerv(GL_SAMPLER_BINDING, a, 0); s.sampler = a[0];
            GLES30.glBindSampler(0, 0);
            // With an unpack buffer bound, glTexImage2D(null) would read from it instead of just reserving memory.
            GLES20.glGetIntegerv(GL_PIXEL_UNPACK_BUFFER_BINDING, a, 0); s.unpackBuffer = a[0];
            GLES20.glBindBuffer(GLES30.GL_PIXEL_UNPACK_BUFFER, 0);
            GLES20.glActiveTexture(s.activeTexture);
            GLES20.glGetIntegerv(GL_VERTEX_ARRAY_BINDING, a, 0); s.vao = a[0];
            GLES20.glGetIntegerv(GLES20.GL_ARRAY_BUFFER_BINDING, a, 0); s.arrayBuffer = a[0];
            GLES20.glGetIntegerv(GLES20.GL_VIEWPORT, s.viewport, 0);
            GLES20.glGetBooleanv(GLES20.GL_COLOR_WRITEMASK, s.mask, 0);
            s.blend = GLES20.glIsEnabled(GLES20.GL_BLEND);
            s.depth = GLES20.glIsEnabled(GLES20.GL_DEPTH_TEST);
            s.cull = GLES20.glIsEnabled(GLES20.GL_CULL_FACE);
            s.scissor = GLES20.glIsEnabled(GLES20.GL_SCISSOR_TEST);
            s.stencil = GLES20.glIsEnabled(GLES20.GL_STENCIL_TEST);
            return s;
        }

        void restore(GlBlitter g) {
            GLES30.glBindVertexArray(vao);
            GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, arrayBuffer);
            GLES20.glBindBuffer(GLES30.GL_PIXEL_UNPACK_BUFFER, unpackBuffer);
            GLES30.glBindSampler(0, sampler);
            GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
            GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, tex2d);
            GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, texExternal);
            GLES20.glActiveTexture(activeTexture);
            GLES20.glUseProgram(program);
            GLES30.glBindFramebuffer(GLES30.GL_DRAW_FRAMEBUFFER, drawFbo);
            GLES30.glBindFramebuffer(GLES30.GL_READ_FRAMEBUFFER, readFbo);
            GLES20.glViewport(viewport[0], viewport[1], viewport[2], viewport[3]);
            GLES20.glColorMask(mask[0], mask[1], mask[2], mask[3]);
            set(GLES20.GL_BLEND, blend);
            set(GLES20.GL_DEPTH_TEST, depth);
            set(GLES20.GL_CULL_FACE, cull);
            set(GLES20.GL_SCISSOR_TEST, scissor);
            set(GLES20.GL_STENCIL_TEST, stencil);
        }

        private static void set(int cap, boolean on) {
            if (on) GLES20.glEnable(cap); else GLES20.glDisable(cap);
        }
    }
}
