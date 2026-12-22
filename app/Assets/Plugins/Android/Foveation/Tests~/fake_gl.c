// A fake libEGL.so / libGLESv2.so (both names point here) for run.sh.
#include <string.h>
int fake_has_ext = 1, fake_error_on_params = 0, fake_incomplete = 0, fake_calls = 0, fake_bits = 0;
float fake_focal_x = 0;
static unsigned int err = 0, bound = 7;
void* eglGetCurrentContext(void) { return (void*)1; }
unsigned int glGetError(void) { unsigned int e = err; err = 0; return e; }
const unsigned char* glGetString(unsigned int n) { (void)n; return (const unsigned char*)(fake_has_ext ? "GL_A GL_QCOM_texture_foveated" : "GL_QCOM_texture_foveated2"); }
void glGetIntegerv(unsigned int n, int* v) { *v = n == 0x8069 ? (int)bound : 0; }
void glBindTexture(unsigned int t, unsigned int n) { (void)t; bound = n; }
unsigned char glIsTexture(unsigned int n) { return n != 0; }
void glGetTexParameteriv(unsigned int t, unsigned int p, int* v) { (void)t; (void)p; *v = 3; }
void glTexParameteri(unsigned int t, unsigned int p, int v) { (void)t; (void)p; fake_bits = v; }
void glTexParameterf(unsigned int t, unsigned int p, float v) { (void)t; (void)p; (void)v; }
void glGenFramebuffers(int n, unsigned int* f) { (void)n; *f = 5; }
void glBindFramebuffer(unsigned int t, unsigned int f) { (void)t; (void)f; }
void glFramebufferTexture2D(unsigned int a, unsigned int b, unsigned int c, unsigned int d, int e) { (void)a; (void)b; (void)c; (void)d; (void)e; }
unsigned int glCheckFramebufferStatus(unsigned int t) { (void)t; return fake_incomplete ? 0x8BFF : 0x8CD5; }
void glDeleteFramebuffers(int n, const unsigned int* f) { (void)n; (void)f; }
static void params(unsigned int t, unsigned int a, unsigned int b, float fx, float fy, float gx, float gy, float ar)
{ (void)t; (void)a; (void)b; (void)fy; (void)gx; (void)gy; (void)ar; fake_calls++; fake_focal_x = fx; if (fake_error_on_params) err = 0x0502; }
unsigned int fake_bound(void) { return bound; }
void* eglGetProcAddress(const char* n) { return strcmp(n, "glTextureFoveationParametersQCOM") == 0 ? (void*)params : 0; }
