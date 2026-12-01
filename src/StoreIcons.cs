// Hallow Updates - v1.3: Microsoft Store rows get the package's own logo. A Store app has no Uninstall entry; it is a Windows app
// package. Windows lists the user's packages (READ ONLY) under
//   HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages\<full name>
// with DisplayName (often "ms-resource:..." - resolved by Windows' SHLoadIndirectString) and PackageRootFolder. The logo is the
// <Properties><Logo> of the package's AppxManifest.xml, stored as scale / target-size variants ("StoreLogo.scale-200.png").
// A row matches a package by its exact display name, then by the name without versions / architecture / brackets; packages of the
// same app (one identity) are fine, two different apps with the same name are not (no icon). Nothing is run, nothing is written.
// Everything is behind IStorePackages: tests and --snap use fakes, and the real reader refuses in test mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;

namespace HallowUpdates
{
    public class StorePackage { public string FullName, Identity, DisplayName, Version, LogoPath; }
    public interface IStorePackages { List<StorePackage> Packages(); }

    public static class StoreIcons
    {
        // "Microsoft.WindowsCalculator_11.2607.0.0_x64__8wekyb3d8bbwe" -> identity "Microsoft.WindowsCalculator", version "11.2607.0.0"
        public static string IdentityOf(string fullName) { var f = fullName ?? ""; int i = f.IndexOf('_'); return i > 0 ? f.Substring(0, i) : f; }
        public static string VersionOf(string fullName) { var p = (fullName ?? "").Split('_'); return p.Length > 1 ? p[1] : null; }

        // a manifest's "ms-resource:" name as the string SHLoadIndirectString understands (null = it isn't one)
        public static string IndirectString(string fullName, string value)
        {
            var v = (value ?? "").Trim();
            if (!v.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(fullName)) return null;
            if (v.StartsWith("@{")) return v;
            var r = v.Substring("ms-resource:".Length);
            string uri;
            if (r.StartsWith("//")) uri = "ms-resource:" + r;                                          // already a full ms-resource://...
            else if (r.StartsWith("/")) uri = "ms-resource://" + IdentityOf(fullName) + r;              // "/Resources/AppName"
            else uri = "ms-resource://" + IdentityOf(fullName) + "/Resources/" + r;                     // "AppName"
            return "@{" + fullName + "?" + uri + "}";
        }

        // the display name and logo from an AppxManifest.xml (framework and resource packages have no logo for us: null)
        public static bool ParseManifest(string xml, out string displayName, out string logo)
        {
            displayName = null; logo = null;
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var sr = new StringReader(xml ?? "")) using (var xr = XmlReader.Create(sr, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) doc.Load(xr);
                var props = doc.DocumentElement == null ? null : doc.DocumentElement.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == "Properties");
                if (props == null) return false;
                Func<string, string> val = n => { var e = props.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x.LocalName == n); return e == null ? null : e.InnerText.Trim(); };
                if (string.Equals(val("Framework"), "true", StringComparison.OrdinalIgnoreCase) || string.Equals(val("ResourcePackage"), "true", StringComparison.OrdinalIgnoreCase)) return false;
                displayName = val("DisplayName"); logo = val("Logo");
                return !string.IsNullOrEmpty(logo);
            }
            catch { return false; }
        }

        // "Assets\StoreLogo.png" -> the file on disk: itself when it's there, else its best variant - the largest scale or the target
        // size closest above 48 px, never a high-contrast one. files = the names in that folder (tests give made-up ones).
        public static string ResolveLogo(string root, string logo, Func<string, IEnumerable<string>> filesIn)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(logo) || logo.Contains("..") || Path.IsPathRooted(logo)) return null;
            var rel = logo.Replace('/', '\\').TrimStart('\\');
            var full = Path.Combine(root, rel); var dir = Path.GetDirectoryName(full);
            var stem = Path.GetFileNameWithoutExtension(rel); var ext = Path.GetExtension(rel);
            List<string> names; try { names = (filesIn(dir) ?? new string[0]).ToList(); } catch { return null; }
            if (names.Any(n => string.Equals(n, Path.GetFileName(full), StringComparison.OrdinalIgnoreCase))) return full;
            string best = null; double bestScore = double.MaxValue;
            foreach (var n in names)
            {
                if (!n.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase) || !n.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) continue;
                var q = n.Substring(stem.Length + 1, n.Length - stem.Length - 1 - ext.Length).ToLowerInvariant();   // "scale-200", "targetsize-48_altform-unplated"
                if (q.Contains("contrast")) continue;
                double score;
                var m = Regex.Match(q, @"scale-(\d+)"); var t = Regex.Match(q, @"targetsize-(\d+)");
                if (t.Success) { var px = int.Parse(t.Groups[1].Value); score = px >= 48 ? px - 48 : 1000 + (48 - px); }
                else if (m.Success) score = 500 - int.Parse(m.Groups[1].Value) / 10.0;   // the bigger the scale the sharper (scale-200 = 100 px for a 50 px logo)
                else score = 900;
                if (q.Contains("altform")) score += 0.5;   // the plain one wins a tie
                if (score < bestScore) { bestScore = score; best = n; }
            }
            return best == null ? null : Path.Combine(dir, best);
        }

        static Version Ver(string v) { Version x; return Version.TryParse(v ?? "", out x) ? x : new Version(0, 0); }
        // the package of the same Store app, or null when there's none or it isn't clear which app it is
        public static StorePackage Match(Pkg p, List<StorePackage> packages)
        {
            if (p == null || p.IsHallow || !p.IsStore || string.IsNullOrEmpty(p.Name) || packages == null) return null;
            var withLogo = packages.Where(x => !string.IsNullOrEmpty(x.DisplayName) && !string.IsNullOrEmpty(x.LogoPath)).ToList();
            List<StorePackage> found;
            if (p.NameCut)
            {
                var prefix = p.Name.Trim().TrimEnd('…').TrimEnd();
                if (prefix.Length < 4) return null;
                found = withLogo.Where(x => x.DisplayName.Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            else
            {
                found = withLogo.Where(x => string.Equals(x.DisplayName.Trim(), p.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (found.Count == 0) { var n = AppIcons.Normalize(p.Name); found = n.Length < 2 ? new List<StorePackage>() : withLogo.Where(x => AppIcons.Normalize(x.DisplayName) == n).ToList(); }
            }
            if (found.Count == 0) return null;
            if (found.Select(x => x.Identity ?? IdentityOf(x.FullName)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) return null;   // two different apps: no guess
            // one app (an update may leave the old version listed for a while): the installed version if it's there, else the newest
            var same = found.FirstOrDefault(x => string.Equals(x.Version, (p.Version ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            return same ?? found.OrderByDescending(x => Ver(x.Version)).First();
        }
    }

    // the real list (read only). Refuses in test mode, so tests can never read this PC's apps.
    public class RealStorePackages : IStorePackages
    {
        const string KeyPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder outBuf, int size, IntPtr reserved);
        static string Resolve(string indirect)
        {
            try { var sb = new StringBuilder(512); return SHLoadIndirectString(indirect, sb, sb.Capacity, IntPtr.Zero) == 0 && sb.Length > 0 ? sb.ToString() : null; } catch { return null; }
        }
        public List<StorePackage> Packages()
        {
            if (Paths.TestMode) throw new InvalidOperationException("the real package list is never read in test mode");
            var list = new List<StorePackage>();
            using (var k = Registry.CurrentUser.OpenSubKey(KeyPath, false))
            {
                if (k == null) return list;
                foreach (var full in k.GetSubKeyNames())
                {
                    try
                    {
                        if (full.Contains("_neutral_~_")) continue;   // a resource bundle, not an app
                        string root;
                        using (var e = k.OpenSubKey(full, false)) root = e == null ? null : e.GetValue("PackageRootFolder") as string;
                        if (string.IsNullOrEmpty(root)) continue;
                        var mf = Path.Combine(root, "AppxManifest.xml"); if (!File.Exists(mf)) continue;
                        string name, logo; if (!StoreIcons.ParseManifest(File.ReadAllText(mf), out name, out logo)) continue;
                        var ind = StoreIcons.IndirectString(full, name); if (ind != null) name = Resolve(ind);
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        var path = StoreIcons.ResolveLogo(root, logo, d => Directory.Exists(d) ? Directory.GetFiles(d).Select(Path.GetFileName) : new string[0]);
                        if (path == null) continue;
                        list.Add(new StorePackage { FullName = full, Identity = StoreIcons.IdentityOf(full), DisplayName = name, Version = StoreIcons.VersionOf(full), LogoPath = path });
                    }
                    catch { }
                }
            }
            return list;
        }
    }

    // tests and --snap: made-up packages (their logo paths only reach FakeIconLoader, which draws an icon in code)
    public class FakeStorePackages : IStorePackages
    {
        public List<StorePackage> List = new List<StorePackage>(); public int Reads;
        public List<StorePackage> Packages() { Reads++; return List; }
    }
}
