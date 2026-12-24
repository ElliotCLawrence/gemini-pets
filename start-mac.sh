#!/usr/bin/env bash
set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SRC="$REPO_DIR/macos/GeminiPets.swift"
APP_BUNDLE="$REPO_DIR/macos/build/GeminiPets.app"
BIN="$APP_BUNDLE/Contents/MacOS/GeminiPets"
PLIST="$APP_BUNDLE/Contents/Info.plist"

mkdir -p "$HOME/.gemini"
printf '%s' "$REPO_DIR" > "$HOME/.gemini/gemini-pets-path.txt"

if ! command -v swiftc >/dev/null 2>&1; then
  echo "swiftc not found. Install Xcode Command Line Tools with: xcode-select --install" >&2
  exit 1
fi

if [[ ! -x "$BIN" || "$SRC" -nt "$BIN" ]]; then
  echo "Building GeminiPets for macOS..."
  mkdir -p "$APP_BUNDLE/Contents/MacOS"
  cat > "$PLIST" <<'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleExecutable</key><string>GeminiPets</string>
  <key>CFBundleIdentifier</key><string>com.geminipets.overlay</string>
  <key>CFBundleName</key><string>Gemini Pets</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSUIElement</key><true/>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
EOF
  swiftc -O -framework Cocoa -framework ImageIO -framework QuartzCore "$SRC" -o "$BIN"
fi

if [[ "${1:-}" == "--self-test" ]]; then
  GEMINI_PETS_DIR="$REPO_DIR" exec "$BIN" --self-test
fi

export GEMINI_PETS_DIR="$REPO_DIR"
nohup "$BIN" >/dev/null 2>&1 &
echo "Gemini Pets (Cletus) launched on macOS!"
