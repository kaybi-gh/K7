#!/usr/bin/env bash
# Installs the K7MibcLaunch + K7TourServer APK on the running emulator, starts it and waits
# for the AotProfileTour-done marker. Always exits 0 once adb answers: the outcome goes to
# OUT_DIR/result (done, timeout, crashed, install-failed) and aot-check-report.py judges it.
# A non-zero exit means the emulator itself is broken, which the workflow may retry.
#
# With K7_TOUR_USERNAME / K7_TOUR_PASSWORD and K7_TOUR_SERVER set (K7TourSignIn=account APK),
# approve-device-code.py signs the app in as the tour account in the background.
#
# Usage: run-aot-tour.sh APK OUT_DIR [TIMEOUT_SECONDS]
set -uo pipefail

apk="$1"
out="$2"
timeout="${3:-1800}"
package="com.k7.maui"

mkdir -p "${out}"
rm -f "${out}/result"

result() {
    echo "$1" > "${out}/result"
    echo "Tour result: $1"
}

# A dead emulator is the only failure worth a retry.
adb wait-for-device || exit 1
adb shell true || exit 1

adb logcat -G 16M >/dev/null 2>&1 || true
adb logcat -c || true

if ! adb install -r -g "${apk}" > "${out}/install.txt" 2>&1; then
    cat "${out}/install.txt"
    result install-failed
    exit 0
fi

adb logcat -v threadtime > "${out}/logcat-full.txt" 2>&1 &
logcat_pid=$!

approve_pid=""
if [ -n "${K7_TOUR_USERNAME:-}" ] && [ -n "${K7_TOUR_PASSWORD:-}" ] && [ -n "${K7_TOUR_SERVER:-}" ]; then
    python3 -I "$(dirname "$0")/approve-device-code.py" "${K7_TOUR_SERVER}" "${out}/logcat-full.txt" 600 \
        > "${out}/approve.txt" 2>&1 &
    approve_pid=$!
fi

adb shell monkey -p "${package}" -c android.intent.category.LAUNCHER 1 > /dev/null 2>&1

start=$(date +%s)
outcome=timeout
seen_process=false
last_marker=""
while :; do
    if grep -q "AotProfileTour-done" "${out}/logcat-full.txt"; then
        outcome=done
        break
    fi

    marker=$(grep -o "AotProfileTour-[A-Za-z-]*" "${out}/logcat-full.txt" | tail -n 1 || true)
    if [ -n "${marker}" ] && [ "${marker}" != "${last_marker}" ]; then
        echo "$(( $(date +%s) - start ))s ${marker}"
        last_marker="${marker}"
    fi

    if adb shell pidof "${package}" > /dev/null 2>&1; then
        seen_process=true
    elif [ "${seen_process}" = true ]; then
        outcome=crashed
        break
    fi

    if [ $(( $(date +%s) - start )) -ge "${timeout}" ]; then
        break
    fi

    sleep 10
done

if [ -n "${approve_pid}" ]; then
    kill "${approve_pid}" 2>/dev/null || true
    wait "${approve_pid}" 2>/dev/null || true
    cat "${out}/approve.txt" 2>/dev/null || true
fi

adb exec-out screencap -p > "${out}/screen.png" 2>/dev/null || true
sleep 2
kill "${logcat_pid}" 2>/dev/null || true
wait "${logcat_pid}" 2>/dev/null || true

grep -E " (K7-Error|K7-Trace|K7-Startup) *:" "${out}/logcat-full.txt" > "${out}/logcat-k7.txt" || true

result "${outcome}"
exit 0
