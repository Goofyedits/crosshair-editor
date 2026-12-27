using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;

[assembly: AssemblyTitle("Crosshair Editor")]
[assembly: AssemblyProduct("Crosshair Editor")]
[assembly: AssemblyDescription("Custom crosshairs for Counter-Strike 1.6")]
[assembly: AssemblyVersion("3.6.0.0")]

namespace CrosshairEditor
{
    public partial class Editor
    {
        const int ThumbBg = 0x4A5140;
        static readonly string[] TypeNames = { "Cross", "T-shape", "Circle", "Dot", "Custom" };
        static readonly string[] FreeKeys = { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
            "KP_INS", "KP_END", "KP_DOWNARROW", "KP_PGDN", "KP_LEFTARROW", "KP_5", "KP_RIGHTARROW", "KP_HOME", "KP_UPARROW", "KP_PGUP" };
        static readonly string[] NumpadOrder = { "KP_INS", "KP_END", "KP_DOWNARROW", "KP_PGDN", "KP_LEFTARROW", "KP_5", "KP_RIGHTARROW", "KP_HOME", "KP_UPARROW", "KP_PGUP" };

        public readonly Window Win;
        public Game TheGame;
        public readonly List<Xhair> SavedList = new List<Xhair>();
        readonly string dataDir;
        readonly Dictionary<string, string> settings = new Dictionary<string, string>();

        bool loading = true;
        double hue = 120, sat, val;
        int screenW, screenH, zoom = 1, stance, weapon;
        Scene scene;
        double yaw, pitch;
        WriteableBitmap bmp;
        int[] back, frame;
        float dist = 4;
        bool ticking, firing;
        double nextShot, lastTick;
        readonly Stopwatch clock = Stopwatch.StartNew();
        Point dragFrom;
        readonly Image[] typeImgs = new Image[5];
        List<string> installs;

        T Get<T>(string name) where T : class { return (T)Win.FindName(name); }

        public Editor(string dataDir, string gameRoot)
        {
            this.dataDir = dataDir;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
                Win = (Window)XamlReader.Load(s);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
            {
                BitmapDecoder dec = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Win.Icon = dec.Frames[0];
                foreach (BitmapFrame f in dec.Frames) if (f.PixelWidth == 16) Get<Image>("Logo").Source = f;
            }

            Version ver = Assembly.GetExecutingAssembly().GetName().Version;
            Get<TextBlock>("Ver").Text = ver.Major + "." + ver.Minor;

            LoadSettings();
            installs = gameRoot != null ? new List<string> { gameRoot } : Game.FindAll();
            string root = gameRoot;
            if (root == null && settings.ContainsKey("game") && Game.LooksRight(settings["game"])) root = settings["game"];
            if (root == null && installs.Count > 0) root = installs[0];
            if (root != null) TheGame = new Game(root);
            Game.ReadResolution(out screenW, out screenH);

            BuildControls();
            LoadFromGame();
            loading = false;
            last = Cur.Save();
            SetColorFromCur();
            RefreshAll();
            LoadScene(0);
            Win.Height = Math.Min(Win.Height, SystemParameters.WorkArea.Height);
            if (settings.ContainsKey("on") && settings["on"] == "1") TurnOn();
        }

        // ---------- setup ----------

        void BuildControls()
        {
            Get<Button>("BtnClose").Click += delegate { Win.Close(); };
            Get<Button>("BtnMin").Click += delegate { Win.WindowState = WindowState.Minimized; };
            Get<Button>("BtnMax").Click += delegate { Win.WindowState = Win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            Border f = Get<Border>("Frame");
            // A maximized borderless window hangs over the screen edge by the resize border.
            Win.StateChanged += delegate { f.Padding = new Thickness(Win.WindowState == WindowState.Maximized ? 7 : 0); };

            for (int i = 0; i < 5; i++)
            {
                typeImgs[i] = PixelImage(null, 29, 2);
                var sp = new StackPanel();
                sp.Children.Add(typeImgs[i]);
                sp.Children.Add(new TextBlock { Text = TypeNames[i], HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
                AddSeg("SegType", "type", sp, i, new Thickness(1, 5, 1, 4), delegate(int v)
                {
                    if (customMode) SetCustom(ToShape(custom, v)); else own.Type = v;
                    Changed();
                });
            }
            int[] sizes = { 0, 4, 1, 2, 3 };
            string[] labels = { "Auto", "XS", "S", "M", "L" };
            for (int i = 0; i < 5; i++)
                AddSeg("SegSize", "size", labels[i], sizes[i], new Thickness(4, 5, 4, 5), delegate(int v) { Cur.Size = v; Changed(); });

            string[] st = { "Standing", "Running", "Crouching", "Jumping" };
            for (int i = 0; i < 4; i++) AddSeg("SegStance", "stance", st[i], i, new Thickness(8, 5, 8, 5), delegate(int v) { stance = v; Kick(); });
            foreach (int z in new[] { 1, 2, 3, 6 }) AddSeg("SegZoom", "zoom", z + "x", z, new Thickness(8, 5, 8, 5), delegate(int v) { zoom = v; settings["zoom"] = v.ToString(); SaveSettings(); ResizeView(); });
            int zz; if (settings.ContainsKey("zoom") && int.TryParse(settings["zoom"], out zz) && (zz == 1 || zz == 2 || zz == 3 || zz == 6)) zoom = zz;
            Check("SegStance", 0); Check("SegZoom", zoom);

            ComboBox w = Get<ComboBox>("CbWeapon");
            foreach (Weapon wp in Weapon.All) w.Items.Add(wp.Name);
            w.SelectedIndex = 0;
            w.SelectionChanged += delegate { weapon = w.SelectedIndex; dist = 0; Kick(); };

            ComboBox sc = Get<ComboBox>("CbScene");
            foreach (string n in Scene.Names) sc.Items.Add(n);
            sc.SelectedIndex = 0;
            sc.SelectionChanged += delegate { LoadScene(sc.SelectedIndex); };

            ComboBox rs = Get<ComboBox>("CbRes");
            rs.SelectionChanged += delegate
            {
                if (loading || rs.SelectedItem == null) return;
                int[] r = (int[])((ComboBoxItem)rs.SelectedItem).Tag;
                if (customMode) { winW = r[0]; winH = r[1]; settings["window"] = winW + "x" + winH; SaveSettings(); }
                else { screenW = r[0]; screenH = r[1]; }
                RenderScene();
            };

            CheckBox add = Get<CheckBox>("CkAdd"), dyn = Get<CheckBox>("CkDyn");
            add.Click += delegate { Cur.Additive = add.IsChecked == true; Changed(); };
            dyn.Click += delegate { Cur.Dynamic = dyn.IsChecked == true; Changed(); };

            BuildColor();
            BuildCustom();

            Get<Button>("BtnSave").Click += delegate { SaveCurrent(); };
            Get<Button>("BtnApply").Click += delegate { Apply(); };
            Get<Button>("BtnFolder").Click += delegate { PickFolder(); };
            Get<Button>("BtnPlay").Click += delegate { Play(); };
            ComboBox gm = Get<ComboBox>("CbGame");
            gm.SelectionChanged += delegate { if (!loading && gm.SelectedItem != null) SwitchGame((string)((ComboBoxItem)gm.SelectedItem).Tag); };
            ScrollViewer sv = Get<ScrollViewer>("SavedScroll");
            sv.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta); e.Handled = true; };

            foreach (string name in new[] { "CbReload", "CbCycle" })
            {
                ComboBox cb = Get<ComboBox>(name);
                string key = name;
                cb.SelectionChanged += delegate
                {
                    if (loading || cb.SelectedItem == null) return;
                    settings[key] = (string)((ComboBoxItem)cb.SelectedItem).Tag ?? "none";
                    SaveSettings();
                    SetOverlayKeys();
                };
            }

            Grid view = Get<Grid>("View");
            view.SizeChanged += delegate { ResizeView(); };
            view.MouseLeftButtonDown += delegate { view.CaptureMouse(); firing = true; nextShot = 0; Kick(); };
            view.MouseLeftButtonUp += delegate { firing = false; if (Mouse.RightButton != MouseButtonState.Pressed) view.ReleaseMouseCapture(); };
            view.MouseRightButtonDown += delegate(object o, MouseButtonEventArgs e) { view.CaptureMouse(); dragFrom = e.GetPosition(view); };
            view.MouseRightButtonUp += delegate { if (!firing) view.ReleaseMouseCapture(); };
            view.LostMouseCapture += delegate { firing = false; };
            view.MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (e.RightButton != MouseButtonState.Pressed || !view.IsMouseCaptured) return;
                Point p = e.GetPosition(view);
                double k = 2.0 / ViewW / zoom;
                yaw += (p.X - dragFrom.X) * k;
                pitch = Math.Max(-1.2, Math.Min(1.2, pitch + (p.Y - dragFrom.Y) * k));
                dragFrom = p;
                RenderScene();
            };
        }

        /// The size for this mode: the window on screen for your own crosshair, the game's resolution for CS's own.
        void ShowRes()
        {
            ComboBox rs = Get<ComboBox>("CbRes");
            int w = customMode ? winW : screenW, h = customMode ? winH : screenH;
            var now = rs.SelectedItem as ComboBoxItem;
            if (now != null && ((int[])now.Tag)[0] == w && ((int[])now.Tag)[1] == h) return;
            bool was = loading; loading = true;
            rs.Items.Clear();
            var res = new List<int[]> { new[] { w, h } };
            foreach (int[] r in new[] { new[] { 640, 480 }, new[] { 800, 600 }, new[] { 1024, 768 }, new[] { 1280, 960 }, new[] { 1280, 720 }, new[] { 1366, 768 }, new[] { 1920, 1080 }, new[] { 2560, 1440 } })
                if (r[0] != w || r[1] != h) res.Add(r);
            foreach (int[] r in res) rs.Items.Add(new ComboBoxItem { Content = r[0] + " x " + r[1], Tag = r });
            rs.SelectedIndex = 0;
            loading = was;
            Get<TextBlock>("ResLabel").Text = customMode ? "Size on your screen" : "Game resolution";
            if (!was) RenderScene();
        }

        void AddSeg(string panel, string group, object content, int value, Thickness pad, Action<int> pick)
        {
            var rb = new RadioButton { Style = (Style)Win.FindResource("Seg"), GroupName = group, Content = content, Tag = value, Padding = pad };
            if (panel == "SegType") System.Windows.Automation.AutomationProperties.SetName(rb, TypeNames[value]);
            rb.Checked += delegate { if (!loading) pick(value); };
            Get<Panel>(panel).Children.Add(rb);
        }

        void Check(string panel, int value)
        {
            bool was = loading; loading = true;
            foreach (RadioButton rb in Get<Panel>(panel).Children) rb.IsChecked = (int)rb.Tag == value;
            loading = was;
        }

        static Image PixelImage(int[] px, int size, int scale)
        {
            var im = new Image { Width = size * scale, Height = size * scale, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.NearestNeighbor);
            if (px != null) im.Source = Bits(px, size);
            return im;
        }

        static BitmapSource Bits(int[] px, int size)
        {
            return BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgr32, null, px, size * 4);
        }

        /// Reads what the game has now and fits the controls to that game.
        void LoadFromGame()
        {
            bool next = TheGame == null || TheGame.IsNextClient;
            Xhair now = null;
            var binds = new Dictionary<string, string>();
            if (TheGame != null)
            {
                try { now = TheGame.ReadCurrent(); binds = TheGame.ReadBinds(); }
                catch (Exception e) { if (!IsFileError(e)) throw; }
            }
            if (now != null) own = now;
            if (!next) { own.Type = 0; if (own.Size == 4) own.Size = 1; }

            LoadSaved(now, next);
            FillKeys("CbReload", "F8", binds);
            FillKeys("CbCycle", "F4", binds);

            ShowInstalls();
            Get<Button>("BtnApply").IsEnabled = Get<Button>("BtnPlay").IsEnabled = TheGame != null;
            SayWhere();
        }

        void FillKeys(string name, string def, Dictionary<string, string> binds)
        {
            ComboBox cb = Get<ComboBox>(name);
            bool was = loading; loading = true;
            cb.Items.Clear();
            string want = settings.ContainsKey(name) ? settings[name] : def;
            cb.Items.Add(new ComboBoxItem { Content = "None", Tag = null });
            cb.SelectedIndex = 0;
            foreach (string k in FreeKeys)
            {
                string label = KeyLabel(k);
                if (binds.ContainsKey(k)) label += "  (now: " + binds[k] + ")";
                var it = new ComboBoxItem { Content = label, Tag = k };
                cb.Items.Add(it);
                // Never take a key that already does something unless the player picked it.
                if (k == want && (settings.ContainsKey(name) || !binds.ContainsKey(k))) cb.SelectedItem = it;
            }
            loading = was;
        }

        static string KeyLabel(string k)
        {
            if (!k.StartsWith("KP_")) return k;
            return "Numpad " + Array.IndexOf(NumpadOrder, k);
        }

        string KeyOf(string name)
        {
            var it = Get<ComboBox>(name).SelectedItem as ComboBoxItem;
            return it == null ? null : (string)it.Tag;
        }

        // ---------- color ----------

        void BuildColor()
        {
            Grid sv = Get<Grid>("SV"), hu = Get<Grid>("Hue");
            Action<MouseEventArgs> svMove = delegate(MouseEventArgs e)
            {
                Point p = e.GetPosition(sv);
                sat = Math.Max(0, Math.Min(1, p.X / sv.ActualWidth));
                val = 1 - Math.Max(0, Math.Min(1, p.Y / sv.ActualHeight));
                FromHsv();
            };
            Action<MouseEventArgs> hueMove = delegate(MouseEventArgs e)
            {
                hue = 359.99 * Math.Max(0, Math.Min(1, e.GetPosition(hu).Y / hu.ActualHeight));
                FromHsv();
            };
            sv.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { sv.CaptureMouse(); svMove(e); };
            sv.MouseMove += delegate(object o, MouseEventArgs e) { if (sv.IsMouseCaptured) svMove(e); };
            sv.MouseLeftButtonUp += delegate { sv.ReleaseMouseCapture(); };
            hu.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { hu.CaptureMouse(); hueMove(e); };
            hu.MouseMove += delegate(object o, MouseEventArgs e) { if (hu.IsMouseCaptured) hueMove(e); };
            hu.MouseLeftButtonUp += delegate { hu.ReleaseMouseCapture(); };
            sv.SizeChanged += delegate { PlaceThumbs(); };
            hu.SizeChanged += delegate { PlaceThumbs(); };

            foreach (string n in new[] { "TxR", "TxG", "TxB" })
            {
                TextBox tb = Get<TextBox>(n);
                string which = n;
                tb.TextChanged += delegate
                {
                    int v;
                    if (loading || !int.TryParse(tb.Text, NumberStyles.None, CultureInfo.InvariantCulture, out v) || v > 255) return;
                    if (which == "TxR") Cur.R = (byte)v; else if (which == "TxG") Cur.G = (byte)v; else Cur.B = (byte)v;
                    SetColorFromCur(tb); Changed();
                };
                tb.LostKeyboardFocus += delegate { SetColorFromCur(); };
            }
            TextBox hex = Get<TextBox>("TxHex");
            hex.TextChanged += delegate
            {
                if (loading) return;
                Match m = Regex.Match(hex.Text.Trim(), "^#?([0-9a-fA-F]{6})$");
                if (!m.Success) return;
                int v = int.Parse(m.Groups[1].Value, NumberStyles.HexNumber);
                Cur.R = (byte)(v >> 16); Cur.G = (byte)(v >> 8); Cur.B = (byte)v;
                SetColorFromCur(hex); Changed();
            };
            hex.LostKeyboardFocus += delegate { SetColorFromCur(); };

            int[] sw = { 0x32FA32, 0x00FFFF, 0xFF00FF, 0xFF6FB5, 0xFFFF00, 0xFF8000, 0xFF2020, 0xFFFFFF, 0x000000 };
            string[] names = { "CS green", "Cyan", "Magenta", "Pink", "Yellow", "Orange", "Red", "White", "Black" };
            for (int i = 0; i < sw.Length; i++)
            {
                int c = sw[i];
                var b = new Button
                {
                    Height = 22, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(0), ToolTip = names[i],
                    Content = new Rectangle { Width = 24, Height = 18, Fill = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)) }
                };
                System.Windows.Automation.AutomationProperties.SetName(b, names[i]);
                b.Click += delegate
                {
                    Cur.R = (byte)(c >> 16); Cur.G = (byte)(c >> 8); Cur.B = (byte)c;
                    // Glow adds light, so a glowing black crosshair would be invisible.
                    if (c == 0) own.Additive = false;
                    SetColorFromCur(); Changed();
                };
                Get<Panel>("Swatches").Children.Add(b);
            }
        }

        static Color Hsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

        void FromHsv()
        {
            Color c = Hsv(hue, sat, val);
            Cur.R = c.R; Cur.G = c.G; Cur.B = c.B;
            ShowColor(null);
            Changed();
        }

        void SetColorFromCur() { SetColorFromCur(null); }
        void SetColorFromCur(TextBox typing)
        {
            double r = Cur.R / 255.0, g = Cur.G / 255.0, b = Cur.B / 255.0;
            double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
            val = mx; sat = mx == 0 ? 0 : d / mx;
            if (d > 0) // grey has no hue, so keep the slider where it was
            {
                hue = mx == r ? 60 * ((g - b) / d) : mx == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
                if (hue < 0) hue += 360;
            }
            ShowColor(typing);
        }

        void ShowColor(TextBox typing)
        {
            bool was = loading; loading = true;
            Get<Rectangle>("SVHue").Fill = new SolidColorBrush(Hsv(hue, 1, 1));
            var t = new Dictionary<string, string> { { "TxR", Cur.R.ToString() }, { "TxG", Cur.G.ToString() }, { "TxB", Cur.B.ToString() },
                { "TxHex", string.Format("#{0:X2}{1:X2}{2:X2}", Cur.R, Cur.G, Cur.B) } };
            foreach (KeyValuePair<string, string> k in t) { TextBox tb = Get<TextBox>(k.Key); if (tb != typing) tb.Text = k.Value; }
            loading = was;
            PlaceThumbs();
        }

        void PlaceThumbs()
        {
            Grid sv = Get<Grid>("SV"), hu = Get<Grid>("Hue");
            Canvas.SetLeft(Get<Grid>("SVThumb"), sat * sv.ActualWidth - 6.5);
            Canvas.SetTop(Get<Grid>("SVThumb"), (1 - val) * sv.ActualHeight - 6.5);
            Canvas.SetTop(Get<Border>("HueThumb"), hue / 360 * hu.ActualHeight - 3);
        }

        // ---------- state ----------

        void Changed()
        {
            if (customMode)
            {
                if (overlay != null) overlay.Set(custom);
                SayWhere();
            }
            else Say("Not in your game yet.", false);
            saveSoon.Stop(); saveSoon.Start();
            RefreshAll();
        }

        public void RefreshAll()
        {
            ShowMode();
            Check("SegType", Cur.Type); Check("SegSize", own.Size);
            Get<CheckBox>("CkAdd").IsChecked = own.Additive;
            Get<CheckBox>("CkDyn").IsChecked = own.Dynamic;
            for (int i = 0; i < (customMode ? 5 : 4); i++)
            {
                Xhair t = customMode ? ToShape(custom, i) : own.Clone();
                t.Type = i;
                typeImgs[i].Source = ThumbOf(t);
            }
            ShowSaved();
            Kick();
        }

        /// Small crosshairs at double size, big ones at real size so they still fit.
        static readonly Dictionary<string, BitmapSource> thumbs = new Dictionary<string, BitmapSource>();
        static BitmapSource ThumbOf(Xhair x)
        {
            string key = x.Save();
            BitmapSource b;
            if (thumbs.TryGetValue(key, out b)) return b;
            if (thumbs.Count > 500) thumbs.Clear();
            int n = x.Custom && XRaster.Extent(x) > 14 ? 58 : 29;
            return thumbs[key] = Bits(XDraw.Thumb(x, n, ThumbBg), n);
        }

        public void Use(Xhair x)
        {
            customMode = x.Custom;
            if (!x.Custom) own = x.Clone();
            else SetCustom(x.Clone());
            if (TheGame != null && !TheGame.IsNextClient) { own.Type = 0; if (own.Size == 4) own.Size = 1; }
            SetColorFromCur(); Changed();
        }

        void Say(string text, bool bad)
        {
            TextBlock s = Get<TextBlock>("Status");
            s.Text = text;
            s.Foreground = bad ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x90)) : (Brush)Win.FindResource("Text");
        }

        public string StatusText { get { return Get<TextBlock>("Status").Text; } }

        // ---------- saved crosshairs ----------

        string SavedFile { get { return Path.Combine(dataDir, "saved-crosshairs.txt"); } }

        void LoadSaved(Xhair now, bool next)
        {
            SavedList.Clear();
            if (File.Exists(SavedFile))
            {
                foreach (string l in File.ReadAllLines(SavedFile)) { Xhair x = Xhair.Load(l); if (x != null) SavedList.Add(x); }
                if (settings.ContainsKey("seeded")) return;
            }
            foreach (string l in new[] { "C 0 50 250 50 6 4 2 1 0 100", "C 0 0 255 255 4 2 1 1 0 100", "C 0 255 255 255 3 0 2 1 0 100", "C 3 255 0 255 0 0 2 1 4 100",
                "C 1 255 255 0 8 5 2 1 2 100", "C 2 0 255 128 0 8 2 1 3 100", "C 0 255 32 32 12 8 1 0 1 100", "C 0 255 255 255 6 4 1.5 0.8 0 100 45", "C 3 50 250 50 0 0 2 1 4.5 100 0 1 1" })
                SavedList.Add(Xhair.Load(l));
            settings["seeded"] = "1";
            if (File.Exists(SavedFile)) { WriteSaved(); SaveSettings(); return; }
            // First run: keep the player's own crosshair first, so there is always a way back.
            if (now != null) SavedList.Add(now.Clone());
            foreach (string l in new[] { "0 4 0 255 255 0 0", "0 1 255 0 255 0 0", "0 2 255 255 255 1 1", "3 0 255 32 32 0 0", "1 1 255 255 0 0 0", "2 1 0 255 128 0 1" })
            {
                Xhair x = Xhair.Load(l);
                if (!next && (x.Type != 0 || x.Size == 4)) continue;
                if (now == null || !x.Same(now)) SavedList.Add(x);
            }
        }

        void WriteSaved()
        {
            try { File.WriteAllLines(SavedFile, SavedList.ConvertAll(delegate(Xhair x) { return x.Save(); }).ToArray()); }
            catch (Exception e) { if (!IsFileError(e)) throw; Say("Couldn't save your list: " + e.Message, true); }
        }

        public void SaveCurrent()
        {
            if (SavedList.Exists(delegate(Xhair x) { return x.Same(Cur); })) { Say("You already saved this one.", false); return; }
            SavedList.Add(Cur.Clone());
            Say("Saved. Click it any time to get it back.", false);
            WriteSaved(); SaveSettings(); ShowSaved();
            Get<ScrollViewer>("SavedScroll").ScrollToRightEnd();
        }

        void ShowSaved()
        {
            Panel p = Get<Panel>("Saved");
            p.Children.Clear();
            for (int i = 0; i < SavedList.Count; i++)
            {
                Xhair x = SavedList[i];
                if (x.Custom != customMode) continue;
                var pic = PixelImage(null, 29, 2);
                pic.Source = ThumbOf(x);
                var g = new Grid { Margin = new Thickness(0, 0, 6, 0) };
                var b = new Button { Width = 64, Height = 64, Padding = new Thickness(0), Content = pic, Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x51, 0x40)) };
                System.Windows.Automation.AutomationProperties.SetName(b, "Saved crosshair " + (i + 1));
                b.Click += delegate { Use(x); };
                g.Children.Add(b);
                if (x.Same(Cur)) g.Children.Add(new Border { BorderBrush = (Brush)Win.FindResource("Gold"), BorderThickness = new Thickness(2), IsHitTestVisible = false });
                var del = new Button { Style = (Style)Win.FindResource("Chrome"), Width = 17, Height = 17, Tag = Geometry.Parse("M0,0 L6,6 M6,0 L0,6"), Margin = new Thickness(0, 3, 3, 0),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, ToolTip = "Delete" };
                System.Windows.Automation.AutomationProperties.SetName(del, "Delete saved crosshair " + (i + 1));
                del.Click += delegate { SavedList.Remove(x); WriteSaved(); SaveSettings(); ShowSaved(); };
                g.MouseEnter += delegate { del.Opacity = 1; };
                g.MouseLeave += delegate { del.Opacity = 0; };
                del.GotKeyboardFocus += delegate { del.Opacity = 1; };
                del.LostKeyboardFocus += delegate { del.Opacity = 0; };
                g.Children.Add(del);
                p.Children.Add(g);
            }
        }

        // ---------- game ----------

        static bool IsFileError(Exception e) { return e is IOException || e is UnauthorizedAccessException; }

        void SayKeysClash(string key) { Say("Both keys are set to " + KeyLabel(key) + ". Pick a different one for one of them.", true); }

        public void Apply()
        {
            if (TheGame == null) return;
            if (customMode) { if (overlay == null) TurnOn(); else TurnOff(); return; }
            string reload = KeyOf("CbReload"), cycle = KeyOf("CbCycle");
            if (reload != null && reload == cycle) { SayKeysClash(reload); return; }
            List<Xhair> saved = SavedList.FindAll(delegate(Xhair x) { return !x.Custom; });
            try
            {
                Game.ApplyResult r = TheGame.Apply(own, saved, reload, cycle, false);
                DropOverlay();
                settings["on"] = "0"; SaveSettings();
                WriteSaved();
                string msg;
                if (!Game.IsRunning) msg = "Done! It will be there when you start CS.";
                else if (r.KeyIsNew) msg = "Done! CS is open, so type this in its console once: exec crosshair.cfg";
                else msg = "Done! Press " + KeyLabel(reload) + " in game to load it.";
                if (cycle != null && saved.Count > 1) msg += " " + KeyLabel(cycle) + " flips through your saved ones.";
                Say(msg, false);
            }
            catch (Exception e)
            {
                if (!IsFileError(e)) throw;
                Say("Windows wouldn't let me write to the game folder: " + e.Message, true);
            }
        }

        void ShowInstalls()
        {
            ComboBox cb = Get<ComboBox>("CbGame");
            bool was = loading; loading = true;
            cb.Items.Clear();
            if (TheGame != null && !installs.Exists(delegate(string s) { return s.Equals(TheGame.Root, StringComparison.OrdinalIgnoreCase); })) installs.Add(TheGame.Root);
            foreach (string s in installs)
            {
                var it = new ComboBoxItem { Content = new Game(s).Name, Tag = s, ToolTip = s };
                cb.Items.Add(it);
                if (TheGame != null && s.Equals(TheGame.Root, StringComparison.OrdinalIgnoreCase)) cb.SelectedItem = it;
            }
            cb.IsEnabled = cb.Items.Count > 0;
            cb.ToolTip = TheGame == null ? null : TheGame.Root;
            loading = was;
        }

        void PickFolder()
        {
            string p = FolderDialog.Pick(new System.Windows.Interop.WindowInteropHelper(Win).Handle, "Find your Counter-Strike 1.6 folder",
                TheGame == null ? null : Path.GetDirectoryName(TheGame.Root));
            if (p == null) return;
            string root = Game.Resolve(p);
            if (root == null) { Say("There's no CS 1.6 in that folder. Pick the one with \"cstrike\" and \"valve\" inside.", true); return; }
            SwitchGame(root);
        }

        public void SwitchGame(string root)
        {
            if (TheGame != null && root.Equals(TheGame.Root, StringComparison.OrdinalIgnoreCase)) return;
            Commit();
            bool on = overlay != null;
            if (on) WriteGame(false);       // the old game gets its own crosshair back
            TheGame = new Game(root);
            settings["game"] = root; SaveSettings();
            loading = true; LoadFromGame(); loading = false; last = Cur.Save();
            if (on) TurnOn();
            SetColorFromCur(); RefreshAll(); LoadScene(Get<ComboBox>("CbScene").SelectedIndex);
        }

        void Play()
        {
            if (TheGame == null) return;
            if (Game.IsRunning) { Say("CS is already open.", false); return; }
            try
            {
                TheGame.Start();
                Say(customMode && overlay == null ? "Starting CS. This crosshair is still off, click \"Turn it on in CS\" to use it." : "Starting CS. Have fun!", false);
            }
            catch (System.ComponentModel.Win32Exception e) { Say("CS didn't start: " + e.Message, true); }
        }
        string SettingsFile { get { return Path.Combine(dataDir, "settings.txt"); } }
        void LoadSettings()
        {
            if (!File.Exists(SettingsFile)) return;
            foreach (string l in File.ReadAllLines(SettingsFile))
            {
                int i = l.IndexOf('=');
                if (i > 0) settings[l.Substring(0, i)] = l.Substring(i + 1);
            }
        }
        void SaveSettings()
        {
            var lines = new List<string>();
            foreach (KeyValuePair<string, string> k in settings) lines.Add(k.Key + "=" + k.Value);
            try { File.WriteAllLines(SettingsFile, lines.ToArray()); }
            catch (Exception e) { if (!IsFileError(e)) throw; Say("Couldn't save your settings: " + e.Message, true); }
        }

        // ---------- preview ----------

        public void LoadScene(int i)
        {
            scene = new Scene(i, TheGame == null ? null : TheGame.Mod);
            yaw = 0; pitch = 0;
            RenderScene();
        }

        void ResizeView()
        {
            Grid view = Get<Grid>("View");
            if (view.ActualWidth < 4 || view.ActualHeight < 4) return;
            PresentationSource src = PresentationSource.FromVisual(view);
            double dpi = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
            // Odd sizes put the middle game pixel in the middle of the view.
            int w = (int)Math.Ceiling(view.ActualWidth * dpi / zoom) | 1, h = (int)Math.Ceiling(view.ActualHeight * dpi / zoom) | 1;
            if (bmp == null || bmp.PixelWidth != w || bmp.PixelHeight != h)
            {
                bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                back = new int[w * h]; frame = new int[w * h];
                Image im = Get<Image>("ViewImg");
                im.Source = bmp;
                im.Width = w * zoom / dpi; im.Height = h * zoom / dpi;
                im.Margin = new Thickness((view.ActualWidth - im.Width) / 2, (view.ActualHeight - im.Height) / 2, (view.ActualWidth - im.Width) / 2, (view.ActualHeight - im.Height) / 2);
            }
            RenderScene();
        }

        void RenderScene()
        {
            if (bmp == null || scene == null) return;
            scene.Render(back, bmp.PixelWidth, bmp.PixelHeight, ViewW, yaw, pitch);
            Compose();
        }

        void Compose()
        {
            if (bmp == null || scene == null) return;
            int w = bmp.PixelWidth, h = bmp.PixelHeight;
            Buffer.BlockCopy(back, 0, frame, 0, back.Length * 4);
            int rest = XDraw.RestGap(Weapon.All[weapon], stance, own.Dynamic);
            if (dist < rest) dist = rest;
            if (customMode) XRaster.Draw(frame, w, h, w / 2, h / 2, custom, moveX, -moveY);    // always static
            else XDraw.Draw(frame, w, h, w / 2, h / 2, own, screenW, dist, rest);
            bmp.WritePixels(new Int32Rect(0, 0, w, h), frame, w * 4, 0);
        }

        /// Start animating. It stops by itself once the crosshair has settled.
        void Kick()
        {
            Compose();
            if (ticking) return;
            ticking = true; lastTick = clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += Tick;
        }

        void Tick(object o, EventArgs e)
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.1, now - lastTick);
            lastTick = now;
            Weapon w = Weapon.All[weapon];
            int rest = XDraw.RestGap(w, stance, own.Dynamic);
            if (firing && now >= nextShot)
            {
                dist = Math.Min(15f, dist + w.Kick);
                nextShot = w.Auto ? now + w.Interval : double.MaxValue;
            }
            else dist -= (1.3f * dist + 10f) * dt;
            if (dist <= rest)
            {
                dist = rest;
                if (!firing) { CompositionTarget.Rendering -= Tick; ticking = false; }
            }
            Compose();
        }

#if TEST
        public void TestView(int st, int wp, float d) { stance = st; weapon = wp; Check("SegStance", st); dist = d; Compose(); }
        public void TestSize(int res, int z) { zoom = z; Check("SegZoom", z); if (res >= 0) Get<ComboBox>("CbRes").SelectedIndex = res; ResizeView(); }
        public void TestFire(bool on) { firing = on; nextShot = 0; Kick(); }
        public string TestState { get { return "dist=" + dist + " ticking=" + ticking; } }
        public void TestScene(int s) { Get<ComboBox>("CbScene").SelectedIndex = s; }
#endif
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
#if TEST
            Tests.Run(args);
#else
            // Only one at a time: a second start brings the first one back up, unless this one is newer.
            string data = Handover.DataDir;
            if (!Handover.Start(data)) return;
            bool first, ignore;
            var wake = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, Handover.ShowEvent, out first);
            if (!first) { wake.Set(); return; }
            var quit = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, Handover.QuitEvent, out ignore);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Editor ed = null;
            app.DispatcherUnhandledException += delegate(object o, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                if (ed != null) ed.Cleanup();
                MessageBox.Show("Something broke: " + e.Exception.Message, "Crosshair Editor");
            };
            ed = new Editor(data, null);
            app.SessionEnding += delegate { ed.Cleanup(); };
            ed.Win.Closed += delegate { app.Shutdown(); };
            System.Threading.ThreadPool.RegisterWaitForSingleObject(wake, delegate { app.Dispatcher.BeginInvoke(new Action(ed.Show)); }, null, -1, false);
            System.Threading.ThreadPool.RegisterWaitForSingleObject(quit, delegate { app.Dispatcher.BeginInvoke(new Action(ed.Quit)); }, null, -1, false);
            app.Run(ed.Win);
            GC.KeepAlive(wake); GC.KeepAlive(quit);
#endif
        }
    }
}
