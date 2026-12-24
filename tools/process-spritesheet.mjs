#!/usr/bin/env node
import fs from "node:fs";
import path from "node:path";

/**
 * Zero-dependency validator & inspector for Gemini Pets bundles.
 * Usage:
 *   node process-spritesheet.mjs validate <pet-folder>
 */
const [, , cmd = "validate", targetArg] = process.argv;

function readPngDimensions(filePath) {
  const buf = fs.readFileSync(filePath);
  if (buf.length < 24) {
    throw new Error("File too small to be a valid PNG.");
  }
  const sig = buf.subarray(0, 8);
  const expected = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  if (!sig.equals(expected)) {
    throw new Error("Invalid PNG signature.");
  }
  const width = buf.readUInt32BE(16);
  const height = buf.readUInt32BE(20);
  const bitDepth = buf.readUInt8(24);
  const colorType = buf.readUInt8(25);
  return { width, height, bitDepth, colorType };
}

function validateBundle(petDir) {
  const resolved = path.resolve(petDir);
  const manifestPath = path.join(resolved, "pet.json");
  if (!fs.existsSync(manifestPath)) {
    throw new Error(`Missing pet.json in ${resolved}`);
  }
  const manifest = JSON.parse(fs.readFileSync(manifestPath, "utf8"));
  const spriteFile = path.join(resolved, manifest.spritesheet || "spritesheet.png");
  if (!fs.existsSync(spriteFile)) {
    throw new Error(`Missing spritesheet file: ${spriteFile}`);
  }

  const dims = readPngDimensions(spriteFile);
  const fw = Number(manifest.frameWidth || 32);
  const fh = Number(manifest.frameHeight || 32);
  const cols = Math.floor(dims.width / fw);
  const rows = Math.floor(dims.height / fh);

  const requiredStates = ["idle", "thinking", "working", "waiting", "ready", "error"];
  const anims = manifest.animations || {};
  const warnings = [];

  for (const st of requiredStates) {
    if (!anims[st]) {
      warnings.push(`Missing animation state '${st}' (will fall back to idle).`);
      continue;
    }
    const { row = 0, frames = cols } = anims[st];
    if (row < 0 || row >= rows) {
      throw new Error(`Animation '${st}' references row ${row}, but PNG only has ${rows} rows (${dims.height}px / ${fh}px).`);
    }
    if (frames <= 0 || frames > cols) {
      throw new Error(`Animation '${st}' expects ${frames} frames, but PNG only has ${cols} columns (${dims.width}px / ${fw}px).`);
    }
  }

  if (dims.colorType !== 6 && dims.colorType !== 4) {
    warnings.push(`PNG colorType is ${dims.colorType} (not RGBA/GA alpha). Background may not be transparent.`);
  }

  const result = {
    ok: true,
    id: manifest.id || path.basename(resolved),
    name: manifest.name || path.basename(resolved),
    png: dims,
    grid: { cols, rows, frameWidth: fw, frameHeight: fh },
    animations: Object.keys(anims),
    warnings
  };
  console.log(JSON.stringify(result, null, 2));
}

try {
  if (cmd === "validate" && targetArg) {
    validateBundle(targetArg);
  } else {
    console.error("Usage: node process-spritesheet.mjs validate <pet-folder>");
    process.exit(1);
  }
} catch (err) {
  console.error(JSON.stringify({ ok: false, error: err.message }));
  process.exit(1);
}
