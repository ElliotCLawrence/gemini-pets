---
name: hatch-pet
description: >-
  Design, generate, validate, package, and activate new custom animated desktop
  companions (pet.json + spritesheet.png) for Gemini Pets on Windows & macOS.
---

# Hatch a Custom Pet (`/hatch-pet`)

Use this skill when the user invokes `/hatch-pet` or asks to create/import a new desktop pet character for **Gemini Pets**.

Resolve `<repo>` from `~/.gemini/gemini-pets-path.txt` (default fallback: `~/git/gemini-pets`).

## Bundle Standard (`<repo>/pets/<pet-id>/`)
Every pet is a folder named with a lowercase `kebab-case` `<pet-id>` containing:
1. **`pet.json`**:
   ```json
   {
     "id": "my-pet",
     "name": "My Pet",
     "tagline": "Short playful description",
     "spritesheet": "spritesheet.png",
     "frameWidth": 32,
     "frameHeight": 32,
     "defaultScale": 3.5,
     "idleQuips": [
       "Quip 1",
       "Quip 2"
     ],
     "animations": {
       "idle":     { "row": 0, "frames": 4, "frameMs": 260 },
       "thinking": { "row": 1, "frames": 4, "frameMs": 200 },
       "working":  { "row": 2, "frames": 4, "frameMs": 130 },
       "waiting":  { "row": 3, "frames": 4, "frameMs": 240 },
       "ready":    { "row": 4, "frames": 4, "frameMs": 160 },
       "error":    { "row": 5, "frames": 4, "frameMs": 240 }
     }
   }
   ```
2. **`spritesheet.png`**: Transparent RGBA PNG grid with **4 columns × 6 rows** (standard `128×192` for crisp `32×32` pixel art, or higher multiple matching `frameWidth`/`frameHeight`).

## Row-to-State Mapping
- Row 0 (`idle`): breathing, blinking, tail wag, gentle bounce
- Row 1 (`thinking`): curious pose, sparkle star, sniff/idea indicator
- Row 2 (`working`): typing, coding glasses, glowing mini keyboard
- Row 3 (`waiting`): raised paw/hand, wide eyes, `?` badge
- Row 4 (`ready`): jump/celebration, sparkles/confetti
- Row 5 (`error`): worried face, sweat/drip, `!` badge

## Workflow
1. Confirm the pet concept (`<pet-id>`, display name, palette, signature quirk).
2. Generate `spritesheet.png`:
   - **Option A (Crisp Pixel Art — Preferred)**: Write a small generator script (Node, Python PIL, or C# `System.Drawing`) producing exact `128×192` RGBA transparent pixel art with distinct frames per row.
   - **Option B (Illustrated / AI Sprite)**: Invoke the `image-generator` subagent to generate a character grid on a transparent/flat background and crop into a `4×6` uniform cell sheet with alpha.
3. Write `pet.json` into `<repo>/pets/<pet-id>/pet.json`.
4. **Validate** using the bundled validator:
   ```bash
   node "<repo>/tools/process-spritesheet.mjs" validate "<repo>/pets/<pet-id>"
   ```
5. **Visually inspect** `spritesheet.png` using `read_file` to verify alignment, readability, and transparent background.
6. **Activate the new pet live** by writing a `switch_pet` command to `<repo>/state/pet_command.json` (ensure `GeminiPets` is running first; see `/pet` skill).
