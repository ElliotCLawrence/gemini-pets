import fs from "node:fs";
import os from "node:os";
import path from "node:path";

function resolveRepoDir() {
  const envDir = (process.env.GEMINI_PETS_DIR || "").trim();
  if (envDir && fs.existsSync(envDir)) {
    return envDir;
  }

  const home = os.homedir();
  const pointerFile = path.join(home, ".gemini", "gemini-pets-path.txt");
  try {
    if (fs.existsSync(pointerFile)) {
      const target = fs.readFileSync(pointerFile, "utf8").trim().split(/\r?\n/)[0].trim();
      if (target && fs.existsSync(target)) {
        return target;
      }
    }
  } catch {
  }

  const candidates = [
    path.join(home, "git", "gemini-pets"),
    path.join(home, "Projects", "gemini-pets"),
    path.join(home, "repos", "gemini-pets"),
    path.join(home, "code", "gemini-pets"),
    path.join(home, "gemini-pets")
  ];
  for (const dir of candidates) {
    if (fs.existsSync(dir)) {
      return dir;
    }
  }

  return path.join(home, "git", "gemini-pets");
}

const STATE_FILE = path.join(resolveRepoDir(), "state", "pet_state.json");

function friendlyToolLabel(toolName) {
  const name = String(toolName || "").toLowerCase();
  if (name === "ask_question") return { state: "waiting", detail: "Waiting for your answer!" };
  if (name === "run_command") return { state: "working", detail: "Running command..." };
  if (name === "edit_file" || name === "write_file") return { state: "working", detail: "Writing code..." };
  if (name === "read_file") return { state: "working", detail: "Reading files..." };
  if (name === "search_web" || name === "search_marketplace") return { state: "working", detail: "Searching the web..." };
  if (name === "invoke_subagent") return { state: "working", detail: "Calling subagent..." };
  if (name.startsWith("browser_")) return { state: "working", detail: "Browsing..." };
  return { state: "working", detail: name ? `Using ${name}...` : "Working..." };
}

function readPreviousState() {
  try {
    if (!fs.existsSync(STATE_FILE)) return null;
    return JSON.parse(fs.readFileSync(STATE_FILE, "utf8"));
  } catch {
    return null;
  }
}

function writeAtomic(obj) {
  const dir = path.dirname(STATE_FILE);
  fs.mkdirSync(dir, { recursive: true });
  const tmp = `${STATE_FILE}.${process.pid}.${Date.now()}.tmp`;
  fs.writeFileSync(tmp, JSON.stringify(obj, null, 2), "utf8");
  fs.renameSync(tmp, STATE_FILE);
}

let raw = "";
process.stdin.setEncoding("utf8");
process.stdin.on("data", (chunk) => {
  raw += chunk;
});

process.stdin.on("end", () => {
  try {
    if (raw.trim()) {
      const payload = JSON.parse(raw);
      const event = String(payload.hookEventName || "");
      const convId = String(payload.conversationId || "");
      let next = null;

      if (event === "SessionStart") {
        next = {
          state: "idle",
          detail: "Session started! *happy snort*",
          tool: "",
          conversationId: convId
        };
      } else if (event === "PreInvocation") {
        const prev = readPreviousState();
        if (payload.invocationNum === 0 || !prev || prev.state !== "thinking") {
          next = {
            state: "thinking",
            detail: "✦ Sniffing out a plan...",
            tool: "",
            conversationId: convId
          };
        }
      } else if (event === "PreToolUse") {
        const toolName = payload.toolCall?.name || "";
        const mapped = friendlyToolLabel(toolName);
        next = {
          state: mapped.state,
          detail: mapped.detail,
          tool: toolName,
          conversationId: convId
        };
      } else if (event === "PostToolUse") {
        if (payload.error) {
          next = {
            state: "error",
            detail: "Tool hit a snag! *achoo*",
            tool: payload.toolCall?.name || "",
            conversationId: convId
          };
        } else {
          next = {
            state: "thinking",
            detail: "✦ Thinking...",
            tool: payload.toolCall?.name || "",
            conversationId: convId
          };
        }
      } else if (event === "Stop") {
        const reason = String(payload.terminationReason || "");
        if (reason === "ERROR" || payload.error) {
          next = {
            state: "error",
            detail: "Task hit an error! *snort*",
            tool: "",
            conversationId: convId
          };
        } else {
          next = {
            state: "ready",
            detail: "🎉 Done! Ready for review ✦",
            tool: "",
            conversationId: convId
          };
        }
      }

      if (next) {
        next.updatedAt = new Date().toISOString();
        writeAtomic(next);
      }
    }
  } catch {
    // Always fail open silently so hooks never disrupt agent execution
  }

  process.stdout.write("{}");
});

process.stdin.on("error", () => {
  process.stdout.write("{}");
});
