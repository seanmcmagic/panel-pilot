#!/bin/sh
# Builds "Panel Pilot Menu.app" into ~/Applications. Needs Xcode's swiftc and BetterDisplay (its CLI integration on).
set -e
cd "$(dirname "$0")"
APP="$HOME/Applications/Panel Pilot Menu.app"
mkdir -p "$APP/Contents/MacOS"
swiftc -O -o "$APP/Contents/MacOS/PanelPilotMenu" PanelPilotMenu.swift
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Panel Pilot Menu</string>
  <key>CFBundleIdentifier</key><string>local.panelpilot.menu</string>
  <key>CFBundleExecutable</key><string>PanelPilotMenu</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>LSUIElement</key><true/>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
</dict></plist>
PLIST
codesign --force --sign - "$APP" >/dev/null 2>&1 || true
echo "built $APP"
