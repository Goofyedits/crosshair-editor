using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CrosshairEditor
{
    /// Custom mode: the sliders, and the crosshair drawn over the game.
    public partial class Editor
    {
        class Row
        {
            public TextBlock Label; public Slider Bar; public TextBox Box;
            public double Min, Max;
            public double Unit;     // what one step is called: 0.1 for a pixel, 1 for a degree or a percent
            public bool Curved;     // gives small sizes more room on the slider than big ones
            public Func<double> Read; public Action<double> Write;
        }

        Xhair own = new Xhair();
        Xhair custom = Xhair.Load("C 0 50 250 50 6 4 2 1 0 100");
        bool customMode = true, quitting, cleaned;
        double moveX, moveY;        // where it sits on this screen, so not part of the crosshair itself
        readonly List<Row> rows = new List<Row>();
        Overlay overlay;
        Forms.NotifyIcon tray;
        DispatcherTimer saveSoon;

        readonly List<string> undo = new List<string>(), redo = new List<string>();
        string last;

        public Xhair Cur { get { return customMode ? custom : own; } }
        public Overlay TheOverlay { get { return overlay; } }

        void BuildCustom()
        {
            if (settings.ContainsKey("custom")) { Xhair x = Xhair.Load(settings["custom"]); if (x != null && x.Custom) custom = x; }
            customMode = !(settings.ContainsKey("mode") && settings["mode"] == "own");
            moveX = ReadMove("moveX"); moveY = ReadMove("moveY");
            ReadWindow();

            AddSeg("SegMode", "mode", "Your own", 1, new Thickness(6, 6, 6, 6), delegate { SetMode(true); });
            AddSeg("SegMode", "mode", "CS's own", 0, new Thickness(6, 6, 6, 6), delegate { SetMode(false); });

            // A cross or T-shape without any length would leave the gap nothing to move.
            AddRow("Sliders", "Length", 0, 100, 0.1, delegate { return custom.Len; }, delegate(double v) { custom.Len = custom.Type == 4 ? v : Math.Max(1, v); Art.Rebase(custom); });
            AddRow("Sliders", "Gap", 0, 100, 0.1, delegate { return custom.Gap; }, delegate(double v) { custom.Gap = v; });
            AddRow("Sliders", "Thickness", 1, 20, 0.1, delegate { return custom.Thick; }, delegate(double v) { custom.Thick = custom.Type == 4 && custom.Len == 0 ? Math.Max(custom.Px, v) : v; });
            AddRow("Sliders", "Outline", 0, 10, 0.1, delegate { return custom.Outline; }, delegate(double v) { custom.Outline = v; });
            AddRow("Sliders", "Center dot", 0, 30, 0.1, delegate { return custom.Dot; }, delegate(double v) { custom.Dot = v; });
            AddRow("Sliders", "Rotate", 0, 90, 1, delegate { return custom.Rot; }, delegate(double v) { custom.Rot = v; });
            AddRow("Sliders", "Opacity %", 10, 100, 1, delegate { return custom.Opacity; }, delegate(double v) { custom.Opacity = v; });
            AddRow("MoveRows", "Left / right", -50, 50, 0.1, delegate { return moveX; }, delegate(double v) { moveX = v; });
            AddRow("MoveRows", "Down / up", -50, 50, 0.1, delegate { return moveY; }, delegate(double v) { moveY = v; });
            AddRow("Sliders", "Square size", 1, 20, 0.1, delegate { return custom.Px; }, delegate(double v) { custom.Px = v; Art.Rebase(custom); });
            ((FrameworkElement)rows[9].Label.Parent).ToolTip = "How big each square you draw is.";
            ((FrameworkElement)rows[5].Label.Parent).ToolTip = "45 turns the cross into an X.";

            BuildBoard();
            CheckBox round = Get<CheckBox>("CkRound"), exact = Get<CheckBox>("CkExact"), soft = Get<CheckBox>("CkSoft");
            soft.Click += delegate { custom.Soft = soft.IsChecked == true; Changed(); };
            round.Click += delegate { custom.Round = round.IsChecked == true; Changed(); };
            exact.Click += delegate { custom.Exact = exact.IsChecked == true; Changed(); };

            CheckBox scope = Get<CheckBox>("CkScope");
            scope.IsChecked = !(settings.ContainsKey("scope") && settings["scope"] == "0");
            scope.Click += delegate
            {
                settings["scope"] = scope.IsChecked == true ? "1" : "0"; SaveSettings();
                if (overlay != null) overlay.HideScoped = scope.IsChecked == true;
            };
            Get<Button>("BtnCenter").Click += delegate
            {
                moveX = moveY = 0;
                if (overlay != null) overlay.Move(0, 0);
                Changed();
                Say("Centered. It's in the exact middle of the game now.", false);
            };

            Get<Button>("BtnUndo").Click += delegate { Undo(); };
            Get<Button>("BtnRedo").Click += delegate { Redo(); };
            Get<Button>("BtnCopy").Click += delegate { CopyCode(); };
            Get<Button>("BtnPaste").Click += delegate { PasteCode(); };
            Win.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (Keyboard.Modifiers != ModifierKeys.Control || (e.Key != Key.Z && e.Key != Key.Y)) return;
                if (e.Key == Key.Z) Undo(); else Redo();
                e.Handled = true;
            };

            saveSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            saveSoon.Tick += delegate { if (!drawing) Commit(); };

            Win.Closing += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (overlay == null || quitting) return;
                e.Cancel = true;
                Win.Hide();
                tray.ShowBalloonTip(4000, "Your crosshair is still on", "The editor is down here. Right-click it to turn it off.", Forms.ToolTipIcon.None);
            };
            Win.Closed += delegate { Cleanup(); };
        }

        double ReadMove(string key)
        {
            double v;
            return settings.ContainsKey(key) && Xhair.Number(settings[key], out v) ? Xhair.Whole(v, -50, 50) : 0;
        }

        int winW, winH;             // how big the game's window is on screen, which is what a custom crosshair is measured in
        int ViewW { get { return customMode ? winW : screenW; } }

        void ReadWindow()
        {
            string[] p = settings.ContainsKey("window") ? settings["window"].Split('x') : new string[0];
            if (p.Length == 2 && int.TryParse(p[0], out winW) && int.TryParse(p[1], out winH) && winW >= 320 && winH >= 200 && winW <= 16384 && winH <= 16384) return;
            System.Drawing.Rectangle r = Forms.Screen.PrimaryScreen.Bounds;
            winW = r.Width; winH = r.Height;
        }

        /// The overlay measured the real game window, so the preview can match it.
        void SawWindow(int w, int h)
        {
            if ((w == winW && h == winH && settings.ContainsKey("window")) || w < 320 || h < 200) return;
            winW = w; winH = h;
            settings["window"] = w + "x" + h; SaveSettings();
            ShowRes(); RenderScene();
        }

        static string Show(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }

        void AddRow(string panel, string label, double min, double max, double unit, Func<double> read, Action<double> write)
        {
            var r = new Row
            {
                Label = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center },
                Bar = new Slider { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) },
                Box = new TextBox { MaxLength = 5, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Type a number like 2.1, or press the up and down keys." },
                Min = min, Max = max, Unit = unit, Curved = min == 0 && max == 100, Read = read, Write = write
            };
            r.Bar.Minimum = r.Curved ? 0 : min;
            r.Bar.Maximum = r.Curved ? 1 : max;
            System.Windows.Automation.AutomationProperties.SetName(r.Bar, label);
            System.Windows.Automation.AutomationProperties.SetName(r.Box, label);

            r.Bar.ValueChanged += delegate
            {
                if (loading) return;
                double v = r.Curved ? r.Bar.Value * r.Bar.Value * max : r.Bar.Value;
                SetRow(r, v);
            };
            r.Bar.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                int way = e.Key == Key.Right || e.Key == Key.Up ? 1 : e.Key == Key.Left || e.Key == Key.Down ? -1 : 0;
                if (way != 0) { Nudge(r, way); e.Handled = true; }
            };
            r.Box.TextChanged += delegate
            {
                double v;
                if (loading || !Xhair.Number(r.Box.Text.Trim().Replace(',', '.'), out v)) return;
                v = Math.Round(v / unit, 6);
                if (v >= min && v <= max) SetRow(r, v);
            };
            r.Box.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key != Key.Up && e.Key != Key.Down) return;
                Nudge(r, e.Key == Key.Up ? 1 : -1);
                r.Box.Text = Show(r.Read() * unit); r.Box.SelectAll();
                e.Handled = true;
            };
            r.Box.LostKeyboardFocus += delegate { ShowRows(); };

            var g = new Grid { Height = 26 };
            foreach (double w in new double[] { 72, 0, 20, 44, 20 })
                g.ColumnDefinitions.Add(w == 0 ? new ColumnDefinition() : new ColumnDefinition { Width = new GridLength(w) });
            RepeatButton less = StepButton("-", label + " down", r, -1), more = StepButton("+", label + " up", r, 1);
            Grid.SetColumn(r.Bar, 1); Grid.SetColumn(less, 2); Grid.SetColumn(r.Box, 3); Grid.SetColumn(more, 4);
            g.Children.Add(r.Label); g.Children.Add(r.Bar); g.Children.Add(less); g.Children.Add(r.Box); g.Children.Add(more);
            Get<Panel>(panel).Children.Add(g);
            rows.Add(r);
        }

        RepeatButton StepButton(string text, string name, Row r, int way)
        {
            var b = new RepeatButton { Content = text, Style = (Style)Win.FindResource("Step"), Delay = 350, Interval = 60 };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += delegate { Nudge(r, way); };
            return b;
        }

        /// One step, or a few if the first ones look the same: a dot, say, can only grow by two and stay in the middle.
        void Nudge(Row r, int way)
        {
            double from = r.Read(), to = Math.Max(r.Min, Math.Min(r.Max, from + way));
            if (rows.IndexOf(r) < 7 || rows.IndexOf(r) == 9)
            {
                Xhair was = custom.Clone();
                string look = Look(was);
                bool stuck = was.Exact && (r == rows[2] || r == rows[4] || r == rows[9]);   // an odd size can't be exactly centered, so don't stop on one
                for (int k = 1; k <= 3; k++)
                {
                    double v = from + way * k;
                    if (v < r.Min || v > r.Max) break;
                    custom = was.Clone(); r.Write(v);
                    if (Look(custom) != look) { to = v; stuck = false; break; }
                }
                custom = was;
                if (stuck) return;
            }
            SetRow(r, to);
        }

        static string Look(Xhair x)
        {
            int half; int[] px = XRaster.Render(x, 0, 0, out half);
            int n = half * 2 + 1; ulong h = 14695981039346656037; int seen = 0;
            for (int i = 0; i < px.Length; i++)
                if (px[i] != 0) { seen++; foreach (int v in new[] { px[i], i % n - half, i / n - half }) h = (h ^ (uint)v) * 1099511628211; }
            return seen + " " + h;
        }

        void SetRow(Row r, double v)
        {
            v = Math.Max(r.Min, Math.Min(r.Max, Math.Floor(v + 0.5)));
            if (v == r.Read()) return;
            r.Write(v);
            if (overlay != null) overlay.Move(moveX, -moveY);
            Changed();
        }

        void ShowRows()
        {
            bool was = loading; loading = true;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                double v = r.Read();
                r.Bar.Value = r.Curved ? Math.Sqrt(v / r.Max) : v;
                if (!r.Box.IsKeyboardFocused) r.Box.Text = Show(v * r.Unit);
                // Length and turning mean nothing for a circle, and a dot only has its own size.
                bool on = custom.Type == 4 || custom.Type < 2 || i > 5 || (custom.Type == 2 ? i != 0 && i != 5 : i > 2 && (i != 5 || !custom.Round));
                ((UIElement)r.Label.Parent).IsEnabled = on;
                ((UIElement)r.Label.Parent).Opacity = on ? 1 : 0.35;
                if (i == 9) ((UIElement)r.Label.Parent).Visibility = custom.Type == 4 ? Visibility.Visible : Visibility.Collapsed;
            }
            rows[1].Label.Text = custom.Type == 2 ? "Radius" : "Gap";
            rows[4].Label.Text = custom.Type == 3 ? "Dot size" : "Center dot";
            CheckBox round = Get<CheckBox>("CkRound");
            round.IsChecked = custom.Round;
            round.IsEnabled = custom.Dot > 0;
            round.Opacity = custom.Dot > 0 ? 1 : 0.35;
            Get<CheckBox>("CkExact").IsChecked = custom.Exact;
            Get<CheckBox>("CkSoft").IsChecked = custom.Soft;
            Get<TextBlock>("StepHint").Text = "0.1 = 1 pixel on your screen";
            loading = was;
        }

        void SetMode(bool toCustom)
        {
            Commit();
            customMode = toCustom;
            last = Cur.Save();
            settings["mode"] = toCustom ? "custom" : "own";
            SaveSettings();
            SetColorFromCur();
            SayWhere();
            RefreshAll();
        }

        /// Fits the panel to the mode.
        void ShowMode()
        {
            Check("SegMode", customMode ? 1 : 0);
            ShowRes();
            bool next = TheGame == null || TheGame.IsNextClient;
            Get<UIElement>("OwnSize").Visibility = Get<UIElement>("OwnStyle").Visibility = customMode ? Visibility.Collapsed : Visibility.Visible;
            Get<UIElement>("CustomSize").Visibility = Get<UIElement>("MoveIt").Visibility = Get<UIElement>("CkScope").Visibility = Get<UIElement>("BtnCopy").Visibility = customMode ? Visibility.Visible : Visibility.Collapsed;
            Get<UIElement>("PlainNote").Visibility = customMode || next ? Visibility.Collapsed : Visibility.Visible;
            foreach (RadioButton rb in Get<Panel>("SegType").Children)
            {
                rb.IsEnabled = customMode || next || (int)rb.Tag == 0;
                if ((int)rb.Tag == 4) rb.Visibility = customMode ? Visibility.Visible : Visibility.Collapsed;   // CS can't draw it
            }
            foreach (RadioButton rb in Get<Panel>("SegSize").Children) rb.IsEnabled = next || (int)rb.Tag != 4;
            Get<TextBlock>("ReloadLabel").Text = customMode ? "Show or hide it" : "Load new changes";
            Get<Button>("BtnApply").Content = !customMode ? "Put it in my game" : overlay == null ? "Turn it on in CS" : "Turn it off";
            Get<System.Windows.Shapes.Ellipse>("Lamp").Fill = new SolidColorBrush(overlay != null ? Color.FromRgb(0x5C, 0xF0, 0x5C) : Color.FromRgb(0x2F, 0x35, 0x2A));
            Get<TextBlock>("LampText").Text = overlay == null ? "Crosshair off" : "Crosshair on";
            Get<Button>("BtnCenter").IsEnabled = moveX != 0 || moveY != 0;
            ShowRows();
            ShowUndo();
            ShowCloseUp();
            ShowBoard();
        }

        /// The crosshair blown up on a plain background, so a change of 0.1 is easy to see.
        void ShowCloseUp()
        {
            Get<UIElement>("CloseUp").Visibility = customMode ? Visibility.Visible : Visibility.Collapsed;
            if (!customMode) return;
            int n = Math.Max(13, Math.Min(65, (int)Math.Ceiling(XRaster.Extent(custom) + 1.5) * 2 + 1)), k = 132 / n;
            var buf = new int[n * n];
            for (int i = 0; i < buf.Length; i++) buf[i] = ThumbBg;
            XRaster.Draw(buf, n, n, n / 2, n / 2, custom, 0, 0);
            Image im = Get<Image>("CloseImg");
            im.Width = im.Height = n * k;
            im.Source = Bits(buf, n);
        }

        void SayWhere()
        {
            if (TheGame == null) { Say("I couldn't find Counter-Strike 1.6. Click Browse and pick its folder.", true); return; }
            if (customMode) Say(overlay != null ? "Your crosshair is on. Changes show up in CS right away." : "Move the sliders until you like it, then turn it on.", false);
            else Say(overlay != null ? "Your custom crosshair is on. The button below swaps it for this one." : "This is the one CS draws itself. It opens up when you shoot.", false);
        }

        void Remember()
        {
            settings["custom"] = custom.Save();
            Xhair art = custom.Type == 4 ? custom : lastArt, plain = custom.Type == 4 ? lastPlain : custom;
            if (art != null) settings["drawing"] = art.Save();
            if (plain != null) settings["plain"] = plain.Save();
            settings["moveX"] = Show(moveX); settings["moveY"] = Show(moveY);
            SaveSettings();
        }

        // ---------- undo ----------

        /// Saves the current state, and makes everything since the last time one undo step.
        void Commit()
        {
            if (saveSoon.IsEnabled) { saveSoon.Stop(); Remember(); }
            string now = Cur.Save();
            if (now == last) return;
            undo.Add(last); redo.Clear();
            if (undo.Count > 200) undo.RemoveAt(0);
            last = now;
            ShowUndo();
        }

        void ShowUndo()
        {
            Get<Button>("BtnUndo").IsEnabled = undo.Count > 0 || Cur.Save() != last;
            Get<Button>("BtnRedo").IsEnabled = redo.Count > 0;
        }

        public void Undo() { Commit(); Step(undo, redo); }
        public void Redo() { Commit(); Step(redo, undo); }

        void Step(List<string> from, List<string> to)
        {
            if (from.Count == 0) return;
            to.Add(last);
            last = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Use(Xhair.Load(last));
        }

        // ---------- share codes ----------

        void CopyCode()
        {
            try { Clipboard.SetDataObject(custom.ToCode(), true); Say("Copied. Paste the code anywhere to share this crosshair.", false); }
            catch (ExternalException) { Say("Another program is using the clipboard. Try again.", true); }
        }

        void PasteCode()
        {
            string t;
            try { t = Clipboard.GetText(); }
            catch (ExternalException) { Say("Another program is using the clipboard. Try again.", true); return; }
            Import(t);
        }

        public bool Import(string text)
        {
            Xhair x = Xhair.FromCode(text);
            if (x == null) { Say("There's no crosshair code in what you copied. Codes start with " + Xhair.CodeStart + ".", true); return false; }
            Commit();
            Use(x);
            Say("Got it. Click \"Save this one\" to keep it, or Undo to go back.", false);
            return true;
        }

        // ---------- the overlay ----------

        static int Vk(string key)
        {
            if (key == null) return 0;
            if (key.StartsWith("KP_")) return 0x60 + Array.IndexOf(NumpadOrder, key);
            return 0x6F + int.Parse(key.Substring(1), CultureInfo.InvariantCulture);
        }

        void SetOverlayKeys()
        {
            if (overlay == null) return;
            overlay.HideVk = Vk(KeyOf("CbReload"));
            overlay.NextVk = Vk(KeyOf("CbCycle"));
        }

        /// Draws the custom crosshair over CS and makes CS's own one invisible.
        public void TurnOn()
        {
            if (TheGame == null) return;
            string hide = KeyOf("CbReload"), next = KeyOf("CbCycle");
            if (hide != null && hide == next) { SayKeysClash(hide); return; }
            if (!WriteGame(true)) return;
            if (overlay == null)
            {
                overlay = new Overlay();
                overlay.OnHideKey = delegate { overlay.Hidden = !overlay.Hidden; };
                overlay.OnNextKey = NextCustom;
                overlay.OnSize = SawWindow;
                overlay.HideScoped = Get<CheckBox>("CkScope").IsChecked == true;
                MakeTray();
            }
            SetOverlayKeys();
            overlay.Move(moveX, -moveY);
            overlay.Set(custom);
            settings["on"] = "1";
            Remember();
            Say(Game.IsRunning ? "It's on! CS is open, so also type this in its console once: exec crosshair.cfg"
                               : "It's on! Start CS and it will be there. You can close this window, it keeps going by the clock.", false);
            RefreshAll();
        }

        public void TurnOff()
        {
            settings["on"] = "0"; SaveSettings();
            DropOverlay();
            if (WriteGame(false)) Say("It's off. You get CS's own crosshair back next time you start CS.", false);
            RefreshAll();
        }

        void DropOverlay()
        {
            if (overlay != null) { overlay.Dispose(); overlay = null; }
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        }

        bool WriteGame(bool hideOwn)
        {
            try
            {
                TheGame.Apply(own, SavedList.FindAll(delegate(Xhair x) { return !x.Custom; }), KeyOf("CbReload"), KeyOf("CbCycle"), hideOwn);
                return true;
            }
            catch (Exception e)
            {
                if (!IsFileError(e)) throw;
                Say("Windows wouldn't let me write to the game folder: " + e.Message, true);
                return false;
            }
        }

        public void NextCustom()
        {
            List<Xhair> l = SavedList.FindAll(delegate(Xhair x) { return x.Custom; });
            if (l.Count > 0) Use(l[(l.FindIndex(delegate(Xhair x) { return x.Same(custom); }) + 1) % l.Count]);
        }

        void MakeTray()
        {
            tray = new Forms.NotifyIcon { Text = "Crosshair Editor", Visible = true };
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                tray.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
            tray.DoubleClick += delegate { Show(); };
            tray.ContextMenu = new Forms.ContextMenu(new[]
            {
                new Forms.MenuItem("Open the editor", delegate { Show(); }) { DefaultItem = true },
                new Forms.MenuItem("Turn it off and quit", delegate { TurnOff(); quitting = true; Win.Close(); })
            });
        }

        public void Show()
        {
            Win.Show();
            if (Win.WindowState == WindowState.Minimized) Win.WindowState = WindowState.Normal;
            Win.Activate();
        }

        /// Closes for good, but stays set to on, so whoever starts next carries on.
        public void Quit() { quitting = true; Win.Close(); }

        /// On the way out, give CS its own crosshair back, or it would start with none at all.
        public void Cleanup()
        {
            if (cleaned) return;
            cleaned = true;
            if (saveSoon.IsEnabled) { saveSoon.Stop(); Remember(); }
            if (overlay == null) return;
            DropOverlay();
            WriteGame(false);
        }
    }
}
