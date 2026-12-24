#!/usr/bin/env bash
set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PID_FILE="$REPO_DIR/state/geminipets-mac.pid"

if [[ -f "$PID_FILE" ]]; then
  PID="$(tr -d '[:space:]' < "$PID_FILE")"
  if [[ -n "$PID" ]] && kill -0 "$PID" 2>/dev/null; then
    kill "$PID" 2>/dev/null || true
    rm -f "$PID_FILE"
    echo "Stopped GeminiPets (PID $PID)."
    exit 0
  fi
  rm -f "$PID_FILE"
fi

if pkill -f "GeminiPets.app/Contents/MacOS/GeminiPets" 2>/dev/null; then
  echo "Stopped GeminiPets."
else
  echo "GeminiPets was not running."
fi
