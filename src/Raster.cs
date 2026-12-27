using System;
using System.Collections.Generic;

namespace CrosshairEditor
{
    /// Turns a custom crosshair into pixels. The preview and the game overlay both use this.
    ///
    /// Every pixel is either fully on or off, so it is all one solid color. With soft edges, slanted lines and
    /// circles are smoothed: their pixels get the share that the crosshair really covers.
    /// Sizes are in game pixels, measured from the anchor. Pixel i covers i to i + 1, and pixel 0 is the
    /// one right of and below the exact middle of the screen, which is the one CS itself draws on.
    public static class XRaster
    {
        const int Grid = 20;    // 20 x 20 points per pixel: exact for sizes in steps of 0.1

        struct Bar { public double X, Y, HW, HH; }

        class Shape
        {
            public readonly List<Bar> Bars = new List<Bar>();
            public double RingIn, RingOut = -1, Disc = -1;

            /// Zero on the edge, negative inside, and never changes faster than the distance moved.
            public double Depth(double x, double y)
            {
                double d = double.MaxValue;
                for (int i = 0; i < Bars.Count; i++)
                {
                    Bar b = Bars[i];
                    d = Math.Min(d, Math.Max(Math.Abs(x - b.X) - b.HW, Math.Abs(y - b.Y) - b.HH));
                }
                if (RingOut > 0 || Disc > 0)
                {
                    double r = Math.Sqrt(x * x + y * y);
                    if (RingOut > 0) d = Math.Min(d, Math.Max(RingIn - r, r - RingOut));
                    if (Disc > 0) d = Math.Min(d, r - Disc);
                }
                return d;
            }
        }

        static Shape Build(Xhair x)
        {
            var s = new Shape();
            double t = x.Thick / 2;
            if ((x.Type < 2 || x.Type == 4) && x.Len > 0)
            {
                double mid = t + x.Gap + x.Len / 2, half = x.Len / 2;
                s.Bars.Add(new Bar { X = mid, HW = half, HH = t });
                s.Bars.Add(new Bar { X = -mid, HW = half, HH = t });
                s.Bars.Add(new Bar { Y = mid, HW = t, HH = half });
                if (x.Type != 1) s.Bars.Add(new Bar { Y = -mid, HW = t, HH = half });
                if (x.Gap == 0) s.Bars.Add(new Bar { HW = t, HH = t });     // no gap: close it up into a solid plus
            }
            else if (x.Type == 2) { s.RingIn = x.Gap; s.RingOut = x.Gap + x.Thick; }
            if (x.Dot > 0)
            {
                if (x.Round) s.Disc = x.Dot / 2;
                else s.Bars.Add(new Bar { HW = x.Dot / 2, HH = x.Dot / 2 });
            }
            return s;
        }

        /// Where the crosshair is centred. The exact middle is the line between two pixels. A line that is an odd
        /// number of pixels thick can't sit there and stay sharp, so unless asked it goes on CS's own middle pixel.
        static double Anchor(Xhair x)
        {
            return AnchorOf(x, x.Type == 3 || x.Type == 2 || x.Len == 0 ? x.Dot : x.Thick);
        }
        static double AnchorOf(Xhair x, double size)
        {
            if (x.Exact) return 0;
            return (int)Math.Floor(size + 0.5) % 2 != 0 ? 0.5 : 0;
        }

        static double Round(double v) { return Math.Floor(v + 0.5); }
        static double AtLeast1(double v) { return v > 0 ? Math.Max(1, Round(v)) : 0; }

        /// The nearest crosshair that whole pixels can draw evenly around its middle.
        static Xhair Solid(Xhair x)
        {
            Xhair t = x.Clone();
            t.Len = AtLeast1(x.Len); t.Gap = Round(x.Gap); t.Thick = AtLeast1(x.Thick); t.Outline = Round(x.Outline); t.Dot = AtLeast1(x.Dot); t.Px = AtLeast1(x.Px);
            double grow = Math.Max(0, Round(x.Thick - x.ThickBase));
            if (x.Exact) grow += grow % 2;
            // Only an even number of pixels fits around the exact middle.
            if (x.Exact) { t.Thick += t.Thick % 2; t.Dot += t.Dot % 2; t.Px += t.Px % 2; }
            // A dot between the lines has to be odd or even like they are, or it would sit off to one side.
            double with = (t.Type < 2 || t.Type == 4) && t.Len > 0 ? t.Thick : t.Type == 4 ? t.Px : t.Dot;
            if (t.Dot > 0 && t.Dot % 2 != with % 2) t.Dot++;
            t.Base = Round(x.Base);
            t.ThickBase = t.Thick - grow;
            return t;
        }

        /// How far the crosshair reaches from the middle.
        public static double Extent(Xhair x)
        {
            if (x.Type == 4)
            {
                // A square corner sticks out further once it is turned.
                double drawn = Art.Reach(x.Draw) < 0 ? 0 : (Art.Reach(x.Draw) * x.Px + Math.Max(0, x.Gap - x.Base)) * (x.Rot == 0 ? 1 : 1.42) + 3 * Math.Max(0, x.Thick - x.ThickBase);
                return Math.Max(drawn, Math.Max(x.Len > 0 ? x.Gap + x.Len + x.Thick : 0, x.Dot * 0.75)) + x.Outline * 1.5;
            }
            double r = x.Type == 3 ? 0 : x.Type == 2 ? x.Gap + x.Thick : x.Gap + x.Len + x.Thick;
            return Math.Max(r, x.Dot * 0.75) + x.Outline * 1.5;
        }

        /// Straight (not premultiplied) ARGB, square, with pixel 0 in the middle. fx and fy move it by part of a pixel.
        public static int[] Render(Xhair x, double fx, double fy, out int half)
        {
            bool solid = !x.Soft;
            x = Solid(x); fx = fy = 0;     // sizes and place are always whole pixels
            half = (int)Math.Ceiling(Extent(x)) + 2;
            int n = half * 2 + 1;
            var px = new int[n * n];
            Shape s = Build(x);
            if (solid) { s.RingIn -= 1e-6; s.RingOut -= 1e-6; }     // a pixel right on both edges of a thin ring still counts once
            Art art = x.Type == 4 ? new Art(x.Draw, x.Px, x.Gap - x.Base, x.Thick - x.ThickBase, x.Gap == 0) : null;
            double at = Anchor(x), o = x.Outline, rad = x.Rot * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
            double ax = at + fx, ay = at + fy;
            // The drawing has its own anchor, so its squares stay sharp whatever the lines are doing.
            double ad = art == null ? 0 : at - AnchorOf(x, x.Px), au = ad * (cos + sin), av = ad * (cos - sin);
            int c0 = half;
            Action<int> line = delegate(int row)
            {
                for (int col = 0; col < n; col++)
                {
                    double X = col - c0 - ax, Y = row - c0 - ay;
                    double cx = X + 0.5, cy = Y + 0.5, cu = cx * cos + cy * sin, cv = cy * cos - cx * sin;
                    double sd = s.Depth(cu, cv), d = art == null ? sd : Math.Min(sd, !art.Any(cu + au, cv + av, o + 0.75) ? double.MaxValue : art.All(cu + au, cv + av, 0.75) ? -1 : 0);
                    if (d > o + 0.75) continue;     // no part of this pixel is close enough
                    double fill, all;               // the share covered by the color, and by color and outline together
                    if (solid)
                    {
                        fill = sd < 0 || (art != null && art.At(cu + au, cv + av)) ? 1 : 0;      // all or nothing, by the middle of the pixel
                        all = fill > 0 || (o > 0 && (sd < o || (art != null && art.Any(cu + au, cv + av, o)))) ? 1 : 0;
                    }
                    else if (d < -0.75) fill = all = 1;
                    else
                    {
                        int f = 0, e = 0;
                        for (int j = 0; j < Grid; j++)
                            for (int i = 0; i < Grid; i++)
                            {
                                double u = X + (i + 0.5) / Grid, v = Y + (j + 0.5) / Grid;
                                double ru = u * cos + v * sin, rv = v * cos - u * sin;
                                double q = s.Depth(ru, rv);
                                if (q < 0 || (art != null && art.At(ru + au, rv + av))) { f++; e++; }
                                else if (q < o || (art != null && o > 0 && art.Any(ru + au, rv + av, o))) e++;
                            }
                        fill = f / (double)(Grid * Grid); all = e / (double)(Grid * Grid);
                    }
                    if (all <= 0) continue;
                    double k = fill / all;          // the outline is black, so it only darkens
                    px[row * n + col] = (int)(all * x.Opacity / 100 * 255 + 0.5) << 24 | (int)(x.R * k + 0.5) << 16 | (int)(x.G * k + 0.5) << 8 | (int)(x.B * k + 0.5);
                }
            };
            // Big ones are worth spreading over the processor's cores.
            if (n > 60) System.Threading.Tasks.Parallel.For(0, n, line); else for (int row = 0; row < n; row++) line(row);
            return px;
        }

        /// Splits a move into whole pixels and what is left over (-0.5 to 0.5).
        public static int Whole(double move, out double rest)
        {
            int w = (int)Math.Floor(move + 0.5);
            rest = move - w;
            return w;
        }

        public static void Draw(int[] buf, int w, int h, int cx, int cy, Xhair x, double moveX, double moveY)
        {
            int half; double fx, fy;
            cx += Whole(moveX, out fx); cy += Whole(moveY, out fy);
            int[] p = Render(x, fx, fy, out half);
            int n = half * 2 + 1;
            for (int yy = 0; yy < n; yy++)
                for (int xx = 0; xx < n; xx++)
                {
                    int s = p[yy * n + xx], a = s >> 24 & 255, tx = cx - half + xx, ty = cy - half + yy;
                    if (a == 0 || tx < 0 || ty < 0 || tx >= w || ty >= h) continue;
                    int d = buf[ty * w + tx], q = 255 - a;
                    buf[ty * w + tx] = ((s >> 16 & 255) * a + (d >> 16 & 255) * q + 127) / 255 << 16
                        | ((s >> 8 & 255) * a + (d >> 8 & 255) * q + 127) / 255 << 8 | ((s & 255) * a + (d & 255) * q + 127) / 255;
                }
        }
    }
}
