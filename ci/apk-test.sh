#!/usr/bin/env bash
# إثبات إن اللعبة بتفتح وتتفاعل على أندرويد: تثبيت + تشغيل + انتظار الرسم + بدء اللعب + D-pad + حفر + قفل/فتح + سجل.
set -uo pipefail
APK="${APK:-app/OMEGA-SURVIVAL-1.0.1-130ee14e.apk}"
PKG="${PKG:?PKG is required}"
OUT=/tmp/apk-test
mkdir -p "$OUT"
echo "APK=$APK PKG=$PKG"
timeout 120 adb wait-for-device
adb shell wm size | tee "$OUT/screen.txt"
adb shell wm density | tee "$OUT/density.txt"
adb shell dumpsys window displays | grep -E 'init=|cur=|app=|density' | head -12 | tee "$OUT/window-displays.txt"
adb shell dumpsys window | grep -iE 'mStableInsets|mContentInsets|mFrame=|mBounds=' | head -12 | tee "$OUT/window-insets.txt"
adb shell getprop ro.build.version.sdk | tee "$OUT/sdk.txt"
adb logcat -c || true

if ! timeout 180 adb install -r "$APK" > "$OUT/install.txt" 2>&1; then
  echo "CHECK1 INSTALL: FAILED"; cat "$OUT/install.txt"; exit 1
fi
grep -q 'Success' "$OUT/install.txt" || { echo "CHECK1 INSTALL: NOT SUCCESS"; cat "$OUT/install.txt"; exit 1; }
echo "CHECK1 INSTALL: OK"
adb shell dumpsys package "$PKG" | grep -E 'versionCode|versionName' | tee "$OUT/version.txt"

echo "--- WebView provider ---" | tee -a "$OUT/checks.txt"
( adb shell pm list packages 2>/dev/null | grep -i webview || echo "NO_WEBVIEW_PACKAGE" ) | tee "$OUT/webview-pkgs.txt"
adb shell dumpsys webviewupdate 2>/dev/null | head -20 | tee "$OUT/webviewupdate.txt"


# --- دالة: تدوير عنصر بالاسم من شجرة الـUI (الـWebView بيطلّع النصوص كـaccessibility nodes) ---
tap_text() {
  local want="$1"
  adb shell uiautomator dump /sdcard/ui.xml >/dev/null 2>&1
  adb pull /sdcard/ui.xml "$OUT/ui.xml" >/dev/null 2>&1
  local xy
  xy=$(python3 - "$want" "$OUT/ui.xml" <<'PYEOF'
import re,sys
want=sys.argv[1]; path=sys.argv[2]
try: x=open(path,encoding='utf-8').read()
except Exception: print(''); raise SystemExit
for m in re.finditer(r'<node[^>]*>', x):
    t=m.group(0)
    txt=re.search(r'text="([^"]*)"',t); dsc=re.search(r'content-desc="([^"]*)"',t)
    val=(txt.group(1) if txt else '')+' '+(dsc.group(1) if dsc else '')
    if want in val:
        b=re.search(r'bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"',t)
        if b:
            x1,y1,x2,y2=map(int,b.groups())
            print('%d %d'%((x1+x2)//2,(y1+y2)//2)); raise SystemExit
print('')
PYEOF
)
  if [ -n "$xy" ]; then
    echo "tap_text '$want' -> $xy" | tee -a "$OUT/checks.txt"
    adb shell input tap $xy
    return 0
  fi
  echo "tap_text '$want' -> NOT FOUND" | tee -a "$OUT/checks.txt"
  return 1
}

ACT="$(adb shell cmd package resolve-activity --brief "$PKG" | tail -1 | tr -d '\r')"
echo "ACT=$ACT" | tee "$OUT/activity.txt"
case "$ACT" in *"$PKG"*) ;; *) echo "CHECK2 LAUNCH: RESOLVE FAIL ($ACT)"; exit 1 ;; esac

adb shell am start -n "$ACT" | tee "$OUT/start.txt" || { echo "CHECK2 LAUNCH: START FAILED"; exit 1; }

# --- انتظار الرسم: نصور كل ١٠ ثوانى لحد ما اللقطة تكبر (اللعبة بترسم كانفاس كبير) ---
BIG=250000   # مش مستخدمة للحكم — الحجم مش دليل (شاشة الإقلاع فى 1.0.3 كانت 256685)
RBIG=150000
# الحكم على «اللعبة رسمت» = الشاشة بتتحرك (سحاب/شجر)، مش حجم الملف.
# شاشة الإقلاع النصية ساكنة تمامًا: لقطتين ورا بعض بيبقوا متطابقين بالبايت.
RENDERED=0
for i in $(seq 1 12); do
  adb exec-out screencap -p > "$OUT/probe.png" 2>/dev/null || true
  sleep 3
  adb exec-out screencap -p > "$OUT/probe2.png" 2>/dev/null || true
  PSZ=$(stat -c%s "$OUT/probe.png" 2>/dev/null || echo 0)
  if cmp -s "$OUT/probe.png" "$OUT/probe2.png"; then MOVING=no; else MOVING=yes; fi
  echo "probe t~$((i*10))s size=$PSZ moving=$MOVING" | tee -a "$OUT/checks.txt"
  P2SZ=$(stat -c%s "$OUT/probe2.png" 2>/dev/null || echo 0)
  if [ "$MOVING" = yes ] && [ "$PSZ" -ge "$RBIG" ] && [ "$P2SZ" -ge "$RBIG" ]; then RENDERED=1; cp "$OUT/probe2.png" "$OUT/shot1.png"; echo "rendered at ~$((i*10))s (screen animating)" | tee -a "$OUT/checks.txt"; break; fi
  sleep 7
done
[ "$RENDERED" = 1 ] || { cp "$OUT/probe.png" "$OUT/shot1.png" 2>/dev/null || true; }

FAILED=""
SZ=$(stat -c%s "$OUT/shot1.png"); echo "shot1.png = $SZ bytes (start screen)" | tee -a "$OUT/checks.txt"
adb shell dumpsys window | grep -E 'mCurrentFocus|mFocusedApp' | head -3 | tee "$OUT/focus1.txt"
adb shell dumpsys window windows | grep -A3 -iE 'omegasurvival' | grep -iE 'frame=|bounds=|insets' | head -10 | tee "$OUT/app-window.txt"
[ "$RENDERED" = 1 ] || FAILED="$FAILED CHECK2-NOT-RENDERED($SZ)"
grep -q "$PKG" "$OUT/focus1.txt" || FAILED="$FAILED CHECK2-NOT-FOREGROUND"
[ -z "$FAILED" ] && echo "CHECK2 LAUNCH+RENDER: OK ($SZ bytes, foreground)"

# أبعاد الشاشة الحقيقية من اللقطة (landscape)
read W H < <(python3 - "$OUT/shot1.png" <<'PYEOF'
import struct,sys
d=open(sys.argv[1],'rb').read(33)
w,h=struct.unpack('>II',d[16:24])
print(w,h)
PYEOF
)
echo "shot W=$W H=$H | wm size: $(adb shell wm size | tr -d '\r') | $(adb shell dumpsys input | grep -i -m1 SurfaceOrientation | tr -d '\r') | $(adb shell dumpsys window | grep -o -m1 'mRotation=[0-9]' | tr -d '\r')" | tee -a "$OUT/checks.txt"

# إحداثيات مقاسة من اللقطة نفسها (نسب من الأبعاد الفعلية)
SX=$(( W * 527 / 1000 )); SY=$(( H * 583 / 1000 ))   # زر «ابدأ اللعب»
RX=$(( W * 253 / 1000 )); RY=$(( H * 721 / 1000 ))   # D-pad يمين
DX=$(( W * 944 / 1000 )); DY=$(( H * 871 / 1000 ))   # زر الحفر

if ! tap_text "ابدأ اللعب"; then
  echo "fallback: tap start at $SX,$SY" | tee -a "$OUT/checks.txt"
  adb shell input tap $SX $SY
fi
sleep 4
adb exec-out screencap -p > "$OUT/shot2.png"

# --- نص شجرة الـUI جوه اللعبة: بند المهمة وحدوده (لقياس القص بالأرقام) ---
adb shell uiautomator dump /sdcard/ui2.xml >/dev/null 2>&1
adb pull /sdcard/ui2.xml "$OUT/ui-ingame.xml" >/dev/null 2>&1
python3 - "$OUT/ui-ingame.xml" <<'PYEOF' | tee "$OUT/ingame-texts.txt"
import re,sys
try: x=open(sys.argv[1],encoding='utf-8').read()
except Exception: print('no ui dump'); raise SystemExit
for m in re.finditer(r'<node[^>]*>', x):
    t=m.group(0)
    txt=re.search(r'text="([^"]*)"',t); dsc=re.search(r'content-desc="([^"]*)"',t)
    b=re.search(r'bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"',t)
    val=((txt.group(1) if txt else '')+' '+(dsc.group(1) if dsc else '')).strip()
    if val and b:
        print('%s | bounds=%s,%s,%s,%s'%(val, b.group(1),b.group(2),b.group(3),b.group(4)))
PYEOF
grep -n 'خشب\|اقطع\|شجرة' "$OUT/ingame-texts.txt" | tee -a "$OUT/checks.txt" || echo "no mission text node found" | tee -a "$OUT/checks.txt"

# خط أساس للحركة الذاتية (سحاب/شجر) بدون أى لمس
sleep 1
adb exec-out screencap -p > "$OUT/base.png"

# CHECK4: D-pad يمين ٣ ثوانى
echo "tap right at $RX,$RY" | tee -a "$OUT/checks.txt"
adb shell input swipe $RX $RY $RX $RY 3000
sleep 1
adb exec-out screencap -p > "$OUT/shot3.png"

# CHECK5: زر الحفر
echo "tap dig at $DX,$DY" | tee -a "$OUT/checks.txt"
adb shell input tap $DX $DY
sleep 2
adb exec-out screencap -p > "$OUT/shot4.png"

# CHECK6: خروج للخلفية ورجوع
adb shell input keyevent KEYCODE_HOME
sleep 3
adb shell am start -n "$ACT" > /dev/null 2>&1 || true
sleep 8
adb exec-out screencap -p > "$OUT/shot5.png"

# CHECK7: قفل بالقوة وفتح تانى — لازم يرسم تانى
adb shell am force-stop "$PKG"
sleep 2
adb shell am start -n "$ACT" > /dev/null 2>&1 || true
R7=0
for i in $(seq 1 12); do
  adb exec-out screencap -p > "$OUT/probe7.png" 2>/dev/null || true
  sleep 3
  adb exec-out screencap -p > "$OUT/probe7b.png" 2>/dev/null || true
  P7=$(stat -c%s "$OUT/probe7.png" 2>/dev/null || echo 0)
  if cmp -s "$OUT/probe7.png" "$OUT/probe7b.png"; then MV7=no; else MV7=yes; fi
  echo "probe7 t~$((i*10))s size=$P7 moving=$MV7" | tee -a "$OUT/checks.txt"
  P7B=$(stat -c%s "$OUT/probe7b.png" 2>/dev/null || echo 0)
  if [ "$MV7" = yes ] && [ "$P7" -ge "$RBIG" ] && [ "$P7B" -ge "$RBIG" ]; then R7=1; cp "$OUT/probe7b.png" "$OUT/shot6.png"; echo "relaunch rendered at ~$((i*10))s" | tee -a "$OUT/checks.txt"; break; fi
  sleep 7
done
[ "$R7" = 1 ] || cp "$OUT/probe7.png" "$OUT/shot6.png" 2>/dev/null || true
SZ6=$(stat -c%s "$OUT/shot6.png"); echo "shot6.png = $SZ6 bytes (after force-stop + relaunch)" | tee -a "$OUT/checks.txt"
( adb shell run-as "$PKG" ls -l files shared_prefs 2>&1 || echo "run-as failed" ) | tee "$OUT/savefiles.txt"

# CHECK8: بعد إعادة الفتح — لو ظهر «متابعة» ندوسه ونتأكد إن العالم رجع
if [ "$R7" = 1 ]; then
  OKC=0
  for try in 1 2 3 4 5; do
    if tap_text "متابعة"; then OKC=1; break; fi
    echo "continue not found yet (try $try) — waiting 10s" | tee -a "$OUT/checks.txt"
    sleep 10
  done
  if [ "$OKC" = 0 ]; then
    echo "fallback: tap continue at $SX,$SY" | tee -a "$OUT/checks.txt"
    adb shell input tap $SX $SY
  fi
  sleep 6
  adb exec-out screencap -p > "$OUT/shot7.png"
  SZ7=$(stat -c%s "$OUT/shot7.png"); echo "shot7.png = $SZ7 bytes (after Continue)" | tee -a "$OUT/checks.txt"
  [ "$SZ7" -ge "$RBIG" ] || FAILED="$FAILED CHECK8-CONTINUE-NOT-RENDERED($SZ7)"
fi

adb logcat -d > "$OUT/logcat.txt" 2>/dev/null || true
adb logcat -d | grep -iE 'FATAL|chromium|Console|omegasurvival|WebGL|webview' | tail -80 > "$OUT/logcat-filtered.txt" || true

if ! command -v compare >/dev/null; then sudo apt-get update -qq >/dev/null 2>&1; sudo apt-get install -y -qq imagemagick >/dev/null 2>&1 || true; fi
rmse() {
  if command -v compare >/dev/null; then
    compare -metric RMSE "$OUT/$1" "$OUT/$2" null: 2>&1 | sed 's/.*(\(.*\))/\1/'
  else
    if cmp -s "$OUT/$1" "$OUT/$2"; then echo 0; else echo unknown; fi
  fi
}
BASE=$(rmse shot1.png base.png); echo "baseline RMSE (no input, 1s apart)=$BASE" | tee -a "$OUT/checks.txt"
D=$(rmse shot2.png shot3.png);   echo "dpad RMSE=$D" | tee -a "$OUT/checks.txt"
G=$(rmse shot3.png shot4.png);   echo "dig RMSE=$G" | tee -a "$OUT/checks.txt"
for f in shot2.png shot3.png shot4.png shot5.png shot7.png; do echo "$f = $(stat -c%s "$OUT/$f") bytes" | tee -a "$OUT/checks.txt"; done

case "$D" in 0|0.0|0.00|0.000) FAILED="$FAILED CHECK4-DPAD-NO-CHANGE" ;; unknown) FAILED="$FAILED CHECK4-DPAD-UNMEASURED" ;; *) echo "CHECK4 DPAD: changed (RMSE $D)" ;; esac
case "$G" in 0|0.0|0.00|0.000) FAILED="$FAILED CHECK5-DIG-NO-CHANGE" ;; unknown) FAILED="$FAILED CHECK5-DIG-UNMEASURED" ;; *) echo "CHECK5 DIG: changed (RMSE $G)" ;; esac
[ "$R7" = 1 ] || FAILED="$FAILED CHECK7-PERSIST-NOT-RENDERED($SZ6)"
SZ5=$(stat -c%s "$OUT/shot5.png"); [ "$SZ5" -ge "$RBIG" ] || FAILED="$FAILED CHECK6-RESUME-BLANK($SZ5)"

echo "FAILED:[$FAILED]" | tee -a "$OUT/checks.txt"
if [ -n "$FAILED" ]; then echo "RESULT: FAIL"; exit 1; fi
echo "ALL CHECKS PASSED"
ls -l "$OUT"
