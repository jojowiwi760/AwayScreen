#!/bin/bash
set -e
cd "$(dirname "$0")"

echo "=================================================="
echo "  AwayScreen 暫離螢幕保護程式 (macOS) - 一鍵建置"
echo "=================================================="
echo ""

if ! command -v swiftc >/dev/null 2>&1; then
  echo "[提示] 系統尚未安裝 Apple 命令列開發者工具（swiftc）。"
  echo "即將為你叫出官方安裝視窗，安裝完成後請再點兩下執行本檔案即可。"
  xcode-select --install || true
  read -p "按 Enter 鍵結束..."
  exit 1
fi

APP_BUNDLE="AwayScreen.app"
CONTENTS="$APP_BUNDLE/Contents"
MACOS_DIR="$CONTENTS/MacOS"
RES_DIR="$CONTENTS/Resources"
ICONSET="AppIcon.iconset"

rm -rf "$APP_BUNDLE" "$ICONSET"
mkdir -p "$MACOS_DIR" "$RES_DIR/ui" "$ICONSET"

echo "[1/3] 正在製作 macOS 專屬馬桶圖示 (AppIcon.icns)..."
sips -z 16 16     assets/icon_512.png --out "$ICONSET/icon_16x16.png" >/dev/null
sips -z 32 32     assets/icon_512.png --out "$ICONSET/icon_16x16@2x.png" >/dev/null
sips -z 32 32     assets/icon_512.png --out "$ICONSET/icon_32x32.png" >/dev/null
sips -z 64 64     assets/icon_512.png --out "$ICONSET/icon_32x32@2x.png" >/dev/null
sips -z 128 128   assets/icon_512.png --out "$ICONSET/icon_128x128.png" >/dev/null
sips -z 256 256   assets/icon_512.png --out "$ICONSET/icon_128x128@2x.png" >/dev/null
sips -z 256 256   assets/icon_512.png --out "$ICONSET/icon_256x256.png" >/dev/null
sips -z 512 512   assets/icon_512.png --out "$ICONSET/icon_256x256@2x.png" >/dev/null
sips -z 512 512   assets/icon_512.png --out "$ICONSET/icon_512x512.png" >/dev/null
iconutil -c icns "$ICONSET" -o "$RES_DIR/AppIcon.icns"
rm -rf "$ICONSET"

cp ui/*.html "$RES_DIR/ui/"

cat << 'PLIST' > "$CONTENTS/Info.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>AwayScreen</string>
  <key>CFBundleDisplayName</key><string>暫離螢幕保護</string>
  <key>CFBundleIdentifier</key><string>com.awayscreen.mac</string>
  <key>CFBundleVersion</key><string>1.0.0</string>
  <key>CFBundleShortVersionString</key><string>1.0.0</string>
  <key>CFBundleExecutable</key><string>AwayScreen</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
PLIST

echo "[2/3] 正在編譯原生雙螢幕應用程式 AwayScreen.app ..."
swiftc -O -framework Cocoa -framework WebKit -framework IOKit \
  src/main.swift -o "$MACOS_DIR/AwayScreen"

echo "[3/3] 正在進行本機簽署..."
codesign --force --deep --sign - "$APP_BUNDLE" >/dev/null 2>&1 || true

echo ""
echo "建置完成！AwayScreen.app 已產生在目前資料夾中。"
echo "你可以直接將 AwayScreen.app 拖進「應用程式」或下方 Dock 固定使用。"
echo ""
read -p "按 Enter 鍵結束..."
