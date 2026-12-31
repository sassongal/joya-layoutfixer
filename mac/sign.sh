#!/bin/bash
# Signs the built app with a Developer ID, has Apple check it (notarization) and packs it again. After that a Mac opens it
# without a warning, and an update keeps the Accessibility permission.
# Usage: mac/sign.sh [zip]      Needs mac/build.sh first, or a zip that CI built.
#
# The certificate comes from the keychain ("Developer ID Application: ..."). Apple's service is reached with either
#   APPLE_ID, APPLE_APP_SPECIFIC_PASSWORD and APPLE_TEAM_ID in the environment (CI), or
#   a keychain profile named "joya", made once by the owner:  xcrun notarytool store-credentials joya
set -euo pipefail
cd "$(dirname "$0")/.."
zip="${1:-artifacts/mac/Joya-layoutfixer-mac.zip}"
identity="$(security find-identity -v -p codesigning | sed -n 's/.*"\(Developer ID Application: .*\)"/\1/p' | head -1)"
[ -n "$identity" ] || { echo "No Developer ID Application certificate with its private key in the keychain. See docs/RELEASING.md."; exit 1; }
if [ -n "${APPLE_ID:-}" ]; then
  apple=(--apple-id "$APPLE_ID" --password "$APPLE_APP_SPECIFIC_PASSWORD" --team-id "$APPLE_TEAM_ID")
else
  apple=(--keychain-profile joya)
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
ditto -x -k "$zip" "$work"
app="$work/Joya-layoutfixer.app"
sign=(codesign --force --options runtime --timestamp --sign "$identity")
"${sign[@]}" "$app/Contents/Frameworks/libjoyacore.dylib"
"${sign[@]}" "$app"
codesign --verify --strict --deep "$app"

ditto -c -k --keepParent "$app" "$work/upload.zip"
xcrun notarytool submit "$work/upload.zip" "${apple[@]}" --wait | tee "$work/notary.txt"
if ! grep -q 'status: Accepted' "$work/notary.txt"; then
  xcrun notarytool log "$(sed -n 's/^ *id: //p' "$work/notary.txt" | head -1)" "${apple[@]}" || true
  exit 1
fi
xcrun stapler staple "$app"
spctl --assess --type execute --verbose "$app"
rm -f "$zip"
ditto -c -k --keepParent "$app" "$zip"
echo "Signed: $zip"
