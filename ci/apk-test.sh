#!/usr/bin/env bash
# إثبات إن اللعبة بتفتح على أندرويد: تثبيت + تشغيل + لقطة + سجل.
set -uo pipefail
APK="${APK:-app/omega-survival.apk}"
PKG="${PKG:?PKG is required}"
OUT=/tmp/apk-test
mkdir -p "$OUT"
echo "APK=$APK PKG=$PKG"
adb wait-for-device
adb shell wm size | tee "$OUT/screen.txt"
adb shell getprop ro.build.version.sdk | tee "$OUT/sdk.txt"
adb logcat -c || true

if ! adb install -r "$APK" > "$OUT/install.txt" 2>&1; then
  echo "INSTALL FAILED"; cat "$OUT/install.txt"; exit 1
fi
grep -q 'Success' "$OUT/install.txt" || { echo "INSTALL NOT SUCCESS"; cat "$OUT/install.txt"; exit 1; }
adb shell dumpsys package "$PKG" | grep -E 'versionCode|versionName' | tee "$OUT/version.txt"

ACT="$(adb shell cmd package resolve-activity --brief "$PKG" | tail -1 | tr -d '\r')"
echo "ACT=$ACT" | tee "$OUT/activity.txt"
case "$ACT" in *"$PKG"*) ;; *) echo "RESOLVE FAIL: $ACT"; exit 1 ;; esac

adb shell am start -n "$ACT" | tee "$OUT/start.txt" || { echo "START FAILED"; exit 1; }
sleep 15
adb exec-out screencap -p > "$OUT/shot.png"
adb shell dumpsys activity activities | grep -iE 'omegasurvival|mResumedActivity|mFocusedApp' | head -10 | tee "$OUT/dumpsys.txt"
adb shell dumpsys window | grep -E 'mCurrentFocus|mFocusedApp' | head -3 | tee "$OUT/focus.txt"
adb logcat -d > "$OUT/logcat.txt" 2>/dev/null || true
adb logcat -d | grep -iE 'chromium|console|omegasurvival|FATAL' | tail -40 > "$OUT/logcat-filtered.txt" || true
SZ=$(stat -c%s "$OUT/shot.png"); echo "shot.png = $SZ bytes" | tee -a "$OUT/dumpsys.txt"
[ "$SZ" -gt 20000 ] || { echo "BLANK SHOT ($SZ bytes)"; exit 1; }
grep -q "$PKG" "$OUT/focus.txt" || { echo "FOCUS FAIL"; cat "$OUT/focus.txt"; exit 1; }
echo "OK: installed, launched, foreground, screenshot captured"
ls -l "$OUT"
