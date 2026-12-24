---
name: pet
description: >-
  Summon, wake, tuck away, switch to Mini pill mode, emote, switch pets, or
  launch Antigravity/Gemini through the Gemini Pets desktop companion
  (Windows & macOS, featuring Cletus the Pixel Pug).
---

# Control Gemini Pets (`/pet`)

Use this skill when the user invokes `/pet` or asks to wake, show, tuck away, switch modes, emote, or change their floating desktop pet (default: **Cletus** the happy snorty snotty pug bud).

## Resolving the Repo Directory
Both platforms record the repository root in `~/.gemini/gemini-pets-path.txt` (default fallback: `~/git/gemini-pets`).

## Windows (PowerShell)
1. **Ensure `GeminiPets.exe` is running**:
   ```powershell
   $ptr = Join-Path $env:USERPROFILE ".gemini\gemini-pets-path.txt"
   $repo = if (Test-Path $ptr) { (Get-Content $ptr -Raw).Trim() } else { Join-Path $env:USERPROFILE "git\gemini-pets" }
   $exe = Join-Path $repo "src\GeminiPets\bin\Release\net10.0-windows\GeminiPets.exe"
   if (-not (Get-Process -Name "GeminiPets" -ErrorAction SilentlyContinue)) {
     Start-Process -FilePath $exe
     Start-Sleep -Milliseconds 600
   }
   ```
2. **Send a command** atomically to `<repo>\state\pet_command.json` with a **unique `id`**:
   ```powershell
   $cmd = @{
     id      = [guid]::NewGuid().ToString("N")
     action  = "wake"   # wake | tuck | untuck | mini | normal | switch_pet | emote | reload | open_antigravity | open_gemini
     petId   = $null
     state   = $null
     message = "Hi! *snort*"
   } | ConvertTo-Json -Compress
   $target = Join-Path $repo "state\pet_command.json"
   $tmp = "$target.tmp"
   Set-Content -Path $tmp -Value $cmd -Encoding UTF8
   Move-Item -Path $tmp -Destination $target -Force
   ```

## macOS (`bash` / `zsh`)
1. **Ensure `GeminiPets` is running**:
   ```bash
   REPO="$(cat "$HOME/.gemini/gemini-pets-path.txt" 2>/dev/null || echo "$HOME/git/gemini-pets")"
   if ! pgrep -f "GeminiPets.app/Contents/MacOS/GeminiPets" >/dev/null 2>&1; then
     "$REPO/start-mac.sh"
     sleep 0.8
   fi
   ```
2. **Send a command** atomically to `$REPO/state/pet_command.json`:
   ```bash
   ID="$(uuidgen | tr -d '-')"
   TMP="$REPO/state/pet_command.json.tmp"
   cat > "$TMP" <<EOF
   {"id":"$ID","action":"wake","message":"Hi! *snort*"}
   EOF
   mv "$TMP" "$REPO/state/pet_command.json"
   ```

## Supported Actions
- `wake` — brings the pet to the front, untucks, exits Mini mode, shows optional `message`.
- `tuck` / `untuck` — docks or undocks the pet from the left/right screen edge.
- `mini` / `normal` — switches between compact **Mini Pill Mode** and full animated pixel sprite.
- `switch_pet` — switches active pet to `petId` (list `pets/` subdirectories if unsure).
- `emote` — plays `state` animation (`idle`, `thinking`, `working`, `waiting`, `ready`, `error`) with optional speech bubble `message`.
- `reload` — reloads current pet's `pet.json` and `spritesheet.png` from disk without restarting.
- `open_antigravity` / `open_gemini` — triggers the pet's launcher action.

Report concisely to the user what action you sent.
