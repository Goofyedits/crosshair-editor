using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace CrosshairEditor
{
    /// The normal File Explorer window, set to pick a folder.
    public static class FolderDialog
    {
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class OpenDialog { }

        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint n, IntPtr types);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint o);
            void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i);
            void SetFolder(IShellItem i);
            void GetFolder(out IShellItem i);
            void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string s);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string s);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetResult(out IShellItem i);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr bc, ref Guid h, ref Guid iid, out IntPtr o);
            void GetParent(out IShellItem i);
            void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string s);
        }

        [DllImport("shell32", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid iid, out IShellItem item);

        const uint PickFolders = 0x20, RealFoldersOnly = 0x40, PathPath = 0x80058000;

        /// The folder picked, or null if the player cancelled.
        public static string Pick(IntPtr owner, string title, string startIn)
        {
            var d = (IFileDialog)new OpenDialog();
            try
            {
                uint o; d.GetOptions(out o);
                d.SetOptions(o | PickFolders | RealFoldersOnly);
                d.SetTitle(title);
                d.SetOkButtonLabel("Use this folder");
                IShellItem at; Guid iid = typeof(IShellItem).GUID;
                if (startIn != null && SHCreateItemFromParsingName(startIn, IntPtr.Zero, ref iid, out at) == 0) d.SetFolder(at);
                if (d.Show(owner) != 0) return null;
                IShellItem got; string path;
                d.GetResult(out got);
                got.GetDisplayName(PathPath, out path);
                return path;
            }
            finally { Marshal.FinalReleaseComObject(d); }
        }
    }

    /// Keeps it to one running copy, and lets a newer version take over from an older one.
    public static class Handover
    {
        public const string AppName = "Crosshair Editor";
        public const string ShowEvent = "Local\\CrosshairEditor.Show", QuitEvent = "Local\\CrosshairEditor.Quit";

        public static string DataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName); }
        }

        /// False if this copy should close again because another one is staying.
        public static bool Start(string data)
        {
            string here = AppDomain.CurrentDomain.BaseDirectory;
            Version mine = typeof(Handover).Assembly.GetName().Version;
            var old = new Dictionary<Process, string>();
            string oldest = null;
            int me; using (Process p = Process.GetCurrentProcess()) me = p.Id;
            foreach (Process p in Process.GetProcesses())
            {
                if (p.Id == me || !p.ProcessName.StartsWith(AppName, StringComparison.OrdinalIgnoreCase)) { p.Dispose(); continue; }
                Version v; string exe;
                try
                {
                    exe = p.MainModule.FileName;
                    FileVersionInfo info = FileVersionInfo.GetVersionInfo(exe);
                    if (info.ProductName != AppName) continue;      // something else with a similar name
                    v = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
                }
                catch (Win32Exception) { Wake(ShowEvent); return false; }   // runs as administrator, so leave it be
                catch (InvalidOperationException) { continue; }             // closed just now
                if (v >= mine) { Wake(ShowEvent); return false; }
                old[p] = Path.GetDirectoryName(exe);
                oldest = Short(v);
            }
            if (old.Count > 0)
            {
                if (MessageBox.Show("Crosshair Editor " + oldest + " is still running.\n\nClose it and switch to version " + Short(mine) + "? Your crosshair and saved ones come along.",
                    AppName, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { Wake(ShowEvent); return false; }
                foreach (KeyValuePair<Process, string> k in old)
                {
                    if (!Close(k.Key))
                    {
                        MessageBox.Show("I couldn't close the old version. Right-click its icon by the clock, pick \"Turn it off and quit\", then open this one again.", AppName);
                        return false;
                    }
                    Adopt(k.Value, data, true);
                }
            }
            Adopt(here, data, false);
            return true;
        }

        static string Short(Version v) { return v.Major + "." + v.Minor; }

        public static bool Wake(string name)
        {
            EventWaitHandle h;
            if (!EventWaitHandle.TryOpenExisting(name, out h)) return false;
            using (h) h.Set();
            return true;
        }

        static bool Close(Process p)
        {
            try
            {
                if (Wake(QuitEvent) && p.WaitForExit(4000)) return true;
                // Versions before 3.1 can't be asked. Killing one is safe: it saves as you go,
                // and this version puts the game's files right as soon as it starts.
                p.Kill();
                return p.WaitForExit(4000);
            }
            catch (InvalidOperationException) { return true; }      // already gone
            catch (Win32Exception) { return false; }
        }

        /// Brings settings and saved crosshairs over from a folder an older version kept them in.
        public static void Adopt(string from, string to, bool ifNewer)
        {
            string a = Path.Combine(from, "settings.txt"), b = Path.Combine(to, "settings.txt");
            string la = Path.Combine(from, "saved-crosshairs.txt"), lb = Path.Combine(to, "saved-crosshairs.txt");
            try
            {
                Directory.CreateDirectory(to);
                if (!File.Exists(a) || string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase)) return;
                if (File.Exists(b) && !(ifNewer && File.GetLastWriteTimeUtc(a) > File.GetLastWriteTimeUtc(b))) return;
                File.Copy(a, b, true);
                if (!File.Exists(la)) return;
                var all = new List<string>(File.Exists(lb) ? File.ReadAllLines(lb) : new string[0]);
                foreach (string l in File.ReadAllLines(la)) if (!all.Contains(l)) all.Add(l);
                File.WriteAllLines(lb, all.ToArray());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
