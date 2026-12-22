// "Sharp centre" (ticket 9.1): foveated drawing of Unity's eye textures with GL_QCOM_texture_foveated, and a
// GPU frame timer with GL_EXT_disjoint_timer_query. Compiled into the app by IL2CPP (source plug-in).
// Nothing is linked: GL and EGL are looked up at run time, so a phone without them just reports "not supported".
// DiyVrFov_SetEye / Get* are called from Unity's main thread, the render event from the render thread.
#include <dlfcn.h>
#include <pthread.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef unsigned int GLenum;
typedef unsigned int GLuint;
typedef int GLint;
typedef int GLsizei;

#define GL_NO_ERROR 0
#define GL_EXTENSIONS 0x1F03
#define GL_TEXTURE_2D 0x0DE1
#define GL_TEXTURE_BINDING_2D 0x8069
#define GL_DRAW_FRAMEBUFFER 0x8CA9
#define GL_DRAW_FRAMEBUFFER_BINDING 0x8CA6
#define GL_COLOR_ATTACHMENT0 0x8CE0
#define GL_FRAMEBUFFER_COMPLETE 0x8CD5
#define GL_TEXTURE_FOVEATED_FEATURE_BITS_QCOM 0x8BFB
#define GL_TEXTURE_FOVEATED_MIN_PIXEL_DENSITY_QCOM 0x8BFC
#define GL_TEXTURE_FOVEATED_FEATURE_QUERY_QCOM 0x8BFD
#define GL_FOVEATION_ENABLE_BIT_QCOM 0x1
#define GL_FOVEATION_SCALED_BIN_METHOD_BIT_QCOM 0x2
#define GL_TIME_ELAPSED_EXT 0x88BF
#define GL_QUERY_RESULT_EXT 0x8866
#define GL_QUERY_RESULT_AVAILABLE_EXT 0x8867
#define GL_GPU_DISJOINT_EXT 0x8FBB

enum { STATUS_UNKNOWN = 0, STATUS_OK = 1, STATUS_UNSUPPORTED = -1, STATUS_ERROR = -2 };
enum { EVENT_APPLY = 1, EVENT_TIMER_TICK = 2, EVENT_TIMER_STOP = 3 };
#define QUERIES 4

static struct {
    GLenum (*GetError)(void);
    const unsigned char* (*GetString)(GLenum);
    void (*GetIntegerv)(GLenum, GLint*);
    void (*BindTexture)(GLenum, GLuint);
    unsigned char (*IsTexture)(GLuint);
    void (*GetTexParameteriv)(GLenum, GLenum, GLint*);
    void (*TexParameteri)(GLenum, GLenum, GLint);
    void (*TexParameterf)(GLenum, GLenum, float);
    void (*GenFramebuffers)(GLsizei, GLuint*);
    void (*BindFramebuffer)(GLenum, GLuint);
    void (*FramebufferTexture2D)(GLenum, GLenum, GLenum, GLuint, GLint);
    GLenum (*CheckFramebufferStatus)(GLenum);
    void (*DeleteFramebuffers)(GLsizei, const GLuint*);
    // Extensions
    void (*FoveationParameters)(GLuint, GLuint, GLuint, float, float, float, float, float);
    void (*GenQueries)(GLsizei, GLuint*);
    void (*BeginQuery)(GLenum, GLuint);
    void (*EndQuery)(GLenum);
    void (*GetQueryObjectuiv)(GLuint, GLenum, GLuint*);
} gl;

static void* (*getContext)(void);

typedef struct { GLuint texture; float focalX, focalY, gainX, gainY, area, minDensity; } Eye;

static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;
static Eye pending[2];
static volatile int status = STATUS_UNKNOWN;
static volatile int lastError = 0;
static volatile int gpuMicros = 0;

// Render thread only.
static void* context;
static int loaded, canFoveate, canTime;
static GLuint checkedTexture[2];
static GLuint queries[QUERIES];
static int queryBusy[QUERIES];
static int active = -1, next = 0;

static int hasExtension(const char* list, const char* name)
{
    size_t n = strlen(name);
    const char* p = list;
    while (p != NULL && (p = strstr(p, name)) != NULL) {
        if ((p == list || p[-1] == ' ') && (p[n] == ' ' || p[n] == '\0')) return 1;
        p += n;
    }
    return 0;
}

#define CORE(field, name) do { *(void**)(&gl.field) = dlsym(glLib, name); if (!gl.field) return; } while (0)

static void load(void)
{
    void* eglLib = dlopen("libEGL.so", RTLD_NOW);
    void* glLib = dlopen("libGLESv2.so", RTLD_NOW);
    void* (*getProc)(const char*);
    const char* extensions;
    canFoveate = canTime = 0;
    if (!eglLib || !glLib) return;
    *(void**)(&getContext) = dlsym(eglLib, "eglGetCurrentContext");
    *(void**)(&getProc) = dlsym(eglLib, "eglGetProcAddress");
    if (!getContext || !getProc) return;
    CORE(GetError, "glGetError");
    CORE(GetString, "glGetString");
    CORE(GetIntegerv, "glGetIntegerv");
    CORE(BindTexture, "glBindTexture");
    CORE(IsTexture, "glIsTexture");
    CORE(GetTexParameteriv, "glGetTexParameteriv");
    CORE(TexParameteri, "glTexParameteri");
    CORE(TexParameterf, "glTexParameterf");
    CORE(GenFramebuffers, "glGenFramebuffers");
    CORE(BindFramebuffer, "glBindFramebuffer");
    CORE(FramebufferTexture2D, "glFramebufferTexture2D");
    CORE(CheckFramebufferStatus, "glCheckFramebufferStatus");
    CORE(DeleteFramebuffers, "glDeleteFramebuffers");
    extensions = (const char*)gl.GetString(GL_EXTENSIONS);
    if (!extensions) return;
    if (hasExtension(extensions, "GL_QCOM_texture_foveated")) {
        *(void**)(&gl.FoveationParameters) = getProc("glTextureFoveationParametersQCOM");
        canFoveate = gl.FoveationParameters != NULL;
    }
    if (hasExtension(extensions, "GL_EXT_disjoint_timer_query")) {
        *(void**)(&gl.GenQueries) = getProc("glGenQueriesEXT");
        *(void**)(&gl.BeginQuery) = getProc("glBeginQueryEXT");
        *(void**)(&gl.EndQuery) = getProc("glEndQueryEXT");
        *(void**)(&gl.GetQueryObjectuiv) = getProc("glGetQueryObjectuivEXT");
        canTime = gl.GenQueries && gl.BeginQuery && gl.EndQuery && gl.GetQueryObjectuiv;
    }
}

// Loads once per GL context; a new context (lost and recreated) forgets everything tied to the old one.
static int ready(void)
{
    if (!loaded) {
        load();
        loaded = 1;
        if (getContext) context = getContext();
    } else if (getContext && getContext() != context) {
        context = getContext();
        memset(queries, 0, sizeof(queries));
        memset(queryBusy, 0, sizeof(queryBusy));
        memset(checkedTexture, 0, sizeof(checkedTexture));
        active = -1;
        load();
    }
    return context != NULL;
}

// Errors left behind by others must not be blamed on us.
static void drain(void)
{
    int i;
    for (i = 0; i < 16 && gl.GetError() != GL_NO_ERROR; i++) { }
}

static void fail(int code)
{
    lastError = code;
    status = STATUS_ERROR;
}

static void applyEye(int index, const Eye* eye)
{
    GLint previous = 0, supported = 0;
    GLenum error;
    if (status < 0 || eye->texture == 0 || !gl.IsTexture(eye->texture)) return;
    drain();
    gl.GetIntegerv(GL_TEXTURE_BINDING_2D, &previous);
    gl.BindTexture(GL_TEXTURE_2D, eye->texture);
    gl.GetTexParameteriv(GL_TEXTURE_2D, GL_TEXTURE_FOVEATED_FEATURE_QUERY_QCOM, &supported);
    if (!(supported & GL_FOVEATION_ENABLE_BIT_QCOM)) {
        gl.BindTexture(GL_TEXTURE_2D, (GLuint)previous);
        status = STATUS_UNSUPPORTED;
        return;
    }
    gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_FOVEATED_FEATURE_BITS_QCOM,
                     GL_FOVEATION_ENABLE_BIT_QCOM | (supported & GL_FOVEATION_SCALED_BIN_METHOD_BIT_QCOM));
    gl.TexParameterf(GL_TEXTURE_2D, GL_TEXTURE_FOVEATED_MIN_PIXEL_DENSITY_QCOM, eye->minDensity);
    gl.FoveationParameters(eye->texture, 0, 0, eye->focalX, eye->focalY, eye->gainX, eye->gainY, eye->area);
    gl.BindTexture(GL_TEXTURE_2D, (GLuint)previous);
    error = gl.GetError();
    if (error != GL_NO_ERROR) { fail((int)error); return; }

    if (checkedTexture[index] != eye->texture) {
        // A texture the driver will not draw into would give a black eye: check it once.
        GLint drawn = 0;
        GLuint framebuffer = 0;
        GLenum complete;
        gl.GetIntegerv(GL_DRAW_FRAMEBUFFER_BINDING, &drawn);
        gl.GenFramebuffers(1, &framebuffer);
        gl.BindFramebuffer(GL_DRAW_FRAMEBUFFER, framebuffer);
        gl.FramebufferTexture2D(GL_DRAW_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, eye->texture, 0);
        complete = gl.CheckFramebufferStatus(GL_DRAW_FRAMEBUFFER);
        gl.BindFramebuffer(GL_DRAW_FRAMEBUFFER, (GLuint)drawn);
        gl.DeleteFramebuffers(1, &framebuffer);
        error = gl.GetError();
        if (error != GL_NO_ERROR) { fail((int)error); return; }
        if (complete != GL_FRAMEBUFFER_COMPLETE) { fail((int)complete); return; }
        checkedTexture[index] = eye->texture;
    }
    status = STATUS_OK;
}

static void apply(void)
{
    Eye eyes[2];
    int i;
    if (!canFoveate) { status = STATUS_UNSUPPORTED; return; }
    pthread_mutex_lock(&lock);
    memcpy(eyes, pending, sizeof(eyes));
    pthread_mutex_unlock(&lock);
    for (i = 0; i < 2; i++) applyEye(i, &eyes[i]);
}

static void stopTimer(void)
{
    if (active >= 0) {
        gl.EndQuery(GL_TIME_ELAPSED_EXT);
        queryBusy[active] = 1;
        active = -1;
    }
}

// Ends the running measurement, reads any finished ones and starts the next: one call per frame.
static void timerTick(int start)
{
    int i;
    if (!canTime) return;
    drain();
    if (!queries[0]) gl.GenQueries(QUERIES, queries);
    stopTimer();
    for (i = 0; i < QUERIES; i++) {
        int q = (next + i) % QUERIES; // oldest first
        GLuint available = 0, nanos = 0;
        GLint disjoint = 0;
        if (!queryBusy[q]) continue;
        gl.GetQueryObjectuiv(queries[q], GL_QUERY_RESULT_AVAILABLE_EXT, &available);
        if (!available) continue;
        gl.GetQueryObjectuiv(queries[q], GL_QUERY_RESULT_EXT, &nanos); // 32 bits hold 4 s
        gl.GetIntegerv(GL_GPU_DISJOINT_EXT, &disjoint);
        queryBusy[q] = 0;
        if (!disjoint) gpuMicros = (int)(nanos / 1000u);
    }
    if (start && !queryBusy[next]) {
        gl.BeginQuery(GL_TIME_ELAPSED_EXT, queries[next]);
        active = next;
        next = (next + 1) % QUERIES;
    }
    if (gl.GetError() != GL_NO_ERROR) { // somebody else is timing, or the driver refuses: no more timing
        canTime = 0;
        active = -1;
        gpuMicros = 0;
    }
}

static void renderEvent(int id)
{
    if (!ready()) return;
    if (id == EVENT_APPLY) apply();
    else if (id == EVENT_TIMER_TICK) timerTick(1);
    else if (id == EVENT_TIMER_STOP) { timerTick(0); gpuMicros = 0; }
}

void DiyVrFov_SetEye(int eye, int texture, float focalX, float focalY, float gainX, float gainY, float area, float minDensity)
{
    Eye e = { (GLuint)texture, focalX, focalY, gainX, gainY, area, minDensity };
    if (eye < 0 || eye > 1) return;
    pthread_mutex_lock(&lock);
    pending[eye] = e;
    pthread_mutex_unlock(&lock);
}

void* DiyVrFov_GetRenderEventFunc(void) { return (void*)renderEvent; }
int DiyVrFov_GetStatus(void) { return status; }
int DiyVrFov_GetError(void) { return lastError; }
int DiyVrFov_GetGpuMicros(void) { return gpuMicros; }

#ifdef __cplusplus
}
#endif
