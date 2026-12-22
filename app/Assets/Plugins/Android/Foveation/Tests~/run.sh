#!/bin/sh
# Host test of diyvr_foveation.c against a fake GL. Unity ignores folders ending in ~.
set -e
here=$(cd "$(dirname "$0")" && pwd)
out=$(mktemp -d)
gcc -std=c99 -D_DEFAULT_SOURCE -Wall -Wextra -Werror -shared -fPIC "$here/fake_gl.c" -o "$out/libEGL.so"
ln -s libEGL.so "$out/libGLESv2.so"
gcc -std=c99 -D_DEFAULT_SOURCE -Wall -Wextra -Werror "$here/test.c" -o "$out/test" -ldl -lpthread
for mode in ok noext glerror incomplete; do LD_LIBRARY_PATH="$out" "$out/test" $mode; done
rm -rf "$out"
