// Hallow Updates tests. Strict rules: winget is NEVER started - every run goes through FakeRunner (and the real runner refuses to exist
// in test mode). No agreement is accepted, nothing is installed or elevated. HALLOW_UPDATES_TESTDIR = %TEMP%\HallowUpdatesTest<pid>, so
// the app's own files (settings, history, status.json) go there; it is removed file by file at the end (never a recursive delete).
// The winget outputs are in tests\fixtures: one real read-only "winget upgrade --source winget" from a dev PC (app names and versions
// only) and hand-made ones (tools\make-fixtures.ps1) for truncation, unicode, sections, agreements and errors.
//   tests\UpdatesTests.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HallowUpdates.Tests
{
    public static class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir, Fix;

        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Dir = Path.Combine(Path.GetTempPath(), "HallowUpdatesTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_UPDATES_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            Fix = Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "fixtures");
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Program.LoadTheme(app);
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir && Paths.LocalDir.StartsWith(Dir), "test mode is on (settings, history, status in the temp folder)");
                Safety();
                ParseReal();
                ParseAllSources();
                ParseUnicode();
                ParseSections();
                ParseUnknown();
                ParseEmptyAndErrors();
                ParseGenerated();
                ParseMisaligned();
                Agreements();
                NeverAcceptsByItself();
                Classify();
                ProgressText();
                QueueOneAtATime();
                QueueCancel();
                QueuePause();
                QueueGame();
                IgnoreList();
                HallowSection();
                ControllerRun();
                DailyCheck();
                PipeAndStatus();
                UiSmoke();
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static void Cleanup()
        {
            try
            {
                var root = Path.GetFullPath(Dir); var tmp = Path.GetFullPath(Path.GetTempPath());
                if (!Path.GetFileName(root).StartsWith("HallowUpdatesTest") || !root.StartsWith(tmp, StringComparison.OrdinalIgnoreCase)) return;
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) if (f.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) try { File.Delete(f); } catch { }
                foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length)) if (d.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(d, false); } catch { }
                Directory.Delete(root, false);
            }
            catch { }
        }
        static bool Pump(Func<bool> until, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (!until() && sw.ElapsedMilliseconds < ms)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(10);
            }
            return until();
        }
        static string F(string name) { return File.ReadAllText(Path.Combine(Fix, name), Encoding.UTF8); }
        static Pkg ById(ListResult r, string id) { return r.Items.FirstOrDefault(p => p.Id == id); }

        // ================================================================
        static void Safety()
        {
            bool threw = false; try { new RealRunner().Run("winget.exe", "--version", null, 1000); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the real runner refuses to run anything in test mode");
            var w = new Winget(new FakeRunner(), null);
            var r = w.List(false);
            Ok(r.WingetMissing && Winget.MissingHelp.Contains("App Installer") && Winget.MissingHelp.Contains("Microsoft Store") && Winget.MissingHelp.Contains("downloads nothing"), "no winget: explains App Installer from the Microsoft Store, downloads nothing");
            var up = Winget.UpgradeArgs(new Pkg { Id = "7zip.7zip", Source = "winget", Version = "24.08" }, false);
            Ok(up == "upgrade --id \"7zip.7zip\" --exact --source \"winget\" --silent --disable-interactivity", "an update is exactly: --id <id> --exact --source --silent --disable-interactivity");
            Ok(!Winget.ListArgs(null, true).Contains("accept") && !up.Contains("accept"), "no accept flag in listing or updating by default");
            bool cut = false; try { Winget.UpgradeArgs(new Pkg { Id = "Contoso.VeryLongApplicationNa\u2026" }, false); } catch (ArgumentException) { cut = true; }
            Ok(cut, "an id winget cut short is never used as a target");
            Ok(Winget.UpgradeArgs(new Pkg { Id = "Blizzard.BattleNet", Source = "winget", Version = "Unknown" }, false).Contains("--include-unknown"), "an unknown-version app is updated with --include-unknown");
        }

        static void ParseReal()
        {
            var r = WingetParse.Upgrade(F("winget-1.29-one-source.txt"), 0);
            Ok(r.Items.Count == 9 && r.Error == null && !r.NoUpdates, "winget 1.29 output (one source): 9 updates");
            Ok(r.Items.All(p => p.Source == null || p.Source == ""), "one-source output: no Source column");
            var ubi = ById(r, "Lantern.Connect");
            Ok(ubi != null && ubi.Version == "< 175.2.0.13423" && ubi.Available == "175.2.0.13423", "\"< version\" kept as the installed version");
            var hy = ById(r, "CinderStudios.Cinders");
            Ok(hy != null && hy.Name == "Cinder Launcher" && hy.Version == "2026.01.13-e6eb932" && hy.Available == "2026.11.23-8717529", "long version strings read whole");
            var wisp = ById(r, "Wsp.WispBot");
            Ok(wisp != null && wisp.Name == "Wisp Bot 1.0.3", "names with spaces and numbers read whole");
            Ok(r.UnknownHidden == 1, "\"1 package(s) have version numbers that cannot be determined\" counted");
        }
        static void ParseAllSources()
        {
            var r = WingetParse.Upgrade(F("all-sources.txt"), 0);
            Ok(r.Items.Count == 9, "all sources: 9 rows (the footer is not a row)");
            var vc = ById(r, "Microsoft.VCRedist.2015+.x64");
            Ok(vc != null && vc.NameCut && vc.Name == "Microsoft Visual C++ 2015-202\u2026", "a name winget cut short (\u2026) is kept and marked");
            var sp = ById(r, "9NCBCSZSJRSB");
            Ok(sp != null && sp.IsStore && sp.SourceLabel == "Microsoft Store", "msstore row: Microsoft Store source");
            Ok(ById(r, "Mozilla.Firefox").Source == "winget" && ById(r, "Mozilla.Firefox").Available == "145.0", "winget row: source and versions");
            var cut = r.Items.FirstOrDefault(p => p.IdCut);
            Ok(cut != null && cut.Id == "Contoso.VeryLongApplicationNa\u2026" && !Controller.CanUpdate(cut), "an id cut short is marked and can't be updated by itself");
            WingetParse.ApplyFullIds(new List<Pkg> { cut }, WingetParse.ExportIds("{\"Sources\":[{\"Packages\":[{\"PackageIdentifier\":\"Contoso.VeryLongApplicationName\"},{\"PackageIdentifier\":\"Mozilla.Firefox\"}]}]}"));
            Ok(cut.Id == "Contoso.VeryLongApplicationName" && Controller.CanUpdate(cut), "winget export gives the full id back");
            var amb = new Pkg { Id = "Contoso.A\u2026" };
            WingetParse.ApplyFullIds(new List<Pkg> { amb }, new List<string> { "Contoso.Alpha", "Contoso.Apple" });
            Ok(amb.IdCut, "two possible full ids: left alone (never guessed)");
            Ok(ById(r, "Lantern.Connect").Version == "< 175.2.0.13423", "\"< version\" in a wide column");
        }
        static void ParseUnicode()
        {
            var r = WingetParse.Upgrade(F("unicode.txt"), 0);
            Ok(r.Items.Count == 6, "unicode: 6 rows");
            Ok(ById(r, "NetEase.CloudMusic") != null && ById(r, "NetEase.CloudMusic").Name == "网易云音乐" && ById(r, "NetEase.CloudMusic").Available == "3.0.1", "Chinese name (wide characters) lines up");
            Ok(ById(r, "Kakao.KakaoTalk") != null && ById(r, "Kakao.KakaoTalk").Name == "카카오톡", "Korean name lines up");
            Ok(ById(r, "Contoso.CafeResume") != null && ById(r, "Contoso.CafeResume").Name == "Café Résumé Éditeur", "accented name");
            var jp = ById(r, "Contoso.JapaneseIME");
            Ok(jp != null && jp.NameCut && jp.Version == "5.0", "a wide name cut short (\u2026)");
            var fw = ById(r, "Contoso.Fullwidth");
            Ok(fw != null && fw.Name == "Ｆｕｌｌ Ａｐｐ" && fw.Source == "msstore", "fullwidth name, msstore");
            Ok(WingetParse.Width("网易") == 4 && WingetParse.Width("ab") == 2 && WingetParse.Width("e\u0301") == 1, "display width: wide 2, combining 0");
        }
        static void ParseSections()
        {
            var r = WingetParse.Upgrade(F("sections.txt"), 0);
            Ok(r.Items.Count(p => p.Section == Section.Normal) == 3 && r.Items.Count(p => p.Section == Section.Explicit) == 2, "sections: 3 normal + 2 explicit targeting");
            Ok(ById(r, "Docker.DockerDesktop").Section == Section.Explicit && ById(r, "Git.Git").Section == Section.Normal, "explicit-targeting rows marked");
            Ok(r.UnknownHidden == 1 && r.PinnedHidden == 2, "unknown-version and pins notes counted");
            Ok(ById(r, "Git.Git").Name == "Git", "spinner and progress bar before the table are ignored");
        }
        static void ParseUnknown()
        {
            var r = WingetParse.Upgrade(F("include-unknown.txt"), 0);
            Ok(r.Items.Count == 3 && r.Items.Count(p => p.UnknownVersion) == 2, "--include-unknown: Unknown versions read and marked");
            var s = new UpdatesSettings();
            var c = new Controller(new Winget(new FakeRunner().On("upgrade", 0, F("include-unknown.txt")), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), s, true);
            c.CheckNow();
            Ok(c.Updatable.Count == 1, "unknown versions hidden unless \"Include unknown versions\" is on");
            s.IncludeUnknown = true; c.CheckNow();
            Ok(c.Updatable.Count == 3, "with the toggle on they are shown");
            var fr = new FakeRunner().On("upgrade", 0, F("include-unknown.txt"));
            new Winget(fr, "winget.exe").List(true);
            Ok(fr.Calls.Count == 1 && fr.Calls[0].Contains("--include-unknown"), "the toggle adds --include-unknown to the listing");
        }
        static void ParseEmptyAndErrors()
        {
            var r = WingetParse.Upgrade(F("no-updates.txt"), WingetCodes.UpdateNotApplicable);
            Ok(r.NoUpdates && r.Error == null && r.Items.Count == 0, "\"No available upgrade found\" = no updates (not an error)");
            r = WingetParse.Upgrade(F("no-updates.txt"), 0);
            Ok(r.NoUpdates && r.Error == null, "no updates with exit 0 too");
            r = WingetParse.Upgrade(F("no-installed.txt"), WingetCodes.NoApplicationsFound);
            Ok(r.NoUpdates && r.Error == null, "\"No installed package found\" = no updates");
            r = WingetParse.Upgrade(F("error.txt"), unchecked((int)0x8A15000F));
            Ok(!r.NoUpdates && r.Error != null && r.Error.Contains("Data required by the source is missing") && r.Error.Contains("0x8A15000F"), "an error: winget's message and code");
            r = WingetParse.Upgrade("", 0);
            Ok(r.NoUpdates && r.Error == null, "empty output = nothing to update");
            r = WingetParse.Upgrade(Demo.Table(true), 0);
            Ok(r.Items.Count == 0 && r.Error == null, "a header with no rows");
        }
        static void ParseGenerated()
        {
            var rows = new[] {
                new[] { "Simple", "A.B", "1.0", "1.1", "winget" },
                new[] { "Name With  Two Spaces", "C.D", "2", "3", "winget" },
                new[] { "中文 English 混合", "E.F", "1.0.0-beta+7", "1.0.0", "msstore" },
                new[] { "Emoji \U0001F680 Rocket", "G.H", "0.1", "0.2", "winget" },
                new[] { "Tab\u00A0NBSP", "I.J", "< 3.0", "3.0", "winget" },
            };
            var r = WingetParse.Upgrade(Demo.Table(true, rows), 0);
            bool same = r.Items.Count == rows.Length && rows.All(x => r.Items.Any(p => p.Name == x[0] && p.Id == x[1] && p.Version == x[2] && p.Available == x[3] && p.Source == x[4]));
            Ok(same, "generated table (double spaces, CJK + Latin, emoji, NBSP, \"< 3.0\") reads back exactly");
            var r4 = WingetParse.Upgrade(Demo.Table(false, rows.Select(x => x.Take(4).ToArray()).ToArray()), 0);
            Ok(r4.Items.Count == rows.Length && r4.Items.All(p => p.Source == null), "the same without a Source column");
        }
        static void ParseMisaligned()
        {
            // a row where the producer measured a character differently: the cells are shifted one to the left
            var t = "Name          Id        Version Available Source\r\n------------------------------------------------\r\n" +
                    "Good App      Good.App  1.0     2.0       winget\r\n" +
                    "Odd\u2764App      Odd.App   1.0    2.0       winget\r\n" +
                    "2 upgrades available.\r\n";
            var r = WingetParse.Upgrade(t, 0);
            var odd = ById(r, "Odd.App");
            Ok(r.Items.Count == 2 && odd != null && odd.Version == "1.0" && odd.Available == "2.0" && odd.Source == "winget", "a shifted row is read by tokens instead (no lost letters)");
        }
        static void Agreements()
        {
            var a = WingetParse.SourceAgreement(WingetCodes.SourceAgreements, F("source-agreement.txt"));
            Ok(a != null && a.Source == "msstore" && a.Links.Contains("https://aka.ms/microsoft-store-terms-of-transaction") && a.Text.Contains("2-letter geographic region"), "msstore source agreement: source, text, link");
            var r = WingetParse.Upgrade(F("source-agreement.txt"), WingetCodes.SourceAgreements);
            Ok(r.SourceAgreement != null && r.Error == null && !r.NoUpdates, "listing: agreements needed (not an error, not \"up to date\")");
            Ok(WingetParse.SourceAgreement(0, F("winget-1.29-one-source.txt")) == null, "no agreement in a normal listing");
            var pa = WingetParse.PackageAgreement(WingetCodes.PackageAgreements, F("package-agreement.txt"));
            Ok(pa != null && pa.PackageId == "Contoso.Studio" && pa.PackageName == "Contoso Studio" && pa.Links.Count == 2 && pa.Text.StartsWith("Agreements for"), "package agreement: id, name, text, links");
            Ok(WingetParse.PackageAgreement(0, F("upgrade-ok.txt")) == null, "no package agreement in a normal update");
            var b = WingetParse.SourceAgreement(WingetCodes.SourceAgreements, "One or more of the source agreements were not agreed to.");
            Ok(b != null && b.Source == "msstore" && b.Text.Length > 0, "an agreement message without the text still asks the user");
        }
        static void NeverAcceptsByItself()
        {
            var fr = Demo.Runner(true);
            var w = new Winget(fr, "winget.exe");
            var r = w.List(false);
            Ok(fr.Calls.All(x => !x.Contains("accept")), "a listing that hits agreements never accepts them");
            Ok(r.SourceAgreement != null && r.SourceAgreement.Source == "msstore" && r.Items.Count > 0 && r.Items.All(p => !p.IsStore), "the winget source is still listed while msstore waits for the user");
            Ok(fr.Calls.Count == 2 && fr.Calls[1].Contains("--source \"winget\""), "the fallback asks the winget source alone");
            fr.Calls.Clear();
            var after = w.AcceptSource("msstore");
            Ok(fr.Calls.Count == 1 && fr.Calls[0] == "upgrade --source \"msstore\" --accept-source-agreements --disable-interactivity", "the user's Accept runs once, for that source only");
            Ok(!fr.Calls[0].Contains("package-agreements"), "accepting a source never accepts package agreements");
            var c = new Controller(new Winget(Demo.Runner(true), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            Ok(c.SourceAgreement != null && c.Updatable.All(p => !p.IsStore), "the window gets the agreement card and the winget list");
            var cr = (FakeRunner)c.W.R; cr.Calls.Clear();
            c.AcceptSource("msstore", null);
            Ok(cr.Calls.Count(x => x.Contains("--accept-source-agreements")) == 1 && cr.Calls.Count(x => x.Contains("--accept")) == 1, "Controller.AcceptSource: one accept call, then a normal check");
        }
        static void Classify()
        {
            var r = WingetParse.Classify(0, F("upgrade-ok.txt"));
            Ok(r.Outcome == Outcome.Ok && r.Good, "exit 0 + \"Successfully installed\" = updated");
            r = WingetParse.Classify(unchecked((int)0x8A150006), F("upgrade-installer-failed.txt"));
            Ok(r.Outcome == Outcome.Failed && r.Message.Contains("Installer failed with exit code: 1603"), "installer failure: failed, with winget's message");
            r = WingetParse.Classify(WingetCodes.InUse, F("upgrade-in-use.txt"));
            Ok(r.Outcome == Outcome.InUse && r.Message.Contains("close it"), "app in use: close it and try again");
            r = WingetParse.Classify(WingetCodes.Cancelled, F("upgrade-admin-declined.txt"));
            Ok(r.Outcome == Outcome.AdminDeclined, "Windows' admin prompt declined");
            r = WingetParse.Classify(WingetCodes.RequiresAdmin, "Command requires administrator privileges to run");
            Ok(r.Outcome == Outcome.NeedsAdmin && r.Message.Contains("never elevates"), "needs admin: explained, never elevated by Hallow Updates");
            r = WingetParse.Classify(WingetCodes.AccessDenied, "Access is denied.");
            Ok(r.Outcome == Outcome.NeedsAdmin, "access denied = needs admin");
            r = WingetParse.Classify(WingetCodes.RebootToFinish, F("upgrade-reboot.txt"));
            Ok(r.Outcome == Outcome.OkRestart && r.Good, "restart to finish = updated, restart");
            r = WingetParse.Classify(WingetCodes.PackageAgreements, F("package-agreement.txt"));
            Ok(r.Outcome == Outcome.PackageAgreement && r.Agreement != null && r.Agreement.PackageId == "Contoso.Studio" && !r.Good, "package agreements needed: the user decides");
            r = WingetParse.Classify(WingetCodes.SourceAgreements, F("source-agreement.txt"));
            Ok(r.Outcome == Outcome.SourceAgreement && r.Agreement.Source == "msstore", "source agreements needed during an update");
            r = WingetParse.Classify(WingetCodes.UpdateNotApplicable, "No applicable upgrade found.");
            Ok(r.Outcome == Outcome.NotApplicable && r.Good, "nothing to update any more = fine");
            r = WingetParse.Classify(WingetCodes.PackageIsPinned, "The package has a pin that prevents upgrade.");
            Ok(r.Outcome == Outcome.Pinned, "pinned");
            r = WingetParse.Classify(WingetCodes.DownloadFailed, "Downloading installer failed");
            Ok(r.Outcome == Outcome.Failed && r.Message.Contains("download"), "download failed");
            r = WingetParse.Classify(unchecked((int)0x8A15FFFF), "");
            Ok(r.Outcome == Outcome.Failed && r.Message.Contains("0x8A15FFFF"), "unknown code: failed, with the code");
            r = WingetParse.Classify(unchecked((int)0x8A150108), "Found X [X.Y] Version 1\r\nSomething odd happened in C:\\Users\\someone\\AppData\\x.log");
            Ok(r.Outcome == Outcome.Failed && r.Message.Contains("<path>") && !r.Message.Contains("someone"), "messages are scrubbed of paths");
        }
        static void ProgressText()
        {
            Ok(WingetParse.ProgressLine("  \u2588\u2588\u2588\u2592\u2592  1.88 MB / 3.00 MB") == "Downloading 1.88 MB / 3.00 MB", "progress bar -> \"Downloading x / y\"");
            Ok(WingetParse.ProgressLine("   - ") == null && WingetParse.ProgressLine("") == null, "spinner frames ignored");
            Ok(WingetParse.ProgressLine("Starting package install...").Contains("admin"), "installing: says Windows may ask for admin");
            Ok(WingetParse.ProgressLine("Downloading https://example.invalid/a.exe") == "Downloading...", "download URL not shown");
        }

        static List<QueueItem> Items(int n) { return Enumerable.Range(1, n).Select(i => new QueueItem { P = new Pkg { Name = "App " + i, Id = "Test.App" + i, Version = "1", Available = "2", Source = "winget" } }).ToList(); }
        static void QueueOneAtATime()
        {
            var order = new List<string>(); int now = 0, max = 0;
            var q = new UpdateQueue(Items(5), (it, progress) =>
            {
                var n = Interlocked.Increment(ref now); lock (order) { max = Math.Max(max, n); order.Add(it.P.Id); }
                progress("Downloading 1 MB / 2 MB"); Thread.Sleep(15);
                Interlocked.Decrement(ref now);
                return it.P.Id == "Test.App3" ? new UpdateResult { Outcome = Outcome.Failed, Message = "nope" } : new UpdateResult { Outcome = Outcome.Ok };
            }, new FakeGames());
            var progressSeen = false; q.Changed += () => { if (q.Items.Any(i => i.Progress == "Downloading 1 MB / 2 MB")) progressSeen = true; };
            q.Start();
            var sw = Stopwatch.StartNew(); while (q.Running && sw.ElapsedMilliseconds < 5000) Thread.Sleep(10);
            Thread.Sleep(50);
            Ok(!q.Running && max == 1 && q.MaxActive == 1, "one app at a time");
            Ok(string.Join(",", order) == "Test.App1,Test.App2,Test.App3,Test.App4,Test.App5", "in the order chosen");
            Ok(q.Ok == 4 && q.Bad == 1 && q.Items[2].Result.Message == "nope", "a failure doesn't stop the rest");
            Ok(progressSeen, "live progress text reaches the window");
        }
        static void QueueCancel()
        {
            var ran = new List<string>(); UpdateQueue q = null;
            q = new UpdateQueue(Items(5), (it, p) => { ran.Add(it.P.Id); if (it.P.Id == "Test.App2") q.CancelRequested = true; return new UpdateResult { Outcome = Outcome.Ok }; }, new FakeGames());
            q.RunSync();
            Ok(ran.Count == 2, "cancel: the app being updated finishes, nothing new starts");
            Ok(q.Items.Skip(2).All(i => i.Result.Outcome == Outcome.Cancelled && i.State == "done") && q.Items[1].Result.Outcome == Outcome.Ok, "the rest are marked \"not started\"");
            Ok(q.Bad == 0, "cancelled apps aren't counted as failures");
        }
        static void QueuePause()
        {
            var ran = new List<string>(); UpdateQueue q = null; int sleeps = 0; bool updatedWhilePaused = false;
            q = new UpdateQueue(Items(3), (it, p) => { ran.Add(it.P.Id); if (q.Paused) updatedWhilePaused = true; if (it.P.Id == "Test.App1") q.PauseRequested = true; return new UpdateResult { Outcome = Outcome.Ok }; }, new FakeGames());
            q.Sleep = ms => { sleeps++; if (sleeps == 1) Ok(q.Paused && ran.Count == 1, "pause: stops between apps (after the first)"); if (sleeps >= 3) q.PauseRequested = false; };
            q.RunSync();
            Ok(ran.Count == 3 && !updatedWhilePaused && sleeps >= 3, "resume: the rest run");
            var q2 = new UpdateQueue(Items(3), (it, p) => new UpdateResult { Outcome = Outcome.Ok }, new FakeGames()) { PauseRequested = true };
            int s2 = 0; q2.Sleep = ms => { if (++s2 == 2) q2.CancelRequested = true; };
            q2.RunSync();
            Ok(q2.Items.All(i => i.Result.Outcome == Outcome.Cancelled), "cancel while paused: nothing more runs");
        }
        static void QueueGame()
        {
            int polls = 0; var g = new FakeGames(); bool gameOn = true; g.When = () => gameOn;
            var log = new List<string>(); UpdateQueue q = null;
            q = new UpdateQueue(Items(3), (it, p) => { log.Add(it.P.Id + (gameOn ? ":GAME" : "")); if (it.P.Id == "Test.App2") gameOn = true; return new UpdateResult { Outcome = Outcome.Ok }; }, g);
            bool sawWaiting = false;
            q.Changed += () => { if (q.WaitingForGame && q.Items.Any(i => i.State == "waiting")) sawWaiting = true; };
            q.Sleep = ms => { polls++; if (polls == 3 || polls == 6) gameOn = false; };
            q.RunSync();
            Ok(log.Count == 3 && log.All(x => !x.EndsWith(":GAME")), "never updates while a game runs");
            Ok(sawWaiting && polls == 6, "waits (queued) until the game ends - before the first app and again mid-run");
            Ok(q.Ok == 3 && !q.WaitingForGame, "then finishes by itself");
            var q3 = new UpdateQueue(Items(2), (it, p) => new UpdateResult { Outcome = Outcome.Ok }, new FakeGames { On = true });
            int s3 = 0; q3.Sleep = ms => { if (++s3 == 2) q3.CancelRequested = true; };
            q3.RunSync();
            Ok(q3.Items.All(i => i.Result.Outcome == Outcome.Cancelled), "cancel while waiting for a game");
        }

        static void IgnoreList()
        {
            var s = new UpdatesSettings();
            var a = new Pkg { Name = "Discord", Id = "Discord.Discord", Version = "1.0.9211", Available = "1.0.9214", Source = "winget" };
            var b = new Pkg { Name = "Git", Id = "Git.Git", Version = "2.56.0", Available = "2.56.1", Source = "winget" };
            s.Ignore(a, true);
            Ok(s.IsIgnored(a) && !s.IsIgnored(b), "skip one version");
            var a2 = a.Copy(); a2.Available = "1.0.9300";
            Ok(!s.IsIgnored(a2), "a newer version shows again");
            s.Ignore(a, false);
            Ok(s.IsIgnored(a2) && s.Ignored.Count == 1, "ignore the app: every version (replaces the skip)");
            Ok(s.IsIgnored(new Pkg { Id = "discord.discord", Available = "9" }), "ids compare case-insensitively");
            s.Unignore("Discord.Discord");
            Ok(!s.IsIgnored(a) && s.Ignored.Count == 0, "stop ignoring");
            var h = new Pkg { IsHallow = true, HallowName = "Mixer", Name = "Hallow Mixer", Id = "Hallow.Mixer", Available = "3.26" };
            s.Ignore(h, true);
            Ok(s.IsIgnored(h) && s.Ignored[0].Id == "hallow:Mixer", "Hallow apps can be skipped too");
            s.Save();
            var back = UpdatesSettings.Load();
            Ok(back.Ignored.Count == 1 && back.Ignored[0].Version == "3.26", "the ignore list is saved");
            // the controller hides ignored ones and counts them
            var c = new Controller(new Winget(Demo.Runner(false), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            int before = c.Updatable.Count;
            var ff = c.Updatable.First(p => p.Id == "Mozilla.Firefox");
            c.S.Ignore(ff, true);
            Ok(c.Updatable.Count == before - 1 && c.IgnoredNow.Count == 1, "ignored updates leave the list and are counted");
        }
        static void HallowSection()
        {
            string err;
            var list = HallowApps.FromSetupJson(Demo.SetupJson, out err);
            Ok(err == null && list.Count == 2 && list.Any(p => p.HallowName == "Mixer" && p.Version == "3.25" && p.Available == "3.26") && list.Any(p => p.HallowName == "Toolkit" && p.HallowNeedsWindow), "Setup JSON: installed apps with a newer release (Toolkit needs Setup's window)");
            Ok(list.All(p => p.HallowName != "Updates" && p.HallowName != "Capture" && p.HallowName != "Display" && p.HallowName != "Places"), "not: Hallow Updates itself, up-to-date, not installed, not a Windows app");
            Ok(list.All(p => p.IsHallow && p.SourceLabel == "Hallow" && p.Key.StartsWith("hallow:")), "Hallow rows are their own kind");
            HallowApps.FromSetupJson("not json", out err); Ok(err != null, "unreadable JSON: a message, no crash");
            HallowApps.FromSetupJson(null, out err); Ok(err != null, "no answer: a message");
            Ok(HallowApps.FromSetupExit(0, "ok Hallow Mixer 3.26 installed").Outcome == Outcome.Ok && HallowApps.FromSetupExit(3, "").Outcome == Outcome.NeedsAdmin && HallowApps.FromSetupExit(4, "").Outcome == Outcome.InUse && HallowApps.FromSetupExit(1, "error Download failed").Message == "Download failed", "Setup's exit codes");
            var c = new Controller(new Winget(new FakeRunner().On("upgrade", 0, F("no-updates.txt")), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            Ok(!c.HallowChecked && c.HallowItems.Count == 0, "no Hallow Setup: the section is skipped");
            var fh = Demo.Hallow();
            c = new Controller(new Winget(new FakeRunner().On("upgrade", 0, F("no-updates.txt")), "winget.exe"), fh, new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            Ok(c.HallowChecked && c.Updatable.Count == 2 && c.AllForUpdateAll.Count == 1, "with Setup: 2 Hallow updates, Toolkit not in \"Update all\"");
            c.StartUpdates(c.AllForUpdateAll, false);
            Ok(fh.Updated.Count == 1 && fh.Updated[0] == "Mixer" && c.Queue.Ok == 1, "a Hallow app is updated through Setup (by name)");
            Ok(HallowApps.Candidates().Any(p => p.EndsWith(@"Downloads\Hallow.Setup\Hallow Setup\HallowSetup.exe")), "Setup is looked for in Downloads\\Hallow.Setup\\Hallow Setup");
        }
        static void ControllerRun()
        {
            var fr = Demo.Runner(false);
            var c = new Controller(new Winget(fr, "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            Ok(c.Updatable.Count == 9 && c.Updatable.Count(p => p.IsStore) == 1, "demo PC: 8 + 1 explicit updates, one from the Store");
            Ok(c.AllForUpdateAll.Count == 8 && c.AllForUpdateAll.All(p => p.Section != Section.Explicit), "\"Update all\" leaves explicit-targeting apps out");
            fr.Calls.Clear();
            c.StartUpdates(c.AllForUpdateAll, false);
            var q = c.Queue;
            Ok(!q.Running && q.Items.Count == 8 && fr.Calls.Count == 8, "every chosen app run once, one call each");
            Ok(fr.Calls.All(x => x.StartsWith("upgrade --id \"") && x.Contains("--exact") && x.Contains("--silent") && x.Contains("--disable-interactivity") && !x.Contains("accept")), "each call: --id --exact --silent --disable-interactivity, no accept flag");
            Func<string, QueueItem> it = id => q.Items.First(i => i.P.Id == id);
            Ok(it("Notepad++.Notepad++").Result.Outcome == Outcome.InUse && it("Lantern.Connect").Result.Outcome == Outcome.Failed && it("Python.Python.3.12").Result.Outcome == Outcome.PackageAgreement && it("Microsoft.VCRedist.2015+.x64").Result.Outcome == Outcome.AdminDeclined, "results: in use, failed, package agreement, admin declined");
            Ok(q.Ok == 4 && c.History.Entries.Count == 8, "the rest updated; all in history");
            Ok(c.Updatable.Count == 5 && c.Updatable.All(p => p.Id != "Mozilla.Firefox"), "updated apps leave the list");
            fr.Calls.Clear();
            c.StartUpdates(new List<Pkg> { it("Python.Python.3.12").P }, true);
            Ok(fr.Calls.Count == 1 && fr.Calls[0].EndsWith("--accept-package-agreements") && c.Queue.Items[0].Result.Outcome == Outcome.Ok, "\"Accept and update\": that one app, with --accept-package-agreements");
            var e = c.History.Entries[0];
            Ok(e.Name.StartsWith("Python") && e.Good && e.From == "3.12.6" && e.To == "3.12.10", "history: name, from, to, result");
            c.Queue.Running = true;
            Ok(c.StartUpdates(c.Updatable, false) != null, "no second run while one is going");
            c.Queue.Running = false;
            var hs = HistoryStore.Load(Paths.History);
            Ok(hs.Entries.Count == 0, "snap/demo controllers never write history to disk");
            var real = new HistoryStore(Paths.History); real.Record(new Pkg { Name = "A", Id = "A.A", Version = "1", Available = "2" }, new UpdateResult { Outcome = Outcome.Ok }, DateTime.Now);
            Ok(HistoryStore.Load(Paths.History).Entries.Count == 1, "history is saved and loads back");
        }
        static void DailyCheck()
        {
            var now = new DateTime(2026, 11, 28, 12, 0, 0);
            Ok(Controller.DailyDue(null, now) && Controller.DailyDue(now.AddHours(-25).ToString("s"), now) && !Controller.DailyDue(now.AddHours(-3).ToString("s"), now), "daily: due after 24 hours");
            var s = new UpdatesSettings();
            Ok(!s.TrayMode && s.DailyCheck, "tray mode is off by default");
            var c = new Controller(new Winget(Demo.Runner(false), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), s, true);
            c.CheckNow();
            var t1 = c.DailyNotice(); var t2 = c.DailyNotice();
            Ok(t1 == "9 app updates are available." && t2 == null, "one quiet notification - not again for the same updates");
            c.Last.Items[0].Available = "999";
            Ok(c.DailyNotice() != null, "a new version: one more notification");
            c.TrayActive = true; c.DailyTick();
            Ok(!c.Checking, "the daily tick does nothing in snap / demo mode");
        }
        static void PipeAndStatus()
        {
            var c = new Controller(new Winget(Demo.Runner(true), "winget.exe"), Demo.Hallow(), new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            Family.Serve("Updates", c.Command);
            Ok(Family.PipeName("Updates").Contains(".test"), "test mode has a pipe of its own");
            Func<string, string> send = line => { string r = null; bool done = false; new Thread(() => { r = Family.Send("Updates", line, 8000); done = true; }) { IsBackground = true }.Start(); Pump(() => done, 10000); return r; };
            var ping = send("ping");
            Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Updates\""), "ping");
            var st = send("status");
            Ok(st != null && st.StartsWith("ok ") && st.Contains("\"updatesAvailable\":") && st.Contains("\"agreementsNeeded\":true") && st.Contains("\"hallowUpdates\":2"), "status: counts and states");
            var names = c.AllFound.SelectMany(p => new[] { p.Name, p.Id, p.Available }).Concat(new[] { "msstore", "Firefox", "Mixer" }).Where(x => !string.IsNullOrEmpty(x) && x.Length > 2);
            Ok(names.All(n => st.IndexOf(n, StringComparison.OrdinalIgnoreCase) < 0), "status has no app names, ids, versions or sources");
            var menu = send("menu");
            Ok(menu != null && menu.StartsWith("ok ") && menu.Contains("\"id\":\"check\"") && names.All(n => menu.IndexOf(n, StringComparison.OrdinalIgnoreCase) < 0), "menu (Hub format), counts only");
            Ok(send("open nowhere") == "error unknown page" && send("bogus") == "error unknown command" && send("invoke nothing") == "error unknown item", "unknown page / command / item");
            Ok(send("check") == "ok", "check (read only)");
            c.Queue = c.MakeQueue(Items(1)); c.Queue.Running = true;
            Ok(send("quit") == "error busy updating", "quit refused while updating");
            var st2 = send("status");
            Ok(st2.Contains("\"updating\":true") && st2.Contains("\"queued\":1"), "status shows the run");
            c.Queue.Running = false;
            Family.WriteStatus(c.StatusJson());
            var file = Path.Combine(Paths.Dir, "status.json");
            Ok(File.Exists(file) && names.All(n => File.ReadAllText(file).IndexOf(n, StringComparison.OrdinalIgnoreCase) < 0), "status.json written, counts only");
        }
        static void UiSmoke()
        {
            var c = new Controller(new Winget(Demo.Runner(true), "winget.exe"), Demo.Hallow(), new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            var w = new MainWindow(c); c.Win = w;
            Ok(w.Selected().Count == c.AllForUpdateAll.Count, "the first list starts with \"Update all\" apps ticked");
            foreach (var page in new[] { "updates", "history", "settings", "progress" }) w.Go(page);
            c.StartUpdates(w.Selected(), false);
            Ok(w.Page == "progress" && c.Queue != null && !c.Queue.Running, "Update selected -> the progress page -> results");
            w.Go("updates"); w.Go("progress");
            Ok(true, "every page builds (dark)");
            Look.IsLight = true; Program.LoadTheme(Application.Current); foreach (var page in new[] { "updates", "history", "settings", "progress" }) w.Go(page); Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(true, "every page builds (light)");
            w.ClosingForQuit = true; w.Close();
        }
    }
}
