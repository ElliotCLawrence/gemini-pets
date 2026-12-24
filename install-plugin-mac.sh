#!/usr/bin/env bash
set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SRC="$REPO_DIR/plugin"
DEST="$HOME/.gemini/config/plugins/gemini-pets"

mkdir -p "$HOME/.gemini/config/plugins"
rm -rf "$DEST"
cp -R "$SRC" "$DEST"
printf '%s' "$REPO_DIR" > "$HOME/.gemini/gemini-pets-path.txt"

echo "Installed gemini-pets Antigravity plugin to $DEST"
echo "Pointed ~/.gemini/gemini-pets-path.txt -> $REPO_DIR"
