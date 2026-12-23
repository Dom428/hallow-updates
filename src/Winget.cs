// Hallow Updates - everything about winget.exe (Windows' App Installer): finding it, the commands it is given, reading its
// "winget upgrade" table, spotting source / package agreements, and turning its exit codes and messages into results.
// v1.2: when the installed winget lists "--output json" for "upgrade" (found from "winget upgrade --help", read only) the JSON is
// read instead, and the table stays the fallback (also used whenever the JSON can't be read). Older wingets have no JSON for
// "upgrade", so the table is read by the header's column positions in DISPLAY cells (East
// Asian wide characters count two, like winget counts them), with a token fallback for rows that don't line up. It handles names
// winget cut short ("..."), the "x upgrades available" footer, the "explicit targeting" section, and the pins / unknown-version notes.
// SAFETY: Hallow Updates never adds --accept-source-agreements or --accept-package-agreements by itself - only the button the user
// clicks for one source / one package does (AcceptSourceArgs / UpgradeArgs(acceptPackage: true)). It never elevates: winget asks
// Windows for admin itself when a machine-wide installer needs it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowUpdates
{
    public enum Section { Normal, Explicit, Pinned }

    public class Pkg
    {
        public string Name, Id, Version, Available, Source;
        public Section Section;
        public long SizeBytes = -1;                 // winget's table has no size: -1 = not known
        public bool IsHallow; public string HallowName, Repo; public bool HallowNeedsWindow;
        public string ReleaseNotesUrl;              // v1.2: from "winget show" when the manifest has one
        public string ReleaseNotes;                 // v1.4: the manifest's own release-notes text (winget show), when it has some
        public bool NameCut { get { return Name != null && Name.EndsWith("…"); } }
        public bool IdCut { get { return Id != null && Id.EndsWith("…"); } }
        public bool UnknownVersion { get { return string.Equals(Version, "Unknown", StringComparison.OrdinalIgnoreCase); } }
        public bool IsStore { get { return string.Equals(Source, "msstore", StringComparison.OrdinalIgnoreCase); } }
        public string Key { get { return (IsHallow ? "hallow:" + HallowName : Id) ?? ""; } }
        public string SourceLabel { get { return IsHallow ? "Hallow" : SourceName(Source); } }
        // 1.2.1: a source as people read it - the Windows app installer's own catalog ("winget") and the Microsoft Store ("msstore")
        // get plain names; a source the user added keeps its own name. Display only: commands always use the real source name.
        public static string SourceName(string source)
        {
            if (string.IsNullOrEmpty(source) || string.Equals(source, "winget", StringComparison.OrdinalIgnoreCase)) return "App installer";
            return string.Equals(source, "msstore", StringComparison.OrdinalIgnoreCase) ? "Microsoft Store" : source;
        }
        public Pkg Copy() { return (Pkg)MemberwiseClone(); }
    }

    public class Agreement
    {
        public string Source, PackageId, PackageName, Text;
        public List<string> Links = new List<string>();
        public bool IsPackage { get { return PackageId != null; } }
    }

    public class ListResult
    {
        public List<Pkg> Items = new List<Pkg>();
        public int UnknownHidden, PinnedHidden;
        public bool NoUpdates, WingetMissing;
        public string Error;
        public Agreement SourceAgreement;
        public int ExitCode;
        public DateTime When = DateTime.Now;
        public bool FromJson;                       // v1.2: read from "upgrade --output json" (else the table)
    }

    // ---- running a program (behind an interface: tests and --snap use fakes; the real one refuses in test mode)
    public class RunOutput { public int ExitCode; public string Text = ""; public string StartError; }
    public interface IProcessRunner { RunOutput Run(string exe, string args, Action<string> line, int timeoutMs); }

    public class RealRunner : IProcessRunner
    {
        public RunOutput Run(string exe, string args, Action<string> line, int timeoutMs)
        {
            if (Paths.TestMode) throw new InvalidOperationException("the real runner is never used in test mode");
            var o = new RunOutput(); var sb = new StringBuilder(); var gate = new object();
            try
            {
                // UseShellExecute = false: this can never elevate. winget asks Windows for admin itself when an installer needs it.
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false) };
                using (var p = new Process { StartInfo = psi })
                {
                    DataReceivedEventHandler h = (s, e) => { if (e.Data == null) return; lock (gate) sb.Append(e.Data).Append('\n'); if (line != null) try { line(e.Data); } catch { } };
                    p.OutputDataReceived += h; p.ErrorDataReceived += h;
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs <= 0 ? -1 : timeoutMs)) { o.StartError = "no answer in time."; try { p.Kill(); } catch { } return o; }
                    p.WaitForExit();
                    o.ExitCode = p.ExitCode;
                }
            }
            catch (Exception e) { o.StartError = Crash.NoPaths(e.Message); }
            lock (gate) o.Text = sb.ToString();
            return o;
        }
    }

    public static class WingetCodes
    {
        public const int SourceAgreements = unchecked((int)0x8A150046), PackageAgreements = unchecked((int)0x8A150041), NoApplicationsFound = unchecked((int)0x8A150014),
            UpdateNotApplicable = unchecked((int)0x8A15002B), RequiresAdmin = unchecked((int)0x8A150019), CtrlSignal = unchecked((int)0x8A150005),
            DownloadFailed = unchecked((int)0x8A150008), HashMismatch = unchecked((int)0x8A150011), NoApplicableInstaller = unchecked((int)0x8A150010),
            StoreBlocked = unchecked((int)0x8A15001B), PackageIsPinned = unchecked((int)0x8A150068), InstallerFailed = unchecked((int)0x8A150006),
            InUse = unchecked((int)0x8A150101), InstallInProgress = unchecked((int)0x8A150102), FileInUse = unchecked((int)0x8A150103),
            DiskFull = unchecked((int)0x8A150105), NoNetwork = unchecked((int)0x8A150107), RebootToFinish = unchecked((int)0x8A150109),
            RebootForInstall = unchecked((int)0x8A15010A), RebootInitiated = unchecked((int)0x8A15010B), CancelledByUser = unchecked((int)0x8A15010C),
            BlockedByPolicy = unchecked((int)0x8A15010F), InUseByApp = unchecked((int)0x8A150111), UpgradeNotSupported = unchecked((int)0x8A150114),
            AccessDenied = unchecked((int)0x80070005), Cancelled = unchecked((int)0x800704C7), ElevationRequired = unchecked((int)0x800702E4);
        public static string Hex(int code) { return "0x" + code.ToString("X8"); }
    }

    public class Winget
    {
        public readonly IProcessRunner R; public string Exe;
        public const int ListTimeout = 5 * 60 * 1000;
        public Winget(IProcessRunner r, string exe) { R = r; Exe = exe; }

        // winget.exe: the App Installer alias in WindowsApps, else on PATH. null = not installed.
        public static string Find()
        {
            try
            {
                var a = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
                if (File.Exists(a)) return a;
                foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(d)) continue;
                    try { var f = Path.Combine(Environment.ExpandEnvironmentVariables(d.Trim().Trim('"')), "winget.exe"); if (File.Exists(f)) return f; } catch { }
                }
            }
            catch { }
            return null;
        }
        public const string MissingHelp = "Hallow Updates uses the Windows app installer, which comes with Windows' \"App Installer\". It isn't on this PC (or is switched off). " +
            "Open the Microsoft Store, search for \"App Installer\" (by Microsoft Corporation), and install or update it - then press Check again. Hallow Updates downloads nothing itself.";

        // ---- the commands (all built here, so tests can see exactly what is run)
        public static string ListArgs(string source, bool includeUnknown)
        {
            return "upgrade" + (source != null ? " --source " + Q(source) : "") + (includeUnknown ? " --include-unknown" : "") + " --disable-interactivity";
        }
        // ONLY after the user clicked "Accept" for this one source
        public static string AcceptSourceArgs(string source) { return "upgrade --source " + Q(source) + " --accept-source-agreements --disable-interactivity"; }
        public static string UpgradeArgs(Pkg p, bool acceptPackage)
        {
            if (p == null || string.IsNullOrEmpty(p.Id) || p.IdCut || p.IsHallow) throw new ArgumentException("no full winget id");
            return "upgrade --id " + Q(p.Id) + " --exact" + (string.IsNullOrEmpty(p.Source) ? "" : " --source " + Q(p.Source)) + (p.UnknownVersion ? " --include-unknown" : "") +
                " --silent --disable-interactivity" + (acceptPackage ? " --accept-package-agreements" : "");
        }
        // v1.2: the same list as JSON (only when winget's own help says "upgrade" has --output json)
        public static string ListJsonArgs(string source, bool includeUnknown)
        {
            return "upgrade --output json" + (source != null ? " --source " + Q(source) : "") + (includeUnknown ? " --include-unknown" : "") + " --disable-interactivity";
        }
        public const string HelpArgs = "upgrade --help";
        // v1.2: one app's manifest for its new version (read only) - the installer URL and the release-notes link
        public static string ShowArgs(Pkg p)
        {
            if (!DetailsParse.Wanted(p)) throw new ArgumentException("no full winget id");
            return "show --id " + Q(p.Id) + " --exact" + (string.IsNullOrEmpty(p.Source) ? "" : " --source " + Q(p.Source)) +
                (string.IsNullOrEmpty(p.Available) || p.Available.Contains("<") ? "" : " --version " + Q(p.Available)) + " --disable-interactivity";
        }
        public PkgDetails Show(Pkg p)
        {
            if (Exe == null || !DetailsParse.Wanted(p)) return null;
            var o = R.Run(Exe, ShowArgs(p), null, 60000);
            if (o.StartError != null || o.ExitCode != 0) return null;
            return DetailsParse.Show(o.Text);
        }
        public static string ExportArgs(string file) { return "export --output " + Q(file) + " --include-versions --disable-interactivity"; }
        static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "") + "\""; }

        public string VersionText()
        {
            if (Exe == null) return null;
            var o = R.Run(Exe, "--version", null, 20000);
            return o.StartError == null ? (o.Text ?? "").Trim() : null;
        }

        // v1.2: does this winget have JSON output for "upgrade"? null = not asked yet. Only a help line that names --output AND json counts
        // (so an "--output <file>" option could never be mistaken for it); if the JSON then can't be read, it is switched off for good.
        public bool? JsonSupport;
        public static bool HelpHasJson(string help)
        {
            return WingetParse.Lines(help).Any(l => Regex.IsMatch(l, @"^\s*(-\w\s*,\s*)?--output\b") && l.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0);
        }
        public void DetectJson()
        {
            if (Exe == null) { JsonSupport = false; return; }
            try { var o = R.Run(Exe, HelpArgs, null, 20000); JsonSupport = o.StartError == null && o.ExitCode == 0 && HelpHasJson(o.Text); }
            catch { JsonSupport = false; }
        }

        // the list of updates (read only). If a source wants its agreements accepted, the other sources are still listed (winget alone).
        public ListResult List(bool includeUnknown)
        {
            if (Exe == null) return new ListResult { WingetMissing = true };
            if (JsonSupport == true)
            {
                var oj = R.Run(Exe, ListJsonArgs(null, includeUnknown), null, ListTimeout);
                if (oj.StartError == null && WingetParse.SourceAgreement(oj.ExitCode, oj.Text) == null)
                {
                    var rj = WingetParse.UpgradeJson(oj.Text, oj.ExitCode, includeUnknown);
                    if (rj != null) return rj;
                    if (oj.ExitCode == 0) JsonSupport = false;   // it said it could, but this wasn't readable JSON: the table from now on
                }
                // agreements, errors and anything unclear: the table path below handles them as before
            }
            var o = R.Run(Exe, ListArgs(null, includeUnknown), null, ListTimeout);
            if (o.StartError != null) return new ListResult { Error = "The Windows app installer couldn't be started. Details: winget: " + o.StartError };
            var r = WingetParse.Upgrade(o.Text, o.ExitCode);
            if (r.SourceAgreement != null && !string.Equals(r.SourceAgreement.Source, "winget", StringComparison.OrdinalIgnoreCase))
            {
                var o2 = R.Run(Exe, ListArgs("winget", includeUnknown), null, ListTimeout);
                if (o2.StartError == null)
                {
                    var r2 = WingetParse.Upgrade(o2.Text, o2.ExitCode);
                    if (r2.SourceAgreement == null) { r2.SourceAgreement = r.SourceAgreement; r2.Error = r2.Items.Count == 0 && !r2.NoUpdates ? r2.Error : null; return r2; }
                }
            }
            return r;
        }
        // the user clicked Accept for this source: lists that source once with the accept flag (winget remembers it), nothing else
        public ListResult AcceptSource(string source)
        {
            if (Exe == null) return new ListResult { WingetMissing = true };
            var o = R.Run(Exe, AcceptSourceArgs(source), null, ListTimeout);
            if (o.StartError != null) return new ListResult { Error = "The Windows app installer couldn't be started. Details: winget: " + o.StartError };
            return WingetParse.Upgrade(o.Text, o.ExitCode);
        }
        public UpdateResult Upgrade(Pkg p, bool acceptPackage, Action<string> progress)
        {
            if (Exe == null) return new UpdateResult { Outcome = Outcome.Failed, Message = "The Windows app installer isn't on this PC." };
            if (p.IdCut) return new UpdateResult { Outcome = Outcome.Failed, Message = "The Windows app installer cut this app's id short, so it can't be targeted exactly. Update it in a terminal instead. Details: winget upgrade" };
            var o = R.Run(Exe, UpgradeArgs(p, acceptPackage), l => { var t = WingetParse.ProgressLine(l); if (t != null && progress != null) progress(t); }, 0);
            if (o.StartError != null) return new UpdateResult { Outcome = Outcome.Failed, Message = "The Windows app installer couldn't be started. Details: winget: " + o.StartError };
            return WingetParse.Classify(o.ExitCode, o.Text);
        }
        // full ids for rows whose id winget cut short: "winget export" (read only) lists every installed package's full id
        public void ResolveCutIds(List<Pkg> items)
        {
            var cut = items.Where(p => p.IdCut && !p.IsHallow).ToList(); if (cut.Count == 0 || Exe == null) return;
            var file = Path.Combine(Paths.LocalDir, "export-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
            try
            {
                Directory.CreateDirectory(Paths.LocalDir);
                var o = R.Run(Exe, ExportArgs(file), null, ListTimeout);
                if (o.StartError != null || !File.Exists(file)) return;
                WingetParse.ApplyFullIds(cut, WingetParse.ExportIds(File.ReadAllText(file)));
            }
            catch { }
            finally { try { if (File.Exists(file)) File.Delete(file); } catch { } }
        }
    }

    public static class WingetParse
    {
        // ---- display width (East Asian wide / fullwidth = 2 cells, combining marks = 0)
        public static int CellWidth(int cp)
        {
            if (cp == 0) return 0;
            if ((cp >= 0x0300 && cp <= 0x036F) || (cp >= 0x200B && cp <= 0x200F) || cp == 0xFE0F) return 0;
            if ((cp >= 0x1100 && cp <= 0x115F) || (cp >= 0x2E80 && cp <= 0x303E) || (cp >= 0x3041 && cp <= 0x33FF) || (cp >= 0x3400 && cp <= 0x4DBF) ||
                (cp >= 0x4E00 && cp <= 0x9FFF) || (cp >= 0xA000 && cp <= 0xA4CF) || (cp >= 0xAC00 && cp <= 0xD7A3) || (cp >= 0xF900 && cp <= 0xFAFF) ||
                (cp >= 0xFE30 && cp <= 0xFE4F) || (cp >= 0xFF00 && cp <= 0xFF60) || (cp >= 0xFFE0 && cp <= 0xFFE6) || (cp >= 0x1F300 && cp <= 0x1FAFF) || (cp >= 0x20000 && cp <= 0x3FFFD)) return 2;
            return 1;
        }
        public static int Width(string s)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                int cp = s[i];
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { cp = char.ConvertToUtf32(s[i], s[i + 1]); i++; }
                n += CellWidth(cp);
            }
            return n;
        }

        // the text in display cells [from, to) of a line (to < 0 = to the end)
        public static string Cells(string line, int from, int to)
        {
            var sb = new StringBuilder(); int cell = 0;
            for (int i = 0; i < line.Length; i++)
            {
                int start = i; int cp;
                if (char.IsHighSurrogate(line[i]) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1])) { cp = char.ConvertToUtf32(line[i], line[i + 1]); i++; } else cp = line[i];
                int w = CellWidth(cp);
                if (cell >= from && (to < 0 || cell < to)) sb.Append(line, start, i - start + 1);
                cell += w;   // a wide char crossing an edge stays with the column it starts in
            }
            return sb.ToString();
        }

        // lines as a terminal would show them: \r rewinds (spinner / progress), backspace deletes, VT escapes go
        public static List<string> Lines(string text)
        {
            var list = new List<string>();
            foreach (var raw0 in (text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                var raw = Regex.Replace(raw0, "\x1b\\[[0-9;?]*[A-Za-z]", "");
                var cr = raw.TrimEnd('\r').LastIndexOf('\r');
                if (cr >= 0) raw = raw.TrimEnd('\r').Substring(cr + 1);
                var sb = new StringBuilder();
                foreach (var ch in raw) { if (ch == '\b') { if (sb.Length > 0) sb.Length--; } else if (ch != '\r') sb.Append(ch); }
                var l = sb.ToString().TrimEnd();
                if (Regex.IsMatch(l, @"^\s*[-\\|/]\s*$")) continue;                       // a spinner frame
                if (l.IndexOf('█') >= 0 || l.IndexOf('▒') >= 0) continue;       // a progress bar
                list.Add(l);
            }
            return list;
        }
        static bool IsDashes(string l) { var t = l.Trim(); return t.Length >= 10 && t.All(c => c == '-'); }
        static readonly Regex IdLike = new Regex(@"^[^\s]+$");

        // column start cells from the header line ("Name   Id   Version   Available   Source")
        public static List<int> Columns(string header)
        {
            var cols = new List<int>(); int cell = 0; bool inWord = false;
            for (int i = 0; i < header.Length; i++)
            {
                int cp = header[i];
                if (char.IsHighSurrogate(header[i]) && i + 1 < header.Length) { cp = char.ConvertToUtf32(header[i], header[i + 1]); i++; }
                bool space = cp == ' ';
                if (!space && !inWord) cols.Add(cell);
                inWord = !space; cell += CellWidth(cp);
            }
            return cols;
        }

        public static ListResult Upgrade(string text, int exitCode)
        {
            var r = new ListResult { ExitCode = exitCode };
            var lines = Lines(text);
            var section = Section.Normal; bool anyTable = false;
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (i + 1 < lines.Count && IsDashes(lines[i + 1]) && Columns(l).Count >= 4)
                {
                    var cols = Columns(l); bool hasSource = cols.Count >= 5; anyTable = true;
                    int j = i + 2;
                    for (; j < lines.Count; j++)
                    {
                        var row = lines[j];
                        if (row.Trim().Length == 0) break;
                        var p = Row(row, cols, hasSource);
                        if (p == null) break;
                        p.Section = section; r.Items.Add(p);
                    }
                    i = j - 1; continue;
                }
                Note(l, r, ref section);
            }
            var all = string.Join("\n", lines);
            r.SourceAgreement = SourceAgreement(exitCode, text);
            if (!anyTable)
            {
                if (Regex.IsMatch(all, "No available upgrade found|No newer package versions are available|No installed package found matching input criteria", RegexOptions.IgnoreCase) ||
                    exitCode == WingetCodes.UpdateNotApplicable || exitCode == WingetCodes.NoApplicationsFound) r.NoUpdates = true;
                else if (r.SourceAgreement == null && exitCode != 0) r.Error = ErrorText(exitCode, lines);
                else if (r.SourceAgreement == null && r.UnknownHidden == 0 && r.PinnedHidden == 0 && lines.All(x => x.Trim().Length == 0)) r.NoUpdates = true;
            }
            return r;
        }
        // footers and section headings between tables
        static void Note(string l, ListResult r, ref Section section)
        {
            Match m;
            if ((m = Regex.Match(l, @"^\s*(\d+)\s+package\(s\) have version numbers that cannot be determined", RegexOptions.IgnoreCase)).Success) r.UnknownHidden += int.Parse(m.Groups[1].Value);
            else if ((m = Regex.Match(l, @"^\s*(\d+)\s+package\(s\) have pins that prevent upgrade", RegexOptions.IgnoreCase)).Success) r.PinnedHidden += int.Parse(m.Groups[1].Value);
            else if (l.IndexOf("explicit targeting", StringComparison.OrdinalIgnoreCase) >= 0) section = Section.Explicit;
            else if (Regex.IsMatch(l, @"\bpinned\b.*:\s*$", RegexOptions.IgnoreCase)) section = Section.Pinned;
        }
        static readonly Regex Footer = new Regex(@"^\s*\d+\s+\S.*\.\s*$");
        static Pkg Row(string row, List<int> cols, bool hasSource)
        {
            if (Footer.IsMatch(row) && Regex.IsMatch(row, @"^\s*\d+\s+(upgrades?|package\(s\)|packages?)\b", RegexOptions.IgnoreCase)) return null;
            Func<int, string> f = k => k >= cols.Count ? "" : Cells(row, cols[k], k + 1 < cols.Count ? cols[k + 1] : -1).Trim();
            var p = new Pkg { Name = f(0), Id = f(1), Version = f(2), Available = f(3), Source = hasSource ? f(4) : null };
            // every column ends in a space when the row lines up with the header (winget always leaves one); otherwise the cells are shifted
            // (a character winget measured differently) and the row is read by tokens instead
            bool aligned = true;
            for (int k = 1; k < Math.Min(cols.Count, hasSource ? 5 : 4); k++) { var before = Cells(row, cols[k] - 1, cols[k]); if (before.Length > 0 && before != " ") aligned = false; }
            if (aligned && Valid(p, hasSource)) return p;
            var t = Tokens(row, hasSource);
            return t != null && Valid(t, hasSource) ? t : null;
        }
        static bool Valid(Pkg p, bool hasSource)
        {
            return p.Name.Length > 0 && p.Id.Length > 0 && IdLike.IsMatch(p.Id) && p.Version.Length > 0 && p.Available.Length > 0 && !p.Available.Contains(" ") &&
                (!hasSource || (p.Source.Length > 0 && IdLike.IsMatch(p.Source)));
        }
        // fallback: from the right - [Source] Available Version(may be "< 1.2") Id, the rest is the name
        static Pkg Tokens(string row, bool hasSource)
        {
            var t = row.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            int need = hasSource ? 5 : 4; if (t.Count < need) return null;
            int k = t.Count - 1; var p = new Pkg();
            if (hasSource) p.Source = t[k--];
            p.Available = t[k--]; p.Version = t[k--];
            if (k >= 1 && (t[k] == "<" || t[k] == ">")) p.Version = t[k--] + " " + p.Version;
            if (k < 1) return null;
            p.Id = t[k--]; p.Name = string.Join(" ", t.Take(k + 1));
            return p;
        }
        static string ErrorText(int exit, List<string> lines)
        {
            var hex = Regex.Match(string.Join("\n", lines), @"0x[0-9a-fA-F]{8}\s*:\s*(.+)");
            var msg = hex.Success ? hex.Groups[1].Value.Trim() : lines.Where(x => x.Trim().Length > 0).Select(x => x.Trim()).LastOrDefault();
            return "The Windows app installer couldn't list updates. Details: winget" + (msg != null ? ": " + Crash.NoPaths(msg) : "") + " (" + WingetCodes.Hex(exit) + ").";
        }

        // ---- agreements
        public static Agreement SourceAgreement(int exit, string text)
        {
            var lines = Lines(text);
            int start = lines.FindIndex(l => Regex.IsMatch(l, @"source requires that you view the following agreements", RegexOptions.IgnoreCase));
            bool said = exit == WingetCodes.SourceAgreements || lines.Any(l => Regex.IsMatch(l, "source agreements were not agreed", RegexOptions.IgnoreCase));
            if (start < 0 && !said) return null;
            var a = new Agreement { Source = "msstore" };
            if (start >= 0)
            {
                var m = Regex.Match(lines[start], "[`'\"‘“]?([A-Za-z0-9._-]+)[`'\"’”]?\\s+source requires", RegexOptions.IgnoreCase);
                if (m.Success) a.Source = m.Groups[1].Value;
                var block = new List<string>();
                for (int i = start; i < lines.Count; i++)
                {
                    var l = lines[i];
                    if (i > start && Regex.IsMatch(l, "Do you agree|were not agreed|Operation cancelled", RegexOptions.IgnoreCase)) break;
                    block.Add(l);
                }
                a.Text = string.Join("\n", block).Trim();
            }
            else a.Text = "The Windows app installer says the source agreements haven't been accepted yet.";
            foreach (Match u in Regex.Matches(a.Text, @"https?://[^\s""')]+")) a.Links.Add(u.Value.TrimEnd('.', ','));
            return a;
        }
        public static Agreement PackageAgreement(int exit, string text)
        {
            var lines = Lines(text);
            bool said = exit == WingetCodes.PackageAgreements || lines.Any(l => Regex.IsMatch(l, "Package agreements were not agreed", RegexOptions.IgnoreCase));
            if (!said) return null;
            var a = new Agreement();
            var found = lines.Select(l => Regex.Match(l, @"^Found (.+?) \[([^\]]+)\]")).FirstOrDefault(m => m.Success);
            if (found != null) { a.PackageName = found.Groups[1].Value.Trim(); a.PackageId = found.Groups[2].Value.Trim(); } else a.PackageId = "";
            int start = lines.FindIndex(l => l.StartsWith("Agreements for", StringComparison.OrdinalIgnoreCase));
            if (start < 0) start = lines.FindIndex(l => l.IndexOf("licensed to you by its owner", StringComparison.OrdinalIgnoreCase) >= 0);
            var block = new List<string>();
            if (start >= 0) for (int i = start; i < lines.Count; i++) { if (Regex.IsMatch(lines[i], "were not agreed|Do you agree", RegexOptions.IgnoreCase)) break; block.Add(lines[i]); }
            a.Text = block.Count > 0 ? string.Join("\n", block).Trim() : "This package asks you to accept its license agreements before it is installed.";
            foreach (Match u in Regex.Matches(a.Text, @"https?://[^\s""')]+")) a.Links.Add(u.Value.TrimEnd('.', ','));
            return a;
        }

        // ---- a line of upgrade output as live progress text (null = nothing worth showing)
        public static string ProgressLine(string raw)
        {
            if (raw == null) return null;
            var t = raw; var cr = t.TrimEnd('\r').LastIndexOf('\r'); if (cr >= 0) t = t.Substring(cr + 1);
            t = Regex.Replace(t, "\x1b\\[[0-9;?]*[A-Za-z]", "").Trim();
            if (t.Length == 0 || Regex.IsMatch(t, @"^[-\\|/]$")) return null;
            var bar = Regex.Match(t, @"[█▒]+\s*(.+)$");
            if (bar.Success) return "Downloading " + bar.Groups[1].Value.Trim();
            if (t.StartsWith("Downloading ", StringComparison.OrdinalIgnoreCase)) return "Downloading...";
            if (t.IndexOf("licensed to you by its owner", StringComparison.OrdinalIgnoreCase) >= 0 || t.StartsWith("Microsoft is not responsible", StringComparison.OrdinalIgnoreCase)) return null;
            if (t.StartsWith("Starting package install", StringComparison.OrdinalIgnoreCase)) return "Installing (Windows may ask for admin)...";
            if (t.StartsWith("Successfully verified installer hash", StringComparison.OrdinalIgnoreCase)) return "Download checked";
            return Crash.NoPaths(t.Length > 140 ? t.Substring(0, 140) + "…" : t);
        }

        // ---- what happened to one upgrade
        // 1.4.1: never "up to date" - winget offered the version, then said it doesn't apply to this copy (nothing was installed)
        public const string NotApplicableText = "Nothing was installed - the Windows app installer offers this version but says it doesn't apply to the copy on this PC. Apps like this often update themselves: open the app to check.";
        public static UpdateResult Classify(int exit, string text)
        {
            var lines = Lines(text);
            var all = string.Join("\n", lines);
            var r = new UpdateResult { ExitCode = exit, Message = LastMessage(lines) };
            Func<string, bool> says = rx => Regex.IsMatch(all, rx, RegexOptions.IgnoreCase);
            var pa = PackageAgreement(exit, text); if (pa != null) { r.Outcome = Outcome.PackageAgreement; r.Agreement = pa; r.Message = "This app asks you to accept its license first."; return r; }
            var sa = exit == WingetCodes.SourceAgreements || says("source agreements were not agreed") ? SourceAgreement(exit, text) : null;
            if (sa != null) { r.Outcome = Outcome.SourceAgreement; r.Agreement = sa; r.Message = "The " + Pkg.SourceName(sa.Source) + " source asks you to accept its agreements first."; return r; }
            if (exit == WingetCodes.RebootToFinish || exit == WingetCodes.RebootInitiated || (exit == 0 && says("Restart your PC to finish"))) { r.Outcome = Outcome.OkRestart; r.Message = "Updated - restart Windows to finish."; return r; }
            if (exit == 0) { r.Outcome = Outcome.Ok; r.Message = says("Successfully installed") ? "Updated." : r.Message ?? "Updated."; return r; }
            if (exit == WingetCodes.UpdateNotApplicable || exit == WingetCodes.NoApplicationsFound || says("No applicable upgrade found|No available upgrade found|No newer package versions"))
            { r.Outcome = Outcome.NotApplicable; r.Message = NotApplicableText; return r; }
            if (exit == WingetCodes.Cancelled || says("operation was canceled by the user|The operation was cancelled by the user"))
            { r.Outcome = Outcome.AdminDeclined; r.Message = "Windows' admin prompt was declined, so it wasn't updated."; return r; }
            if (exit == WingetCodes.RequiresAdmin || exit == WingetCodes.AccessDenied || exit == WingetCodes.ElevationRequired || says("requires administrator|Access is denied|administrator privileges"))
            { r.Outcome = Outcome.NeedsAdmin; r.Message = "Needs admin: this installer works machine-wide. Run it again and accept Windows' admin prompt (Hallow Updates never elevates by itself)."; return r; }
            if (exit == WingetCodes.InUse || exit == WingetCodes.FileInUse || exit == WingetCodes.InUseByApp || says("currently running|being used"))
            { r.Outcome = Outcome.InUse; r.Message = "The app is open - close it and try again."; return r; }
            if (exit == WingetCodes.PackageIsPinned || says("pin that prevents upgrade")) { r.Outcome = Outcome.Pinned; r.Message = "Pinned in the Windows app installer - not updated. Details: winget pin"; return r; }
            if (exit == WingetCodes.CtrlSignal || exit == WingetCodes.CancelledByUser) { r.Outcome = Outcome.Cancelled; r.Message = "Cancelled."; return r; }
            if (exit == WingetCodes.NoNetwork || exit == WingetCodes.DownloadFailed) { r.Outcome = Outcome.Failed; r.Message = "The download failed - check the internet connection and try again."; return r; }
            if (exit == WingetCodes.RebootForInstall) { r.Outcome = Outcome.Failed; r.Message = "Restart Windows, then try again."; return r; }
            r.Outcome = Outcome.Failed;
            if (string.IsNullOrEmpty(r.Message)) r.Message = "The Windows app installer stopped. Details: winget " + WingetCodes.Hex(exit) + ".";
            else if (exit != 0 && r.Message.IndexOf("0x", StringComparison.OrdinalIgnoreCase) < 0 && !Regex.IsMatch(r.Message, @"exit code:?\s*-?\d+")) r.Message += " (" + WingetCodes.Hex(exit) + ")";
            return r;
        }
        static string LastMessage(List<string> lines)
        {
            var l = lines.Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("Downloading ") && !x.StartsWith("Found ") && !Regex.IsMatch(x, @"^[-\\|/]$")).LastOrDefault();
            return l == null ? null : Crash.NoPaths(l);
        }

        // ---- v1.2: "winget upgrade --output json". The exact shape isn't fixed yet, so this reads what a winget JSON list reasonably looks
        // like: an array of packages, or an object holding one ("Upgrades" / "Packages" / "Data" / "Items" / "Results"), or "Sources":
        // [{ "SourceName", "Packages": [...] }]. Keys are matched without case: Name / PackageName, Id / PackageIdentifier, Version /
        // InstalledVersion, Available / AvailableVersion, Source / SourceName, RequireExplicitUpgrade / Explicit, Pinned / PinType.
        // null = not JSON / not a list this understands (the caller falls back to the table).
        public static ListResult UpgradeJson(string text, int exitCode, bool includeUnknown)
        {
            if (exitCode != 0 || string.IsNullOrWhiteSpace(text)) return null;
            int a = text.IndexOf('{'), b = text.IndexOf('[');
            int start = a < 0 ? b : b < 0 ? a : Math.Min(a, b); if (start < 0) return null;
            object root;
            try { root = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.DeserializeObject(text.Substring(start).Trim()); }
            catch { return null; }
            var r = new ListResult { ExitCode = exitCode, FromJson = true };
            var found = new List<KeyValuePair<Dictionary<string, object>, string>>();
            if (!Collect(root, null, found, 0)) return null;
            foreach (var kv in found)
            {
                var d = kv.Key;
                Func<string[], string> s = keys => { foreach (var k in keys) { var v = Get(d, k); if (v != null && !(v is Dictionary<string, object>) && !(v is object[])) return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture).Trim(); } return null; };
                Func<string[], bool> flag = keys => { foreach (var k in keys) { var v = Get(d, k); if (v is bool) return (bool)v; var t = v as string; if (t != null && t.Length > 0 && !t.Equals("false", StringComparison.OrdinalIgnoreCase) && !t.Equals("none", StringComparison.OrdinalIgnoreCase)) return true; } return false; };
                var p = new Pkg { Name = s(new[] { "Name", "PackageName" }), Id = s(new[] { "Id", "PackageIdentifier", "PackageId" }), Version = s(new[] { "Version", "InstalledVersion" }),
                    Available = s(new[] { "Available", "AvailableVersion", "LatestVersion" }), Source = s(new[] { "Source", "SourceName" }) ?? kv.Value };
                if (string.IsNullOrEmpty(p.Id) || string.IsNullOrEmpty(p.Available)) continue;
                if (string.IsNullOrEmpty(p.Name)) p.Name = p.Id;
                if (string.IsNullOrEmpty(p.Version)) p.Version = "Unknown";
                if (flag(new[] { "Pinned", "IsPinned", "PinType" })) { r.PinnedHidden++; continue; }
                if (p.UnknownVersion && !includeUnknown) { r.UnknownHidden++; continue; }
                if (flag(new[] { "RequireExplicitUpgrade", "RequiresExplicitUpgrade", "ExplicitTargeting", "Explicit" })) p.Section = Section.Explicit;
                r.Items.Add(p);
            }
            r.NoUpdates = r.Items.Count == 0 && r.UnknownHidden == 0 && r.PinnedHidden == 0;
            return r;
        }
        static object Get(Dictionary<string, object> d, string key)
        {
            foreach (var kv in d) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }
        static bool IsPackage(Dictionary<string, object> d) { return Get(d, "Id") != null || Get(d, "PackageIdentifier") != null || Get(d, "PackageId") != null; }
        // true when a package list was found (an empty one counts)
        static bool Collect(object node, string source, List<KeyValuePair<Dictionary<string, object>, string>> into, int depth)
        {
            if (depth > 4) return false;
            var arr = node as object[];
            if (arr != null)
            {
                bool any = false;
                foreach (var x in arr)
                {
                    var d = x as Dictionary<string, object>; if (d == null) continue;
                    if (IsPackage(d)) { into.Add(new KeyValuePair<Dictionary<string, object>, string>(d, source)); any = true; }
                    else if (Collect(d, source, into, depth + 1)) any = true;
                }
                return any || arr.Length == 0;
            }
            var o = node as Dictionary<string, object>; if (o == null) return false;
            var src = (Get(o, "SourceName") ?? Get(o, "Source")) as string ?? source;
            foreach (var k in new[] { "Upgrades", "Packages", "Data", "Items", "Results", "Sources" })
            {
                var v = Get(o, k); if (v is object[] && Collect(v, src, into, depth + 1)) return true;
            }
            return false;
        }

        // ---- "winget export" JSON: Sources[].Packages[].PackageIdentifier
        public static List<string> ExportIds(string json)
        {
            var ids = new List<string>();
            foreach (Match m in Regex.Matches(json ?? "", "\"PackageIdentifier\"\\s*:\\s*\"([^\"]+)\"")) ids.Add(m.Groups[1].Value);
            return ids;
        }
        // a cut id ("Contoso.VeryLongApplicationNa...") gets the one full id that starts with it; none or several = left as it is
        public static void ApplyFullIds(List<Pkg> cut, List<string> ids)
        {
            foreach (var p in cut)
            {
                var prefix = p.Id.TrimEnd('…');
                var m = ids.Where(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (m.Count == 1) p.Id = m[0];
            }
        }
    }
}
