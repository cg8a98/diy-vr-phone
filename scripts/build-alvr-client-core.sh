#!/usr/bin/env bash
# Builds libalvr_client_core.so (arm64-v8a) from the pinned ALVR source and puts it where Unity expects native plugins.
# Needs: git, rustup/cargo, the Android NDK (ANDROID_NDK_HOME), a C compiler. cargo-ndk and cbindgen are installed if missing.
# Run from anywhere: scripts/build-alvr-client-core.sh   (takes 10-20 minutes the first time; CI caches the result)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# Pinned: ALVR v20.14.1, the latest stable release when this was written (MIT licence). Change both lines together.
ALVR_TAG="v20.14.1"
ALVR_COMMIT="a9f6542fa507a841f40ab4f3fcb531427cd02550"

DEST_DIR="$ROOT/app/Assets/Plugins/Android/libs/arm64-v8a"
HEADER_DEST="${ALVR_HEADER_OUT:-$ROOT/build/alvr_client_core.h}"
WORK="${ALVR_WORK_DIR:-$(mktemp -d)}"

if [ -z "${ANDROID_NDK_HOME:-}" ]; then
  echo "ERROR: ANDROID_NDK_HOME is not set (point it at the Android NDK folder)." >&2
  exit 1
fi

git init -q "$WORK/alvr"
git -C "$WORK/alvr" fetch -q --depth 1 https://github.com/alvr-org/ALVR.git "$ALVR_COMMIT"
git -C "$WORK/alvr" checkout -q FETCH_HEAD
got="$(git -C "$WORK/alvr" rev-parse HEAD)"
if [ "$got" != "$ALVR_COMMIT" ]; then
  echo "ERROR: fetched $got, expected $ALVR_COMMIT ($ALVR_TAG)" >&2
  exit 1
fi

# alvr_session reads the OpenVR headers from a git submodule (pinned by the ALVR commit).
git -C "$WORK/alvr" submodule update --init --depth 1 openvr

# Patch 1: ClientCoreContext::new() asks Android for the microphone permission. We never want the microphone, and the permission
# dialog pauses the app. Remove that one call; stop loudly if the line is not there exactly once.
LIB_RS="$WORK/alvr/alvr/client_core/src/lib.rs"
MIC_LINE='alvr_system_info::try_get_permission(alvr_system_info::MICROPHONE_PERMISSION);'
count="$(grep -cF "$MIC_LINE" "$LIB_RS" || true)"
if [ "$count" != "1" ]; then
  echo "ERROR: expected the microphone permission call exactly once in client_core/src/lib.rs, found $count" >&2
  exit 1
fi
grep -vF "$MIC_LINE" "$LIB_RS" > "$LIB_RS.patched"
mv "$LIB_RS.patched" "$LIB_RS"
if grep -qF "MICROPHONE_PERMISSION);" "$LIB_RS"; then echo "ERROR: patch did not apply" >&2; exit 1; fi

rustup target add aarch64-linux-android
# cargo-ndk 4.x panics on the flags ALVR v20.14.1 passes (seen in CI), so use the 3.5 line from the same time as ALVR 20.14.
if ! command -v cargo-ndk >/dev/null; then cargo install --locked cargo-ndk --version 3.5.4; fi
if ! command -v cbindgen >/dev/null; then cargo install --locked cbindgen --version 0.28.0; fi

(cd "$WORK/alvr" && cargo xtask package-client-lib)

so="$(find "$WORK/alvr/build" -path '*arm64-v8a*' -name 'libalvr_client_core.so' | head -n 1)"
header="$(find "$WORK/alvr/build" -name 'alvr_client_core.h' | head -n 1)"
if [ -z "$so" ]; then echo "ERROR: libalvr_client_core.so was not produced" >&2; exit 1; fi

# Sanity: it must be an arm64 ELF that exports the functions the app calls.
file "$so" | grep -q "ARM aarch64" || { echo "ERROR: not an arm64 library" >&2; exit 1; }
for sym in alvr_initialize alvr_poll_event alvr_send_tracking alvr_send_view_params alvr_hud_message alvr_protocol_id; do
  nm -D "$so" | grep -q " T $sym\$" || { echo "ERROR: missing export $sym" >&2; exit 1; }
done

mkdir -p "$DEST_DIR" "$(dirname "$HEADER_DEST")"
cp "$so" "$DEST_DIR/libalvr_client_core.so"
[ -n "$header" ] && cp "$header" "$HEADER_DEST"
echo "OK: $DEST_DIR/libalvr_client_core.so"
sha256sum "$DEST_DIR/libalvr_client_core.so"
