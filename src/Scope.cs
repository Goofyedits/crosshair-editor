using System;
using System.Runtime.InteropServices;

namespace CrosshairEditor
{
    /// Tells from the picture on screen whether a sniper scope is up. It never looks inside the game.
    ///
    /// A scoped AWP, Scout, G3SG1 or SG-550 shows a circle as tall as the screen, and everything outside it is solid black.
    /// So this looks at one patch left and one right of the circle, and one inside it.
    public class ScopeEye : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BMI { public int Size, W, H; public short Planes, Bits; public int Comp, Image, XP, YP, Used, Imp; public int Pad; }
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BMI bmi, int usage, out IntPtr bits, IntPtr sec, int off);
        [DllImport("gdi32")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int op);

        const int N = 16;       // each patch is shrunk to 16 x 16 points
        readonly IntPtr dc, dib, old, bits;
        readonly int[] px = new int[N * N];

        public ScopeEye()
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            var b = new BMI { Size = 40, W = N, H = -N, Planes = 1, Bits = 32 };
            dib = CreateDIBSection(dc, ref b, 0, out bits, IntPtr.Zero, 0);
            old = SelectObject(dc, dib);
        }

        /// The game's picture is w by h with its top left corner at x, y on the screen.
        public bool Scoped(int x, int y, int w, int h)
        {
            double side = (w - h) / 2.0;
            if (side < 8) return false;     // no room next to the circle to tell
            IntPtr screen = GetDC(IntPtr.Zero);
            try
            {
                // Close to the circle, so black bars from a stretched-off 4:3 picture are not mistaken for a scope.
                int from = (int)(side * 0.6), wide = Math.Max(1, (int)(side * 0.35)), top = (int)(h * 0.3), tall = (int)(h * 0.4);
                return Dark(screen, x + from, y + top, wide, tall) > 0.7
                    && Dark(screen, x + w - from - wide, y + top, wide, tall) > 0.7
                    && Dark(screen, x + w / 2 - h / 4, y + h / 4, h / 2, Math.Max(1, h / 12)) < 0.95;   // an all black screen is no scope
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
        }

        /// How much of a patch of the screen is black.
        double Dark(IntPtr screen, int x, int y, int w, int h)
        {
            if (!StretchBlt(dc, 0, 0, N, N, screen, x, y, w, h, 0xCC0020)) return 0;
            Marshal.Copy(bits, px, 0, px.Length);
            int n = 0;
            foreach (int p in px) if ((p >> 16 & 255) < 9 && (p >> 8 & 255) < 9 && (p & 255) < 9) n++;
            return n / (double)px.Length;
        }

        public void Dispose() { SelectObject(dc, old); DeleteObject(dib); DeleteDC(dc); }
    }
}