using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;

namespace CrosshairEditor
{
    /// A see-through window that sits in the middle of the game window. Clicks go straight through it.
    /// It only looks at which window is in front and where it is. It never reads or changes the game.
    public class Overlay : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RC { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        struct BMI { public int Size, W, H; public short Planes, Bits; public int Comp, Image, XP, YP, Used, Imp; public int Pad; }

        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr h, out RC r);
        [DllImport("user32")] static extern bool ClientToScreen(IntPtr h, ref PT p);
        [DllImport("user32")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int max);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pos, ref PT size, IntPtr src, ref PT from, int key, ref BLEND b, int flags);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BMI bmi, int usage, out IntPtr bits, IntPtr sec, int off);

        readonly DispatcherTimer timer;
        readonly Dictionary<int, bool> keyDown = new Dictionary<int, bool>();
        int half, lastX, lastY, sinceTop;
        Xhair cur; double moveX, moveY; int wholeX, wholeY; bool oddW, oddH;
        IntPtr checkedWnd; bool checkedIsGame; int sinceCheck;
        public bool Shown { get; private set; }
        public bool Hidden;                 // the player pressed the hide key
        public int HideVk, NextVk;          // 0 = no key
        public bool HideScoped = true;      // hide it while a sniper scope is up
        public bool Scoped { get; private set; }
        readonly ScopeEye eye = new ScopeEye();
        int lookIn, hurry;
        public Action OnHideKey, OnNextKey;
        public Action<int, int> OnSize;     // the size of the game window, whenever it is new
        int sawW, sawH;

        public Overlay()
        {
            InPixels(delegate
            {
                CreateHandle(new CreateParams
                {
                    Caption = "Crosshair Editor overlay",
                    Style = unchecked((int)0x80000000),                                         // popup
                    ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000,                          // layered, click-through, topmost, no taskbar button, never active
                    X = 0, Y = 0, Width = 1, Height = 1
                });
            });
            timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
            timer.Tick += delegate { InPixels(Step); };
            timer.Start();
        }

        /// Work in real screen pixels, whatever the Windows scaling is.
        static void InPixels(Action a)
        {
            IntPtr old = IntPtr.Zero;
            try { old = SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }
            try { a(); }
            finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
        }

        /// Shifts it away from the middle, in game pixels. Down is positive.
        public void Move(double x, double y)
        {
            if (x == moveX && y == moveY) return;
            moveX = x; moveY = y;
            if (cur != null) Set(cur);
        }

        public void Set(Xhair x)
        {
            cur = x.Clone();
            double fx, fy;
            // In a window with an odd size the exact middle is halfway through the middle pixel.
            wholeX = XRaster.Whole(moveX + (x.Exact && oddW ? 0.5 : 0), out fx);
            wholeY = XRaster.Whole(moveY + (x.Exact && oddH ? 0.5 : 0), out fy);
            int[] p = XRaster.Render(x, fx, fy, out half);
            int n = half * 2 + 1;
            for (int i = 0; i < p.Length; i++)
            {
                int a = p[i] >> 24 & 255;
                p[i] = a << 24 | ((p[i] >> 16 & 255) * a + 127) / 255 << 16 | ((p[i] >> 8 & 255) * a + 127) / 255 << 8 | ((p[i] & 255) * a + 127) / 255;
            }
            InPixels(delegate
            {
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bits;
                var bmi = new BMI { Size = 40, W = n, H = -n, Planes = 1, Bits = 32 };
                IntPtr dib = CreateDIBSection(dc, ref bmi, 0, out bits, IntPtr.Zero, 0);
                Marshal.Copy(p, 0, bits, p.Length);
                IntPtr old = SelectObject(dc, dib);
                var sz = new PT { X = n, Y = n }; var from = new PT();
                var bl = new BLEND { Alpha = 255, Format = 1 };
                UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref sz, dc, ref from, 0, ref bl, 2);
                SelectObject(dc, old); DeleteObject(dib); DeleteDC(dc);
                sinceTop = 1000;    // place it again on the next step
            });
        }

#if TEST
        public static IntPtr TestTarget;    // stands in for the game, so tests need no focus
#endif

        static bool IsGame(IntPtr h)
        {
#if TEST
            if (h == TestTarget) return true;
#endif
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    if (p.ProcessName.Equals("cstrike", StringComparison.OrdinalIgnoreCase)) return true;
                    if (!p.ProcessName.Equals("hl", StringComparison.OrdinalIgnoreCase)) return false;
                    var s = new System.Text.StringBuilder(200);
                    GetWindowText(h, s, s.Capacity);
                    return !IsOtherGame(s.ToString());
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        /// Steam runs CS as hl.exe, the same program as Half-Life and its other games. The window title tells them apart.
        public static bool IsOtherGame(string title)
        {
            foreach (string t in new[] { "Condition Zero", "Half-Life", "Opposing Force", "Blue Shift", "Day of Defeat", "Team Fortress", "Deathmatch Classic", "Ricochet" })
                if (title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        bool Pressed(int vk)
        {
            if (vk == 0) return false;
            bool now = (GetAsyncKeyState(vk) & 0x8000) != 0, was;
            keyDown.TryGetValue(vk, out was);
            keyDown[vk] = now;
            return now && !was;
        }

        void Step()
        {
#if TEST
            IntPtr fg = TestTarget;
#else
            IntPtr fg = GetForegroundWindow();
#endif
            if (fg != checkedWnd || ++sinceCheck > 60)
            {
                checkedWnd = fg; sinceCheck = 0; sinceTop = 1000;
                checkedIsGame = fg != IntPtr.Zero && IsGame(fg);
            }
            if (checkedIsGame)
            {
                if (Pressed(HideVk) && OnHideKey != null) OnHideKey();
                if (Pressed(NextVk) && OnNextKey != null) OnNextKey();
            }
            RC r = new RC();
            bool playing = checkedIsGame && !Hidden && !IsIconic(fg) && GetClientRect(fg, out r) && r.R >= 64;
            LookForScope(playing && HideScoped, fg, r);
            if (!playing || Scoped)
            {
                if (Shown) { ShowWindow(Handle, 0); Shown = false; }
                return;
            }
            if (r.R != sawW || r.B != sawH) { sawW = r.R; sawH = r.B; if (OnSize != null) OnSize(sawW, sawH); }
            if (oddW != (r.R % 2 != 0) || oddH != (r.B % 2 != 0))
            {
                oddW = r.R % 2 != 0; oddH = r.B % 2 != 0;
                if (cur != null) Set(cur);
            }
            var p = new PT { X = r.R / 2, Y = r.B / 2 };    // the same middle pixel the game uses
            ClientToScreen(fg, ref p);
            int x = p.X + wholeX - half, y = p.Y + wholeY - half;
            // Full screen games put themselves on top, so take the spot back now and then.
            if (Shown && x == lastX && y == lastY && ++sinceTop < 30) return;
            sinceTop = 0; lastX = x; lastY = y; Shown = true;
            SetWindowPos(Handle, new IntPtr(-1), x, y, 0, 0, 0x1 | 0x10 | 0x40 | 0x200);
        }

        /// Four looks a second are plenty, except right after a right click and while zoomed in.
        void LookForScope(bool on, IntPtr wnd, RC r)
        {
            if (!on) { Scoped = false; lookIn = 0; return; }
            if (Pressed(2)) { hurry = 40; lookIn = 0; }
            if (hurry > 0) hurry--;
            if (--lookIn > 0) return;
            var p = new PT();
            ClientToScreen(wnd, ref p);
            Scoped = eye.Scoped(p.X, p.Y, r.R, r.B);
            lookIn = Scoped || hurry > 0 ? 2 : 16;
        }

        public void Dispose()
        {
            timer.Stop();
            eye.Dispose();
            DestroyHandle();
        }
    }
}
