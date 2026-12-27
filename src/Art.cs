using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CrosshairEditor
{
    /// A crosshair the player drew: 25 x 25 squares, saved as one short piece of text.
    public class Art
    {
        public const int N = 25, Mid = N / 2, TextLength = 106;

        public static readonly string Empty = Encode(new bool[N * N]);

        /// The squares that move and grow the same way when the gap or thickness changes.
        class Layer { public readonly int[] Sum = new int[(N + 1) * (N + 1)]; public double DX, DY, Left, Right, Up, Down; }   // Sum: how many are filled above and left of each corner

        readonly List<Layer> layers = new List<Layer>();
        readonly double size;

        /// push moves everything away from the middle by that many pixels, or towards it if negative.
        /// grow makes the strokes that much thicker, the same way the lines get thicker: gap and length stay as they are.
        public Art(string text, double size, double push, double grow, bool closed)
        {
            this.size = size;
            bool[] on = Decode(text);
            if (push == 0 && grow <= 0) { Add(on, new Layer()); return; }
            // With no gap left, a thicker cross is solid in the middle. Without this it would get a hole there.
            if (closed && grow > 0 && Array.IndexOf(on, true) >= 0) on[Mid * N + Mid] = true;
            // An odd pixel goes to the left or top, as it does for the lines.
            double less = Math.Floor(grow / 2), more = grow - less;
            var parts = new Dictionary<int, bool[]>();
            for (int i = 0; i < on.Length; i++)
            {
                if (!on[i]) continue;
                int cx = i % N, cy = i / N, dx, dy; Way(cx - Mid, cy - Mid, out dx, out dy);
                if (!Stays(cx - Mid, cy - Mid, push / size)) continue;
                bool across = (cx > 0 && on[i - 1]) || (cx < N - 1 && on[i + 1]), along = (cy > 0 && on[i - N]) || (cy < N - 1 && on[i + N]);
                // Part of a line across only gets taller, part of a line down only gets wider, anything else both.
                bool middle = cx == Mid && cy == Mid;
                int key = (dx + 1) + 3 * (dy + 1) + 9 * (middle ? 0 : across && !along ? 1 : along && !across ? 2 : 0);
                bool[] part;
                if (!parts.TryGetValue(key, out part)) parts[key] = part = new bool[N * N];
                part[i] = true;
            }
            foreach (KeyValuePair<int, bool[]> k in parts)
            {
                int dx = k.Key % 3 - 1, dy = k.Key / 3 % 3 - 1, line = k.Key / 9;
                var l = new Layer();
                Grow(dx, line != 1, push, grow, less, more, out l.DX, out l.Left, out l.Right);
                Grow(dy, line != 2, push, grow, less, more, out l.DY, out l.Up, out l.Down);
                Add(k.Value, l);
            }
        }

        static void Grow(int way, bool wider, double push, double grow, double less, double more, out double move, out double before, out double after)
        {
            // Around the middle it grows to both sides. Further out it makes room for the thicker middle and grows outwards.
            move = way > 0 ? push + less : way < 0 ? -push - more : 0;
            before = !wider ? 0 : way > 0 ? 0 : way < 0 ? grow : more;
            after = !wider ? 0 : way > 0 ? grow : way < 0 ? 0 : less;
        }

        /// Which way a square goes: along the line it is on, or diagonally if it is exactly between two.
        static void Way(int x, int y, out int dx, out int dy)
        {
            dx = Math.Abs(x) >= Math.Abs(y) ? Math.Sign(x) : 0;
            dy = Math.Abs(y) >= Math.Abs(x) ? Math.Sign(y) : 0;
        }

        /// Squares that would be pulled past the middle disappear, instead of coming out on the other side.
        static bool Stays(int x, int y, double push) { int far = Math.Max(Math.Abs(x), Math.Abs(y)); return far == 0 || far + push > -1e-9; }

        /// The drawing itself moved by whole squares, the way it looks at another gap.
        public static string Moved(string text, double push)
        {
            int by = (int)Math.Floor(push + 0.5);
            if (by == 0) return text ?? Empty;
            bool[] on = Decode(text); var res = new bool[N * N];
            for (int i = 0; i < on.Length; i++)
            {
                if (!on[i]) continue;
                int x = i % N - Mid, y = i / N - Mid, dx, dy; Way(x, y, out dx, out dy);
                if (!Stays(x, y, by)) continue;
                x += dx * by + Mid; y += dy * by + Mid;
                if (x >= 0 && y >= 0 && x < N && y < N) res[y * N + x] = true;
            }
            return Encode(res);
        }

        void Add(bool[] on, Layer l)
        {
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    l.Sum[(y + 1) * (N + 1) + x + 1] = l.Sum[y * (N + 1) + x + 1] + l.Sum[(y + 1) * (N + 1) + x] - l.Sum[y * (N + 1) + x] + (on[y * N + x] ? 1 : 0);
            layers.Add(l);
        }

        static int Count(Layer l, int x0, int y0, int x1, int y1)   // both ends included
        {
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(N - 1, x1); y1 = Math.Min(N - 1, y1);
            if (x0 > x1 || y0 > y1) return 0;
            return l.Sum[(y1 + 1) * (N + 1) + x1 + 1] - l.Sum[y0 * (N + 1) + x1 + 1] - l.Sum[(y1 + 1) * (N + 1) + x0] + l.Sum[y0 * (N + 1) + x0];
        }
        int Low(double v) { return (int)Math.Floor(v / size + 0.5) + Mid; }
        int High(double v) { return (int)Math.Ceiling(v / size + 0.5) - 1 + Mid; }

        /// Is this point on a filled square?
        public bool At(double x, double y)
        {
            foreach (Layer l in layers) { double u = x - l.DX, v = y - l.DY; if (Count(l, Low(u - l.Right), Low(v - l.Down), Low(u + l.Left), Low(v + l.Up)) > 0) return true; }
            return false;
        }

        /// Is any filled square less than r away, sideways and up or down?
        public bool Any(double x, double y, double r)
        {
            foreach (Layer l in layers)
            {
                double u = x - l.DX, v = y - l.DY;
                if (Count(l, Low(u - r - l.Right), Low(v - r - l.Down), High(u + r + l.Left), High(v + r + l.Up)) > 0) return true;
            }
            return false;
        }

        /// Is everything less than r away filled? May say no when it is, which only costs time.
        public bool All(double x, double y, double r)
        {
            foreach (Layer l in layers)
            {
                double u = x - l.DX, v = y - l.DY;
                int x0 = Low(u - r), y0 = Low(v - r), x1 = High(u + r), y1 = High(v + r);
                if (Count(l, x0, y0, x1, y1) == (x1 - x0 + 1) * (y1 - y0 + 1)) return true;
            }
            return false;
        }

        const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

        public static bool Valid(string text)
        {
            if (text == null || text.Length != TextLength) return false;
            foreach (char c in text) if (Digits.IndexOf(c) < 0) return false;
            return true;
        }

        /// Six squares per character.
        public static string Encode(bool[] on)
        {
            var c = new char[TextLength];
            for (int i = 0; i < TextLength; i++)
            {
                int v = 0;
                for (int b = 0; b < 6; b++) if (i * 6 + b < N * N && on[i * 6 + b]) v |= 1 << b;
                c[i] = Digits[v];
            }
            return new string(c);
        }

        public static bool[] Decode(string text)
        {
            var on = new bool[N * N];
            if (Valid(text))
                for (int i = 0; i < on.Length; i++) on[i] = (Digits.IndexOf(text[i / 6]) >> i % 6 & 1) != 0;
            return on;
        }

        /// Makes Gap mean what it says when there are no lines: the empty pixels between the middle and the nearest square.
        /// Nothing moves on screen, only the number changes.
        public static void Rebase(Xhair x)
        {
            if (x.Type != 4 || x.Len > 0) return;
            x.Thick = x.Px + Math.Max(0, x.Thick - x.ThickBase); x.ThickBase = x.Px;     // the same for thickness: how thick a line of single squares is
            bool[] on = Decode(x.Draw);
            int near = N;
            for (int i = 0; i < on.Length; i++)
            {
                int far = Math.Max(Math.Abs(i % N - Mid), Math.Abs(i / N - Mid));
                if (on[i] && far > 0) near = Math.Min(near, far);
            }
            if (near == N) return;      // empty, or just the middle square
            double room = (near - 1) * x.Px;
            x.Gap = Math.Max(0, Math.Min(100, x.Gap + room - x.Base));
            x.Base = room;
        }

        /// How far the drawing reaches from the middle, in squares.
        public static double Reach(string text)
        {
            bool[] on = Decode(text);
            int r = -1;
            for (int i = 0; i < on.Length; i++) if (on[i]) r = Math.Max(r, Math.Max(Math.Abs(i % N - Mid), Math.Abs(i / N - Mid)));
            return r + 0.5;
        }

        /// The same look as one of the other shapes, as a drawing to carry on from.
        public static string From(Xhair x)
        {
            Xhair t = x.Clone();
            if (t.Type == 4) t.Type = 0;
            t.Soft = false; t.Outline = 0; t.Rot = 0; t.Opacity = 100; t.Exact = false;
            int half; int[] px = XRaster.Render(t, 0, 0, out half);
            var on = new bool[N * N];
            bool any = false;
            for (int y = -Mid; y <= Mid; y++)
                for (int i = -Mid; i <= Mid; i++)
                    if (Math.Abs(i) <= half && Math.Abs(y) <= half && (px[(y + half) * (half * 2 + 1) + i + half] >> 24 & 255) >= 128)
                        any = on[(y + Mid) * N + i + Mid] = true;
            if (!any) on[Mid * N + Mid] = true;
            return Encode(on);
        }
    }

    /// The drawing board in the Custom shape.
    public partial class Editor
    {
        const int Cell = 10;
        int mirror = 2;             // 0 off, 1 left and right, 2 every side
        bool drawing, inking;
        int atX, atY;

        Xhair lastArt, lastPlain;   // Custom and the other shapes each remember their own sizes

        static void TakeSizes(Xhair to, Xhair from)
        {
            to.Len = from.Len; to.Gap = from.Gap; to.Thick = from.Thick; to.Dot = from.Dot; to.Round = from.Round;
            to.Draw = from.Draw; to.Px = from.Px; to.Base = from.Base; to.ThickBase = from.ThickBase;
        }

        /// What this crosshair turns into when another shape is picked.
        Xhair ToShape(Xhair x, int type)
        {
            Xhair t = x.Clone();
            if (type == 4 && x.Type != 4)
            {
                if (lastArt != null) TakeSizes(t, lastArt);
                else
                {
                    // A cross carries on as it is, lines and all. A circle or T-shape becomes squares.
                    t.Px = 1; t.Base = t.Gap; t.ThickBase = t.Thick; t.Draw = Art.Empty;
                    if (x.Type == 1 || x.Type == 2) { Xhair lines = x.Clone(); lines.Dot = 0; t.Draw = Art.From(lines); }
                    if (x.Type != 0) t.Len = 0;
                    t.Type = 4; Art.Rebase(t);
                }
            }
            if (type != 4 && x.Type == 4)
            {
                if (lastPlain != null) TakeSizes(t, lastPlain);
                else if (t.Len == 0) { t.Len = 6; t.Gap = 4; }
                t.Draw = null; t.Px = 1; t.Base = 0;
            }
            t.Type = type;
            if (type == 3 && t.Dot == 0) t.Dot = Math.Max(2, t.Thick);  // a dot of size 0 is nothing at all
            return t;
        }

        void SetCustom(Xhair x)
        {
            if (custom.Type == 4 && x.Type != 4) lastArt = custom.Clone();
            if (custom.Type != 4 && x.Type == 4) lastPlain = custom.Clone();
            custom = x;
        }

        void BuildBoard()
        {
            if (settings.ContainsKey("drawing"))
            {
                string[] p = settings["drawing"].Split(' ');
                double px;
                if (p.Length == 2 && Art.Valid(p[0]) && Xhair.Number(p[1], out px))     // how 3.2 and 3.3 kept it
                    lastArt = new Xhair { Custom = true, Type = 4, Len = 0, Dot = 0, Gap = 4, Base = 4, Thick = 1, ThickBase = 1, Draw = p[0], Px = Xhair.Whole(px, 1, 20) };
                else lastArt = Xhair.Load(settings["drawing"]);
                if (lastArt != null && lastArt.Type != 4) lastArt = null;
                if (lastArt != null) Art.Rebase(lastArt);
            }
            if (settings.ContainsKey("plain")) lastPlain = Xhair.Load(settings["plain"]);
            if (lastPlain != null && (!lastPlain.Custom || lastPlain.Type == 4)) lastPlain = null;
            string[] names = { "Off", "Sides", "All" };
            for (int i = 0; i < 3; i++) AddSeg("SegMirror", "mirror", names[i], i, new Thickness(4, 5, 4, 5), delegate(int v) { mirror = v; });
            Check("SegMirror", mirror);
            Get<Button>("BtnClear").Click += delegate { Commit(); custom.Draw = Art.Empty; custom.Len = custom.Dot = 0; Changed(); Commit(); };

            Image im = Get<Image>("BoardImg");
            im.MouseDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (drawing || (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Right)) return;
                Commit();
                inking = e.ChangedButton == MouseButton.Left;
                im.CaptureMouse(); drawing = true;
                Spot(e.GetPosition(im), out atX, out atY);
                Stroke(atX, atY, inking);
            };
            im.MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (!drawing) return;
                int x, y; Spot(e.GetPosition(im), out x, out y);
                if (x != atX || y != atY) Stroke(x, y, inking);
            };
            im.MouseUp += delegate { im.ReleaseMouseCapture(); };
            im.LostMouseCapture += delegate { if (!drawing) return; drawing = false; Commit(); };
        }

        static void Spot(Point p, out int x, out int y) { x = (int)Math.Floor(p.X / Cell); y = (int)Math.Floor(p.Y / Cell); }

        /// Draws or erases in a straight line from the last square to this one, so quick moves leave no holes.
        public void Stroke(int x, int y, bool ink)
        {
            // The board shows it at the current gap, so draw on what is showing.
            string was = Art.Moved(custom.Draw, (custom.Gap - custom.Base) / custom.Px);
            bool[] on = Art.Decode(was);
            int steps = Math.Max(1, Math.Max(Math.Abs(x - atX), Math.Abs(y - atY)));
            for (int i = 0; i <= steps; i++)
            {
                int px = (int)Math.Round(atX + (x - atX) * (double)i / steps) - Art.Mid, py = (int)Math.Round(atY + (y - atY) * (double)i / steps) - Art.Mid;
                Dab(on, px, py, ink);
                if (mirror > 0) Dab(on, -px, py, ink);
                if (mirror < 2) continue;
                Dab(on, px, -py, ink); Dab(on, -px, -py, ink);
                Dab(on, py, px, ink); Dab(on, -py, px, ink); Dab(on, py, -px, ink); Dab(on, -py, -px, ink);
            }
            atX = x; atY = y;
            string now = Art.Encode(on);
            if (now == was) return;
            custom.Draw = now; custom.Base = custom.Gap;
            Art.Rebase(custom);
            Changed();
        }

        static void Dab(bool[] on, int x, int y, bool ink)
        {
            if (Math.Abs(x) <= Art.Mid && Math.Abs(y) <= Art.Mid) on[(y + Art.Mid) * Art.N + x + Art.Mid] = ink;
        }

        void ShowBoard()
        {
            bool show = customMode && custom.Type == 4;
            Get<UIElement>("Board").Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            const int n = Art.N * Cell + 1;
            bool[] on = Art.Decode(Art.Moved(custom.Draw, (custom.Gap - custom.Base) / custom.Px)), lines = new bool[Art.N * Art.N];
            if (custom.Len > 0 || custom.Dot > 0)
            {
                // The lines and dot from the sliders, in squares
                Xhair t = custom.Clone(); double k = 1 / custom.Px;
                t.Len *= k; t.Gap *= k; t.Dot *= k; t.Thick *= k;
                lines = Art.Decode(Art.From(t));
            }
            int ink = custom.R << 16 | custom.G << 8 | custom.B;
            int faint = (custom.R + 0x2F) / 2 << 16 | (custom.G + 0x35) / 2 << 8 | (custom.B + 0x2A) / 2;
            var px = new int[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int cx = x / Cell, cy = y / Cell;
                    bool line = x % Cell == 0 || y % Cell == 0, mid = cx == Art.Mid || cy == Art.Mid;
                    px[y * n + x] = line ? 0x3E4637 : on[cy * Art.N + cx] ? ink : lines[cy * Art.N + cx] ? faint : mid ? 0x3A4234 : 0x2F352A;
                }
            Get<Image>("BoardImg").Source = Bits(px, n);
        }
    }
}
