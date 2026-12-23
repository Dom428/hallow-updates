// Hallow Updates - v1.2: download sizes and release-notes links, where winget can tell. For each winget-source row (not the Microsoft
// Store, not Hallow apps, not an id winget cut short) it asks "winget show --id <id> --exact --source <src> --version <new>" (read
// only, never an accept flag), reads the installer's URL and the manifest's Release Notes Url, then asks the download server for the
// file's size with ONE HEAD request (https only - nothing is downloaded). A size is shown only when the server says it; otherwise
// nothing is shown. v1.4: the manifest's own "Release Notes:" text too (the row's "What's new"). The HEAD request is behind ISizeProbe: tests and --snap use fakes; the real one refuses in test mode.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace HallowUpdates
{
    public class PkgDetails { public string InstallerUrl, ReleaseNotesUrl, ReleaseNotes; public long SizeBytes = -1; }   // v1.4: ReleaseNotes = the manifest's own text

    public interface ISizeProbe { long Size(string url); }   // -1 = not known

    public static class DetailsParse
    {
        // "winget show" text -> installer URL + release-notes URL (either may be missing)
        public static PkgDetails Show(string text)
        {
            var d = new PkgDetails();
            List<string> notes = null; bool inNotes = false;
            foreach (var l in WingetParse.Lines(text))
            {
                Match m;
                // v1.4: "Release Notes:" - on its own line and / or the indented lines under it, up to the next top-level "Key:" line
                if (inNotes)
                {
                    if (l.Length > 0 && !char.IsWhiteSpace(l[0]) && Regex.IsMatch(l, @"^[A-Za-z][A-Za-z ]{0,40}:(\s|$)")) inNotes = false;
                    else { notes.Add(l); continue; }
                }
                if (notes == null && (m = Regex.Match(l, @"^Release Notes:\s*(.*)$", RegexOptions.IgnoreCase)).Success)
                {
                    notes = new List<string>(); if (m.Groups[1].Value.Trim().Length > 0) notes.Add(m.Groups[1].Value); inNotes = true; continue;
                }
                if (d.InstallerUrl == null && (m = Regex.Match(l, @"^\s*Installer Url:\s*(\S+)\s*$", RegexOptions.IgnoreCase)).Success) d.InstallerUrl = Url(m.Groups[1].Value);
                else if (d.ReleaseNotesUrl == null && (m = Regex.Match(l, @"^\s*Release Notes Url:\s*(\S+)\s*$", RegexOptions.IgnoreCase)).Success) d.ReleaseNotesUrl = Url(m.Groups[1].Value);
            }
            if (notes != null)
            {
                // winget indents the notes under their key: take off the indent they share
                int ind = notes.Where(x => x.Trim().Length > 0).Select(x => x.Length - x.TrimStart().Length).DefaultIfEmpty(0).Min();
                notes = notes.Select(x => x.Length >= ind && x.Substring(0, ind).Trim().Length == 0 ? x.Substring(ind) : x.TrimStart()).ToList();
            }
            if (notes != null) { var t = string.Join("\n", notes).Trim(); if (t.Length > 0) d.ReleaseNotes = t.Length > 20000 ? t.Substring(0, 20000) : t; }
            return d;
        }
        // only well-formed http(s) links are kept
        static string Url(string s)
        {
            Uri u; return Uri.TryCreate(s.Trim(), UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) ? u.AbsoluteUri : null;
        }
        public static bool Wanted(Pkg p) { return p != null && !p.IsHallow && !p.IsStore && !p.IdCut && !string.IsNullOrEmpty(p.Id) && p.Section != Section.Pinned; }
        public static string Key(Pkg p) { return (p.Id ?? "") + "|" + (p.Available ?? ""); }
    }

    // one HEAD request for the Content-Length; https only, short timeout, no cookies, no body
    public class RealSizeProbe : ISizeProbe
    {
        public long Size(string url)
        {
            if (Paths.TestMode) throw new InvalidOperationException("no network in test mode");
            try
            {
                Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps) return -1;
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
                var rq = (HttpWebRequest)WebRequest.Create(u);
                rq.Method = "HEAD"; rq.AllowAutoRedirect = true; rq.MaximumAutomaticRedirections = 8; rq.Timeout = 8000; rq.ReadWriteTimeout = 8000;
                rq.UserAgent = "HallowUpdates/" + Program.Version; rq.Proxy = WebRequest.DefaultWebProxy;
                using (var rs = (HttpWebResponse)rq.GetResponse())
                {
                    if ((int)rs.StatusCode >= 300) return -1;
                    if ((rs.ContentType ?? "").StartsWith("text/html", StringComparison.OrdinalIgnoreCase)) return -1;   // a web page, not an installer
                    return rs.ContentLength > 0 ? rs.ContentLength : -1;
                }
            }
            catch { return -1; }
        }
    }

    public class FakeSizeProbe : ISizeProbe
    {
        public readonly Dictionary<string, long> Sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Asked = new List<string>();
        public long Size(string url) { lock (Asked) Asked.Add(url); long n; return url != null && Sizes.TryGetValue(url, out n) ? n : -1; }
    }
}
