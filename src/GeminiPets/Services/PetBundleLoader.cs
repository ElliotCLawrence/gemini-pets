using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using GeminiPets.Models;

namespace GeminiPets.Services
{
    public sealed class LoadedPet
    {
        public PetManifest Manifest { get; }
        public string FolderPath { get; }
        public Dictionary<string, BitmapSource[]> Animations { get; }

        public LoadedPet(PetManifest manifest, string folderPath, Dictionary<string, BitmapSource[]> animations)
        {
            Manifest = manifest;
            FolderPath = folderPath;
            Animations = animations;
        }

        public BitmapSource[] GetFrames(string state)
        {
            if (Animations.TryGetValue(state, out BitmapSource[]? frames) && frames.Length > 0)
            {
                return frames;
            }
            if (Animations.TryGetValue("idle", out BitmapSource[]? idle) && idle.Length > 0)
            {
                return idle;
            }
            return Animations.Values.First();
        }

        public int GetFrameMs(string state)
        {
            if (Manifest.Animations.TryGetValue(state, out PetAnimDef? def) && def.FrameMs >= 40)
            {
                return def.FrameMs;
            }
            if (Manifest.Animations.TryGetValue("idle", out PetAnimDef? idle) && idle.FrameMs >= 40)
            {
                return idle.FrameMs;
            }
            return 220;
        }
    }

    public static class PetBundleLoader
    {
        public static List<PetManifest> DiscoverPets(string petsDir)
        {
            var list = new List<PetManifest>();
            if (!Directory.Exists(petsDir))
            {
                return list;
            }

            foreach (string sub in Directory.GetDirectories(petsDir).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string manifestPath = Path.Combine(sub, "pet.json");
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                try
                {
                    string json = File.ReadAllText(manifestPath);
                    var manifest = JsonSerializer.Deserialize<PetManifest>(json, PetJson.ReadOptions);
                    if (manifest != null)
                    {
                        if (string.IsNullOrWhiteSpace(manifest.Id))
                        {
                            manifest.Id = Path.GetFileName(sub);
                        }
                        string spritePath = Path.Combine(sub, manifest.Spritesheet);
                        if (File.Exists(spritePath))
                        {
                            list.Add(manifest);
                        }
                    }
                }
                catch
                {
                }
            }

            // Ensure Cletus shows up first if present
            list.Sort((a, b) =>
            {
                if (string.Equals(a.Id, "cletus", StringComparison.OrdinalIgnoreCase)) return -1;
                if (string.Equals(b.Id, "cletus", StringComparison.OrdinalIgnoreCase)) return 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });

            return list;
        }

        public static LoadedPet? LoadPet(string petsDir, string petId)
        {
            string? folder = null;
            PetManifest? manifest = null;

            foreach (string sub in Directory.GetDirectories(petsDir))
            {
                string manifestPath = Path.Combine(sub, "pet.json");
                if (!File.Exists(manifestPath)) continue;

                try
                {
                    var candidate = JsonSerializer.Deserialize<PetManifest>(File.ReadAllText(manifestPath), PetJson.ReadOptions);
                    if (candidate == null) continue;
                    string candidateId = string.IsNullOrWhiteSpace(candidate.Id) ? Path.GetFileName(sub) : candidate.Id;
                    if (string.Equals(candidateId, petId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileName(sub), petId, StringComparison.OrdinalIgnoreCase))
                    {
                        candidate.Id = candidateId;
                        folder = sub;
                        manifest = candidate;
                        break;
                    }
                }
                catch
                {
                }
            }

            if (folder == null || manifest == null)
            {
                return null;
            }

            string spritePath = Path.Combine(folder, manifest.Spritesheet);
            if (!File.Exists(spritePath))
            {
                return null;
            }

            // Load fully into memory so spritesheet.png is never locked on disk
            var sheet = new BitmapImage();
            sheet.BeginInit();
            sheet.CacheOption = BitmapCacheOption.OnLoad;
            sheet.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            sheet.UriSource = new Uri(spritePath, UriKind.Absolute);
            sheet.EndInit();
            sheet.Freeze();

            int fw = Math.Max(1, manifest.FrameWidth);
            int fh = Math.Max(1, manifest.FrameHeight);
            int sheetW = sheet.PixelWidth;
            int sheetH = sheet.PixelHeight;

            var animations = new Dictionary<string, BitmapSource[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in manifest.Animations)
            {
                PetAnimDef def = kv.Value;
                int row = Math.Max(0, def.Row);
                int y = row * fh;
                if (y + fh > sheetH)
                {
                    continue;
                }

                int maxCols = Math.Max(1, sheetW / fw);
                int count = Math.Clamp(def.Frames <= 0 ? maxCols : def.Frames, 1, maxCols);
                var frames = new List<BitmapSource>(count);

                for (int i = 0; i < count; i++)
                {
                    int x = i * fw;
                    if (x + fw > sheetW) break;
                    var cropped = new CroppedBitmap(sheet, new Int32Rect(x, y, fw, fh));
                    cropped.Freeze();
                    frames.Add(cropped);
                }

                if (frames.Count > 0)
                {
                    animations[kv.Key] = frames.ToArray();
                }
            }

            if (animations.Count == 0)
            {
                return null;
            }

            return new LoadedPet(manifest, folder, animations);
        }
    }
}
