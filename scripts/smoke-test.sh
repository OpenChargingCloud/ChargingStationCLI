#!/bin/bash
#
# Smoke test for a built ChargingStationCLI binary (used by ci.yml and nightly.yml).
# Starts the station against a temporary directory and verifies:
#   - GET /              -> 200 with the embedded web interface
#   - GET /api/v1/status -> 401 (JSON API shut to unauthenticated requests)
#   - GET /api/v1/clock  -> 401 (route exists and requires authentication)
#   - SSH on 22126       -> SSH-2.0-* banner

set -u

cd "$(dirname "$0")/.."

binary="${1:-ChargingStationCLI/bin/Release/net11.0/cloud.charging.open.ChargingStation.dll}"

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

dotnet "$binary" \
    --port      18126 \
    --ssh-port  22126 \
    --accounts  "$tmp/accounts" \
    --config    "$tmp/configuration.json" \
    --log-file  "$tmp/logs" \
    --no-kiosk \
    --no-local-app \
    > "$tmp/console.log" 2>&1 &
pid=$!

# curl -w writes "000" itself when it could not connect, so nothing may be
# appended on failure ("000000" is not "000"), and "|| true" keeps curl's
# exit 7 from ending the shell before it has waited.
root=000
for _ in $(seq 1 60); do
    root="$(curl -sS -o "$tmp/index.html" -w '%{http_code}' http://127.0.0.1:18126/ 2>/dev/null || true)"
    root="${root:-000}"
    if [ "$root" != 000 ]; then
        break
    fi
    # Gone rather than slow: stop waiting for it.
    kill -0 "$pid" 2>/dev/null || break
    sleep 1
done

api="$(curl -sS -o /dev/null -w '%{http_code}' http://127.0.0.1:18126/api/v1/status 2>/dev/null || true)"
api="${api:-000}"

clock="$(curl -sS -o /dev/null -w '%{http_code}' http://127.0.0.1:18126/api/v1/clock 2>/dev/null || true)"
clock="${clock:-000}"

# Its command line over SSH, on a port of its own: 22126 is below Linux's
# ephemeral port range (32768-60999), below Windows' (49152+), and clear of
# the defaults 22347-22353. An SSH server speaks first, so its first line is
# its banner.
ssh_banner="$(timeout 5 bash -c 'exec 3<>/dev/tcp/127.0.0.1/22126 && head -n 1 <&3' 2>/dev/null | tr -d '\r' || true)"

# Asked before it is stopped, so that the answer below means something.
running=0
kill -0 "$pid" 2>/dev/null && running=1

kill "$pid" 2>/dev/null || true
wait "$pid" 2>/dev/null || true

echo "GET /                -> $root"
echo "GET /api/v1/status   -> $api"
echo "GET /api/v1/clock    -> $clock"
echo "SSH 22126            -> ${ssh_banner:-nothing}"

# What the banner says this was built from - in every run, not only a red one,
# because a stamp that reads "unknown" or "-dirty" is worth seeing while
# everything else is green.
awk '/^  built from/ { f = 1 } f && !/^  built from/ && !/^                 / { f = 0 } f' "$tmp/console.log" || true

fault=0
if [ "$root" != 200 ]; then
    echo "The web interface did not answer."
    fault=1
elif ! grep -q "<title>Charging Station</title>" "$tmp/index.html"; then
    echo "Something answered, but it is not the embedded web interface."
    fault=1
fi
if [ "$api" != 401 ]; then
    echo "The JSON API answered $api where 401 was expected: it is supposed to be shut to anyone not signed in."
    fault=1
fi
if [ "$clock" != 401 ]; then
    echo "The clock answered $clock where 401 was expected: a 404 means the route has gone missing, a 200 that it is open to anyone."
    fault=1
fi
case "$ssh_banner" in
    SSH-2.0-*) ;;
    *) echo "The SSH server did not answer on 22126."; fault=1 ;;
esac

if [ "$fault" != 0 ]; then
    echo
    if [ "$running" = 1 ]; then
        echo "It was still running when it was asked."
    else
        echo "It was no longer running when it was asked."
    fi
    echo "What it said, without the first-start password:"
    grep -v -i password "$tmp/console.log" || echo "(nothing at all)"
    exit 1
fi
