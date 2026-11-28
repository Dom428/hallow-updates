// Hallow Updates - fakes for tests, test mode (HALLOW_UPDATES_TESTDIR) and --snap: a scripted winget, a made-up Hallow Setup and a
// game switch. Nothing here starts a real program.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HallowUpdates
{
    // answers by the first rule whose text is in the arguments; every call is logged (tests check exactly what would have been run)
    public class FakeRunner : IProcessRunner
    {
        public class Rule { public string Match; public Func<RunOutput> Answer; public int DelayMs; }
        public readonly List<Rule> Rules = new List<Rule>();
        public readonly List<string> Calls = new List<string>();
        public RunOutput Default = new RunOutput { ExitCode = 0, Text = "" };
        public FakeRunner On(string match, int exit, string text) { Rules.Add(new Rule { Match = match, Answer = () => new RunOutput { ExitCode = exit, Text = text } }); return this; }
        public FakeRunner On(string match, Func<RunOutput> answer) { Rules.Add(new Rule { Match = match, Answer = answer }); return this; }
        public RunOutput Run(string exe, string args, Action<string> line, int timeoutMs)
        {
            lock (Calls) Calls.Add(args);
            var r = Rules.FirstOrDefault(x => args.IndexOf(x.Match, StringComparison.OrdinalIgnoreCase) >= 0);
            var o = r == null ? Default : r.Answer();
            if (r != null && r.DelayMs > 0) System.Threading.Thread.Sleep(r.DelayMs);
            if (line != null) foreach (var l in (o.Text ?? "").Replace("\r\n", "\n").Split('\n')) line(l);
            return new RunOutput { ExitCode = o.ExitCode, Text = o.Text, StartError = o.StartError };
        }
    }

    public class FakeHallow : IHallowSource
    {
        public bool Present = true; public string Json; public readonly List<string> Updated = new List<string>();
        public Func<string, UpdateResult> Answer = n => new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." };
        public bool Available { get { return Present; } }
        public string ListJson() { return Present ? Json : null; }
        public UpdateResult Update(string name, Action<string> progress) { lock (Updated) Updated.Add(name); if (progress != null) progress("Hallow Setup is downloading and installing..."); return Answer(name); }
    }

    public static class Demo
    {
        public static readonly DateTime Today = new DateTime(2026, 11, 28, 10, 24, 0);

        // a winget-style table (columns sized to the content, like winget does)
        public static string Table(bool withSource, params string[][] rows)
        {
            var heads = withSource ? new[] { "Name", "Id", "Version", "Available", "Source" } : new[] { "Name", "Id", "Version", "Available" };
            var w = new int[heads.Length];
            for (int c = 0; c < heads.Length; c++) w[c] = Math.Max(WingetParse.Width(heads[c]), rows.Length == 0 ? 0 : rows.Max(r => WingetParse.Width(r[c]))) + 1;
            Func<string[], string> line = cells => { var sb = new StringBuilder(); for (int c = 0; c < cells.Length; c++) { sb.Append(cells[c]); if (c < cells.Length - 1) sb.Append(' ', w[c] - WingetParse.Width(cells[c])); } return sb.ToString(); };
            var o = new StringBuilder();
            o.Append(line(heads)).Append("\r\n").Append(new string('-', w.Sum())).Append("\r\n");
            foreach (var r in rows) o.Append(line(r)).Append("\r\n");
            o.Append(rows.Length + (rows.Length == 1 ? " upgrade available." : " upgrades available.")).Append("\r\n");
            return o.ToString();
        }

        public static readonly string[][] Rows = {
            new[] { "Mozilla Firefox (x64 en-US)", "Mozilla.Firefox", "144.0.1", "145.0", "winget" },
            new[] { "Microsoft Visual C++ 2015-2022 Redistributable", "Microsoft.VCRedist.2015+.x64", "14.40.33810.0", "14.44.35211.0", "winget" },
            new[] { "Spotify Music", "9NCBCSZSJRSB", "1.2.74.477.0", "1.2.76.298.0", "msstore" },
            new[] { "7-Zip 24.08 (x64)", "7zip.7zip", "24.08", "25.01", "winget" },
            new[] { "Python 3.12.6 (64-bit)", "Python.Python.3.12", "3.12.6", "3.12.10", "winget" },
            new[] { "Cinder Launcher", "CinderStudios.Cinders", "2026.01.13-e6eb932", "2026.11.23-8717529", "winget" },
            new[] { "Notepad++ (64-bit x64)", "Notepad++.Notepad++", "8.7", "8.8.6", "winget" },
            new[] { "Lantern Connect", "Lantern.Connect", "< 175.2.0.13423", "175.2.0.13423", "winget" },
        };
        public static string ListText() { return ListText(true); }
        public static string ListText(bool withStore)
        {
            var t = Table(true, Rows.Where(r => withStore || r[4] != "msstore").ToArray());
            t += "\r\nThe following packages have an upgrade available, but require explicit targeting for upgrade:\r\n";
            t += Table(true, new[] { "Discord", "Discord.Discord", "1.0.9211", "1.0.9214", "winget" }).Replace("1 upgrade available.\r\n", "");
            t += "1 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.\r\n";
            return t;
        }
        public const string SetupJson = "{\"app\":\"Setup\",\"version\":\"1.18\",\"items\":[" +
            "{\"name\":\"Mixer\",\"title\":\"Hallow Mixer\",\"kind\":\"app\",\"installable\":true,\"repo\":\"Dom428/hallow-mixer\",\"installed\":true,\"version\":\"3.25\",\"latest\":\"3.26\",\"updateAvailable\":true,\"running\":true,\"needsAdmin\":false}," +
            "{\"name\":\"Capture\",\"title\":\"Hallow Capture\",\"kind\":\"app\",\"installable\":true,\"repo\":\"Dom428/hallow-capture\",\"installed\":true,\"version\":\"1.4\",\"latest\":\"1.4\",\"updateAvailable\":false,\"running\":false,\"needsAdmin\":false}," +
            "{\"name\":\"Toolkit\",\"title\":\"Hallow Toolkit\",\"kind\":\"toolkit\",\"installable\":true,\"repo\":\"Dom428/hallow-toolkit\",\"installed\":true,\"version\":\"5.16\",\"latest\":\"5.17\",\"updateAvailable\":true,\"running\":false,\"needsAdmin\":true}," +
            "{\"name\":\"Display\",\"title\":\"Hallow Display\",\"kind\":\"app\",\"installable\":true,\"repo\":\"Dom428/hallow-display\",\"installed\":false,\"version\":null,\"latest\":\"2.1\",\"updateAvailable\":false,\"running\":false,\"needsAdmin\":false}," +
            "{\"name\":\"Updates\",\"title\":\"Hallow Updates\",\"kind\":\"app\",\"installable\":true,\"repo\":\"Dom428/hallow-updates\",\"installed\":true,\"version\":\"1.0\",\"latest\":\"1.1\",\"updateAvailable\":true,\"running\":true,\"needsAdmin\":false}," +
            "{\"name\":\"Places\",\"title\":\"Hallow Places\",\"kind\":\"site\",\"installable\":false,\"repo\":\"Dom428/hallow-places\",\"installed\":false,\"version\":null,\"latest\":\"1.2\",\"updateAvailable\":false,\"running\":false,\"needsAdmin\":false,\"note\":\"a website\"}]}";

        public const string StoreAgreementText = "The `msstore` source requires that you view the following agreements before using.\r\n" +
            "Terms of Transaction: https://aka.ms/microsoft-store-terms-of-transaction\r\n" +
            "The source requires the current machine's 2-letter geographic region to be sent to the backend service to function properly (ex. \"US\").\r\n\r\n" +
            "One or more of the source agreements were not agreed to. Operation cancelled. Please accept the source agreements or remove the corresponding sources.\r\n";
        public const string OkText = "Found {0} [{1}] Version {2}\r\nThis application is licensed to you by its owner.\r\nDownloading https://example.invalid/setup.exe\r\n  ██████████  12.0 MB / 12.0 MB\r\nSuccessfully verified installer hash\r\nStarting package install...\r\nSuccessfully installed\r\n";

        // the demo PC: everything listed, upgrades succeed except a few telling cases
        public static FakeRunner Runner(bool storeAgreementNeeded)
        {
            var f = new FakeRunner();
            f.On("--version", 0, "v1.29.380\r\n");
            if (storeAgreementNeeded)
            {
                f.On("upgrade --source \"winget\"", 0, ListText(false));
                f.On("--accept-source-agreements", 0, Table(true, Rows[2]));
                f.On("upgrade --disable-interactivity", WingetCodes.SourceAgreements, StoreAgreementText);
                f.On("upgrade --include-unknown --disable-interactivity", WingetCodes.SourceAgreements, StoreAgreementText);
            }
            else
            {
                f.On("upgrade --disable-interactivity", 0, ListText());
                f.On("upgrade --include-unknown --disable-interactivity", 0, ListText());
            }
            f.On("--id \"Notepad++.Notepad++\"", WingetCodes.InUse, "Found Notepad++ [Notepad++.Notepad++] Version 8.8.6\r\nStarting package install...\r\nApplication is currently running. Exit the application then try again.\r\n");
            f.On("--id \"Lantern.Connect\"", 1603, "Found Lantern Connect [Lantern.Connect] Version 175.2.0.13423\r\nStarting package install...\r\nInstaller failed with exit code: 1603\r\n");
            f.On("--id \"Python.Python.3.12\" --exact --source \"winget\" --silent --disable-interactivity --accept-package-agreements", 0, string.Format(OkText, "Python 3.12", "Python.Python.3.12", "3.12.10"));
            f.On("--id \"Python.Python.3.12\"", WingetCodes.PackageAgreements, "Found Python 3.12 [Python.Python.3.12] Version 3.12.10\r\nThis application is licensed to you by its owner.\r\nAgreements for Python 3.12 [Python.Python.3.12] Version 3.12.10\r\nLicense: https://docs.python.org/3/license.html\r\n\r\nPackage agreements were not agreed to. Operation cancelled.\r\n");
            f.On("--id \"Microsoft.VCRedist.2015+.x64\"", WingetCodes.Cancelled, "Found Microsoft Visual C++ [Microsoft.VCRedist.2015+.x64] Version 14.44.35211.0\r\nStarting package install...\r\nThe operation was canceled by the user.\r\n");
            f.On("upgrade --id", () => new RunOutput { ExitCode = 0, Text = string.Format(OkText, "App", "Id", "1.0") });
            return f;
        }
        public static FakeHallow Hallow() { return new FakeHallow { Json = SetupJson, Answer = n => n == "Toolkit" ? HallowApps.FromSetupExit(3, "error Hallow Toolkit needs the window") : new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." } }; }
    }
}
