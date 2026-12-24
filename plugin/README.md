# Gemini Pets Plugin (Windows & macOS)

Syncs live **Google Antigravity** agent lifecycle events to your floating desktop companion (**Cletus the Pixel Pug** by default) and provides the `/pet` and `/hatch-pet` skills on both Windows and macOS.

- Repo path resolution: `GEMINI_PETS_DIR` env var → `~/.gemini/gemini-pets-path.txt` → `~/git/gemini-pets`
- Hooks: `SessionStart`, `PreInvocation`, `PreToolUse`, `PostToolUse`, `Stop` -> `hooks/pet-hook.mjs`
- Skills: `/pet`, `/hatch-pet`
