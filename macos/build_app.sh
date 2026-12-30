#!/bin/bash
set -euo pipefail

APP_NAME="Lyrics Spotify Widget"
BIN_NAME="LyricsSpotifyWidget"
BUNDLE_ID="club.legitplayer.lsw"
OUT_APP="dist/${APP_NAME}.app"

echo "Building ${APP_NAME} (Release)..."
ARCH=$(uname -m)
SDK_PATH=$(xcrun --sdk macosx --show-sdk-path)

rm -rf "${OUT_APP}"
mkdir -p "${OUT_APP}/Contents/MacOS" "${OUT_APP}/Contents/Resources"

swiftc -O \
  -sdk "${SDK_PATH}" \
  -target "${ARCH}-apple-macos13.0" \
  -parse-as-library \
  Sources/LyricsSpotifyWidget/*.swift \
  -o "${OUT_APP}/Contents/MacOS/${BIN_NAME}"
chmod +x "${OUT_APP}/Contents/MacOS/${BIN_NAME}"

# Generate AppIcon.icns from Assets/app.png if present
if [ -f "Assets/app.png" ]; then
  ICONSET="dist/AppIcon.iconset"
  rm -rf "${ICONSET}"
  mkdir -p "${ICONSET}"
  for sz in 16 32 64 128 256 512; do
    sips -z "${sz}" "${sz}" "Assets/app.png" --out "${ICONSET}/icon_${sz}x${sz}.png" >/dev/null
    sz2=$((sz * 2))
    sips -z "${sz2}" "${sz2}" "Assets/app.png" --out "${ICONSET}/icon_${sz}x${sz}@2x.png" >/dev/null
  done
  iconutil -c icns "${ICONSET}" -o "${OUT_APP}/Contents/Resources/AppIcon.icns"
  rm -rf "${ICONSET}"
fi

cat > "${OUT_APP}/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>${APP_NAME}</string>
  <key>CFBundleDisplayName</key>
  <string>${APP_NAME}</string>
  <key>CFBundleIdentifier</key>
  <string>${BUNDLE_ID}</string>
  <key>CFBundleVersion</key>
  <string>1.1.0</string>
  <key>CFBundleShortVersionString</key>
  <string>1.1.0</string>
  <key>CFBundleExecutable</key>
  <string>${BIN_NAME}</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>LSMinimumSystemVersion</key>
  <string>13.0</string>
  <key>LSUIElement</key>
  <true/>
  <key>NSAppleEventsUsageDescription</key>
  <string>Нужен доступ к Spotify, чтобы читать текущий трек и позицию воспроизведения.</string>
</dict>
</plist>
EOF

echo "Done! App bundle ready at: ${OUT_APP}"
echo "To install to Applications: cp -R \"${OUT_APP}\" /Applications/"
