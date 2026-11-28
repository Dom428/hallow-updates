// Hallow Updates - the Hallow apps' own updates, through Hallow Setup (it knows each app's GitHub release and installed version):
//   HallowSetup.exe --list --check --json --out <file>    which Hallow apps have a newer release (read only)
//   HallowSetup.exe --update <App> --quiet --out <file>   updates one (Setup downloads from the app's own GitHub releases and checks
//                                                         GitHub's SHA-256; exit 0 ok, 1 failed, 2 unknown / not installed,
//                                                         3 needs Setup's window (Hallow Toolkit installs as admin), 4 installer busy)
// Without Hallow Setup the section is simply not shown. Hallow Updates itself is left out: Settings > About updates it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace HallowUpdates
{
    public interface IHallowSource
    {
        bool Available { get; }
        string ListJson();                                            // null = couldn't ask
        UpdateResult Update(string name, Action<string> progress);
    }

    public static class HallowApps
    {
        // where Hallow Setup usually is: installed by itself, or unpacked in Downloads
        public static List<string> Candidates()
        {
            var list = new List<string>();
            Action<string> add = p => { if (!string.IsNullOrEmpty(p)) list.Add(p); };
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            add(Path.Combine(local, @"Programs\Hallow Setup\HallowSetup.exe"));
            add(Path.Combine(home, @"Downloads\Hallow.Setup\Hallow Setup\HallowSetup.exe"));
            add(Path.Combine(home, @"Downloads\Hallow Setup\HallowSetup.exe"));
            add(Path.Combine(home, @"Downloads\Hallow.Setup\HallowSetup.exe"));
            add(Path.Combine(home, @"Desktop\Hallow Setup\HallowSetup.exe"));
            return list;
        }
        public static string FindSetup() { try { return Candidates().FirstOrDefault(File.Exists); } catch { return null; } }

        // Setup's JSON -> the installed Hallow apps with a newer release
        public static List<Pkg> FromSetupJson(string json, out string error)
        {
            error = null; var list = new List<Pkg>();
            if (string.IsNullOrWhiteSpace(json)) { error = "Hallow Setup didn't answer."; return list; }
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object items; if (d == null || !d.TryGetValue("items", out items) || !(items is System.Collections.IEnumerable)) { error = "Hallow Setup's list wasn't readable."; return list; }
                foreach (var o in (System.Collections.IEnumerable)items)
                {
                    var i = o as Dictionary<string, object>; if (i == null) continue;
                    Func<string, string> s = k => { object v; return i.TryGetValue(k, out v) && v != null ? v.ToString() : null; };
                    Func<string, bool> b = k => { object v; return i.TryGetValue(k, out v) && v is bool && (bool)v; };
                    var name = s("name"); if (string.IsNullOrEmpty(name) || name.Equals("Updates", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!b("installed") || !b("updateAvailable") || !b("installable")) continue;
                    list.Add(new Pkg { IsHallow = true, HallowName = name, Name = s("title") ?? "Hallow " + name, Id = "Hallow." + name, Version = s("version") ?? "?", Available = s("latest") ?? "?",
                        Source = "hallow", Repo = s("repo"), HallowNeedsWindow = b("needsAdmin") || string.Equals(s("kind"), "toolkit", StringComparison.OrdinalIgnoreCase) });
                }
            }
            catch { error = "Hallow Setup's list wasn't readable."; }
            return list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static UpdateResult FromSetupExit(int exit, string text)
        {
            var msg = (text ?? "").Trim(); if (msg.StartsWith("ok ")) msg = msg.Substring(3); else if (msg.StartsWith("error ")) msg = msg.Substring(6);
            msg = Crash.NoPaths(msg.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x.Length > 0) ?? "");
            switch (exit)
            {
                case 0: return new UpdateResult { Outcome = Outcome.Ok, ExitCode = 0, Message = msg.Length > 0 ? msg : "Updated." };
                case 2: return new UpdateResult { Outcome = Outcome.NotApplicable, ExitCode = 2, Message = "Hallow Setup says it isn't installed (any more)." };
                case 3: return new UpdateResult { Outcome = Outcome.NeedsAdmin, ExitCode = 3, Message = "This one installs as admin - open Hallow Setup to update it." };
                case 4: return new UpdateResult { Outcome = Outcome.InUse, ExitCode = 4, Message = "Another Hallow install is still running - try again in a moment." };
                default: return new UpdateResult { Outcome = Outcome.Failed, ExitCode = exit, Message = msg.Length > 0 ? msg : "Hallow Setup couldn't update it." };
            }
        }
    }

    public class RealHallowSource : IHallowSource
    {
        readonly IProcessRunner r; public readonly string Exe;
        public RealHallowSource(IProcessRunner runner, string exe) { r = runner; Exe = exe; }
        public bool Available { get { return Exe != null && File.Exists(Exe); } }
        string Temp() { Directory.CreateDirectory(Paths.LocalDir); return Path.Combine(Paths.LocalDir, "setup-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt"); }
        public string ListJson()
        {
            if (!Available) return null;
            var f = Temp();
            try
            {
                var o = r.Run(Exe, "--list --check --json --out \"" + f + "\"", null, 120000);
                if (File.Exists(f)) return File.ReadAllText(f);
                return o.StartError == null && (o.Text ?? "").TrimStart().StartsWith("{") ? o.Text : null;
            }
            catch { return null; }
            finally { try { if (File.Exists(f)) File.Delete(f); } catch { } }
        }
        public UpdateResult Update(string name, Action<string> progress)
        {
            if (!Available) return new UpdateResult { Outcome = Outcome.Failed, Message = "Hallow Setup isn't there any more." };
            var f = Temp();
            try
            {
                if (progress != null) progress("Hallow Setup is downloading and installing...");
                var o = r.Run(Exe, "--update " + name + " --quiet --out \"" + f + "\"", null, 15 * 60 * 1000);
                if (o.StartError != null) return new UpdateResult { Outcome = Outcome.Failed, Message = "Hallow Setup couldn't be started: " + o.StartError };
                return HallowApps.FromSetupExit(o.ExitCode, File.Exists(f) ? File.ReadAllText(f) : o.Text);
            }
            finally { try { if (File.Exists(f)) File.Delete(f); } catch { } }
        }
    }
}
