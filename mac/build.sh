#!/bin/bash
# Builds artifacts/mac/Joya-layoutfixer.app and Joya-layoutfixer-mac.zip, for Apple silicon and Intel.
# Usage: mac/build.sh [version]
# Signs for this computer only, unless JOYA_SIGN_IDENTITY names a "Developer ID Application" certificate in the keychain.
set -euo pipefail
cd "$(dirname "$0")/.."
version="${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/LayoutFixer.App/LayoutFixer.App.csproj)}"
out=artifacts/mac
rm -rf "$out"
mkdir -p "$out"

for arch in arm64 x64; do
  dotnet publish src/LayoutFixer.Bridge -c Release -r "osx-$arch" -o "$out/core-$arch" --nologo -v q
done
lipo -create "$out"/core-*/joyacore.dylib -output "$out/libjoyacore.dylib"
install_name_tool -id @rpath/libjoyacore.dylib "$out/libjoyacore.dylib"

swift build --package-path mac -c release --arch arm64 --arch x86_64
built="$(swift build --package-path mac -c release --arch arm64 --arch x86_64 --show-bin-path)"

app="$out/Joya-layoutfixer.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Frameworks" "$app/Contents/Resources"
cp "$built/JoyaLayoutfixer" "$app/Contents/MacOS/"
cp "$out/libjoyacore.dylib" "$app/Contents/Frameworks/"
cp LICENSE data/ATTRIBUTION.md "$app/Contents/Resources/"
sed "s/VERSION/$version/" mac/Info.plist > "$app/Contents/Info.plist"

icons="$out/AppIcon.iconset"
mkdir "$icons"
for size in 16 32 128 256 512; do
  sips -z $size $size mac/icon.png --out "$icons/icon_${size}x${size}.png" > /dev/null
  sips -z $((size * 2)) $((size * 2)) mac/icon.png --out "$icons/icon_${size}x${size}@2x.png" > /dev/null
done
iconutil -c icns "$icons" -o "$app/Contents/Resources/AppIcon.icns"

identity="${JOYA_SIGN_IDENTITY:--}"
options=(--force --sign "$identity")
if [ "$identity" != "-" ]; then options+=(--options runtime --timestamp); fi
codesign "${options[@]}" "$app/Contents/Frameworks/libjoyacore.dylib"
codesign "${options[@]}" "$app"
codesign --verify --strict "$app"

# The typing test, as an app of its own so that macOS can give it permission.
test_app="$out/LiveTyping.app"
mkdir -p "$test_app/Contents/MacOS"
cp "$built/LiveTyping" "$test_app/Contents/MacOS/"
sed -e "s/VERSION/$version/" -e 's/net.joya-tech.layoutfixer/net.joya-tech.livetyping/' -e 's/>JoyaLayoutfixer</>LiveTyping</' -e '/LSUIElement/d' mac/Info.plist > "$test_app/Contents/Info.plist"
codesign --force --sign - "$test_app"

ditto -c -k --keepParent "$app" "$out/Joya-layoutfixer-mac.zip"
lipo -archs "$app/Contents/MacOS/JoyaLayoutfixer"
lipo -archs "$app/Contents/Frameworks/libjoyacore.dylib"
du -sh "$app" | cut -f1
