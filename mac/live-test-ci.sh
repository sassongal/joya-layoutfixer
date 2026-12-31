#!/bin/bash
# Installs the app, gives it permission and runs the typing test. Only for a throwaway CI machine: it edits the system's
# permission database, which macOS does not allow on a normal Mac.
set -euo pipefail
[ -n "${CI:-}" ] || { echo "CI only. On your own Mac follow docs/TESTING.md."; exit 1; }
cd "$(dirname "$0")/.."
for id in net.joya-tech.layoutfixer net.joya-tech.livetyping; do
  for service in kTCCServiceAccessibility kTCCServicePostEvent kTCCServiceListenEvent; do
    sudo sqlite3 "/Library/Application Support/com.apple.TCC/TCC.db" \
      "INSERT OR REPLACE INTO access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier) VALUES ('$service', '$id', 0, 2, 4, 1, 'UNUSED');"
  done
done
sudo killall tccd || true
sleep 3 # it reads the database again; asked too early it says no for good
sudo xattr -dr com.apple.quarantine "/Applications/Google Chrome.app" || true # or it waits for "are you sure"
cp -R artifacts/mac/Joya-layoutfixer.app artifacts/mac/LiveTyping.app /Applications/
open /Applications/Joya-layoutfixer.app
sleep 8
pgrep -x JoyaLayoutfixer || { echo "the app is not running"; ls ~/Library/Logs/DiagnosticReports 2>/dev/null; exit 1; }
report="$PWD/artifacts/mac/live.txt"
open /Applications/LiveTyping.app --args "$report" "$PWD/tests/editors.html"
mkdir -p artifacts/mac/screens
for i in $(seq 1 45); do
  sleep 10
  screencapture -x "artifacts/mac/screens/$i.png" || true
  grep -qs ' passed$' "$report" && break
  [ "$i" -lt 6 ] || pgrep -x LiveTyping > /dev/null || break # a slow machine may need a while to open it
done
ls ~/Library/Logs/DiagnosticReports 2>/dev/null || true
cat "$report"
ls -la "$HOME/Library/Application Support/Joya-layoutfixer"
ps -o rss=,%cpu= -p "$(pgrep -x JoyaLayoutfixer)"
grep -q '^FAIL' "$report" && exit 1 || true
grep -q ' passed$' "$report"
