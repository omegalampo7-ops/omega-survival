#!/usr/bin/env bash
# إثبات إن اللعبة بتفتح وتتفاعل على أندرويد: تثبيت + تشغيل + لقطات + مقارنة بكسلات + سجل.
set -uo pipefail
APK="${APK:-app/omega-survival.apk}"
PKG="${PKG:?PKG is required}"
OUT=/tmp/apk-test
mkdir -p "$OUT"
echo "APK=$APK PKG=$PKG"
timeout 120 adb wait-for-device
adb shell wm size | tee "$OUT/screen.txt"
adb shell getprop ro.build.version.sdk | tee "$OUT/sdk.txt"
adb logcat -c || true

if ! timeout 180 adb install -r "$APK" > "$OUT/install.txt" 2>&1; then
  echo "CHECK1 INSTALL: FAILED"; cat "$OUT/install.txt"; exit 1
fi
grep -q 'Success' "$OUT/install.txt" || { echo "CHECK1 INSTALL: NOT SUCCESS"; cat "$OUT/install.txt"; exit 1; }
echo "CHECK1 INSTALL: OK"
echo "--- WebView provider ---" | tee -a "$OUT/checks.txt"
( adb shell pm list packages 2>/dev/null | grep -i webview || echo "NO_WEBVIEW_PACKAGE" ) | tee "$OUT/webview-pkgs.txt"
adb shell dumpsys webviewupdate 2>/dev/null | head -20 | tee "$OUT/webviewupdate.txt"
adb shell cmd webviewupdate getCurrentWebViewPackage 2>/dev/null | tee -a "$OUT/webviewupdate.txt"
adb shell dumpsys package "$PKG" | grep -E 'versionCode|versionName' | tee "$OUT/version.txt"

ACT="$(adb shell cmd package resolve-activity --brief "$PKG" | tail -1 | tr -d '\r')"
echo "ACT=$ACT" | tee "$OUT/activity.txt"
case "$ACT" in *"$PKG"*) ;; *) echo "CHECK2 LAUNCH: RESOLVE FAIL ($ACT)"; exit 1 ;; esac

adb shell am start -n "$ACT" | tee "$OUT/start.txt" || { echo "CHECK2 LAUNCH: START FAILED"; exit 1; }
sleep 25
adb logcat -d > "$OUT/logcat.txt" 2>/dev/null || true
adb logcat -d | grep -iE 'FATAL|chromium|Console|omegasurvival|WebGL|webview' | tail -80 > "$OUT/logcat-filtered.txt" || true
echo "--- webgl/console lines ---"; tail -20 "$OUT/logcat-filtered.txt" | tee -a "$OUT/checks.txt"
adb exec-out screencap -p > "$OUT/shot1.png"
adb shell dumpsys window | grep -E 'mCurrentFocus|mFocusedApp' | head -3 | tee "$OUT/focus1.txt"
SZ=$(stat -c%s "$OUT/shot1.png"); echo "shot1.png = $SZ bytes" | tee "$OUT/checks.txt"
FAILED=""
[ "$SZ" -gt 20000 ] || FAILED="$FAILED CHECK2-BLANK($SZ)"
grep -q "$PKG" "$OUT/focus1.txt" || FAILED="$FAILED CHECK2-NOT-FOREGROUND"
[ -z "$FAILED" ] && echo "CHECK2 LAUNCH: OK (foreground, not blank)"

# أبعاد الشاشة الفعلية — من اللقطة نفسها (بعد الـrotation) عشان landscape يبقى صح
read W H < <(python3 - "$OUT/shot1.png" <<'PYEOF'
import struct,sys
d=open(sys.argv[1],'rb').read(33)
w,h=struct.unpack('>II',d[16:24])
print(w,h)
PYEOF
)
echo "shot W=$W H=$H | wm size: $(adb shell wm size | tr -d '\r')" | tee -a "$OUT/checks.txt"
echo "rotation: $(adb shell dumpsys input | grep -i -m1 SurfaceOrientation | tr -d '\r') | $(adb shell dumpsys window | grep -i -m1 'mRotation' | tr -d '\r')" | tee -a "$OUT/checks.txt"

# CHECK4: D-pad يمين — ضغط مستمر ٣ ثوانى ثم لقطة ومقارنة بكسلات
RX=$(( W * 82 / 100 )); RY=$(( H * 78 / 100 ))
echo "tap right at $RX,$RY" | tee -a "$OUT/checks.txt"
adb shell input swipe $RX $RY $RX $RY 3000
sleep 1
adb exec-out screencap -p > "$OUT/shot2.png"
# CHECK5: زر الحفر
DX=$(( W * 62 / 100 )); DY=$(( H * 85 / 100 ))
echo "tap dig at $DX,$DY" | tee -a "$OUT/checks.txt"
adb shell input tap $DX $DY
sleep 2
adb exec-out screencap -p > "$OUT/shot3.png"

# CHECK6: خروج للخلفية ورجوع
adb shell input keyevent KEYCODE_HOME
sleep 3
adb shell am start -n "$ACT" > /dev/null 2>&1 || true
sleep 5
adb exec-out screencap -p > "$OUT/shot4.png"
SZ4=$(stat -c%s "$OUT/shot4.png"); echo "shot4.png = $SZ4 bytes" | tee -a "$OUT/checks.txt"

adb logcat -d > "$OUT/logcat.txt" 2>/dev/null || true
adb logcat -d | grep -iE 'FATAL|chromium|Console|omegasurvival' | tail -60 > "$OUT/logcat-filtered.txt" || true

if ! command -v compare >/dev/null; then sudo apt-get update -qq >/dev/null 2>&1; sudo apt-get install -y -qq imagemagick >/dev/null 2>&1 || true; fi
for pair in "shot1.png shot2.png dpad" "shot2.png shot3.png dig"; do
  set -- $pair
  if command -v compare >/dev/null; then
    RMSE=$(compare -metric RMSE "$OUT/$1" "$OUT/$2" null: 2>&1 | sed 's/.*(\(.*\))/\1/')
  else
    if cmp -s "$OUT/$1" "$OUT/$2"; then RMSE=0; else RMSE=unknown; fi
  fi
  echo "$3 RMSE=$RMSE" | tee -a "$OUT/checks.txt"
done

D=$(grep -o 'dpad RMSE=[0-9.]*' "$OUT/checks.txt" | cut -d= -f2)
case "$D" in
  0|0.0|0.00|0.000) FAILED="$FAILED CHECK4-DPAD-NO-CHANGE" ;;
  unknown) FAILED="$FAILED CHECK4-DPAD-UNMEASURED" ;;
  *) echo "CHECK4 DPAD: OK (RMSE $D)" ;;
esac
G=$(grep -o 'dig RMSE=[0-9.]*' "$OUT/checks.txt" | cut -d= -f2)
case "$G" in
  0|0.0|0.00|0.000) FAILED="$FAILED CHECK5-DIG-NO-CHANGE" ;;
  unknown) FAILED="$FAILED CHECK5-DIG-UNMEASURED" ;;
  *) echo "CHECK5 DIG: OK (RMSE $G)" ;;
esac
[ "$SZ4" -gt 20000 ] || FAILED="$FAILED CHECK6-RESUME-BLANK($SZ4)"

# CHECK7: الحفظ — نحفر، نقفل التطبيق بالقوة، نفتحه تانى، ونتأكد إنه لسه بيرسم
adb shell input tap $DX $DY
sleep 2
adb exec-out screencap -p > "$OUT/shot5.png"
adb shell am force-stop "$PKG"
sleep 2
adb shell am start -n "$ACT" > /dev/null 2>&1 || true
sleep 60
adb exec-out screencap -p > "$OUT/shot6.png"
SZ6=$(stat -c%s "$OUT/shot6.png"); echo "shot6.png = $SZ6 bytes (after force-stop + relaunch)" | tee -a "$OUT/checks.txt"
( adb shell run-as "$PKG" ls -l files shared_prefs 2>&1 || echo "run-as failed" ) | tee "$OUT/savefiles.txt"
[ "$SZ6" -gt 20000 ] || FAILED="$FAILED CHECK7-PERSIST-BLANK($SZ6)"
echo "FAILED:[$FAILED]" | tee -a "$OUT/checks.txt"
if [ -n "$FAILED" ]; then echo "RESULT: FAIL"; exit 1; fi
echo "ALL CHECKS PASSED"
ls -l "$OUT"
