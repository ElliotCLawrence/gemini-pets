using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using GeminiPets.Models;

namespace GeminiPets.Services
{
    public static class DefaultPetsGenerator
    {
        private const int FrameSize = 32;
        private const int Cols = 4;
        private const int Rows = 6;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static void EnsureDefaultPets(string petsDir, bool forceRegenerate = false)
        {
            Directory.CreateDirectory(petsDir);
            EnsureCletus(Path.Combine(petsDir, "cletus"), forceRegenerate);
            EnsureGeminiSpark(Path.Combine(petsDir, "gemini-spark"), forceRegenerate);
        }

        public static Icon CreateCletusTrayIcon()
        {
            using Bitmap sheet = RenderCletusSpritesheet();
            using Bitmap cell = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(cell))
            {
                g.Clear(Color.Transparent);
                g.DrawImage(sheet, new Rectangle(0, 0, 32, 32), new Rectangle(0, 0, 32, 32), GraphicsUnit.Pixel);
            }

            IntPtr hIcon = cell.GetHicon();
            try
            {
                using Icon temp = Icon.FromHandle(hIcon);
                return (Icon)temp.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        private static void EnsureCletus(string dir, bool force)
        {
            Directory.CreateDirectory(dir);
            string manifestPath = Path.Combine(dir, "pet.json");
            string spritePath = Path.Combine(dir, "spritesheet.png");

            if (force || !File.Exists(spritePath))
            {
                using Bitmap bmp = RenderCletusSpritesheet();
                bmp.Save(spritePath, ImageFormat.Png);
            }

            if (force || !File.Exists(manifestPath))
            {
                var manifest = new PetManifest
                {
                    Id = "cletus",
                    Name = "Cletus",
                    Tagline = "Happy snorty snotty pug bud",
                    Spritesheet = "spritesheet.png",
                    FrameWidth = FrameSize,
                    FrameHeight = FrameSize,
                    DefaultScale = 3.5,
                    IdleQuips = new List<string>
                    {
                        "*snort* *puff*",
                        "*happy pug wheeze*",
                        "*snot bubble wobble*",
                        "*curly tail wag*",
                        "Need treats or Antigravity?",
                        "*sniff sniff* smells like bugs!"
                    },
                    Animations = new Dictionary<string, PetAnimDef>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["idle"] = new PetAnimDef { Row = 0, Frames = 4, FrameMs = 260 },
                        ["thinking"] = new PetAnimDef { Row = 1, Frames = 4, FrameMs = 200 },
                        ["working"] = new PetAnimDef { Row = 2, Frames = 4, FrameMs = 130 },
                        ["waiting"] = new PetAnimDef { Row = 3, Frames = 4, FrameMs = 240 },
                        ["ready"] = new PetAnimDef { Row = 4, Frames = 4, FrameMs = 160 },
                        ["error"] = new PetAnimDef { Row = 5, Frames = 4, FrameMs = 240 }
                    }
                };
                File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, PetJson.WriteOptions));
            }
        }

        private static void EnsureGeminiSpark(string dir, bool force)
        {
            Directory.CreateDirectory(dir);
            string manifestPath = Path.Combine(dir, "pet.json");
            string spritePath = Path.Combine(dir, "spritesheet.png");

            if (force || !File.Exists(spritePath))
            {
                using Bitmap bmp = RenderGeminiSparkSpritesheet();
                bmp.Save(spritePath, ImageFormat.Png);
            }

            if (force || !File.Exists(manifestPath))
            {
                var manifest = new PetManifest
                {
                    Id = "gemini-spark",
                    Name = "Gemini Spark",
                    Tagline = "Floating starlight coding sprite",
                    Spritesheet = "spritesheet.png",
                    FrameWidth = FrameSize,
                    FrameHeight = FrameSize,
                    DefaultScale = 3.5,
                    IdleQuips = new List<string>
                    {
                        "✦ Orbiting calmly...",
                        "✦ Ready to spark ideas!",
                        "✦ Click to focus Antigravity",
                        "✦ Double-click for Gemini"
                    },
                    Animations = new Dictionary<string, PetAnimDef>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["idle"] = new PetAnimDef { Row = 0, Frames = 4, FrameMs = 260 },
                        ["thinking"] = new PetAnimDef { Row = 1, Frames = 4, FrameMs = 180 },
                        ["working"] = new PetAnimDef { Row = 2, Frames = 4, FrameMs = 120 },
                        ["waiting"] = new PetAnimDef { Row = 3, Frames = 4, FrameMs = 220 },
                        ["ready"] = new PetAnimDef { Row = 4, Frames = 4, FrameMs = 150 },
                        ["error"] = new PetAnimDef { Row = 5, Frames = 4, FrameMs = 230 }
                    }
                };
                File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, PetJson.WriteOptions));
            }
        }

        private sealed class PixelCanvas
        {
            public Bitmap Bitmap { get; }

            public PixelCanvas(int width, int height)
            {
                Bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using Graphics g = Graphics.FromImage(Bitmap);
                g.Clear(Color.Transparent);
            }

            public static Color ParseHex(string hex)
            {
                string h = hex.TrimStart('#');
                if (h.Length == 6)
                {
                    return Color.FromArgb(
                        255,
                        Convert.ToInt32(h.Substring(0, 2), 16),
                        Convert.ToInt32(h.Substring(2, 2), 16),
                        Convert.ToInt32(h.Substring(4, 2), 16));
                }

                if (h.Length == 8)
                {
                    return Color.FromArgb(
                        Convert.ToInt32(h.Substring(0, 2), 16),
                        Convert.ToInt32(h.Substring(2, 2), 16),
                        Convert.ToInt32(h.Substring(4, 2), 16),
                        Convert.ToInt32(h.Substring(6, 2), 16));
                }

                throw new ArgumentException($"Invalid hex color: {hex}");
            }

            public void Px(int ox, int oy, int x, int y, string hex)
            {
                int px = ox + x;
                int py = oy + y;
                if (px >= ox && px < ox + FrameSize && py >= oy && py < oy + FrameSize &&
                    px >= 0 && px < Bitmap.Width && py >= 0 && py < Bitmap.Height)
                {
                    Bitmap.SetPixel(px, py, ParseHex(hex));
                }
            }

            public void Rect(int ox, int oy, int x, int y, int w, int h, string hex)
            {
                for (int dy = 0; dy < h; dy++)
                {
                    for (int dx = 0; dx < w; dx++)
                    {
                        Px(ox, oy, x + dx, y + dy, hex);
                    }
                }
            }

            public void OutlineRect(int ox, int oy, int x, int y, int w, int h, string hex)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    Px(ox, oy, x + dx, y, hex);
                    Px(ox, oy, x + dx, y + h - 1, hex);
                }
                for (int dy = 0; dy < h; dy++)
                {
                    Px(ox, oy, x, y + dy, hex);
                    Px(ox, oy, x + w - 1, y + dy, hex);
                }
            }

            public void Star4(int ox, int oy, int cx, int cy, int arm, string outerHex, string coreHex)
            {
                Px(ox, oy, cx, cy, coreHex);
                for (int i = 1; i <= arm; i++)
                {
                    string c = i == 1 ? coreHex : outerHex;
                    Px(ox, oy, cx + i, cy, c);
                    Px(ox, oy, cx - i, cy, c);
                    Px(ox, oy, cx, cy + i, c);
                    Px(ox, oy, cx, cy - i, c);
                }
            }

            public void SnotBubble(int ox, int oy, int cx, int cy, int radius)
            {
                // Translucent cyan snot bubble with bright highlight
                const string border = "#DCBDF4FF";
                const string fill = "#997EE8FA";
                const string core = "#BB9CF2FF";
                const string gleam = "#FFFFFFFF";

                if (radius <= 1)
                {
                    Rect(ox, oy, cx, cy, 2, 2, fill);
                    Px(ox, oy, cx, cy, gleam);
                    Px(ox, oy, cx + 1, cy + 1, border);
                    return;
                }

                if (radius == 2)
                {
                    // 4x4 rounded bubble
                    Px(ox, oy, cx + 1, cy, border);
                    Px(ox, oy, cx + 2, cy, border);
                    Px(ox, oy, cx, cy + 1, border);
                    Px(ox, oy, cx + 1, cy + 1, gleam);
                    Px(ox, oy, cx + 2, cy + 1, core);
                    Px(ox, oy, cx + 3, cy + 1, border);
                    Px(ox, oy, cx, cy + 2, border);
                    Px(ox, oy, cx + 1, cy + 2, fill);
                    Px(ox, oy, cx + 2, cy + 2, fill);
                    Px(ox, oy, cx + 3, cy + 2, border);
                    Px(ox, oy, cx + 1, cy + 3, border);
                    Px(ox, oy, cx + 2, cy + 3, border);
                    return;
                }

                // 5x5 chunky comical snot bubble
                Px(ox, oy, cx + 1, cy, border);
                Px(ox, oy, cx + 2, cy, border);
                Px(ox, oy, cx + 3, cy, border);

                Px(ox, oy, cx, cy + 1, border);
                Px(ox, oy, cx + 1, cy + 1, gleam);
                Px(ox, oy, cx + 2, cy + 1, gleam);
                Px(ox, oy, cx + 3, cy + 1, core);
                Px(ox, oy, cx + 4, cy + 1, border);

                Px(ox, oy, cx, cy + 2, border);
                Px(ox, oy, cx + 1, cy + 2, gleam);
                Px(ox, oy, cx + 2, cy + 2, fill);
                Px(ox, oy, cx + 3, cy + 2, fill);
                Px(ox, oy, cx + 4, cy + 2, border);

                Px(ox, oy, cx, cy + 3, border);
                Px(ox, oy, cx + 1, cy + 3, fill);
                Px(ox, oy, cx + 2, cy + 3, core);
                Px(ox, oy, cx + 3, cy + 3, fill);
                Px(ox, oy, cx + 4, cy + 3, border);

                Px(ox, oy, cx + 1, cy + 4, border);
                Px(ox, oy, cx + 2, cy + 4, border);
                Px(ox, oy, cx + 3, cy + 4, border);
            }
        }

        private static Bitmap RenderCletusSpritesheet()
        {
            var c = new PixelCanvas(Cols * FrameSize, Rows * FrameSize);

            for (int row = 0; row < Rows; row++)
            {
                for (int f = 0; f < Cols; f++)
                {
                    DrawCletusFrame(c, f * FrameSize, row * FrameSize, row, f);
                }
            }

            return c.Bitmap;
        }

        private static void DrawCletusFrame(PixelCanvas c, int ox, int oy, int row, int f)
        {
            // Palette — Cletus the happy snorty snotty fawn pug
            const string outline = "#231915";
            const string fawn = "#E5B983";
            const string fawnHi = "#F5D7AE";
            const string fawnSh = "#C8955B";
            const string wrinkle = "#8C6239";
            const string earDark = "#2E221E";
            const string earMid = "#46352F";
            const string mask = "#352824";
            const string maskDark = "#231A17";
            const string nose = "#17110F";
            const string noseShine = "#5A4942";
            const string eyeBlack = "#120D0B";
            const string eyeWhite = "#FFFFFF";
            const string tongue = "#FF7A9E";
            const string tongueHi = "#FFA8BF";
            const string collar = "#4B8BFF";
            const string collarHi = "#7FB0FF";
            const string tagGold = "#FFD166";
            const string pawDark = "#3B2D27";
            const string snot = "#7EE8FA";
            const string snotLight = "#CEF7FF";
            const string puff = "#E8FAFF";

            // Vertical motion per state
            int bodyBob = 0;
            int headBob = 0;
            int tailWag = (f % 2 == 0) ? 0 : 1;
            int headShiftX = 0;
            bool leftEarPerk = false;
            bool droopyEars = false;
            bool raiseRightPaw = false;
            bool wideEyes = false;
            bool worriedEyes = false;
            bool happySquint = false;
            bool bigGrin = false;
            int tongueLen = 2;

            switch (row)
            {
                case 0: // idle — happy breathing pug with growing/shrinking snot bubble
                    bodyBob = (f == 1 || f == 2) ? 1 : 0;
                    headBob = (f == 2) ? 1 : 0;
                    tongueLen = (f % 2 == 0) ? 2 : 3;
                    break;
                case 1: // thinking — curious tilt, sniff puffs, Gemini star
                    headShiftX = (f == 1 || f == 2) ? 1 : 0;
                    headBob = (f == 2) ? -1 : 0;
                    leftEarPerk = true;
                    tongueLen = 1;
                    break;
                case 2: // working — cyan coding glasses + holographic keyboard typing
                    bodyBob = (f % 2 == 0) ? 0 : 1;
                    headBob = (f % 2 == 0) ? 0 : 1;
                    tongueLen = 1;
                    break;
                case 3: // waiting — sitting upright, raised paw, wide puppy eyes, ? badge
                    raiseRightPaw = (f % 2 == 0);
                    wideEyes = true;
                    bodyBob = (f == 1) ? -1 : 0;
                    headBob = (f == 1) ? -1 : 0;
                    tongueLen = 2;
                    break;
                case 4: // ready — joyous pug jump + popped snot sneeze confetti + stars
                    int[] hop = { 0, -2, -3, -1 };
                    bodyBob = hop[f];
                    headBob = hop[f];
                    happySquint = (f == 1 || f == 2);
                    bigGrin = true;
                    tongueLen = 3;
                    break;
                case 5: // error — droopy ears, worried brows, dramatic wiggly snot drip, ! badge
                    droopyEars = true;
                    worriedEyes = true;
                    bodyBob = (f == 2 || f == 3) ? 1 : 0;
                    headBob = (f == 2 || f == 3) ? 1 : 0;
                    tongueLen = 0;
                    break;
            }

            // Ground shadow on floor (except slightly smaller when jumping)
            int shadowW = row == 4 && f == 2 ? 12 : (row == 4 && f == 1 ? 14 : 16);
            int shadowX = 16 - shadowW / 2;
            c.Rect(ox, oy, shadowX, 29, shadowW, 1, "#40000000");

            // ---- Curly cinnamon-bun tail on left rump ----
            int tx = 5;
            int ty = 19 + bodyBob - tailWag;
            c.Rect(ox, oy, tx, ty, 4, 4, outline);
            c.Rect(ox, oy, tx + 1, ty + 1, 2, 2, fawn);
            c.Px(ox, oy, tx + 1, ty + 1, fawnHi);
            c.Px(ox, oy, tx + 2, ty + 2, wrinkle);
            c.Px(ox, oy, tx + 1, ty - 1 + tailWag, fawnSh);

            // ---- Plump pug body (x=8..22, y=19..27) ----
            int by = 19 + bodyBob;
            // Body outline silhouette
            c.Rect(ox, oy, 8, by + 1, 15, 7, outline);
            c.Rect(ox, oy, 9, by, 13, 9, outline);
            // Body fill
            c.Rect(ox, oy, 9, by + 1, 13, 7, fawn);
            c.Rect(ox, oy, 10, by, 11, 8, fawn);
            // Cream belly patch
            c.Rect(ox, oy, 12, by + 2, 8, 5, fawnHi);
            // Back shading
            c.Rect(ox, oy, 9, by + 2, 2, 5, fawnSh);
            c.Rect(ox, oy, 9, by + 6, 12, 1, fawnSh);

            // ---- Stubby legs / paws ----
            if (row == 2)
            {
                // Furiously typing paws hitting holographic keyboard
                int leftPawY = (f % 2 == 0) ? 24 : 26;
                int rightPawY = (f % 2 == 0) ? 26 : 24;
                DrawPaw(c, ox, oy, 11, leftPawY, fawn, pawDark, outline);
                DrawPaw(c, ox, oy, 19, rightPawY, fawn, pawDark, outline);
            }
            else if (row == 3 && raiseRightPaw)
            {
                // Front left paw planted, right paw waving happily for attention
                DrawPaw(c, ox, oy, 10, 25 + bodyBob, fawn, pawDark, outline);
                DrawPaw(c, ox, oy, 17, 25 + bodyBob, fawn, pawDark, outline);
                c.Rect(ox, oy, 22, 20 + bodyBob, 3, 4, outline);
                c.Rect(ox, oy, 22, 21 + bodyBob, 2, 2, fawn);
                c.Px(ox, oy, 23, 21 + bodyBob, pawDark);
            }
            else
            {
                // Cute grounded paws
                DrawPaw(c, ox, oy, 9, 26 + bodyBob, fawn, pawDark, outline);
                DrawPaw(c, ox, oy, 13, 26 + bodyBob, fawn, pawDark, outline);
                DrawPaw(c, ox, oy, 18, 26 + bodyBob, fawn, pawDark, outline);
            }

            // ---- Gemini-blue collar + gold star tag ----
            int cy = 19 + headBob;
            c.Rect(ox, oy, 10 + headShiftX, cy, 13, 2, collar);
            c.Rect(ox, oy, 12 + headShiftX, cy, 8, 1, collarHi);
            // Gold tag hanging on chest
            c.Rect(ox, oy, 16 + headShiftX, cy + 1, 3, 3, outline);
            c.Px(ox, oy, 17 + headShiftX, cy + 2, tagGold);
            c.Px(ox, oy, 17 + headShiftX, cy + 1, "#FFF2B2");

            // ---- Big round pug head (center x~16, y=8..19) ----
            int hx = 8 + headShiftX;
            int hy = 8 + headBob;

            // Head outline
            c.Rect(ox, oy, hx + 1, hy, 15, 12, outline);
            c.Rect(ox, oy, hx, hy + 2, 17, 8, outline);
            c.Rect(ox, oy, hx + 2, hy - 1, 13, 1, outline);
            // Head base fawn fill
            c.Rect(ox, oy, hx + 2, hy, 13, 11, fawn);
            c.Rect(ox, oy, hx + 1, hy + 2, 15, 8, fawn);
            // Forehead highlight
            c.Rect(ox, oy, hx + 5, hy + 1, 7, 2, fawnHi);
            // Pug forehead wrinkles (iconic!)
            c.Rect(ox, oy, hx + 5, hy + 3, 7, 1, wrinkle);
            c.Rect(ox, oy, hx + 6, hy + 1, 5, 1, "#B8844E");
            c.Px(ox, oy, hx + 4, hy + 4, wrinkle);
            c.Px(ox, oy, hx + 12, hy + 4, wrinkle);
            // Cheek shade
            c.Rect(ox, oy, hx + 1, hy + 8, 2, 2, fawnSh);
            c.Rect(ox, oy, hx + 14, hy + 8, 2, 2, fawnSh);

            // ---- Velvety dark floppy pug ears ----
            if (droopyEars)
            {
                // Sad flattened side ears
                c.Rect(ox, oy, hx - 2, hy + 2, 4, 6, earDark);
                c.Px(ox, oy, hx - 1, hy + 3, earMid);
                c.Rect(ox, oy, hx + 15, hy + 2, 4, 6, earDark);
                c.Px(ox, oy, hx + 16, hy + 3, earMid);
            }
            else
            {
                // Left ear (perks up higher when thinking!)
                int lyOff = leftEarPerk ? -2 : 0;
                c.Rect(ox, oy, hx - 1, hy + 1 + lyOff, 4, 5, earDark);
                c.Px(ox, oy, hx, hy + lyOff, earDark);
                c.Px(ox, oy, hx + 1, hy + lyOff, earDark);
                c.Px(ox, oy, hx, hy + 2 + lyOff, earMid);
                c.Px(ox, oy, hx + 1, hy + 1 + lyOff, earMid);
                // Right ear
                c.Rect(ox, oy, hx + 14, hy + 1, 4, 5, earDark);
                c.Px(ox, oy, hx + 15, hy, earDark);
                c.Px(ox, oy, hx + 16, hy, earDark);
                c.Px(ox, oy, hx + 15, hy + 2, earMid);
            }

            // ---- Dark pug muzzle / face mask ----
            int mx = hx + 4;
            int my = hy + 6;
            c.Rect(ox, oy, mx, my, 9, 5, mask);
            c.Rect(ox, oy, mx + 1, my - 1, 7, 1, mask);
            c.Rect(ox, oy, mx + 1, my + 4, 7, 1, maskDark);
            // Cute jowl folds
            c.Px(ox, oy, mx, my + 3, maskDark);
            c.Px(ox, oy, mx + 8, my + 3, maskDark);

            // Pug nose button & nostrils
            c.Rect(ox, oy, mx + 3, my + 1, 3, 2, nose);
            c.Px(ox, oy, mx + 4, my, nose);
            c.Px(ox, oy, mx + 3, my + 1, noseShine);
            c.Px(ox, oy, mx + 3, my + 2, "#000000");
            c.Px(ox, oy, mx + 5, my + 2, "#000000");

            // ---- Slightly wall-eyed shiny pug eyes ----
            int lx = hx + 2;
            int rx = hx + 12;
            int ey = hy + 4;

            if (happySquint)
            {
                // Happy ^ ^ pug squint!
                c.Px(ox, oy, lx, ey + 1, eyeBlack);
                c.Px(ox, oy, lx + 1, ey, eyeBlack);
                c.Px(ox, oy, lx + 2, ey + 1, eyeBlack);

                c.Px(ox, oy, rx, ey + 1, eyeBlack);
                c.Px(ox, oy, rx + 1, ey, eyeBlack);
                c.Px(ox, oy, rx + 2, ey + 1, eyeBlack);
            }
            else if (wideEyes)
            {
                // Extra big sparkly puppy-dog eyes
                c.Rect(ox, oy, lx, ey - 1, 3, 4, eyeBlack);
                c.Px(ox, oy, lx, ey - 1, eyeWhite);
                c.Px(ox, oy, lx + 2, ey + 2, "#CCFFFFFF");

                c.Rect(ox, oy, rx, ey - 1, 3, 4, eyeBlack);
                c.Px(ox, oy, rx + 2, ey - 1, eyeWhite);
                c.Px(ox, oy, rx, ey + 2, "#CCFFFFFF");
            }
            else
            {
                // Classic endearing slightly outward-looking derpy pug eyes
                c.Rect(ox, oy, lx, ey, 3, 3, eyeBlack);
                c.Px(ox, oy, lx, ey, eyeWhite);
                c.Px(ox, oy, lx + 2, ey + 2, "#88FFFFFF");

                c.Rect(ox, oy, rx, ey, 3, 3, eyeBlack);
                c.Px(ox, oy, rx + 2, ey, eyeWhite);
                c.Px(ox, oy, rx, ey + 2, "#88FFFFFF");

                if (worriedEyes)
                {
                    // Tilted worried pug eyebrows
                    c.Px(ox, oy, lx + 1, ey - 1, wrinkle);
                    c.Px(ox, oy, lx + 2, ey - 2, wrinkle);
                    c.Px(ox, oy, rx + 1, ey - 1, wrinkle);
                    c.Px(ox, oy, rx, ey - 2, wrinkle);
                }
            }

            // ---- Happy pink tongue blep ----
            if (bigGrin)
            {
                c.Rect(ox, oy, mx + 2, my + 3, 5, 2, "#200D10");
                c.Rect(ox, oy, mx + 3, my + 4, 3, 2, tongue);
                c.Px(ox, oy, mx + 4, my + 4, tongueHi);
            }
            else if (tongueLen > 0)
            {
                c.Rect(ox, oy, mx + 4, my + 3, 2, tongueLen, tongue);
                c.Px(ox, oy, mx + 4, my + 3, tongueHi);
            }

            // ---- State-specific signature snot bubbles, snorts & accessories! ----
            if (row == 0)
            {
                // Iconic expanding/shrinking translucent cyan snot bubble from Cletus's right nostril!
                int bx = mx + 6;
                int bySnot = my;
                if (f == 0)
                {
                    c.SnotBubble(ox, oy, bx, bySnot + 1, 1);
                }
                else if (f == 1)
                {
                    c.SnotBubble(ox, oy, bx, bySnot, 2);
                }
                else if (f == 2)
                {
                    c.SnotBubble(ox, oy, bx, bySnot - 1, 3);
                    // Little happy snort puff on the opposite side
                    c.Px(ox, oy, mx - 1, my + 1, puff);
                }
                else
                {
                    c.SnotBubble(ox, oy, bx, bySnot, 2);
                    c.Px(ox, oy, bx + 4, bySnot - 1, snotLight);
                    c.Px(ox, oy, bx + 5, bySnot - 2, "#99CEF7FF");
                }
            }
            else if (row == 1)
            {
                // Thinking: little sniff puffs + orbiting Gemini sparkle star above head!
                int snX = mx + 7;
                if (f % 2 == 0)
                {
                    c.Px(ox, oy, snX, my + 1, puff);
                    c.Px(ox, oy, snX + 1, my, snotLight);
                    c.Px(ox, oy, snX + 2, my - 1, "#88E8FAFF");
                }
                else
                {
                    c.Px(ox, oy, snX + 1, my + 1, snotLight);
                    c.Px(ox, oy, snX + 3, my, "#88E8FAFF");
                }

                // Gemini star floating above head
                int starX = 18 + (f == 2 ? 1 : 0);
                int starY = 3 + (f % 2);
                int arm = (f == 1 || f == 2) ? 2 : 1;
                string outer = (f % 2 == 0) ? "#6EA8FE" : "#FFD166";
                c.Star4(ox, oy, starX, starY, arm, outer, "#FFFFFF");
                if (f >= 2)
                {
                    c.Px(ox, oy, 12, 4, "#9CC4FF");
                }
            }
            else if (row == 2)
            {
                // Working: cool cyan coding glasses!
                const string frame = "#5CE1E6";
                const string lens = "#77BDF4FF";
                c.Rect(ox, oy, lx - 1, ey - 1, 5, 1, frame);
                c.Rect(ox, oy, lx - 1, ey + 3, 5, 1, frame);
                c.Rect(ox, oy, lx - 1, ey, 1, 3, frame);
                c.Rect(ox, oy, lx + 3, ey, 1, 3, frame);
                c.Rect(ox, oy, lx, ey, 3, 3, lens);
                c.Px(ox, oy, lx, ey, "#DDFFFFFF");

                // Bridge
                c.Rect(ox, oy, lx + 4, ey, 4, 1, frame);

                c.Rect(ox, oy, rx - 1, ey - 1, 5, 1, frame);
                c.Rect(ox, oy, rx - 1, ey + 3, 5, 1, frame);
                c.Rect(ox, oy, rx - 1, ey, 1, 3, frame);
                c.Rect(ox, oy, rx + 3, ey, 1, 3, frame);
                c.Rect(ox, oy, rx, ey, 3, 3, lens);
                c.Px(ox, oy, rx, ey, "#DDFFFFFF");

                // Glowing mini holographic keyboard at bottom
                c.Rect(ox, oy, 8, 27, 17, 3, "#CC1E3A8A");
                c.Rect(ox, oy, 9, 27, 15, 1, "#FF60A5FA");
                for (int kx = 9; kx <= 22; kx += 2)
                {
                    bool lit = ((kx + f) % 4 == 0);
                    c.Px(ox, oy, kx, 28, lit ? "#FFFFFF" : "#93C5FD");
                }

                // Little intense typing snort puffs
                int px = (f % 2 == 0) ? 24 : 25;
                c.Px(ox, oy, px, my + 1, snotLight);
                c.Px(ox, oy, px + 1, my - (f % 2), "#887EE8FA");
                c.Px(ox, oy, 26, 2, (f % 2 == 0) ? "#6EA8FE" : "#5CE1E6");
            }
            else if (row == 3)
            {
                // Waiting: bobbing amber '?' badge + tiny nervous snot bubble
                c.SnotBubble(ox, oy, mx + 6, my + 1, 1);
                int qy = 1 + (f % 2);
                int qx = 24;
                c.Rect(ox, oy, qx, qy, 7, 8, "#EE161922");
                c.OutlineRect(ox, oy, qx, qy, 7, 8, "#FBBF24");
                // Crisp 3x5 '?' glyph inside badge
                c.Px(ox, oy, qx + 2, qy + 1, "#FBBF24");
                c.Px(ox, oy, qx + 3, qy + 1, "#FBBF24");
                c.Px(ox, oy, qx + 4, qy + 2, "#FBBF24");
                c.Px(ox, oy, qx + 3, qy + 3, "#FBBF24");
                c.Px(ox, oy, qx + 3, qy + 4, "#FBBF24");
                c.Px(ox, oy, qx + 3, qy + 6, "#FFFFFF");
            }
            else if (row == 4)
            {
                // Ready: joyous sneeze-pop burst of cyan snot droplets + Gemini gold/blue confetti!
                int spread = f;
                c.Star4(ox, oy, 5, 6 - (f % 2), (f % 2 == 0) ? 2 : 1, "#FFD166", "#FFFFFF");
                c.Star4(ox, oy, 26, 5 + (f % 2), (f % 2 == 1) ? 2 : 1, "#6EA8FE", "#FFFFFF");
                // Celebratory popped snot droplets flying outward
                c.Px(ox, oy, mx + 7 + spread, my - spread, snot);
                c.Px(ox, oy, mx + 8 + spread, my + 1, snotLight);
                c.Px(ox, oy, mx - 2 - spread, my - (spread / 2), snot);
                c.Px(ox, oy, 11 - (f % 2), 3, "#FF7A9E");
                c.Px(ox, oy, 22 + (f % 2), 2, "#FFD166");
                c.Px(ox, oy, 28, 12 + f, "#7EE8FA");
                c.Px(ox, oy, 3, 13 + (f % 3), "#6EA8FE");
            }
            else if (row == 5)
            {
                // Error: dramatic long wiggly cyan snot drip + coral '!' alert badge
                int sway = (f % 2 == 0) ? 0 : 1;
                int dripLen = 4 + (f % 3);
                for (int d = 0; d < dripLen; d++)
                {
                    int dx = mx + 5 + (d >= 2 ? sway : 0);
                    c.Px(ox, oy, dx, my + 2 + d, d == dripLen - 1 ? snotLight : snot);
                }
                c.Px(ox, oy, mx + 5 + sway, my + 2 + dripLen, "#FFFFFFFF");

                int eyBadge = 1 + (f % 2);
                int exBadge = 24;
                c.Rect(ox, oy, exBadge, eyBadge, 7, 8, "#EE201218");
                c.OutlineRect(ox, oy, exBadge, eyBadge, 7, 8, "#FB7185");
                c.Rect(ox, oy, exBadge + 3, eyBadge + 1, 1, 3, "#FB7185");
                c.Px(ox, oy, exBadge + 3, eyBadge + 5, "#FFFFFF");
            }
        }

        private static void DrawPaw(PixelCanvas c, int ox, int oy, int x, int y, string fawn, string pawDark, string outline)
        {
            c.Rect(ox, oy, x, y, 4, 3, outline);
            c.Rect(ox, oy, x + 1, y, 2, 1, fawn);
            c.Rect(ox, oy, x + 1, y + 1, 2, 1, pawDark);
        }

        private static Bitmap RenderGeminiSparkSpritesheet()
        {
            var c = new PixelCanvas(Cols * FrameSize, Rows * FrameSize);
            for (int row = 0; row < Rows; row++)
            {
                for (int f = 0; f < Cols; f++)
                {
                    int ox = f * FrameSize;
                    int oy = row * FrameSize;
                    int bob = (f == 1 || f == 2) ? -1 : 0;
                    if (row == 4)
                    {
                        bob = new[] { 0, -3, -4, -1 }[f];
                    }

                    int cx = 16;
                    int cy = 15 + bob;
                    string outer = row switch
                    {
                        1 => "#818CF8",
                        2 => "#38BDF8",
                        3 => "#FBBF24",
                        4 => "#FFD166",
                        5 => "#FB7185",
                        _ => "#4F8CFF"
                    };
                    string mid = row switch
                    {
                        3 => "#FDE68A",
                        4 => "#7EE8FA",
                        5 => "#FDA4AF",
                        _ => "#93C5FD"
                    };

                    // Ground glow shadow
                    c.Rect(ox, oy, 12, 28, 8, 1, "#404B8BFF");

                    // 4-point rounded crystal Gemini body
                    for (int dy = -10; dy <= 10; dy++)
                    {
                        for (int dx = -10; dx <= 10; dx++)
                        {
                            double dist = Math.Pow(Math.Abs(dx), 0.72) + Math.Pow(Math.Abs(dy), 0.72);
                            if (dist <= 6.2)
                            {
                                c.Px(ox, oy, cx + dx, cy + dy, "#1E293B");
                            }
                            if (dist <= 5.4)
                            {
                                c.Px(ox, oy, cx + dx, cy + dy, outer);
                            }
                            if (dist <= 3.7)
                            {
                                c.Px(ox, oy, cx + dx, cy + dy, mid);
                            }
                            if (dist <= 1.8)
                            {
                                c.Px(ox, oy, cx + dx, cy + dy, "#FFFFFF");
                            }
                        }
                    }

                    // Cute pixel eyes
                    if (row == 4 && (f == 1 || f == 2))
                    {
                        c.Px(ox, oy, cx - 3, cy + 1, "#0F172A");
                        c.Px(ox, oy, cx - 2, cy, "#0F172A");
                        c.Px(ox, oy, cx + 2, cy, "#0F172A");
                        c.Px(ox, oy, cx + 3, cy + 1, "#0F172A");
                    }
                    else
                    {
                        c.Rect(ox, oy, cx - 3, cy, 2, 2, "#0F172A");
                        c.Rect(ox, oy, cx + 2, cy, 2, 2, "#0F172A");
                        c.Px(ox, oy, cx - 3, cy, "#FFFFFF");
                        c.Px(ox, oy, cx + 2, cy, "#FFFFFF");
                    }

                    // Orbiting mini sparkle
                    int[] oxs = { 6, 16, 26, 16 };
                    int[] oys = { 12, 4, 12, 24 };
                    c.Star4(ox, oy, oxs[f], oys[f], 1, row == 5 ? "#FB7185" : "#FFD166", "#FFFFFF");
                }
            }
            return c.Bitmap;
        }
    }
}
