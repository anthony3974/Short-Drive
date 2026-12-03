#!/usr/bin/env bash
# Plays two (or three) copies of the game against each other on this computer, over the loopback network, to check that
# hosting, finding, joining and leaving work, and that a joining phone builds the host's world. Builds a Linux player first
# (Unity must not have the project open), unless told not to.
# Usage: Tools/test-together.sh [--no-build]
#        Tools/test-together.sh --shots DIR   also takes pictures of the screen (opens small windows for a few seconds)
#        Tools/test-together.sh --only-shots DIR   just the pictures
# Needs a display (it sets DISPLAY=:0 if none is set), but no window opens unless --shots is given.
set -uo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

BUILD=1
SHOTS=""
ONLY_SHOTS=0
while [[ $# -gt 0 ]]; do
    case "$1" in
        --no-build) BUILD=0; shift ;;
        --shots) SHOTS="$(realpath -m "$2")"; shift 2 ;;
        --only-shots) SHOTS="$(realpath -m "$2")"; ONLY_SHOTS=1; shift 2 ;;
        *) echo "Unknown argument $1" >&2; exit 2 ;;
    esac
done

export DISPLAY="${DISPLAY:-:0}"
export XAUTHORITY="${XAUTHORITY:-$HOME/.Xauthority}"
# No sound, as with the other test scripts.
export ALSA_CONFIG_PATH="$ROOT/Tools/silent-alsa.conf"
export PULSE_SERVER="unix:/nonexistent/none"
export PIPEWIRE_REMOTE="/nonexistent/none"

PLAYER="Builds/Linux/ShortDrive.x86_64"
OUT="Logs/together"

if [[ $BUILD == 1 ]]; then
    VERSION="$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt)"
    UNITY="${UNITY_EDITOR_DIR:-$HOME/Unity/Hub/Editor/$VERSION/Editor}/Unity"
    [[ -x "$UNITY" ]] || { echo "Unity $VERSION not found at $UNITY" >&2; exit 2; }
    mkdir -p Logs
    # Building for Linux rewrites the render settings; put them back unless there was something of yours in them.
    git diff --quiet -- Assets/Settings && SETTINGS_CLEAN=1 || SETTINGS_CLEAN=0
    echo "Building the Linux player (log: Logs/linux-build.log)..."
    if ! "$UNITY" -batchmode -buildTarget Linux64 -projectPath "$ROOT" \
            -executeMethod ShortDrive.EditorTools.TestPlayerBuild.CommandLine -logFile Logs/linux-build.log; then
        grep -E 'error CS|Error|Exception' Logs/linux-build.log | sort -u | head -20 >&2
        echo "Build failed." >&2
        exit 1
    fi
    [[ "${SETTINGS_CLEAN:-0}" == 1 ]] && git checkout -- Assets/Settings
fi
[[ -x "$PLAYER" ]] || { echo "$PLAYER is missing: run without --no-build." >&2; exit 2; }

rm -rf "$OUT"
mkdir -p "$OUT"
[[ -n "$SHOTS" ]] && mkdir -p "$SHOTS"

PIDS=()
# start NAME ARGS...: runs one copy of the game, and notes its report in $OUT/NAME.report
start() {
    local name="$1"; shift
    local window=(-batchmode)
    [[ -n "$SHOTS" ]] && window=(-screen-width 960 -screen-height 540 -screen-fullscreen 0)
    "$PLAYER" "${window[@]}" -logFile "$OUT/$name.log" -together-report "$OUT/$name.report" "$@" >/dev/null 2>&1 &
    PIDS+=($!)
}
finish() { wait "${PIDS[@]}" 2>/dev/null; PIDS=(); }
shot() { [[ -n "$SHOTS" ]] && echo -together-shot "$SHOTS/$1.png"; }

FAILED=0
field() { sed -n "s/^$2=//p" "$OUT/$1.report" 2>/dev/null | head -1; }
check() { # check DESCRIPTION ACTUAL EXPECTED
    if [[ "$2" == "$3" ]]; then echo "  ok    $1"; else echo "  FAIL  $1: expected '$3', got '$2'"; FAILED=1; fi
}
contains() { # contains DESCRIPTION TEXT NEEDLE
    if [[ "$2" == *"$3"* ]]; then echo "  ok    $1"; else echo "  FAIL  $1: '$2' lacks '$3'"; FAILED=1; fi
}
near() { # near DESCRIPTION "x,z" "x,z" METRES
    local far
    far="$(python3 -c "
import sys
try:
    a=[float(v) for v in sys.argv[1].split(',')]; b=[float(v) for v in sys.argv[2].split(',')]
    print(round(((a[0]-b[0])**2+(a[1]-b[1])**2)**0.5, 2))
except Exception:
    print('nan')" "$2" "$3")"
    if python3 -c "import sys; sys.exit(0 if float(sys.argv[1]) <= float(sys.argv[2]) else 1)" "$far" "$4" 2>/dev/null; then
        echo "  ok    $1 (${far} m apart)"
    else
        echo "  FAIL  $1: '$2' and '$3' are $far m apart, more than $4"; FAILED=1
    fi
}
close() { # close DESCRIPTION NUMBER NUMBER TOLERANCE
    if python3 -c "import sys; sys.exit(0 if abs(float(sys.argv[1]) - float(sys.argv[2])) <= float(sys.argv[3]) else 1)" "$2" "$3" "$4" 2>/dev/null; then
        echo "  ok    $1 ($2 and $3)"
    else
        echo "  FAIL  $1: '$2' and '$3' differ by more than $4"; FAILED=1
    fi
}
below() { # below DESCRIPTION NUMBER LIMIT
    if python3 -c "import sys; sys.exit(0 if float(sys.argv[1]) < float(sys.argv[2]) else 1)" "$2" "$3" 2>/dev/null; then
        echo "  ok    $1 ($2)"
    else
        echo "  FAIL  $1: $2 is not below $3"; FAILED=1
    fi
}
above() { # above DESCRIPTION NUMBER LIMIT
    if python3 -c "import sys; sys.exit(0 if float(sys.argv[1]) > float(sys.argv[2]) else 1)" "$2" "$3" 2>/dev/null; then
        echo "  ok    $1 ($2)"
    else
        echo "  FAIL  $1: $2 is not above $3"; FAILED=1
    fi
}
nonempty() {
    if [[ -n "$2" ]]; then echo "  ok    $1"; else echo "  FAIL  $1: nothing there"; FAILED=1; fi
}

if [[ $ONLY_SHOTS == 1 ]]; then
    start host -together-host -together-seed 777 -together-seconds 20 -together-menu $(shot host-hosting)
    sleep 7
    start client -together-join 127.0.0.1 -together-seconds 11 $(shot client-joined)
    finish
    start search -together-search -together-seconds 8 -together-menu $(shot client-searching)
    finish
    start idle -together-idle -together-seconds 8 -together-menu $(shot start-screen)
    finish
    ls "$SHOTS"
    exit 0
fi

echo "A phone joins a game in another world: it builds the host's world"
start host -together-host -together-seed 777 -together-seconds 24 -together-menu $(shot host-hosting)
sleep 7
start client -together-join 127.0.0.1 -together-seconds 12 $(shot client-joined)
finish
check "host is hosting" "$(field host state)" Hosting
check "the other phone was counted" "$(field host peakPlayers)" 1
check "client is in the game" "$(field client state)" Joined
check "client built the host's seed" "$(field client seed)" 777
nonempty "client has a world" "$(field client world)"
check "same road, land and buildings" "$(field client world)" "$(field host world)"
check "same number of meshes built" "$(field client built)" "$(field host built)"

echo "A phone finds the game by itself"
start host -together-host -together-seed 31 -together-seconds 24
sleep 7
start client -together-join find -together-seconds 14
finish
check "client found it and joined" "$(field client state)" Joined
check "client built the host's seed" "$(field client seed)" 31
check "same world" "$(field client world)" "$(field host world)"

echo "Two phones with the same world need no restart"
start host -together-host -together-seconds 22
sleep 7
start client -together-join 127.0.0.1 -together-seconds 10
finish
check "client joined" "$(field client state)" Joined
check "same seed" "$(field client seed)" "$(field host seed)"
check "same world" "$(field client world)" "$(field host world)"

echo "A different version of the game is turned away"
start host -together-host -together-seconds 20
sleep 7
start client -together-join 127.0.0.1 -together-protocol 99 -together-seconds 9
finish
check "client failed" "$(field client state)" Failed
contains "and says why" "$(field client message)" "different version"

echo "A third phone can't join a full game"
start host -together-host -together-seconds 30
sleep 7
start first -together-join 127.0.0.1 -together-seconds 20
sleep 7
start second -together-join 127.0.0.1 -together-seconds 10
finish
check "first is in" "$(field first state)" Joined
check "second is out" "$(field second state)" Failed
check "host counts one" "$(field host peakPlayers)" 1

echo "The host leaves"
start host -together-host -together-seconds 14
sleep 7
start client -together-join 127.0.0.1 -together-seconds 24
finish
check "client has lost the game and is trying to get back" "$(field client state)" Reconnecting
contains "and says so" "$(field client message)" "Lost"

echo "The host stays away, and the other gives up and plays on alone"
start host -together-host -together-seconds 12
sleep 7
start client -together-join 127.0.0.1 -together-reconnect 5 -together-seconds 24
finish
check "client gave up" "$(field client state)" Failed
contains "and says so" "$(field client message)" "get back"
check "the car is its own again" "$(field client carRemote)" False
check "playing alone" "$(field client role)" Alone

echo "The other phone leaves"
start host -together-host -together-seconds 26
sleep 7
start client -together-join 127.0.0.1 -together-seconds 8
finish
check "host is still hosting" "$(field host state)" Hosting
check "nobody is left with it" "$(field host players)" 0
check "but someone was" "$(field host peakPlayers)" 1

echo "Nobody is hosting"
start client -together-join 127.0.0.1 -together-seconds 16
finish
check "joining gives up" "$(field client state)" Failed
contains "and says where" "$(field client message)" "127.0.0.1"

echo "Looking for games finds none"
start client -together-search -together-seconds 8 -together-menu $(shot client-searching)
finish
check "still looking" "$(field client state)" Searching
check "found none" "$(field client games)" 0

echo "Two phones walk about and see each other"
start host -together-host -together-seed 31 -together-script stroll -together-seconds 40
sleep 7
start client -together-join 127.0.0.1 -together-script stroll -together-seconds 30
finish
check "the host met the other" "$(field host met)" yes
check "the other met the host" "$(field client met)" yes
check "the host sees the other as a person" "$(field host peerSeat)" None
near "the host sees where the other is" "$(field host peer)" "$(field client me)" 0.7
near "the other sees where the host is" "$(field client peer)" "$(field host me)" 0.7
above "the other moved from beside the host" "$(python3 -c "import sys; a=[float(v) for v in sys.argv[1].split(',')]; b=[float(v) for v in sys.argv[2].split(',')]; print(((a[0]-b[0])**2+(a[1]-b[1])**2)**0.5)" "$(field host me)" "$(field client me)")" 3

echo "One drives and the other rides"
start host -together-host -together-seed 31 -together-script lead -together-seconds 75
sleep 7
start client -together-join 127.0.0.1 -together-script ride -together-seconds 65
finish
check "host met the other" "$(field host met)" yes
check "host got to the door" "$(field host atDoor)" yes
check "the other got in beside" "$(field host boarded)" yes
check "the other is a passenger" "$(field client seated)" Passenger
above "host reached speed" "$(field host topSpeedKmh)" 40
check "host's car is its own" "$(field host carRemote)" False
check "the other's car is only shown" "$(field client carRemote)" True
check "host stopped" "$(field host stopped)" yes
check "host got out" "$(field host out)" yes
check "the other saw the host get out" "$(field client peerSeat)" None
check "the other got out" "$(field client out)" yes
check "the other is on foot" "$(field client seatAfter)" None
near "both see the car in the same place" "$(field client car)" "$(field host car)" 0.5
near "the host sees where the other got out" "$(field host peer)" "$(field client me)" 0.7
check "nothing stayed open at speed" "$(field client doorOpenAtSpeed)" no
above "the car was measured while it drove" "$(field client shownWindows)" 40
below "the car is shown at the speed it goes, on average" "$(field client shownAvgError)" 0.1
below "and never in jumps" "$(field client shownWorstError)" 0.5

echo "One drives and the other rides, over a bad connection (15% lost, 40 to 120 ms late)"
start host -together-host -together-seed 31 -together-script lead -together-bad 0.15,40,80 -together-seconds 75
sleep 7
start client -together-join 127.0.0.1 -together-script ride -together-bad 0.15,40,80 -together-seconds 65
finish
check "the other got in beside" "$(field host boarded)" yes
above "host reached speed" "$(field host topSpeedKmh)" 40
check "the other's car is only shown" "$(field client carRemote)" True
check "still in the game" "$(field client state)" Joined
check "the other got out" "$(field client out)" yes
near "both see the car in the same place" "$(field client car)" "$(field host car)" 1.5
above "the car was measured while it drove" "$(field client shownWindows)" 40
below "the car is shown at the speed it goes, on average" "$(field client shownAvgError)" 0.15
below "and never in big jumps" "$(field client shownWorstError)" 0.8
echo "  info  $(grep '^link=' "$OUT/client.report")"

echo "Two players share an item, the trunk, the meters and a door"
start host -together-host -together-seed 31 -together-script share -together-seconds 70
sleep 7
start client -together-join 127.0.0.1 -together-script share -together-seconds 58
finish
check "the host met the other" "$(field host met)" yes
check "the item was there to reach for" "$(field host haveItem)" yes
held="$(field host held)/$(field client held)"
if [[ "$held" == "None/None" || ( "$(field host held)" != None && "$(field client held)" != None ) ]]; then
    echo "  FAIL  exactly one got the item: host '$(field host held)', other '$(field client held)'"; FAILED=1
else echo "  ok    exactly one got the item ($held)"; fi
check "it is gone from the host's shelf" "$(field host taken)" yes
check "and from the other's" "$(field client taken)" yes
check "it went in the trunk, as the host sees it" "$(field host stored)" 1
check "and as the other sees it" "$(field client stored)" 1
below "the host's meters ran low" "$(field host foodLow)" 0.3
close "the other sees the same food meter" "$(field client foodLow)" "$(field host foodLow)" 0.05
check "the other took it out of the trunk" "$(field client tookOut)" yes
close "the host's food meter rose or not as the other's does" "$(field client foodEnd)" "$(field host foodEnd)" 0.05
close "and the water meter" "$(field client waterEnd)" "$(field host waterEnd)" 0.05
above "something was eaten" "$(python3 -c "import sys; print(float(sys.argv[1]) + float(sys.argv[2]))" "$(field host foodEnd)" "$(field host waterEnd)")" 0.3
check "the trunk is empty for the host" "$(field host trunkEnd)" 0
check "and for the other" "$(field client trunkEnd)" 0
check "the other opened the front door; the host sees it" "$(field host frontDoor)" yes
check "and the other sees it" "$(field client frontDoor)" yes

echo "The other phone loses the connection and gets back in"
start host -together-host -together-seed 31 -together-script blip -together-seconds 40
sleep 7
start client -together-join 127.0.0.1 -together-script blip -together-seconds 31
finish
check "the other noticed it was lost" "$(field client lost)" yes
check "and got back in" "$(field client back)" yes
check "once" "$(field client reconnects)" 1
check "it is in the game at the end" "$(field client state)" Joined
check "the host saw the other go away" "$(field host peerWentAway)" yes
check "and the host sees them again" "$(field host peerBack)" yes
check "and the other sees the host" "$(field client peerHere)" True
near "the host sees where the other is" "$(field host peer)" "$(field client me)" 0.7
near "the other sees where the host is" "$(field client peer)" "$(field host me)" 0.7

echo "A phone that dropped without saying so is replaced when it comes back"
start host -together-host -together-seconds 40
sleep 7
start first -together-join 127.0.0.1 -together-seconds 30
sleep 5
victim="${PIDS[-1]}"
kill -9 "$victim" 2>/dev/null
wait "$victim" 2>/dev/null
unset 'PIDS[-1]'
sleep 3.5
start second -together-join 127.0.0.1 -together-seconds 20
finish
check "the second is in the game" "$(field second state)" Joined
check "the host is still hosting" "$(field host state)" Hosting

if [[ -n "$SHOTS" ]]; then
    start idle -together-idle -together-seconds 8 -together-menu $(shot start-screen)
    finish
fi

if [[ $FAILED == 0 ]]; then echo "All together checks passed."; else echo "Some together checks failed (logs in $OUT)."; fi
exit $FAILED
