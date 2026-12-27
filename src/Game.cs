using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CrosshairEditor
{
    /// One crosshair. Either the five settings CS itself understands, or a custom one that we draw.
    public class Xhair
    {
        public int Type;            // 0 cross, 1 T, 2 circle, 3 dot, 4 drawn by the player (custom only)
        public int Size;            // 0 auto, 1 small, 2 medium, 3 large, 4 extra_small
        public byte R = 50, G = 250, B = 50;
        public bool Additive = true;
        public bool Dynamic = true;

        // Custom only. All in whole screen pixels. The sliders show them divided by ten: 0.1 is one pixel.
        public bool Custom;
        public double Len = 6, Gap = 4, Thick = 2, Outline = 1, Dot, Opacity = 100, Rot;
        public string Draw;         // what the player drew, see Art. Null if nothing yet
        public double Px = 1;       // how big each square of it is
        public double Base;         // the gap it was drawn at. Any other gap moves it in or out by the difference
        public double ThickBase;    // the thickness it looks as drawn at. More than that makes its strokes thicker
        public bool Round;          // the center dot
        public bool Soft;           // blend the edge pixels instead of drawing every pixel in one solid color
        public bool Exact;          // centred to the half pixel, even if that softens thin lines

        public static readonly string[] SizeNames = { "auto", "small", "medium", "large", "extra_small" };

        public Xhair Clone() { return (Xhair)MemberwiseClone(); }

        public bool Same(Xhair o)
        {
            return o.Save() == Save();
        }

        public string Save()
        {
            if (Custom) return string.Format(CultureInfo.InvariantCulture, "C {0} {1} {2} {3} {4:0.#} {5:0.#} {6:0.#} {7:0.#} {8:0.#} {9:0.#} {10:0.#} {11} {12}",
                Type, R, G, B, Len, Gap, Thick, Outline, Dot, Opacity, Rot, Round ? 1 : 0, Exact ? 1 : 0)
                + (Type == 4 ? string.Format(CultureInfo.InvariantCulture, " {0:0.#} {1} {2:0.#} {3:0.#} {4}", Px, Soft ? 1 : 0, Base, ThickBase, Draw ?? Art.Empty) : Soft ? " 1" : "");
            return string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4} {5} {6}",
                Type, Size, R, G, B, Additive ? 1 : 0, Dynamic ? 1 : 0);
        }

        public static Xhair Load(string line)
        {
            string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 11 && p[0] == "C")
            {
                string art = null; bool before34 = false, before36 = false;
                if (p[1] == "4")
                {
                    if (p.Length < 16 || p.Length > 19 || !Art.Valid(p[p.Length - 1])) return null;
                    art = p[p.Length - 1];
                    before34 = p.Length < 18; before36 = p.Length < 19;
                    Array.Resize(ref p, p.Length - 1);
                }
                // Version 2 stopped after the opacity, so what comes after it may be missing.
                var d = new double[Math.Max(17, p.Length - 1)];
                for (int i = 1; i < p.Length; i++) if (!Number(p[i], out d[i - 1])) return null;
                var x = new Xhair
                {
                    Custom = true, Type = art != null ? 4 : (int)Tenth(Math.Floor(d[0]), 0, 3), Draw = art, Px = art != null ? Whole(d[13], 1, 20) : 1,
                    R = (byte)Tenth(d[1], 0, 255), G = (byte)Tenth(d[2], 0, 255), B = (byte)Tenth(d[3], 0, 255),
                    Len = Whole(d[4], 0, 100), Gap = Whole(d[5], 0, 100), Thick = Whole(d[6], 1, 20),
                    Outline = Whole(d[7], 0, 10), Dot = Whole(d[8], 0, 30), Opacity = Tenth(d[9], 10, 100),
                    Rot = Tenth(d[10], 0, 90), Round = d[11] != 0, Exact = d[12] != 0, Soft = d[art != null ? 14 : 13] != 0, Base = Whole(d[15], 0, 100), ThickBase = Whole(d[16], 0, 20)
                };
                if (before36) x.ThickBase = x.Thick;    // thickness did nothing to drawings yet
                if (before34)
                {
                    // Versions 3.2 and 3.3 drew only the squares. If those are just a copy of the cross, use the real one.
                    x.Base = x.Gap;
                    if (x.Px == 1 && x.Len > 0 && x.Draw == Art.From(x)) x.Draw = Art.Empty; else x.Len = x.Dot = 0;
                }
                Art.Rebase(x);
                return x;
            }
            if (p.Length != 7) return null;
            int[] v = new int[7];
            for (int i = 0; i < 7; i++)
                if (!int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i])) return null;
            return new Xhair
            {
                Type = Clamp(v[0], 0, 3), Size = Clamp(v[1], 0, 4),
                R = (byte)Clamp(v[2], 0, 255), G = (byte)Clamp(v[3], 0, 255), B = (byte)Clamp(v[4], 0, 255),
                Additive = v[5] != 0, Dynamic = v[6] != 0
            };
        }

        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

        /// Rounded to one decimal and kept in range.
        public static double Tenth(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, Math.Round(v * 10, MidpointRounding.AwayFromZero) / 10)); }

        /// Rounded to whole pixels, and never rounded away to nothing.
        public static double Whole(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v > 0 ? Math.Max(1, Math.Floor(v + 0.5)) : Math.Ceiling(v - 0.5))); }

        public static bool Number(string s, out double v)
        {
            return double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        // Share codes: the same numbers, in a form that survives being pasted into a chat.
        public const string CodeStart = "CS16X";
        public string ToCode() { return CodeStart + Save().Substring(1).Replace(' ', ';'); }
        public static Xhair FromCode(string text)
        {
            Match m = Regex.Match(text ?? "", CodeStart + "((?:;[0-9.]{1,6}){14,17};[A-Za-z0-9_-]{106}(?![A-Za-z0-9_;-])|(?:;[0-9.]{1,6}){10,14}(?![0-9;]))", RegexOptions.IgnoreCase);
            return m.Success ? Load("C" + m.Groups[1].Value.Replace(';', ' ')) : null;
        }

        /// The console lines that switch the game to this crosshair.
        public void WriteCfg(StringBuilder sb, bool nextClient)
        {
            if (nextClient) sb.Append("cl_crosshair_type \"").Append(Type).Append("\"\r\n");
            string size = !nextClient && Size == 4 ? "small" : SizeNames[Size];
            sb.Append("cl_crosshair_size \"").Append(size).Append("\"\r\n");
            sb.Append("cl_crosshair_color \"").Append(R).Append(' ').Append(G).Append(' ').Append(B).Append("\"\r\n");
            sb.Append("cl_crosshair_translucent \"").Append(Additive ? 1 : 0).Append("\"\r\n");
            sb.Append("cl_dynamiccrosshair \"").Append(Dynamic ? 1 : 0).Append("\"\r\n");
        }
    }

    /// Everything that touches the Counter-Strike folder.
    public class Game
    {
        const string Header = "// Made with Crosshair Editor";
        public readonly string Root;
        public string Mod { get { return Path.Combine(Root, "cstrike"); } }
        public string MainCfg { get { return Path.Combine(Mod, "crosshair.cfg"); } }
        public string CycleDir { get { return Path.Combine(Mod, "crosshairs"); } }

        public Game(string root) { Root = root; }

        /// NextClient builds add shapes and the extra small size. Plain CS only has the cross.
        public bool IsNextClient
        {
            get { return File.Exists(Path.Combine(Mod, "cl_dlls\\client_mini.dll")); }
        }

        public static bool LooksRight(string root)
        {
            try
            {
                return !string.IsNullOrEmpty(root) && Directory.Exists(Path.Combine(root, "cstrike\\cl_dlls"))
                    && Directory.Exists(Path.Combine(root, "valve"));
            }
            catch (ArgumentException) { return false; }
        }

        /// Turns whatever folder was picked into the game's own: cstrike inside it, or the folder around it, will do.
        public static string Resolve(string picked)
        {
            string p = picked;
            for (int i = 0; i < 4 && !string.IsNullOrEmpty(p); i++, p = Path.GetDirectoryName(p)) if (LooksRight(p)) return p;
            try { foreach (string d in Directory.GetDirectories(picked)) if (LooksRight(d)) return d; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        public bool IsSteam { get { return Root.IndexOf("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase) >= 0; } }

        public string Name { get { return IsSteam ? "Counter-Strike (Steam)" : Path.GetFileName(Root.TrimEnd('\\')); } }

        /// Starts the game. Steam copies have to be started through Steam.
        public void Start()
        {
            if (IsSteam) { using (Process.Start(new ProcessStartInfo("steam://rungameid/10") { UseShellExecute = true })) { } return; }
            string exe = Path.Combine(Root, "cstrike.exe"), args = "";
            if (!File.Exists(exe)) { exe = Path.Combine(Root, "hl.exe"); args = "-game cstrike"; }
            using (Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Root })) { }
        }

        /// CS 1.6 inside every library of one Steam install.
        public static List<string> InSteam(string steam)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(steam)) return found;
            steam = steam.Replace('/', '\\');
            var libs = new List<string> { steam };
            try
            {
                foreach (string f in new[] { "steamapps\\libraryfolders.vdf", "config\\libraryfolders.vdf" })
                {
                    string vdf = Path.Combine(steam, f);
                    if (!File.Exists(vdf)) continue;
                    // Newer files say "path" "D:\\Games", old ones just number them: "1" "D:\\Games"
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"(?:path|\\d+)\"\\s+\"([^\"]*\\\\[^\"]*)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                }
                foreach (string lib in libs)
                {
                    var names = new List<string> { "Half-Life" };
                    foreach (string id in new[] { "10", "70" })     // Counter-Strike and Half-Life share a folder
                    {
                        string acf = Path.Combine(lib, "steamapps\\appmanifest_" + id + ".acf");
                        if (!File.Exists(acf)) continue;
                        Match m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"");
                        if (m.Success) names.Add(m.Groups[1].Value);
                    }
                    foreach (string n in names) found.Add(Path.Combine(lib, "steamapps\\common", n));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }       // a path in there with characters Windows doesn't allow
            return found.FindAll(LooksRight);
        }

        static string RegString(RegistryKey root, string key, string name)
        {
            using (RegistryKey k = root.OpenSubKey(key)) return k == null ? null : k.GetValue(name) as string;
        }

        /// Every CS 1.6 on this PC, Steam first.
        public static List<string> FindAll()
        {
            var tries = InSteam(RegString(Registry.CurrentUser, "Software\\Valve\\Steam", "SteamPath"));
            tries.AddRange(InSteam(RegString(Registry.LocalMachine, "SOFTWARE\\WOW6432Node\\Valve\\Steam", "InstallPath")));
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.Fixed) continue;
                tries.Add(d.Name + "SteamLibrary\\steamapps\\common\\Half-Life");
                foreach (string dir in new[] { "Games\\", "", "Program Files (x86)\\", "Program Files\\" })
                    foreach (string name in new[] { "Counter-Strike 1.6", "Counter Strike 1.6", "CS 1.6", "Valve", "Half-Life" })
                        tries.Add(d.Name + dir + name);
                // Builds have all sorts of names, so also look at everything in a Games folder.
                try { if (Directory.Exists(d.Name + "Games")) tries.AddRange(Directory.GetDirectories(d.Name + "Games")); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            var res = new List<string>();
            foreach (string t in tries)
                if (LooksRight(t) && !res.Exists(delegate(string r) { return r.Equals(t, StringComparison.OrdinalIgnoreCase); })) res.Add(t);
            return res;
        }
        public static void ReadResolution(out int w, out int h)
        {
            w = 0; h = 0;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Half-Life\\Settings"))
            {
                if (k != null)
                {
                    object a = k.GetValue("ScreenWidth"), b = k.GetValue("ScreenHeight");
                    if (a is int) w = (int)a;
                    if (b is int) h = (int)b;
                }
            }
            if (w < 320 || h < 200) { w = 1024; h = 768; }
        }

        public static bool IsRunning
        {
            get
            {
                foreach (string n in new[] { "cstrike", "hl" })
                {
                    Process[] ps = Process.GetProcessesByName(n);
                    foreach (Process p in ps) p.Dispose();
                    if (ps.Length > 0) return true;
                }
                return false;
            }
        }

        static string ReadCvar(string text, string name)
        {
            // The last one wins, the same as in the game.
            MatchCollection m = Regex.Matches(text, "^[ \\t]*" + Regex.Escape(name) + "[ \\t]+(?:\"([^\"\\r\\n]*)\"|(\\S+))",
                RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (m.Count == 0) return null;
            Match last = m[m.Count - 1];
            return last.Groups[1].Success ? last.Groups[1].Value : last.Groups[2].Value;
        }

        /// What the player has right now, or null if there is nothing to read.
        public Xhair ReadCurrent()
        {
            foreach (string f in new[] { MainCfg, Path.Combine(Mod, "config.cfg") })
            {
                if (!File.Exists(f)) continue;
                string t = File.ReadAllText(f);
                // While a custom crosshair is on, the settings in our file are the invisible ones.
                Match mine = Regex.Match(t, "^// own: ([0-9 ]+)", RegexOptions.Multiline);
                Xhair kept = f == MainCfg && mine.Success ? Xhair.Load(mine.Groups[1].Value) : null;
                if (kept != null) return kept;
                string color = ReadCvar(t, "cl_crosshair_color");
                if (color == null) continue;
                var x = new Xhair();
                string[] c = color.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int r, g, b;
                if (c.Length >= 3 && int.TryParse(c[0], out r) && int.TryParse(c[1], out g) && int.TryParse(c[2], out b))
                {
                    x.R = (byte)Xhair.Clamp(r, 0, 255); x.G = (byte)Xhair.Clamp(g, 0, 255); x.B = (byte)Xhair.Clamp(b, 0, 255);
                }
                string s = ReadCvar(t, "cl_crosshair_size") ?? "auto";
                int n;
                if (int.TryParse(s, out n)) x.Size = n >= 0 && n <= 4 ? n : 0;
                else x.Size = Math.Max(0, Array.IndexOf(Xhair.SizeNames, s.ToLowerInvariant()));
                double d;
                if (double.TryParse(ReadCvar(t, "cl_crosshair_type"), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    x.Type = Xhair.Clamp((int)d, 0, 3);
                x.Additive = !IsZero(ReadCvar(t, "cl_crosshair_translucent"));
                x.Dynamic = !IsZero(ReadCvar(t, "cl_dynamiccrosshair"));
                return x;
            }
            return null;
        }

        static bool IsZero(string v)
        {
            double d;
            return v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d == 0;
        }

        /// Key name (upper case) to what it does now, leaving out our own binds.
        public Dictionary<string, string> ReadBinds()
        {
            var res = new Dictionary<string, string>();
            string f = Path.Combine(Mod, "config.cfg");
            if (!File.Exists(f)) return res;
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "^bind \"([^\"]+)\" \"([^\"]*)\"", RegexOptions.Multiline))
            {
                string cmd = m.Groups[2].Value;
                if (cmd == "exec crosshair.cfg" || cmd == "crosshair_next") continue;
                res[m.Groups[1].Value.ToUpperInvariant()] = cmd;
            }
            return res;
        }

        public class ApplyResult { public bool KeyIsNew; }

        public ApplyResult Apply(Xhair cur, List<Xhair> saved, string reloadKey, string cycleKey, bool hideOwn)
        {
            bool next = IsNextClient;
            string old = File.Exists(MainCfg) ? File.ReadAllText(MainCfg) : null;
            if (old != null && !old.StartsWith(Header)) File.Copy(MainCfg, MainCfg + ".bak", true);

            var sb = new StringBuilder();
            sb.Append(Header).Append("\r\n// own: ").Append(cur.Save()).Append("\r\n");
            // CS has no working "off" for its crosshair. See-through adds light, and black adds none.
            if (hideOwn) new Xhair { Type = 3, R = 0, G = 0, B = 0, Additive = true, Dynamic = false }.WriteCfg(sb, next);
            else cur.WriteCfg(sb, next);
            string reloadBind = null;
            if (reloadKey != null)
            {
                reloadBind = "bind \"" + reloadKey + "\" \"exec crosshair.cfg\"";
                sb.Append(reloadBind).Append("\r\n");
            }

            // Each saved crosshair gets a file that also points the key at the next one.
            int count = cycleKey != null && !hideOwn ? saved.Count : 0;
            if (hideOwn) sb.Append("alias crosshair_next \"exec crosshair.cfg\"\r\n");  // the app handles that key now
            if (count > 0)
            {
                Directory.CreateDirectory(CycleDir);
                for (int i = 0; i < count; i++)
                {
                    var one = new StringBuilder(Header + "\r\n");
                    saved[i].WriteCfg(one, next);
                    one.Append("alias crosshair_next \"exec crosshairs/").Append((i + 1) % count + 1).Append(".cfg\"\r\n");
                    File.WriteAllText(Path.Combine(CycleDir, (i + 1) + ".cfg"), one.ToString(), Encoding.ASCII);
                }
                // Carry on from the one being applied, so the first press always changes something.
                int at = saved.FindIndex(delegate(Xhair x) { return x.Same(cur); });
                sb.Append("alias crosshair_next \"exec crosshairs/").Append((at + 1) % count + 1).Append(".cfg\"\r\n");
                sb.Append("bind \"").Append(cycleKey).Append("\" \"crosshair_next\"\r\n");
            }
            if (Directory.Exists(CycleDir))
                foreach (string f in Directory.GetFiles(CycleDir, "*.cfg"))
                {
                    int n;
                    if (int.TryParse(Path.GetFileNameWithoutExtension(f), out n) && n > count && File.ReadAllText(f).StartsWith(Header))
                        File.Delete(f);
                }
            File.WriteAllText(MainCfg, sb.ToString(), Encoding.ASCII);

            // userconfig.cfg is run by the game on every start. Work in Latin-1 so other lines keep their exact bytes.
            Encoding raw = Encoding.GetEncoding(28591);
            string user = Path.Combine(Mod, "userconfig.cfg");
            string ut = File.Exists(user) ? File.ReadAllText(user, raw) : "";
            // Ours has to be the last line, or crosshair settings further down would win.
            if (!Regex.IsMatch(ut, "^[ \\t]*exec[ \\t]+\"?crosshair\\.cfg\"?\\s*\\z", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            {
                if (ut.Length > 0 && !File.Exists(user + ".bak")) File.Copy(user, user + ".bak");
                ut = Regex.Replace(ut, "^[ \\t]*exec[ \\t]+\"?crosshair\\.cfg\"?[ \\t]*(\\r?\\n|\\z)", "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (ut.Length > 0 && !ut.EndsWith("\n")) ut += "\r\n";
                File.WriteAllText(user, ut + "exec crosshair.cfg\r\n", raw);
            }
            return new ApplyResult { KeyIsNew = reloadBind == null || old == null || !old.Contains(reloadBind) };
        }
    }

    public class Tex
    {
        public int W, H;
        public int[] Px;

        /// Reads one texture out of a Half-Life WAD3 file. Null if it is not there.
        public static Tex FromWad(string file, string name)
        {
            try
            {
                if (!File.Exists(file)) return null;
                using (var br = new BinaryReader(File.OpenRead(file)))
                {
                    if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "WAD3") return null;
                    int n = br.ReadInt32(), dir = br.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        br.BaseStream.Position = dir + 32L * i;
                        int pos = br.ReadInt32();
                        br.ReadBytes(12);
                        string nm = Encoding.ASCII.GetString(br.ReadBytes(16)).Split('\0')[0];
                        if (!nm.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                        br.BaseStream.Position = pos + 16;
                        int w = br.ReadInt32(), h = br.ReadInt32();
                        int m0 = br.ReadInt32(); br.ReadInt32(); br.ReadInt32(); int m3 = br.ReadInt32();
                        if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return null;
                        br.BaseStream.Position = pos + m0;
                        byte[] idx = br.ReadBytes(w * h);
                        br.BaseStream.Position = pos + m3 + (w / 8) * (h / 8) + 2;
                        byte[] pal = br.ReadBytes(768);
                        if (idx.Length < w * h || pal.Length < 768) return null;
                        var t = new Tex { W = w, H = h, Px = new int[w * h] };
                        for (int p = 0; p < idx.Length; p++)
                        {
                            int c = idx[p] * 3;
                            t.Px[p] = pal[c] << 16 | pal[c + 1] << 8 | pal[c + 2];
                        }
                        return t;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        /// Stand-in for a missing texture: speckled plaster with a panel edge.
        public static Tex Plain(int rgb)
        {
            var t = new Tex { W = 128, H = 128, Px = new int[128 * 128] };
            var rnd = new Random(rgb);
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    double k = 0.9 + rnd.NextDouble() * 0.14;
                    if (x < 3 || y < 3) k *= 0.7;
                    int r = (int)Math.Min(255, (rgb >> 16 & 255) * k), g = (int)Math.Min(255, (rgb >> 8 & 255) * k), b = (int)Math.Min(255, (rgb & 255) * k);
                    t.Px[y * 128 + x] = r << 16 | g << 8 | b;
                }
            return t;
        }
    }
}
