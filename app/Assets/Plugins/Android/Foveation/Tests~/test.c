#include <assert.h>
#include <dlfcn.h>
#include <stdio.h>
#include <string.h>
#include "../diyvr_foveation.c"
int main(int argc, char** argv)
{
    void* fake = dlopen("libEGL.so", RTLD_NOW);
    int* hasExt = dlsym(fake, "fake_has_ext");
    int* errorOn = dlsym(fake, "fake_error_on_params");
    int* incomplete = dlsym(fake, "fake_incomplete");
    int* calls = dlsym(fake, "fake_calls");
    int* bits = dlsym(fake, "fake_bits");
    float* focal = dlsym(fake, "fake_focal_x");
    unsigned int (*boundNow)(void) = (unsigned int (*)(void))dlsym(fake, "fake_bound");
    void (*event)(int) = (void (*)(int))DiyVrFov_GetRenderEventFunc();
    const char* mode = argc > 1 ? argv[1] : "ok";
    if (!strcmp(mode, "noext")) *hasExt = 0;
    if (!strcmp(mode, "glerror")) *errorOn = 1;
    if (!strcmp(mode, "incomplete")) *incomplete = 1;
    DiyVrFov_SetEye(0, 11, 0.25f, 0, 1, 1, 0, 0.5f);
    DiyVrFov_SetEye(1, 12, -0.25f, 0, 1, 1, 0, 0.5f);
    event(1);
    assert(boundNow() == 7); // Unity's texture binding is put back
    if (!strcmp(mode, "ok")) {
        assert(DiyVrFov_GetStatus() == 1 && *calls == 2 && *bits == 3 && *focal == -0.25f);
        event(2); event(3); // no timer extension: nothing happens
        assert(DiyVrFov_GetGpuMicros() == 0);
    } else if (!strcmp(mode, "noext")) {
        assert(DiyVrFov_GetStatus() == -1 && *calls == 0);
    } else {
        assert(DiyVrFov_GetStatus() == -2 && *calls == 1); // stops at the first failure
        event(1);
        assert(*calls == 1);
    }
    printf("native %s: ok\n", mode);
    return 0;
}
