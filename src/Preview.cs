using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace CrosshairEditor
{
    public class Weapon
    {
        public string Name;
        public int Gap, Kick;       // resting gap, and how much each shot opens it
        public int Flags;           // 1 jump, 2 run, 4 crouch
        public double Interval;     // seconds between shots
        public bool Auto;
        public double RunSpeed;     // slower than this does not count as running

        // Numbers from the game client's own crosshair code.
        public static readonly Weapon[] All =
        {
            new Weapon { Name = "AK-47",   Gap = 4, Kick = 4, Flags = 3, Interval = 0.0955, Auto = true },
            new Weapon { Name = "M4A1",    Gap = 4, Kick = 3, Flags = 3, Interval = 0.0875, Auto = true },
            new Weapon { Name = "Deagle",  Gap = 8, Kick = 3, Flags = 7, Interval = 0.225 },
            new Weapon { Name = "USP",     Gap = 8, Kick = 3, Flags = 7, Interval = 0.15 },
            new Weapon { Name = "Glock",   Gap = 8, Kick = 3, Flags = 7, Interval = 0.15 },
            new Weapon { Name = "MP5",     Gap = 6, Kick = 2, Flags = 1, Interval = 0.075, Auto = true },
            new Weapon { Name = "P90",     Gap = 7, Kick = 3, Flags = 3, Interval = 0.066, Auto = true },
            new Weapon { Name = "M3",      Gap = 8, Kick = 6, Flags = 0, Interval = 0.875, Auto = true },
            new Weapon { Name = "Knife",   Gap = 7, Kick = 3, Flags = 0, Interval = 0.4, Auto = true },
        };
    }

    /// The crosshair maths of the game client, so the preview is the same pixels you get in game.
    public static class XDraw
    {
        public static int RestGap(Weapon w, int stance, bool dynamic)
        {
            int gap = w.Gap;
            if (!dynamic || w.Flags == 0) return gap;
            if (stance == 3 && (w.Flags & 1) != 0) return gap * 2;
            if (stance == 2 && (w.Flags & 4) != 0) return (int)(gap * 0.5f);
            if (stance == 1 && (w.Flags & 2) != 0) return (int)(gap * 1.5f);
            return gap;
        }

        static int ScaleBase(int size, int screenW)
        {
            switch (size)
            {
                case 1: return 1024;
                case 2: return 800;
                case 3: return 640;
                case 4: return 1400;
            }
            return screenW >= 1024 ? 640 : screenW >= 800 ? 800 : 1024;
        }

        /// Draws around (cx, cy) in a w*h buffer, as the game would on a screen screenW wide.
        public static void Draw(int[] buf, int w, int h, int cx, int cy, Xhair x, int screenW, float dist, int restGap)
        {
            int bar = (int)((dist - restGap) * 0.5f + 5);
            int sb = ScaleBase(x.Size, screenW);
            if (sb != screenW)
            {
                dist = dist * screenW / sb;
                bar = screenW * bar / sb;
            }
            int d = (int)dist;
            Action<int, int, int, int> fill = delegate(int px, int py, int fw, int fh)
            {
                for (int yy = Math.Max(0, py); yy < Math.Min(h, py + fh); yy++)
                    for (int xx = Math.Max(0, px); xx < Math.Min(w, px + fw); xx++)
                    {
                        int i = yy * w + xx, c = buf[i];
                        if (x.Additive)
                            buf[i] = Math.Min(255, (c >> 16 & 255) + x.R) << 16 | Math.Min(255, (c >> 8 & 255) + x.G) << 8 | Math.Min(255, (c & 255) + x.B);
                        else
                            buf[i] = x.R << 16 | x.G << 8 | x.B;
                    }
            };
            if (x.Type == 2)
            {
                float radius = bar / 2 + dist;
                int count = (int)(Math.Cos(Math.PI / 4) * radius + 0.5);
                for (int i = 0; i < count; i++)
                {
                    int s = (int)Math.Sqrt(radius * radius - i * i);
                    fill(cx + i, cy + s, 1, 1); fill(cx + i, cy - s, 1, 1);
                    fill(cx - i, cy + s, 1, 1); fill(cx - i, cy - s, 1, 1);
                    fill(cx + s, cy + i, 1, 1); fill(cx + s, cy - i, 1, 1);
                    fill(cx - s, cy + i, 1, 1); fill(cx - s, cy - i, 1, 1);
                }
            }
            else if (x.Type == 3) fill(cx - 1, cy - 1, 3, 3);
            else
            {
                fill(cx + d, cy, bar, 1);
                fill(cx - d - bar + 1, cy, bar, 1);
                fill(cx, cy + d, 1, bar);
                if (x.Type != 1) fill(cx, cy - d - bar + 1, 1, bar);
            }
        }

        /// Small picture of a crosshair on a flat background.
        public static int[] Thumb(Xhair x, int size, int background)
        {
            var buf = new int[size * size];
            for (int i = 0; i < buf.Length; i++) buf[i] = background;
            if (x.Custom) XRaster.Draw(buf, size, size, size / 2, size / 2, x, 0, 0);
            else Draw(buf, size, size, size / 2, size / 2, x, 800, 4, 4);
            return buf;
        }
    }

    class Box
    {
        public float X0, Y0, Z0, X1, Y1, Z1;
        public Tex Side, Top;
        public Box(float x0, float y0, float z0, float x1, float y1, float z1, Tex side, Tex top)
        {
            X0 = x0; Y0 = y0; Z0 = z0; X1 = x1; Y1 = y1; Z1 = z1; Side = side; Top = top;
        }
    }

    /// A little map corner to aim at, built from the player's own map textures and ray traced.
    public class Scene
    {
        public static readonly string[] Names = { "Dust", "Aztec", "Office", "Assault" };

        readonly List<Box> boxes = new List<Box>();
        Tex floor;
        float sx, sy, sz;                    // towards the sun
        float ambR, ambG, ambB, sunR, sunG, sunB;
        int skyTop, skyLow;
        float lampX, lampY, lampZ, lamp;     // optional warm lamp

        public Scene(int which, string mod)
        {
            Func<string, string, int, Tex> tex = delegate(string wad, string name, int fallback)
            {
                return (mod == null ? null : Tex.FromWad(Path.Combine(mod, wad + ".wad"), name)) ?? Tex.Plain(fallback);
            };
            float ang, up;
            if (which == 0)
            {
                Tex wall = tex("cs_dust", "-0csSandWall", 0xC2A878), wall2 = tex("cs_dust", "csSandWall2", 0xB89C6C);
                Tex big = tex("cs_dust", "SandCrtLrgSd", 0x8E7146), bigT = tex("cs_dust", "SandCrtLrgTp", 0x8E7146);
                Tex sm = tex("cs_dust", "SandCrtSmSd", 0x80663E), smT = tex("cs_dust", "SandCrtSmTp", 0x80663E);
                Tex mil = tex("cs_dust", "MltryCrteSd", 0x66684A), milT = tex("cs_dust", "MltryCrteTp", 0x66684A);
                Tex door = tex("cs_dust", "SandWllDoor", 0x9A7F54), win = tex("cs_dust", "SandWllWndw", 0xB89C6C);
                Tex trim = tex("cs_dust", "SandTrim", 0xA98F62), top = tex("cs_dust", "-0Sand", 0xBFA777);
                floor = tex("cs_dust", "SandRoad", 0xBDA374);
                boxes.Add(new Box(880, -640, 0, 960, 640, 240, wall, top));
                boxes.Add(new Box(872, -640, 240, 960, 640, 272, trim, top));
                boxes.Add(new Box(1040, 60, 0, 1500, 700, 480, win, top));
                boxes.Add(new Box(876, -250, 0, 880, -58, 160, door, top));
                boxes.Add(new Box(-400, 440, 0, 700, 520, 240, wall2, top));
                boxes.Add(new Box(-400, 432, 240, 700, 520, 272, trim, top));
                boxes.Add(new Box(-400, -600, 0, 560, -460, 240, wall2, top));
                boxes.Add(new Box(-400, -600, 240, 560, -452, 272, trim, top));
                boxes.Add(new Box(610, 60, 0, 738, 188, 128, big, bigT));
                boxes.Add(new Box(600, 200, 0, 728, 328, 128, big, bigT));
                boxes.Add(new Box(630, 130, 128, 694, 194, 192, sm, smT));
                boxes.Add(new Box(520, 130, 0, 584, 194, 64, sm, smT));
                boxes.Add(new Box(470, -340, 0, 534, -276, 64, mil, milT));
                boxes.Add(new Box(540, -330, 0, 604, -266, 64, mil, milT));
                ang = -0.75f + (float)Math.PI; up = 0.95f;
                Light(0.62f, 0.60f, 0.62f, 0.80f, 0.72f, 0.56f); skyTop = 0x5E8FC2; skyLow = 0xC9D8DE;
            }
            else if (which == 1)
            {
                Tex wall = tex("de_aztec", "-0AzWll", 0x7C7A66), moss = tex("de_aztec", "-0AzMoss", 0x66704E);
                Tex trim = tex("de_aztec", "AzTrim", 0x7A745E), stat = tex("de_aztec", "AzStatA", 0x7A745E);
                Tex cr = tex("de_aztec", "WoodCrateSd", 0x7A5E3A), crT = tex("de_aztec", "WoodCrateLid", 0x7A5E3A);
                floor = tex("de_aztec", "AzGrnd", 0x5E6442);
                boxes.Add(new Box(900, -700, 0, 1000, 700, 256, wall, moss));
                boxes.Add(new Box(884, -700, 256, 1000, 700, 288, trim, moss));
                boxes.Add(new Box(1000, -384, 288, 1200, 384, 416, moss, moss));
                boxes.Add(new Box(780, -500, 0, 900, -116, 64, moss, trim));
                boxes.Add(new Box(896, 64, 64, 900, 192, 192, stat, moss));
                boxes.Add(new Box(-400, 460, 0, 620, 560, 256, moss, moss));
                boxes.Add(new Box(-400, -640, 0, 520, -500, 192, wall, moss));
                boxes.Add(new Box(600, 150, 0, 728, 278, 128, cr, crT));
                boxes.Add(new Box(620, -300, 0, 748, -172, 128, cr, crT));
                boxes.Add(new Box(560, 40, 0, 624, 104, 64, tex("de_aztec", "WoodCrateSdSm", 0x7A5E3A), tex("de_aztec", "WoodCrateLidSm", 0x7A5E3A)));
                ang = 2.6f; up = 1.3f;
                Light(0.62f, 0.68f, 0.66f, 0.42f, 0.44f, 0.36f); skyTop = 0x6C7B80; skyLow = 0xA9B4AE;
            }
            else if (which == 2)
            {
                Tex rock = tex("cs_office", "snow_rockcliff4", 0xB4BAC0), conc = tex("cs_office", "conc33", 0x9A9C9C), snow = tex("cs_office", "snow", 0xE6ECF2);
                Tex a = tex("cs_office", "of_crate03a", 0x8A7350), at = tex("cs_office", "of_crate03top", 0x8A7350);
                Tex b = tex("cs_office", "of_crate02b", 0x8A7350);
                floor = snow;
                boxes.Add(new Box(900, -760, 0, 1000, 760, 224, conc, snow));
                boxes.Add(new Box(1040, -900, 0, 1400, 900, 512, rock, snow));
                boxes.Add(new Box(-400, 480, 0, 640, 600, 256, conc, snow));
                boxes.Add(new Box(-400, -700, 0, 560, -520, 256, rock, snow));
                boxes.Add(new Box(640, 80, 0, 768, 208, 128, a, at));
                boxes.Add(new Box(600, 230, 0, 664, 294, 64, b, b));
                boxes.Add(new Box(620, -330, 0, 748, -202, 128, a, at));
                boxes.Add(new Box(560, -190, 0, 624, -126, 64, b, b));
                ang = 2.3f; up = 0.8f;
                Light(0.70f, 0.74f, 0.82f, 0.50f, 0.48f, 0.42f); skyTop = 0xA9BCCB; skyLow = 0xE2E9EE;
            }
            else
            {
                Tex brick = tex("cs_assault", "c_bldg2_brck", 0x5C4A42), bl = tex("cs_assault", "c_bldg1_2", 0x585A5C), bl2 = tex("cs_assault", "c_bldg3_1", 0x505254);
                Tex con = tex("cs_assault", "bcontainer2", 0x4A5C6E), conS = tex("cs_assault", "bcontainer1", 0x4A5C6E), walk = tex("cs_assault", "c_sidewlk1", 0x606060);
                floor = tex("cs_assault", "c_tnnl_ccrete", 0x4C4C4C);
                boxes.Add(new Box(900, -760, 0, 1000, 760, 384, brick, walk));
                boxes.Add(new Box(-400, 480, 0, 700, 600, 384, bl, walk));
                boxes.Add(new Box(-400, -700, 0, 560, -500, 384, bl2, walk));
                boxes.Add(new Box(840, -760, 0, 900, 760, 8, walk, walk));
                boxes.Add(new Box(640, 90, 0, 768, 346, 128, con, conS));
                boxes.Add(new Box(560, -340, 0, 688, -212, 128, conS, conS));
                ang = 2.5f; up = 1.0f;
                Light(0.30f, 0.33f, 0.42f, 0.10f, 0.11f, 0.15f); skyTop = 0x0C1018; skyLow = 0x1C2430;
                lampX = 780; lampY = -60; lampZ = 210; lamp = 1.5f;
            }
            float len = (float)Math.Sqrt(1 + up * up);
            sx = (float)Math.Cos(ang) / len; sy = (float)Math.Sin(ang) / len; sz = up / len;
        }

        void Light(float ar, float ag, float ab, float r, float g, float b)
        {
            ambR = ar; ambG = ag; ambB = ab; sunR = r; sunG = g; sunB = b;
        }

        static bool Hit(Box b, float ox, float oy, float oz, float ix, float iy, float iz, float max, out float t, out int axis)
        {
            float a, c, lo, hi; t = 0; axis = 0;
            a = (b.X0 - ox) * ix; c = (b.X1 - ox) * ix; lo = a < c ? a : c; hi = a < c ? c : a;
            a = (b.Y0 - oy) * iy; c = (b.Y1 - oy) * iy; if (a > c) { float s = a; a = c; c = s; }
            if (a > lo) { lo = a; axis = 1; } if (c < hi) hi = c;
            a = (b.Z0 - oz) * iz; c = (b.Z1 - oz) * iz; if (a > c) { float s = a; a = c; c = s; }
            if (a > lo) { lo = a; axis = 2; } if (c < hi) hi = c;
            t = lo;
            return lo <= hi && lo > 0.01f && lo < max;
        }

        bool Blocked(float px, float py, float pz, float dx, float dy, float dz, float max)
        {
            float ix = 1 / dx, iy = 1 / dy, iz = 1 / dz, t; int ax;
            for (int i = 0; i < boxes.Count; i++)
                if (Hit(boxes[i], px, py, pz, ix, iy, iz, max, out t, out ax)) return true;
            return false;
        }

        /// Renders the middle w*h pixels of a screenW wide game picture (90 degree view).
        public void Render(int[] buf, int w, int h, int screenW, double yaw, double pitch)
        {
            float f = screenW / 2f;
            float cy = (float)Math.Cos(yaw), sy0 = (float)Math.Sin(yaw), cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
            const float ox = 0.13f, oy = 0.17f, oz = 64.1f;
            Parallel.For(0, h, delegate(int row)
            {
                float v = -(row - h / 2 + 0.5f) / f;
                for (int col = 0; col < w; col++)
                {
                    float u = (col - w / 2 + 0.5f) / f;
                    // forward + right*u + up*v
                    float dx = cy * cp + sy0 * u - cy * sp * v;
                    float dy = sy0 * cp - cy * u - sy0 * sp * v;
                    float dz = sp + cp * v;
                    float ix = 1 / dx, iy = 1 / dy, iz = 1 / dz;
                    float best = 1e9f; Box hit = null; int axis = 2;
                    if (dz < -1e-5f) best = -oz * iz;
                    for (int i = 0; i < boxes.Count; i++)
                    {
                        float t; int ax;
                        if (Hit(boxes[i], ox, oy, oz, ix, iy, iz, best, out t, out ax)) { best = t; hit = boxes[i]; axis = ax; }
                    }
                    float dl = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (best > 9000)
                    {
                        float k = Math.Max(0, Math.Min(1, dz / dl * 1.8f));
                        buf[row * w + col] = Mix(skyLow, skyTop, k);
                        continue;
                    }
                    float px = ox + dx * best, py = oy + dy * best, pz = oz + dz * best;
                    Tex tex; float tu, tv, nx = 0, ny = 0, nz = 0;
                    if (hit == null) { tex = floor; tu = px; tv = py; nz = 1; }
                    else if (axis == 0) { tex = hit.Side; nx = dx > 0 ? -1 : 1; tu = hit.Y1 - py; tv = hit.Z1 - pz; }
                    else if (axis == 1) { tex = hit.Side; ny = dy > 0 ? -1 : 1; tu = px - hit.X0; tv = hit.Z1 - pz; }
                    else { tex = hit.Top; nz = dz > 0 ? -1 : 1; tu = px - hit.X0; tv = py - hit.Y0; }

                    float lr = ambR, lg = ambG, lb = ambB;
                    if (axis != 2 && hit != null)
                    {
                        float ao = pz / 40f; if (ao < 1) { ao = 0.72f + 0.28f * ao; lr *= ao; lg *= ao; lb *= ao; }
                        if (axis == 0) { lr *= 0.92f; lg *= 0.92f; lb *= 0.92f; }
                    }
                    float hx = px + nx * 0.3f, hy = py + ny * 0.3f, hz = pz + nz * 0.3f;
                    float nd = nx * sx + ny * sy + nz * sz;
                    if (nd > 0 && !Blocked(hx, hy, hz, sx, sy, sz, 4000)) { lr += sunR * nd; lg += sunG * nd; lb += sunB * nd; }
                    if (lamp > 0)
                    {
                        float qx = lampX - px, qy = lampY - py, qz = lampZ - pz;
                        float q = (float)Math.Sqrt(qx * qx + qy * qy + qz * qz), qd = (nx * qx + ny * qy + nz * qz) / q;
                        if (qd > 0 && !Blocked(hx, hy, hz, qx, qy, qz, 1))
                        {
                            float a = lamp * (0.25f + 0.75f * qd) / (1 + q * q / 60000f);
                            lr += a; lg += a * 0.82f; lb += a * 0.55f;
                        }
                    }
                    float haze = Math.Min(0.35f, best * dl / 9000f);
                    buf[row * w + col] = Shade(tex, tu, tv, lr, lg, lb, haze);
                }
            });
        }

        int Shade(Tex t, float u, float v, float lr, float lg, float lb, float haze)
        {
            u -= 0.5f; v -= 0.5f;
            int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
            float fx = u - x0, fy = v - y0;
            x0 = ((x0 % t.W) + t.W) % t.W; y0 = ((y0 % t.H) + t.H) % t.H;
            int x1 = x0 + 1 == t.W ? 0 : x0 + 1, y1 = y0 + 1 == t.H ? 0 : y0 + 1;
            int a = t.Px[y0 * t.W + x0], b = t.Px[y0 * t.W + x1], c = t.Px[y1 * t.W + x0], d = t.Px[y1 * t.W + x1];
            float wa = (1 - fx) * (1 - fy), wb = fx * (1 - fy), wc = (1 - fx) * fy, wd = fx * fy;
            float r = ((a >> 16 & 255) * wa + (b >> 16 & 255) * wb + (c >> 16 & 255) * wc + (d >> 16 & 255) * wd) * lr;
            float g = ((a >> 8 & 255) * wa + (b >> 8 & 255) * wb + (c >> 8 & 255) * wc + (d >> 8 & 255) * wd) * lg;
            float bl = ((a & 255) * wa + (b & 255) * wb + (c & 255) * wc + (d & 255) * wd) * lb;
            r += ((skyLow >> 16 & 255) - r) * haze; g += ((skyLow >> 8 & 255) - g) * haze; bl += ((skyLow & 255) - bl) * haze;
            return (r > 255 ? 255 : (int)r) << 16 | (g > 255 ? 255 : (int)g) << 8 | (bl > 255 ? 255 : (int)bl);
        }

        static int Mix(int a, int b, float k)
        {
            int r = (int)((a >> 16 & 255) + ((b >> 16 & 255) - (a >> 16 & 255)) * k);
            int g = (int)((a >> 8 & 255) + ((b >> 8 & 255) - (a >> 8 & 255)) * k);
            int l = (int)((a & 255) + ((b & 255) - (a & 255)) * k);
            return r << 16 | g << 8 | l;
        }
    }
}
