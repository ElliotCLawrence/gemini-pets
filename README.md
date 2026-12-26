# Gemini Pets (Featuring Cletus the Pixel Pug)

[![CI](https://github.com/ElliotCLawrence/gemini-pets/actions/workflows/ci.yml/badge.svg)](https://github.com/ElliotCLawrence/gemini-pets/actions/workflows/ci.yml)

A Codex-style native desktop companion for **Google Antigravity** and **Gemini** on **Windows & macOS**, featuring **Cletus the happy snorty snotty pug bud**.

## Controls
- **Single Left-Click**: Focuses your open **Antigravity Desktop** window (or launches Antigravity)
- **Double Left-Click**: Focuses/opens the native **Gemini Desktop App** (falls back to a Chrome/Edge `--app=https://gemini.google.com` window or default browser if not installed)
- **Drag**: Move Cletus anywhere across single or multi-monitor / Retina setups — stays locked under your cursor! Push the cursor against a true outer left/right screen edge to **Tuck Away** (hover to peek him back out)
- **Right-Click**: Floating menu — Antigravity, Gemini App, Gemini Browser Tab, Quick Prompt, Tuck Away, Mini Pill Mode, Switch Pet, Preview Animations, Desk Roaming, Run at Startup / Login, Quit
- **Global Hotkey on Windows (`Win+Alt+P`)**: Wake Cletus and toggle the floating Quick Prompt bar (`Copy & AGY` or `Run agy CLI`)
- **In Antigravity Chat**:
  - `/pet` — wake, tuck, untuck, mini mode, emote, or switch pets
  - `/hatch-pet` — design, package, and activate custom `pet.json` + `spritesheet.png` companions

---

## Quick Start — Windows
- **Prebuilt downloads (self-contained — no .NET runtime install needed!)** from [**GitHub Releases**](https://github.com/ElliotCLawrence/gemini-pets/releases):
  - **Standard PC (`x64`)**: `GeminiPets-win-x64.exe` (or `gemini-pets-windows-x64.zip` with plugin & launcher scripts)
  - **Surface / Snapdragon (`ARM64`)**: `GeminiPets-win-arm64.exe` (or `gemini-pets-windows-arm64.zip` with plugin & launcher scripts)
  - Standalone `.exe` downloads automatically store `pets\` and `state\` under `%LOCALAPPDATA%\GeminiPets` so your Desktop/Downloads folder stays clean.
- **From source**:
  - Launch: [`Start-GeminiPet.cmd`](./Start-GeminiPet.cmd)
  - Stop: [`Stop-GeminiPet.cmd`](./Stop-GeminiPet.cmd)
  - Install/refresh plugin: [`Install-PluginWindows.cmd`](./Install-PluginWindows.cmd)
  - Build manually: `dotnet build src\GeminiPets\GeminiPets.csproj -c Release`

## Quick Start — macOS
Requires Xcode Command Line Tools (`xcode-select --install` for `swiftc`):
```bash
chmod +x start-mac.sh stop-mac.sh install-plugin-mac.sh
./install-plugin-mac.sh   # installs Antigravity plugin & links this repo path
./start-mac.sh            # compiles macos/GeminiPets.swift (cached) & launches Cletus
./stop-mac.sh             # stops GeminiPets cleanly
```
Add `./start-mac.sh --self-test` to verify pet bundles and sprite slicing on macOS.

---

## Live Antigravity Plugin (Cross-Platform)
Mirrored in `plugin/` inside this repository and installed at `~/.gemini/config/plugins/gemini-pets/`.
The app and install scripts record this repository path in `~/.gemini/gemini-pets-path.txt`, so `hooks/pet-hook.mjs` automatically syncs `SessionStart`, `PreInvocation`, `PreToolUse`, `PostToolUse`, and `Stop` to `<repo>/state/pet_state.json` on both Windows and macOS.

## Adding Custom Pets
Each pet lives in `pets/<pet-id>/` with:
- `pet.json` — manifest defining name, frame dimensions, idle quips, and animation rows
- `spritesheet.png` — transparent PNG atlas (standard: 4 columns × 6 rows: `idle`, `thinking`, `working`, `waiting`, `ready`, `error`)

## Releases
Push a version tag to build and attach Windows & macOS release zips automatically via GitHub Actions:
```bash
git tag v1.1.0 && git push origin v1.1.0
```
