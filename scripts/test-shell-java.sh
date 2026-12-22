#!/usr/bin/env bash
# Compiles the Java that has no android imports with plain javac and runs its checks (no Unity, no Android SDK).
set -euo pipefail
cd "$(dirname "$0")/.."
src=app/Assets/Plugins/Android/AppWindows.androidlib/java/com/diyvr/appwindows
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
javac -encoding UTF-8 -d "$out" \
    "$src/SafeTask.java" "$src/shell/Limits.java" "$src/shell/WindowProbe.java" "$src/shell/TextPlan.java" "$src/shell/PadReport.java" \
    scripts/java-tests/PadReportChecks.java \
    scripts/java-tests/SafeTaskCheck.java scripts/java-tests/ShellTests.java
java -cp "$out" com.diyvr.appwindows.shell.ShellTests
java -cp "$out" com.diyvr.appwindows.shell.PadReportChecks
javac -encoding UTF-8 -d "$out" app/Assets/Plugins/Android/ModelPicker.androidlib/java/com/diyvr/modelpicker/BoundedCopy.java \
    scripts/java-tests/BoundedCopyCheck.java
java -cp "$out" com.diyvr.modelpicker.BoundedCopyCheck
