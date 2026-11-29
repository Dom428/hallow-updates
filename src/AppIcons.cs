// Hallow Updates - v1.2: real app icons on the rows. A winget row is matched to the same app's entry under Windows' Uninstall keys
// (HKLM / HKCU ...\CurrentVersion\Uninstall, 64- and 32-bit views - READ ONLY, never written) by its display name (exact, then without
// versions / architecture / brackets, then the prefix of a name winget cut short), with the installed version breaking ties. Its
// DisplayIcon ("C:\...\app.exe,0", "app.ico", "%SystemRoot%\...dll,-101") is loaded from that file. No match or no icon = the letter tile.
// Everything is behind IUninstallSource / IIconLoader: tests and --snap use fakes; the real registry reader refuses in test mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace HallowUpdates
{
    public class UninstallEntry { public string DisplayName, DisplayIcon, DisplayVersion, KeyName; }
    public interface IUninstallSource { List<UninstallEntry> Entries(); }
    public interface IIconLoader { ImageSource Load(string path, int index, int size); }

    public static class AppIcons
    {
        public const int Size = 48;   // pixels loaded (the tile is 28-30 px; 48 stays sharp at 150 %)

        // "\"C:\x\app.exe\",0" / "C:\x\app.ico" / "%SystemRoot%\system32\x.dll,-101" -> path + index (null = nothing usable)
        public static string ParseDisplayIcon(string value, out int index)
        {
            index = 0;
            var v = (value ?? "").Trim(); if (v.Length == 0) return null;
            string path;
            if (v.StartsWith("\""))
            {
                int end = v.IndexOf('"', 1); if (end < 0) return null;
                path = v.Substring(1, end - 1); var rest = v.Substring(end + 1).Trim();
                if (rest.StartsWith(",")) int.TryParse(rest.Substring(1).Trim(), out index);
            }
            else
            {
                var m = Regex.Match(v, @"^(.*?),\s*(-?\d+)\s*$");
                if (m.Success) { path = m.Groups[1].Value.Trim(); int.TryParse(m.Groups[2].Value, out index); } else path = v;
            }
            path = path.Trim().Trim('"');
            try { path = Environment.ExpandEnvironmentVariables(path); } catch { }
            return path.Length == 0 ? null : path;
        }

        // a name without versions, architecture, brackets, (R)/(TM) and punctuation: "Mozilla Firefox (x64 en-US)" -> "mozilla firefox"
        public static string Normalize(string name)
        {
            var s = (name ?? "").ToLowerInvariant().Replace("…", " ").Replace("®", " ").Replace("™", " ");
            s = Regex.Replace(s, @"\([^)]*\)|\[[^\]]*\]", " ");
            s = Regex.Replace(s, @"\bv?\d+(\.\d+)+\b", " ");
            s = Regex.Replace(s, @"\b(x64|x86|amd64|arm64|64-bit|32-bit|64 bit|32 bit|win64|win32)\b", " ");
            s = Regex.Replace(s, @"[^\p{L}\p{N}+#]+", " ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        // the Uninstall entry of the same app, or null when there's none or it isn't clear which one
        public static UninstallEntry Match(Pkg p, List<UninstallEntry> entries)
        {
            if (p == null || p.IsHallow || string.IsNullOrEmpty(p.Name) || entries == null) return null;
            var withIcon = entries.Where(e => !string.IsNullOrEmpty(e.DisplayName) && !string.IsNullOrEmpty(e.DisplayIcon)).ToList();
            var name = p.Name.Trim();
            List<UninstallEntry> found;
            if (p.NameCut)
            {
                var prefix = name.TrimEnd('…').TrimEnd();
                if (prefix.Length < 4) return null;
                found = withIcon.Where(e => e.DisplayName.Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            else
            {
                found = withIcon.Where(e => string.Equals(e.DisplayName.Trim(), name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (found.Count == 0)
                {
                    var n = Normalize(name);
                    found = n.Length < 2 ? new List<UninstallEntry>() : withIcon.Where(e => Normalize(e.DisplayName) == n).ToList();
                }
            }
            return Pick(found, p.Version);
        }
        static UninstallEntry Pick(List<UninstallEntry> found, string version)
        {
            if (found.Count == 0) return null;
            if (found.Count == 1) return found[0];
            var v = (version ?? "").TrimStart('<', '>', ' ');
            var same = found.Where(e => !string.IsNullOrEmpty(e.DisplayVersion) && string.Equals(e.DisplayVersion.Trim(), v, StringComparison.OrdinalIgnoreCase)).ToList();
            if (same.Count >= 1) found = same;
            // several left: fine when they all point at the same icon (one app registered twice), otherwise it isn't clear
            return found.Select(e => Key(e.DisplayIcon)).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? found[0] : null;
        }
        static string Key(string displayIcon) { int i; var p = ParseDisplayIcon(displayIcon, out i); return (p ?? "") + "|" + i; }
    }

    // the real Uninstall keys (read only). Refuses in test mode, so tests can never read this PC's installed apps.
    public class RealUninstall : IUninstallSource
    {
        const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        public List<UninstallEntry> Entries()
        {
            if (Paths.TestMode) throw new InvalidOperationException("the real registry is never read in test mode");
            var list = new List<UninstallEntry>();
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (var root = RegistryKey.OpenBaseKey(hive, view))
                        using (var k = root.OpenSubKey(KeyPath, false))
                        {
                            if (k == null) continue;
                            foreach (var sub in k.GetSubKeyNames())
                            {
                                try
                                {
                                    using (var e = k.OpenSubKey(sub, false))
                                    {
                                        if (e == null) continue;
                                        var name = e.GetValue("DisplayName") as string; var icon = e.GetValue("DisplayIcon") as string;
                                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(icon)) continue;
                                        list.Add(new UninstallEntry { DisplayName = name, DisplayIcon = icon, DisplayVersion = e.GetValue("DisplayVersion") as string, KeyName = sub });
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            return list;
        }
    }

    // loads an icon from an .ico / image file, or by index (or -resource id) from an .exe / .dll - read only; nothing is run
    public class RealIconLoader : IIconLoader
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint n, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint n);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        public ImageSource Load(string path, int index, int size)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                if (ext == ".ico" || ext == ".png" || ext == ".bmp")
                {
                    var d = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var f = d.Frames.OrderBy(x => Math.Abs(x.PixelWidth - size) + (x.PixelWidth < size ? 1000 : 0)).FirstOrDefault();
                    if (f == null) return null; f.Freeze(); return f;
                }
                var h = new IntPtr[1]; IntPtr hi = IntPtr.Zero;
                if (index >= 0) { var ids = new uint[1]; if (PrivateExtractIcons(path, index, size, size, h, ids, 1, 0) >= 1 && h[0] != IntPtr.Zero && h[0] != new IntPtr(-1)) hi = h[0]; }
                if (hi == IntPtr.Zero) { var small = new IntPtr[1]; if (ExtractIconEx(path, index, h, small, 1) >= 1) { hi = h[0]; if (small[0] != IntPtr.Zero) DestroyIcon(small[0]); } }
                if (hi == IntPtr.Zero) return null;
                try { var bs = Imaging.CreateBitmapSourceFromHIcon(hi, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); bs.Freeze(); return bs; }
                finally { DestroyIcon(hi); }
            }
            catch { return null; }
        }
    }

    // tests and --snap: made-up Uninstall entries, and icons drawn in code for made-up paths (no file is opened)
    public class FakeUninstall : IUninstallSource
    {
        public List<UninstallEntry> List = new List<UninstallEntry>(); public int Reads;
        public List<UninstallEntry> Entries() { Reads++; return List; }
    }
    public class FakeIconLoader : IIconLoader
    {
        public readonly List<string> Loaded = new List<string>();
        public ImageSource Load(string path, int index, int size)
        {
            lock (Loaded) Loaded.Add(path + "|" + index);
            if (path == null || path.IndexOf("missing", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            // a soft rounded square in a colour from the path, with a white mark - clearly "an icon", not the letter tile
            var h = Math.Abs(path.ToLowerInvariant().GetHashCode());
            var hues = new[] { "#E8743B", "#3B8BE8", "#2FA572", "#8A5CE0", "#D9466F", "#2BA3B8" };
            var c = (Color)ColorConverter.ConvertFromString(hues[h % hues.Length]);
            var g = new DrawingGroup();
            var bg = new LinearGradientBrush(Color.FromRgb((byte)Math.Min(255, c.R + 40), (byte)Math.Min(255, c.G + 40), (byte)Math.Min(255, c.B + 40)), c, 90);
            g.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, 48, 48), 11, 11)));
            Geometry mark;
            switch (h / 7 % 3)
            {
                case 0: mark = new EllipseGeometry(new Point(24, 24), 11, 11); break;
                case 1: mark = Geometry.Parse("M24,11 L37,35 L11,35 Z"); break;
                default: mark = new RectangleGeometry(new Rect(14, 14, 20, 20), 4, 4); break;
            }
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0xF0, 255, 255, 255)), null, mark));
            var img = new DrawingImage(g); img.Freeze(); return img;
        }
    }
}
