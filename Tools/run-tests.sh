#!/usr/bin/env bash
# Runs the play-mode tests without opening the editor and without touching the PC's sound, so music or a video keeps
# playing. Unity must not have the project open.
# Usage: Tools/run-tests.sh [test filter] [--pictures DIR]
#   Tools/run-tests.sh                              all tests
#   Tools/run-tests.sh ShortDrive.Tests.HomeTests   one fixture or test
#   Tools/run-tests.sh BuildingPictures --pictures /tmp/shots   also saves the pictures the tests take
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

VERSION="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt)"
UNITY="${UNITY_EDITOR_DIR:-$HOME/Unity/Hub/Editor/$VERSION/Editor}/Unity"
[[ -x "$UNITY" ]] || { echo "Unity $VERSION not found at $UNITY" >&2; exit 2; }

FILTER=""
SHOTS=""
while [[ $# -gt 0 ]]; do
    case "$1" in
        --pictures) SHOTS="$2"; shift 2 ;;
        *) FILTER="$1"; shift ;;
    esac
done

mkdir -p Logs
LOG="Logs/tests.log"
RESULTS="Logs/test-results.xml"

# Sound goes nowhere: ALSA's devices are null, and PulseAudio / PipeWire can't be reached.
export ALSA_CONFIG_PATH="$ROOT/Tools/silent-alsa.conf"
export PULSE_SERVER="unix:/nonexistent/none"
export PIPEWIRE_REMOTE="/nonexistent/none"
[[ -n "$SHOTS" ]] && export SHOTS_DIR="$SHOTS"

args=(-batchmode -projectPath "$ROOT" -runTests -testPlatform PlayMode -testResults "$RESULTS" -logFile "$LOG")
[[ -n "$FILTER" ]] && args+=(-testFilter "$FILTER")

echo "Running tests (silently; log: $LOG)..."
status=0
"$UNITY" "${args[@]}" || status=$?
grep -o 'total="[0-9]*" passed="[0-9]*" failed="[0-9]*"' "$RESULTS" | head -1 || true
grep 'error CS' "$LOG" | sort -u | head -20 || true
exit $status
