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
    public static partial class Run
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
                IconParsing();
                IconMatching();
                IconLoading();
                DetailsShow();
                DetailsController();
                JsonDetect();
                JsonParse();
                JsonFallback();
                IdleRules();
                IdleRun();
                RestartReminder();
                NewSettingsAndUi();
                StartupSwitch();
                StoreLogos();
                OwnDialogs();
                ClearerList();  // tests\ListTests.cs (1.4)
                SettledUpdates();   // tests\SettledTests.cs (1.4.1)
                CloseQuits();   // tests\QuitTests.cs (1.3.2: closing the window no longer crashes) - last: quitting stops the family pipe
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            Ok(Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4", "1.2.2: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)");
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
            Ok(Pkg.SourceName("winget") == "App installer" && Pkg.SourceName("msstore") == "Microsoft Store" && Pkg.SourceName("mysource") == "mysource" && ById(r, "Mozilla.Firefox").SourceLabel == "App installer" && Winget.UpgradeArgs(ById(r, "Mozilla.Firefox"), false).Contains("--source \"winget\""), "1.2.1: plain source names on screen, the real source name in the command");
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
            // 1.5: every page has an icon in the bar on the left, and they all show at the smallest window
            w.Go("history"); var bar = w.RailButtons().ToList(); double last = 0, room = 0;
            Ok(bar.Select(b => (string)b.Content).SequenceEqual(new[] { "Updates", "Last run", "History", "Settings" }) && bar.All(b => b.Icon != null && (b.ToolTip as string ?? "").StartsWith((string)b.Content) && System.Windows.Automation.AutomationProperties.GetName(b) == (string)b.Content), "rail: an icon, a tooltip and a name for every page");
            Ok((string)bar.Single(b => b.IsChecked == true).Content == "History" && bar[0].Badge == RailButton.Count(c.Updatable.Count) && bar[2].Badge == "", "rail: the open page is selected; Updates shows how many wait, History has no count");
            Snap.Save(w, Path.Combine(Dir, "rail.png"), w.MinWidth, w.MinHeight - 40, v =>
            {
                var rail = (Rail)((System.Windows.Controls.DockPanel)((System.Windows.Controls.Border)v).Child).Children[0]; rail.Fit(); rail.UpdateLayout();
                var p = rail.Pages.Children.OfType<RailButton>().Last(); last = p.TranslatePoint(new Point(0, p.ActualHeight), rail).Y; room = rail.End.TranslatePoint(new Point(0, 0), rail).Y;
            });
            Ok(last > 150 && last <= room, "rail: all pages fit at the smallest window (" + Math.Round(last) + " of " + Math.Round(room) + ")");
            w.ClosingForQuit = true; w.Close();
        }


        // ================================================================ v1.3.1: the app's own dialogs, never Windows' message boxes
        static void OwnDialogs()
        {
            var srcDir = Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "src");
            var hits = Directory.GetFiles(srcDir, "*.cs").SelectMany(f => File.ReadAllLines(f).Select((l, i) => new { f = Path.GetFileName(f), i, l }))
                .Where(x => x.l.Contains("MessageBox.Show") && !x.l.Contains("last-resort")).Select(x => x.f + ":" + (x.i + 1)).ToList();
            Ok(hits.Count == 0, "no MessageBox.Show in src (the app's own dialog instead)" + (hits.Count > 0 ? ": " + string.Join(", ", hits) : ""));
            Ok(File.ReadAllText(Path.Combine(srcDir, "App.cs")).Contains("Ask.Confirm(owner, \"Update Hallow Updates\"") && File.ReadAllText(Path.Combine(srcDir, "MainWindow.cs")).Contains("\"Close and stop the rest\", \"Keep updating\", AskTone.Danger"), "the update prompt and the close-while-updating question use it");
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var mode = light ? " (light)" : " (dark)";
                var d = Ask.Build(new AskSpec { Title = "Close Hallow Updates?", Text = "Updates are still running.", Go = "Close and stop the rest", Stay = "Keep updating", Tone = AskTone.Danger }, true);
                Ok(d.Focused == d.StayButton && d.Rings[d.StayButton].BorderBrush != System.Windows.Media.Brushes.Transparent && d.Rings[d.GoButton].BorderBrush == System.Windows.Media.Brushes.Transparent, "a red question focuses the safe choice" + mode);
                var red = ((System.Windows.Media.SolidColorBrush)d.GoButton.Background).Color; Ok(red.R > 0xB0 && red.G < 0x50 && d.GoButton.Foreground == System.Windows.Media.Brushes.White, "the destructive button is red" + mode);
                Ok(((System.Windows.Controls.TextBlock)d.GoButton.Content).Text == "Close and stop the rest" && ((System.Windows.Controls.TextBlock)d.StayButton.Content).Text == "Keep updating", "verb buttons (labels as text, never turned into icons)" + mode);
                Ok(d.Root is System.Windows.Controls.Grid && ((System.Windows.Controls.Grid)d.Root).Background is System.Windows.Media.SolidColorBrush && ((System.Windows.Media.SolidColorBrush)((System.Windows.Controls.Grid)d.Root).Background).Color.A > 0, "over the window: a dimmed layer with the card in it" + mode);
                Ok(Ask.KeyResult(d, System.Windows.Input.Key.Escape, d.GoButton) == false && Ask.KeyResult(d, System.Windows.Input.Key.Enter, d.StayButton) == false && Ask.KeyResult(d, System.Windows.Input.Key.Enter, d.GoButton) == true && Ask.KeyResult(d, System.Windows.Input.Key.Enter, null) == false && Ask.KeyResult(d, System.Windows.Input.Key.A, null) == null,
                    "Esc = cancel, Enter = the focused button (the safe one when nothing is)" + mode);
                var p = Ask.Build(new AskSpec { Title = "Update Hallow Updates", Text = "Install now?", Go = "Install now", Stay = "Not now", Tone = AskTone.Plain }, false);
                Ok(p.Focused == p.GoButton && Ask.KeyResult(p, System.Windows.Input.Key.Enter, null) == true && p.Root == p.Card, "a plain question focuses its action; no window: the card on its own" + mode);
                var n = Ask.Build(new AskSpec { Title = "Update Hallow Updates", Text = "Updates are still running.", Go = "Close" }, true);
                Ok(n.StayButton == null && n.Focused == n.GoButton && Ask.KeyResult(n, System.Windows.Input.Key.Escape, null) == false, "a notice: one Close button, Esc closes" + mode);
                n.Card.Measure(new Size(360, double.PositiveInfinity)); Ok(n.Card.DesiredSize.Width <= 360, "fits a narrow window" + mode);
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            // modal answers go back unchanged (the hook stands in for a click)
            var asked = new List<AskSpec>(); Ask.Answer = s => { asked.Add(s); return s.Go == "Install now"; };
            Ok(Ask.Confirm(null, "t", "x", "Install now", "Not now", AskTone.Plain) && !Ask.Confirm(null, "t", "x", "Close and stop the rest", "Keep updating", AskTone.Danger) && asked.Count == 2, "Confirm returns the chosen button");
            Ask.Tell(null, "t", "x"); Ok(asked.Count == 3 && asked[2].Notice && asked[2].Go == "Close", "Tell: a notice with Close");
            Ask.Answer = null;
            // the real modal window (see-through here): Esc answers "no", the action button "yes", and the call waits until then
            Ask.Opening = (dw, dv) => { dw.Opacity = 0; dw.ShowActivated = false; dw.Loaded += (o, e) => dw.Dispatcher.BeginInvoke(new Action(() => dw.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(dw), 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent }))); };
            var esc = Ask.Confirm(null, "t", "x", "Install now", "Not now", AskTone.Plain);
            Ask.Opening = (dw, dv) => { dw.Opacity = 0; dw.ShowActivated = false; dw.Loaded += (o, e) => dw.Dispatcher.BeginInvoke(new Action(() => dv.GoButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)))); };
            var go = Ask.Confirm(null, "t", "x", "Close and stop the rest", "Keep updating", AskTone.Danger);
            Ask.Opening = null;
            Ok(!esc && go, "the live dialog: Esc = cancel, the action button = yes (modal until answered)");
        }

        // ================================================================ v1.2
        static IEnumerable<DependencyObject> Tree(DependencyObject d)
        {
            yield return d;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var x in Tree(c)) yield return x;
        }
        static string Texts(Window w) { return string.Join("\n", Tree(w).OfType<System.Windows.Controls.TextBlock>().Select(t => t.Text)); }
        static Controller Demo12(bool store, UpdatesSettings s)
        {
            var c = new Controller(new Winget(Demo.Runner(store), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), s ?? new UpdatesSettings(), true);
            c.Uninstall = Demo.Uninstall(); c.IconLoader = new FakeIconLoader(); c.Sizes = Demo.Sizes(); c.Idle = new FakeIdle();
            c.CheckNow();
            return c;
        }
        // 1.4.1: a past try of an older version (the same From and To as now would settle the row)
        static Pkg Earlier(Pkg p) { var e = p.Copy(); e.Available = p.Version; e.Version = "0.9-earlier"; return e; }
        static Pkg P(string name, string id, string ver) { return new Pkg { Name = name, Id = id, Version = ver, Available = "99", Source = "winget" }; }

        static void IconParsing()
        {
            int i;
            Ok(AppIcons.ParseDisplayIcon("\"C:\\Program Files\\Demo\\demo.exe\",0", out i) == "C:\\Program Files\\Demo\\demo.exe" && i == 0, "DisplayIcon: quoted path with an index");
            Ok(AppIcons.ParseDisplayIcon("C:\\Program Files\\Demo\\demo.exe,3", out i) == "C:\\Program Files\\Demo\\demo.exe" && i == 3, "DisplayIcon: unquoted path, index 3");
            Ok(AppIcons.ParseDisplayIcon("C:\\Demo\\res.dll,-101", out i) == "C:\\Demo\\res.dll" && i == -101, "DisplayIcon: a negative resource id");
            Ok(AppIcons.ParseDisplayIcon("C:\\Demo Apps\\demo.ico", out i) == "C:\\Demo Apps\\demo.ico" && i == 0, "DisplayIcon: an .ico with spaces, no index");
            Environment.SetEnvironmentVariable("HALLOW_TEST_ICONS", "C:\\IconRoot");
            Ok(AppIcons.ParseDisplayIcon("%HALLOW_TEST_ICONS%\\x.exe,1", out i) == "C:\\IconRoot\\x.exe" && i == 1, "DisplayIcon: environment variables expanded");
            Ok(AppIcons.ParseDisplayIcon("", out i) == null && AppIcons.ParseDisplayIcon(null, out i) == null && AppIcons.ParseDisplayIcon("\"unterminated", out i) == null, "DisplayIcon: empty or broken = nothing");
            Ok(AppIcons.Normalize("Mozilla Firefox (x64 en-US)") == "mozilla firefox" && AppIcons.Normalize("7-Zip 24.08 (x64)") == "7 zip" && AppIcons.Normalize("Notepad++ (64-bit x64)") == "notepad++", "names normalised (no versions, architecture, brackets)");
        }
        static void IconMatching()
        {
            var u = Demo.Uninstall().List;
            Func<Pkg, string> m = p => { var e = AppIcons.Match(p, u); return e == null ? null : e.DisplayName; };
            Ok(m(P("Mozilla Firefox (x64 en-US)", "Mozilla.Firefox", "144.0.1")) == "Mozilla Firefox (x64 en-US)", "icon match: the same display name");
            Ok(m(P("Microsoft Visual C++ 2015-2022 Redistributable", "Microsoft.VCRedist.2015+.x64", "14.40.33810.0")) == "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810", "icon match: the name without version / architecture");
            Ok(m(P("Microsoft Visual C++ 2015-202\u2026", "Microsoft.VCRedist.2015+.x64", "14.40.33810.0")) != null, "icon match: a name winget cut short matches by its prefix");
            Ok(m(P("Python 3.12.6 (64-bit)", "Python.Python.3.12", "3.12.6")) == "Python 3.12.6 (64-bit)", "icon match: the right one of two Pythons");
            Ok(m(P("Discord", "Discord.Discord", "1.0")) == null && m(new Pkg { Name = "Spotify Music", Id = "9NCBCSZSJRSB", Source = "msstore", Version = "1" }) == null, "no Uninstall entry: no icon (the letter tile)");
            Ok(m(new Pkg { IsHallow = true, HallowName = "Mixer", Name = "Mozilla Firefox (x64 en-US)" }) == null, "Hallow rows keep the Hallow icon");
            var two = new List<UninstallEntry> {
                new UninstallEntry { DisplayName = "Contoso Tool", DisplayIcon = "C:\\A\\tool.exe,0", DisplayVersion = "1.0" },
                new UninstallEntry { DisplayName = "Contoso Tool", DisplayIcon = "C:\\B\\tool.exe,0", DisplayVersion = "2.0" } };
            var hit = AppIcons.Match(P("Contoso Tool", "Contoso.Tool", "2.0"), two);
            Ok(hit != null && hit.DisplayIcon.StartsWith("C:\\B"), "two entries with the same name: the installed version decides");
            Ok(AppIcons.Match(P("Contoso Tool", "Contoso.Tool", "3.0"), two) == null, "two entries and no version match: no guess");
            var same = new List<UninstallEntry> { two[0], new UninstallEntry { DisplayName = "Contoso Tool", DisplayIcon = "\"C:\\A\\tool.exe\",0" } };
            Ok(AppIcons.Match(P("Contoso Tool", "Contoso.Tool", "9"), same) != null, "two entries with the same icon: fine");
            Ok(AppIcons.Match(P("Contoso Tool", "Contoso.Tool", "1.0"), new List<UninstallEntry> { new UninstallEntry { DisplayName = "Contoso Tool", DisplayIcon = "" } }) == null, "an entry without DisplayIcon is not used");
            Ok(AppIcons.Match(P("Co\u2026", "Co.X", "1"), u) == null, "a very short cut name never matches");
        }
        static void IconLoading()
        {
            bool threw = false; try { new RealUninstall().Entries(); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the real Uninstall keys are never read in test mode");
            var c = Demo12(false, null);
            var loader = (FakeIconLoader)c.IconLoader;
            int n = c.LoadIcons(c.Last.Items);
            Func<string, Pkg> by = id => c.Last.Items.First(p => p.Id == id);
            Ok(n == 6 && c.IconFor(by("Mozilla.Firefox")) != null && c.IconFor(by("Python.Python.3.12")) != null && c.IconFor(by("7zip.7zip")) != null, "made-up Uninstall data: icons for the matching apps");
            Ok(c.IconFor(by("Lantern.Connect")) == null && c.IconFor(by("Discord.Discord")) == null && c.IconFor(by("9NCBCSZSJRSB")) == null, "a missing icon file / no entry / Store app: the letter tile");
            int loads = loader.Loaded.Count; c.LoadIcons(c.Last.Items);
            Ok(loader.Loaded.Count == loads && loader.Loaded.Distinct().Count() == loader.Loaded.Count, "each icon file is loaded once");
            // the real loader on files made in the temp folder (and this test exe's own icon) - never an installed app
            var ico = Path.Combine(Dir, "demo icon.ico");
            using (var s = typeof(Program).Assembly.GetManifestResourceStream("HallowUpdates.hallow.ico")) using (var f = File.Create(ico)) s.CopyTo(f);
            var real = new RealIconLoader();
            var a = real.Load(ico, 0, AppIcons.Size);
            Ok(a != null && a.IsFrozen && ((System.Windows.Media.Imaging.BitmapSource)a).PixelWidth >= 32, "real loader: an .ico file (closest frame, frozen)");
            var b = real.Load(typeof(Run).Assembly.Location, 0, AppIcons.Size);
            Ok(b != null && b.IsFrozen, "real loader: an icon from an .exe by index");
            Ok(real.Load(Path.Combine(Dir, "nope.ico"), 0, 48) == null && real.Load(null, 0, 48) == null && real.Load(typeof(Run).Assembly.Location, 50, 48) == null, "real loader: missing file / no such index = null");
            var c2 = new Controller(new Winget(new FakeRunner().On("upgrade", 0, Demo.Table(true, new[] { "Demo Icon App", "Demo.IconApp", "1.0", "2.0", "winget" })), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c2.Uninstall = new FakeUninstall { List = { new UninstallEntry { DisplayName = "Demo Icon App", DisplayIcon = "\"" + ico + "\",0", DisplayVersion = "1.0" } } };
            c2.IconLoader = real; c2.CheckNow();
            Ok(c2.LoadIcons(c2.Last.Items) == 1 && c2.IconFor(c2.Last.Items[0]) != null, "fake registry entry -> real icon file -> the row's icon");
            var w = new MainWindow(c); c.Win = w; w.Go("updates");
            var imgs = Tree(w).OfType<System.Windows.Controls.Image>().Select(x => x.Source).ToList();
            Ok(imgs.Contains(c.IconFor(by("Mozilla.Firefox"))) && imgs.Contains(c.IconFor(by("Python.Python.3.12"))), "the rows show the real icons");
            Ok(Texts(w).Split('\n').Contains("D") && Texts(w).Split('\n').Contains("L"), "apps without one keep the letter tile");
            w.ClosingForQuit = true; w.Close();
        }
        static void DetailsShow()
        {
            var d = DetailsParse.Show(Demo.ShowText("Demo", "Demo.App", "2.0", "https://downloads.example.invalid/demo.exe", "https://notes.example.invalid/demo/2.0"));
            Ok(d.InstallerUrl == "https://downloads.example.invalid/demo.exe" && d.ReleaseNotesUrl == "https://notes.example.invalid/demo/2.0", "winget show: installer URL and release-notes URL");
            d = DetailsParse.Show(Demo.ShowText("Demo", "Demo.App", "2.0", null, null));
            Ok(d.InstallerUrl == null && d.ReleaseNotesUrl == null && d.SizeBytes == -1, "no URLs in the manifest: nothing known");
            d = DetailsParse.Show("Release Notes Url: javascript:alert(1)\r\nInstaller:\r\n  Installer Url: ftp://x.example.invalid/a.exe\r\n");
            Ok(d.InstallerUrl == null && d.ReleaseNotesUrl == null, "only http(s) links are kept");
            var args = Winget.ShowArgs(new Pkg { Name = "Firefox", Id = "Mozilla.Firefox", Version = "144.0.1", Available = "145.0", Source = "winget" });
            Ok(args == "show --id \"Mozilla.Firefox\" --exact --source \"winget\" --version \"145.0\" --disable-interactivity", "winget show is exactly: --id --exact --source --version <new> (read only)");
            Ok(!args.Contains("accept"), "winget show never accepts anything");
            Ok(!DetailsParse.Wanted(new Pkg { Id = "9NCBCSZSJRSB", Source = "msstore", Available = "2" }) && !DetailsParse.Wanted(new Pkg { IsHallow = true, Id = "Hallow.Mixer" }) && !DetailsParse.Wanted(new Pkg { Id = "Contoso.Long\u2026", Source = "winget" }), "not asked: Store apps, Hallow apps, ids cut short");
            bool threw = false; try { new RealSizeProbe().Size("https://downloads.example.invalid/x.exe"); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the real HEAD request never runs in test mode (no network in tests)");
        }
        static void DetailsController()
        {
            var c = Demo12(false, null);
            var fr = (FakeRunner)c.W.R; fr.Calls.Clear();
            c.ExtrasNow();
            Func<string, Pkg> by = id => c.Last.Items.First(p => p.Id == id);
            Ok(by("Mozilla.Firefox").SizeBytes == 74L * 1024 * 1024 + 300 * 1024 && by("Mozilla.Firefox").ReleaseNotesUrl == "https://notes.example.invalid/firefox/145.0", "size from the HEAD answer, release notes from the manifest");
            Ok(by("CinderStudios.Cinders").SizeBytes == -1 && by("Lantern.Connect").SizeBytes == -1 && by("Microsoft.VCRedist.2015+.x64").ReleaseNotesUrl == null, "unknown size / no release notes: nothing shown");
            Ok(fr.Calls.All(x => x.StartsWith("show --id ") && !x.Contains("accept")) && fr.Calls.Count == c.Last.Items.Count(DetailsParse.Wanted), "one winget show per winget app, nothing else run");
            Ok(fr.Calls.All(x => !x.Contains("9NCBCSZSJRSB")), "the Store app isn't asked");
            var probe = (FakeSizeProbe)c.Sizes;
            Ok(probe.Asked.All(u => u.StartsWith("https://downloads.example.invalid/")) && probe.Asked.Count == 6, "only installer URLs get a size request");
            fr.Calls.Clear(); c.ExtrasNow();
            Ok(fr.Calls.Count == 0, "asked once per app version");
            var w = new MainWindow(c); c.Win = w; w.Go("updates");
            var t = Texts(w);
            Ok(t.Contains("Mozilla.Firefox  ·  App installer  ·  74 MB download") && !t.Split((char)10).Any(l => l.StartsWith("CinderStudios.Cinders") && l.Contains("download")) , "the row shows the size only when known");
            w.Go("settings"); var ts = Texts(w);
            Ok(ts.Contains("WHAT POWERS HALLOW UPDATES") && ts.Contains("Font Awesome Free") && ts.Contains("GitHub releases") && ts.Contains("Windows' App Installer") && !ts.Contains("using Windows' own winget"), "1.2.1: Settings > About lists what powers Hallow Updates; the everyday line uses Hallow's wording");
            w.Go("updates");
            var rn = Tree(w).OfType<System.Windows.Controls.Button>().Where(b => (b.ToolTip as string ?? "").StartsWith("Release notes")).ToList();
            Ok(rn.Count == 4, "a release-notes button only where the manifest has a link");
            c.S.ShowDetails = false; c.ApplyDetails(c.Last.Items); w.Go("updates");
            Ok(!Texts(w).Contains("MB download") && by("Mozilla.Firefox").ReleaseNotesUrl == null, "switched off: no sizes, no links");
            fr.Calls.Clear(); var s2 = new UpdatesSettings { ShowDetails = false }; var c2 = Demo12(false, s2); ((FakeRunner)c2.W.R).Calls.Clear(); c2.ExtrasNow();
            Ok(((FakeRunner)c2.W.R).Calls.Count == 0 && ((FakeSizeProbe)c2.Sizes).Asked.Count == 0, "switched off: winget show and HEAD are never asked");
            w.ClosingForQuit = true; w.Close();
        }
        static string JsonList(params string[][] rows)
        {
            return "[" + string.Join(",", rows.Select(r => "{\"Name\":\"" + r[0] + "\",\"Id\":\"" + r[1] + "\",\"Version\":\"" + r[2] + "\",\"Available\":\"" + r[3] + "\",\"Source\":\"" + r[4] + "\"" + (r.Length > 5 ? "," + r[5] : "") + "}")) + "]";
        }
        static void JsonDetect()
        {
            Ok(Winget.HelpHasJson("Options:\r\n  -o,--output                 Output format: table, json\r\n  --include-unknown  ...") && Winget.HelpHasJson("  --output <format>   table | json"), "help that lists --output json: supported");
            Ok(!Winget.HelpHasJson("Options:\r\n  --output   Write the list to a file\r\n  --source  Find package using the specified source (json manifests)"), "--output for a file (no json on that line): not supported");
            Ok(!Winget.HelpHasJson(File.ReadAllText(Path.Combine(Fix, "winget-1.29-one-source.txt"))) && !Winget.HelpHasJson(""), "no --output at all: not supported");
            var fr = new FakeRunner().On("upgrade --help", 0, "  -o,--output   Output format: table, json\r\n");
            var w = new Winget(fr, "winget.exe");
            Ok(w.JsonSupport == null, "not asked until the first check");
            w.DetectJson();
            Ok(w.JsonSupport == true && fr.Calls.Count == 1 && fr.Calls[0] == "upgrade --help", "detected with \"winget upgrade --help\" (read only)");
            var w2 = new Winget(new FakeRunner().On("upgrade --help", 1, "  -o,--output   Output format: table, json\r\n"), "winget.exe"); w2.DetectJson();
            var w3 = new Winget(new FakeRunner().On("upgrade --help", () => new RunOutput { StartError = "nope" }), "winget.exe"); w3.DetectJson();
            var w4 = new Winget(new FakeRunner(), null); w4.DetectJson();
            Ok(w2.JsonSupport == false && w3.JsonSupport == false && w4.JsonSupport == false, "an error, no start or no winget: not supported");
            // the window's real check path asks once, then reads JSON
            var fc = new FakeRunner().On("upgrade --help", 0, "  -o,--output   Output format: table, json\r\n").On("upgrade --output json", 0, JsonList(Demo.Rows));
            var c = new Controller(new Winget(fc, "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings { ShowDetails = false }, false);
            bool done = false; c.Check(true, () => done = true); Pump(() => done, 10000);
            Ok(done && c.Last != null && c.Last.FromJson && c.Last.Items.Count == Demo.Rows.Length && fc.Calls[0] == "upgrade --help" && fc.Calls[1] == "upgrade --output json --disable-interactivity", "Check: detects once, then lists with --output json");
            done = false; c.Check(true, () => done = true); Pump(() => done, 10000);
            Ok(fc.Calls.Count(x => x == "upgrade --help") == 1, "support is asked only once");
            Pump(() => false, 300);
        }
        static void JsonParse()
        {
            var r = WingetParse.UpgradeJson(JsonList(Demo.Rows), 0, false);
            var t = WingetParse.Upgrade(Demo.Table(true, Demo.Rows), 0);
            Ok(r != null && r.FromJson && r.Items.Count == t.Items.Count && t.Items.All(x => r.Items.Any(p => p.Name == x.Name && p.Id == x.Id && p.Version == x.Version && p.Available == x.Available && p.Source == x.Source)), "JSON and table read the same demo PC the same way");
            var nested = "{\"Sources\":[{\"SourceName\":\"winget\",\"Packages\":[{\"PackageName\":\"Demo One\",\"PackageIdentifier\":\"Demo.One\",\"InstalledVersion\":\"1.0\",\"AvailableVersion\":\"1.1\"}," +
                "{\"PackageName\":\"Demo Two\",\"PackageIdentifier\":\"Demo.Two\",\"InstalledVersion\":\"2.0\",\"AvailableVersion\":\"2.1\",\"RequireExplicitUpgrade\":true}]}," +
                "{\"SourceName\":\"msstore\",\"Packages\":[{\"PackageName\":\"Demo Store\",\"PackageIdentifier\":\"9DEMO\",\"InstalledVersion\":\"3\",\"AvailableVersion\":\"4\"}]}]}";
            r = WingetParse.UpgradeJson(nested, 0, false);
            Ok(r != null && r.Items.Count == 3 && r.Items.First(p => p.Id == "9DEMO").IsStore && r.Items.First(p => p.Id == "Demo.One").Source == "winget", "\"Sources\" / \"Packages\" shape, other key names, source from the parent");
            Ok(r.Items.First(p => p.Id == "Demo.Two").Section == Section.Explicit, "explicit targeting from JSON");
            var marks = JsonList(new[] { "Pinned App", "Demo.Pinned", "1", "2", "winget", "\"Pinned\":true" }, new[] { "Unknown App", "Demo.Unknown", "Unknown", "2", "winget" }, new[] { "Fine", "Demo.Fine", "1", "2", "winget", "\"PinType\":\"None\"" });
            r = WingetParse.UpgradeJson("{\"Upgrades\":" + marks + "}", 0, false);
            Ok(r.Items.Count == 1 && r.PinnedHidden == 1 && r.UnknownHidden == 1, "pinned and unknown-version apps counted, not listed");
            r = WingetParse.UpgradeJson("{\"Upgrades\":" + marks + "}", 0, true);
            Ok(r.Items.Count == 2 && r.Items.Any(p => p.UnknownVersion), "with --include-unknown they are listed");
            r = WingetParse.UpgradeJson("Searching...\r\n[]", 0, false);
            Ok(r != null && r.NoUpdates && r.Items.Count == 0, "an empty list (after a progress line) = no updates");
            Ok(WingetParse.UpgradeJson("Name  Id  Version", 0, false) == null && WingetParse.UpgradeJson("{\"Message\":\"hello\"}", 0, false) == null && WingetParse.UpgradeJson("{broken", 0, false) == null && WingetParse.UpgradeJson(JsonList(Demo.Rows), 1, false) == null, "not JSON / not a list / an error code: null (the table is used)");
            Ok(WingetParse.UpgradeJson(JsonList(new[] { "No Id", "", "1", "2", "winget" }), 0, false).Items.Count == 0, "a package without an id is skipped");
        }
        static void JsonFallback()
        {
            var fr = new FakeRunner().On("upgrade --output json", 0, "this is not json").On("upgrade", 0, Demo.ListText());
            var w = new Winget(fr, "winget.exe") { JsonSupport = true };
            var r = w.List(false);
            Ok(!r.FromJson && r.Items.Count == 9 && fr.Calls.Count == 2 && fr.Calls[1] == "upgrade --disable-interactivity", "unreadable JSON: the table is read instead");
            Ok(w.JsonSupport == false, "and JSON is switched off for good");
            fr.Calls.Clear(); w.List(false);
            Ok(fr.Calls.Count == 1 && !fr.Calls[0].Contains("--output"), "next time: only the table");
            var fs = new FakeRunner().On("upgrade --output json", WingetCodes.SourceAgreements, Demo.StoreAgreementText).On("upgrade --source \"winget\"", 0, Demo.ListText(false)).On("upgrade --disable-interactivity", WingetCodes.SourceAgreements, Demo.StoreAgreementText);
            var ws = new Winget(fs, "winget.exe") { JsonSupport = true };
            r = ws.List(false);
            Ok(r.SourceAgreement != null && r.Items.Count > 0 && fs.Calls.All(x => !x.Contains("accept")) && ws.JsonSupport == true, "agreements during JSON: the table path asks the user, never accepts");
            var fu = new FakeRunner().On("upgrade --output json", 0, JsonList(Demo.Rows));
            new Winget(fu, "winget.exe") { JsonSupport = true }.List(true);
            Ok(fu.Calls.Count == 1 && fu.Calls[0] == "upgrade --output json --include-unknown --disable-interactivity", "JSON listing keeps --include-unknown");
            var fn = new FakeRunner().On("upgrade", 0, Demo.ListText());
            new Winget(fn, "winget.exe") { JsonSupport = false }.List(false);
            Ok(fn.Calls.All(x => !x.Contains("--output")), "not supported: --output is never passed");
            var fe = new FakeRunner().On("upgrade --output json", unchecked((int)0x8A15000F), "Data required by the source is missing").On("upgrade", unchecked((int)0x8A15000F), F("error.txt"));
            var we = new Winget(fe, "winget.exe") { JsonSupport = true };
            r = we.List(false);
            Ok(r.Error != null && we.JsonSupport == true, "a winget error during JSON: the table path reports it (JSON stays on)");
        }
        static void IdleRules()
        {
            var s = new UpdatesSettings();
            Ok(!s.IdleUpdate && s.ShowDetails && s.LastIdleRun == null, "update while idle is off by default; sizes on");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"Look\":\"dark\",\"TrayMode\":true,\"Ignored\":[]}");
            var old = UpdatesSettings.Load();
            Ok(old.Look == "dark" && old.TrayMode && !old.IdleUpdate && old.ShowDetails, "a 1.1 settings file loads with the new defaults");
            var h = new HistoryStore(null);
            var now = new DateTime(2026, 11, 28, 3, 0, 0);
            Func<string, string, Pkg> pk = (id, name) => new Pkg { Name = name, Id = id, Version = "1", Available = "2", Source = "winget" };
            var ff = pk("Mozilla.Firefox", "Firefox"); var zip = pk("7zip.7zip", "7-Zip"); var npp = pk("Notepad++.Notepad++", "Notepad++"); var git = pk("Git.Git", "Git");
            var disc = pk("Discord.Discord", "Discord"); disc.Section = Section.Explicit;
            var unk = pk("Demo.Unknown", "Unknown"); unk.Version = "Unknown";
            var hal = new Pkg { IsHallow = true, HallowName = "Mixer", Name = "Hallow Mixer", Id = "Hallow.Mixer", Available = "3.26" };
            h.Record(ff, new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-9));
            h.Record(zip, new UpdateResult { Outcome = Outcome.OkRestart }, now.AddDays(-8));
            h.Record(npp, new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-7));
            h.Record(npp, new UpdateResult { Outcome = Outcome.InUse }, now.AddDays(-6));
            h.Record(disc, new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-5));
            h.Record(unk, new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-5));
            h.Record(hal, new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-5));
            var cand = Controller.IdleCandidates(new[] { ff, zip, npp, git, disc, unk, hal }, h);
            Ok(cand.Count == 1 && cand[0] == ff, "idle: only apps whose last update here went fine");
            Ok(!cand.Contains(npp) && !cand.Contains(zip) && !cand.Contains(git), "not: last try failed, last one needed a restart, never updated here");
            Ok(!cand.Contains(disc) && !cand.Contains(unk) && !cand.Contains(hal), "not: explicit targeting, unknown version, Hallow apps");
            var c = Demo12(false, new UpdatesSettings());
            c.History.Record(Earlier(c.Updatable.First(p => p.Id == "Mozilla.Firefox")), new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-3));
            var idle = TimeSpan.FromMinutes(30);
            Ok(c.IdleBlock(false, idle, now) == "off", "off: nothing happens");
            c.S.IdleUpdate = true;
            Ok(c.IdleBlock(false, idle, now) == "not in tray mode", "only in tray mode");
            c.TrayActive = true;
            Ok(c.IdleBlock(true, idle, now) == "a game is running", "never during a game");
            Ok(c.IdleBlock(false, TimeSpan.FromMinutes(Controller.IdleMinutes - 1), now) == "the PC is in use", "only when the PC is idle (" + Controller.IdleMinutes + " minutes)");
            Ok(c.IdleBlock(false, idle, now) == null, "idle, no game, tray mode, an app that updated fine: it may start");
            c.S.LastIdleRun = now.AddMinutes(-20).ToString("s");
            Ok(c.IdleBlock(false, idle, now) == "ran less than an hour ago", "at most once an hour");
            c.S.LastIdleRun = null; c.History.Entries.Clear();
            Ok(c.IdleBlock(false, idle, now) == "nothing that updated fine before", "nothing that updated fine before: nothing starts");
        }
        static void IdleRun()
        {
            var now = new DateTime(2026, 11, 28, 3, 0, 0);
            var c = Demo12(false, new UpdatesSettings { IdleUpdate = true });
            c.TrayActive = true;
            foreach (var id in new[] { "Mozilla.Firefox", "7zip.7zip", "Notepad++.Notepad++" }) c.History.Record(Earlier(c.Updatable.First(p => p.Id == id)), new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-3));
            var fr = (FakeRunner)c.W.R; fr.Calls.Clear();
            var games = (FakeGames)c.Games; games.On = true;
            Ok(c.TryIdleUpdate(true, TimeSpan.FromHours(1), now) != null && fr.Calls.Count == 0 && c.Queue == null, "a game is running: nothing is started");
            games.On = false;
            ((FakeIdle)c.Idle).Idle = TimeSpan.FromHours(1);
            Ok(c.TryIdleUpdate(false, TimeSpan.FromHours(1), now) == null, "idle: the run starts");
            var q = c.Queue;
            Ok(q.Idle && q.Items.Count == 3 && fr.Calls.Count == 3 && q.MaxActive == 1, "only the apps that updated fine before, one at a time");
            Ok(fr.Calls.All(x => x.StartsWith("upgrade --id \"") && !x.Contains("accept")), "plain updates - never an agreement");
            Ok(q.Items.First(i => i.P.Id == "Notepad++.Notepad++").Result.Outcome == Outcome.InUse && q.Ok == 2, "results as usual (the open app needs a look)");
            var sum = Controller.IdleSummary(q);
            Ok(sum == "While you were away: 2 of 3 apps updated - 1 needs a look.", "one summary notification: " + sum);
            Ok(c.S.LastIdleRun == now.ToString("s") && c.TryIdleUpdate(false, TimeSpan.FromHours(1), now.AddMinutes(30)) == "ran less than an hour ago", "not again within the hour");
            // the user comes back after the first app: the rest wait for later
            var c2 = Demo12(false, new UpdatesSettings { IdleUpdate = true }); c2.TrayActive = true;
            foreach (var id in new[] { "Mozilla.Firefox", "7zip.7zip", "Python.Python.3.12" }) c2.History.Record(Earlier(c2.Updatable.First(p => p.Id == id)), new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-3));
            int asks = 0; ((FakeIdle)c2.Idle).When = () => ++asks == 1 ? TimeSpan.FromHours(1) : TimeSpan.FromSeconds(5);
            var f2 = (FakeRunner)c2.W.R; f2.Calls.Clear();
            c2.TryIdleUpdate(false, TimeSpan.FromHours(1), now);
            Ok(f2.Calls.Count == 1 && c2.Queue.Items.Count(i => i.Result.Outcome == Outcome.Skipped) == 2 && c2.Queue.Bad == 0, "you came back: the app being updated finishes, the rest wait");
            Ok(Controller.IdleSummary(c2.Queue) == "While you were away: 1 of 1 app updated (2 left for later: you came back).", "the summary says so");
            Ok(c2.Updatable.Count(p => p.Id == "Python.Python.3.12" || p.Id == "7zip.7zip") >= 1, "skipped apps stay in the list");
            // a game starts mid-run
            var c3 = Demo12(false, new UpdatesSettings { IdleUpdate = true }); c3.TrayActive = true;
            foreach (var id in new[] { "Mozilla.Firefox", "7zip.7zip" }) c3.History.Record(Earlier(c3.Updatable.First(p => p.Id == id)), new UpdateResult { Outcome = Outcome.Ok }, now.AddDays(-3));
            var f3 = (FakeRunner)c3.W.R; f3.Calls.Clear();
            ((FakeIdle)c3.Idle).Idle = TimeSpan.FromHours(1); ((FakeGames)c3.Games).When = () => f3.Calls.Count >= 1;   // the game starts after the first app
            c3.TryIdleUpdate(false, TimeSpan.FromHours(1), now);
            Ok(f3.Calls.Count == 1 && c3.Queue.StoppedBecause == "a game started" && !c3.Queue.WaitingForGame, "a game starts: the rest stop (no waiting in the background)");
            var q0 = new UpdateQueue(Items(3), (it, p) => new UpdateResult { Outcome = Outcome.Ok }, new FakeGames()) { StopBefore = () => "stop" };
            q0.RunSync();
            Ok(q0.Items.All(i => i.Result.Outcome == Outcome.Skipped) && Controller.IdleSummary(q0) == null, "stopped before the first app: no notification");
            Ok(c.StatusJson().Contains("\"idleUpdate\":true") && c.StatusJson().Contains("\"updatingWhileIdle\":false"), "status.json: idleUpdate, updatingWhileIdle");
        }
        static void RestartReminder()
        {
            var fr = Demo.Runner(false); fr.Rules.Insert(0, new FakeRunner.Rule { Match = "upgrade --id \"7zip.7zip\"", Answer = () => new RunOutput { ExitCode = WingetCodes.RebootToFinish, Text = F("upgrade-reboot.txt") } });
            var c = new Controller(new Winget(fr, "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow();
            c.StartUpdates(c.Updatable.Where(p => p.Id == "7zip.7zip" || p.Id == "Mozilla.Firefox").ToList(), false);
            Ok(c.RestartNeeded == 1 && c.RestartSince == Demo.Today, "an update that asks for a restart is remembered");
            Ok(Controller.RestartText(1) == "Restart Windows to finish 1 update." && Controller.RestartText(3) == "Restart Windows to finish 3 updates.", "restart text");
            Ok(c.StatusJson().Contains("\"restartNeeded\":1"), "status.json: restartNeeded");
            var t0 = Demo.Today;
            Ok(c.RestartTick(t0.AddHours(5)) == null, "no tray mode: no reminder");
            c.TrayActive = true;
            Ok(c.RestartTick(t0.AddHours(1)) == null, "not straight away");
            c.GameNow = true;
            Ok(c.RestartTick(t0.AddHours(5)) == null, "never during a game");
            c.GameNow = false;
            var r = c.RestartTick(t0.AddHours(5));
            Ok(r != null && r.StartsWith("Restart Windows to finish 1 update.") && r.Contains("never restarts"), "one reminder a few hours later (never restarts by itself)");
            Ok(c.RestartTick(t0.AddHours(9)) == null, "only once");
            Ok(!Controller.RestartReminderDue(null, false, t0) && Controller.RestartReminderDue(t0, false, t0.AddHours(Controller.RestartRemindHours)) && !Controller.RestartReminderDue(t0, true, t0.AddDays(1)), "reminder rules");
            var w = new MainWindow(c); c.Win = w; w.Go("updates");
            Ok(Texts(w).Contains("Restart Windows to finish 1 update."), "the Updates page says a restart is needed");
            c.RestartHidden = true; w.Go("updates");
            Ok(!Texts(w).Contains("Restart Windows to finish"), "\"Not now\" hides it");
            w.ClosingForQuit = true; w.Close();
        }
        static void NewSettingsAndUi()
        {
            var c = Demo12(true, new UpdatesSettings { IdleUpdate = true });
            c.TrayActive = true; c.ExtrasNow();
            var w = new MainWindow(c); c.Win = w;
            w.Go("settings");
            var t = Texts(w);
            Ok(t.Contains("Update while idle") && t.Contains("Show download sizes and release notes"), "Settings: the two new switches");
            Ok(t.Contains("read from its table"), "Settings > About says how winget's list is read");
            w.Go("updates");
            Ok(Texts(w).Contains("Update while idle is on"), "the Updates page explains what update while idle will do");
            foreach (var light in new[] { true, false })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                foreach (var page in new[] { "updates", "history", "settings", "progress" }) w.Go(page);
            }
            Ok(true, "every page builds with icons, sizes and idle (light and dark)");
            w.ClosingForQuit = true; w.Close();
        }

        // ================================================================ v1.3
        static System.Windows.Controls.CheckBox SwitchNamed(Window w, string name)
        {
            return Tree(w).OfType<System.Windows.Controls.CheckBox>().FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name);
        }
        static void StartupSwitch()
        {
            bool threw = true;
            foreach (var a in new Action[] { () => new RealRunKey().Get("HallowUpdates"), () => new RealRunKey().Set("HallowUpdates", "x"), () => new RealRunKey().Delete("HallowUpdates") })
            { try { a(); threw = false; } catch (InvalidOperationException) { } }
            Ok(threw, "the real Run key is never read or written in test mode");
            var file = Path.Combine(Dir, "run-key-test.json");
            var k = new FileRunKey(file);
            var c = Demo12(false, null); c.RunKey = k; c.StartupExe = @"C:\Demo\Programs\Hallow Updates\HallowUpdates.exe";
            Ok(!c.StartsWithWindows && !File.Exists(file) && c.StatusJson().Contains("\"startWithWindows\":false"), "Start with Windows is off by default (nothing written)");
            Ok(c.SetStartWithWindows(true) == null && k.Get("HallowUpdates") == "\"C:\\Demo\\Programs\\Hallow Updates\\HallowUpdates.exe\" --tray", "on: HallowUpdates = \"<exe>\" --tray (the value Hallow Setup writes and the uninstaller removes)");
            Ok(c.StartsWithWindows && c.StatusJson().Contains("\"startWithWindows\":true") && new FileRunKey(file).Get("HallowUpdates") != null, "on: kept in the (stand-in) key, status.json says so");
            Ok(c.SetStartWithWindows(false) == null && k.Get("HallowUpdates") == null && !c.StartsWithWindows, "off: the value is removed");
            Ok(c.SetStartWithWindows(false) == null, "off twice: fine");
            k.Set("Other", "x"); c.SetStartWithWindows(true); c.SetStartWithWindows(false);
            Ok(k.Get("Other") == "x", "only its own value is touched");
            Ok(StartWithWindows.ExeOf("\"C:\\A B\\HallowUpdates.exe\" --tray") == "C:\\A B\\HallowUpdates.exe" && StartWithWindows.ExeOf("C:\\X\\HallowUpdates.exe --tray") == "C:\\X\\HallowUpdates.exe" && StartWithWindows.ExeOf("") == null, "the exe a Run value starts");
            k.Set("HallowUpdates", "\"C:\\Elsewhere\\HallowUpdates.exe\" --tray");
            Ok(c.StartsWithWindows && StartWithWindows.OtherCopy(k, c.StartupExe) && !StartWithWindows.OtherCopy(k, "C:\\Elsewhere\\HallowUpdates.exe"), "a value for another copy still counts as on, and is noticed");
            var c0 = Demo12(false, null); c0.RunKey = null;
            Ok(c0.SetStartWithWindows(true) != null && !c0.StartsWithWindows, "no key: a sentence, no crash");
            Ok(StartWithWindows.Set(new ThrowingRunKey(), true, "C:\\x.exe").StartsWith("Windows didn't take the change"), "Windows refuses: says so");
            // the switch in Settings > Tray
            k.Delete("HallowUpdates");
            var w = new MainWindow(c); c.Win = w; w.Go("settings");
            var sw = SwitchNamed(w, "Start Hallow Updates in the tray with Windows");
            Ok(sw != null && sw.IsChecked == false && sw.IsEnabled && Texts(w).Contains("Start Hallow Updates in the tray with Windows"), "Settings > Tray: the switch, off");
            sw.IsChecked = true; sw.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Ok(k.Get("HallowUpdates") == StartWithWindows.Command(c.StartupExe), "turning the switch on writes the value");
            sw = SwitchNamed(w, "Start Hallow Updates in the tray with Windows");
            Ok(sw != null && sw.IsChecked == true, "the page shows it on");
            k.Set("HallowUpdates", "\"C:\\Elsewhere\\HallowUpdates.exe\" --tray"); w.Go("settings");
            Ok(Texts(w).Contains("from another folder"), "another copy: the page says so");
            sw = SwitchNamed(w, "Start Hallow Updates in the tray with Windows");
            sw.IsChecked = false; sw.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Ok(k.Get("HallowUpdates") == null, "turning it off removes the value");
            foreach (var light in new[] { true, false }) { Look.IsLight = light; Program.LoadTheme(Application.Current); w.Go("settings"); }
            Ok(true, "Settings builds with the switch (light and dark)");
            w.ClosingForQuit = true; w.Close();
            // a 1.2 settings file loads; the switch isn't a setting (the Run value is the truth), so nothing new is saved there
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"Look\":\"dark\",\"TrayMode\":true,\"DailyCheck\":true,\"ShowDetails\":true,\"IdleUpdate\":false,\"Ignored\":[{\"Id\":\"A.B\",\"Name\":\"A\",\"Version\":null}]}");
            var s12 = UpdatesSettings.Load();
            Ok(s12.TrayMode && s12.Look == "dark" && s12.Ignored.Count == 1, "a 1.2 settings.json still loads");
            File.Delete(Path.Combine(Paths.Dir, "settings.json"));
            // test mode runs the app with the stand-in key in the test folder (never the real one)
            var src = File.ReadAllText(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "src", "App.cs"));
            Ok(src.Contains("c.RunKey = new FileRunKey(Path.Combine(Paths.TestDir, \"run-key.json\"))"), "test mode: the Run key is a file in the test folder");
            var un = File.ReadAllText(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "package", "Uninstall.ps1"));
            Ok(un.Contains("Remove-ItemProperty 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Run' -Name 'HallowUpdates'"), "the uninstaller removes the same value");
            if (File.Exists(file)) File.Delete(file);
        }
        class ThrowingRunKey : IRunKey
        {
            public string Get(string n) { return null; }
            public void Set(string n, string v) { throw new UnauthorizedAccessException("denied"); }
            public void Delete(string n) { throw new UnauthorizedAccessException("denied"); }
        }

        static void StoreLogos()
        {
            Ok(StoreIcons.IdentityOf("Contoso.Music_1.2.3.0_x64__abc") == "Contoso.Music" && StoreIcons.VersionOf("Contoso.Music_1.2.3.0_x64__abc") == "1.2.3.0", "a package's identity and version from its full name");
            var full = "Contoso.Music_1.2.3.0_x64__abc";
            Ok(StoreIcons.IndirectString(full, "ms-resource:AppName") == "@{Contoso.Music_1.2.3.0_x64__abc?ms-resource://Contoso.Music/Resources/AppName}", "ms-resource:Name -> the indirect string");
            Ok(StoreIcons.IndirectString(full, "ms-resource:/Strings/Title") == "@{Contoso.Music_1.2.3.0_x64__abc?ms-resource://Contoso.Music/Strings/Title}", "ms-resource:/path -> the indirect string");
            Ok(StoreIcons.IndirectString(full, "ms-resource://Other/Res/X") == "@{Contoso.Music_1.2.3.0_x64__abc?ms-resource://Other/Res/X}" && StoreIcons.IndirectString(full, "Contoso Music") == null, "a full ms-resource uri kept; a plain name needs nothing");
            string dn, logo;
            var app = "<?xml version=\"1.0\"?><Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\"><Identity Name=\"Contoso.Music\"/><Properties><DisplayName>Contoso Music</DisplayName><PublisherDisplayName>Contoso</PublisherDisplayName><Logo>Assets\\StoreLogo.png</Logo></Properties></Package>";
            Ok(StoreIcons.ParseManifest(app, out dn, out logo) && dn == "Contoso Music" && logo == "Assets\\StoreLogo.png", "manifest: display name and logo");
            var fw = "<Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\"><Properties><DisplayName>Runtime</DisplayName><Framework>true</Framework><Logo>logo.png</Logo></Properties></Package>";
            Ok(!StoreIcons.ParseManifest(fw, out dn, out logo), "a framework package is skipped");
            Ok(!StoreIcons.ParseManifest("<Package><Properties>", out dn, out logo) && !StoreIcons.ParseManifest(null, out dn, out logo), "a broken manifest is skipped");
            Ok(!StoreIcons.ParseManifest("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><Package><Properties><DisplayName>&e;</DisplayName><Logo>a.png</Logo></Properties></Package>", out dn, out logo), "a manifest with a DTD is refused (nothing is fetched)");
            Func<string[], Func<string, IEnumerable<string>>> files = names => d => names;
            Ok(StoreIcons.ResolveLogo("C:\\Pkg", "Assets\\StoreLogo.png", files(new[] { "StoreLogo.png", "StoreLogo.scale-200.png" })) == "C:\\Pkg\\Assets\\StoreLogo.png", "logo: the file itself when it's there");
            Ok(StoreIcons.ResolveLogo("C:\\Pkg", "Assets\\StoreLogo.png", files(new[] { "StoreLogo.scale-100.png", "StoreLogo.scale-200.png", "StoreLogo.scale-400_contrast-black.png", "Other.scale-400.png" })) == "C:\\Pkg\\Assets\\StoreLogo.scale-200.png", "logo: the largest scale, never a high-contrast one");
            Ok(StoreIcons.ResolveLogo("C:\\Pkg", "Assets/Logo.png", files(new[] { "Logo.targetsize-24.png", "Logo.targetsize-48.png", "Logo.targetsize-256.png", "Logo.targetsize-48_altform-unplated.png" })) == "C:\\Pkg\\Assets\\Logo.targetsize-48.png", "logo: the target size closest above 48 px (plain before altform)");
            Ok(StoreIcons.ResolveLogo("C:\\Pkg", "Assets\\StoreLogo.png", files(new[] { "StoreLogo.scale-100_contrast-white.png" })) == null && StoreIcons.ResolveLogo("C:\\Pkg", "..\\x.png", files(new[] { "x.png" })) == null && StoreIcons.ResolveLogo("C:\\Pkg", "C:\\x.png", files(new[] { "x.png" })) == null, "logo: nothing usable / outside the package = none");
            // the same on real files made in the temp folder
            var pkg = Path.Combine(Dir, "pkg demo"); Directory.CreateDirectory(Path.Combine(pkg, "Assets"));
            foreach (var n in new[] { "StoreLogo.scale-100.png", "StoreLogo.scale-200.png", "StoreLogo.scale-200_contrast-black.png" }) File.WriteAllBytes(Path.Combine(pkg, "Assets", n), new byte[] { 1 });
            Ok(StoreIcons.ResolveLogo(pkg, "Assets\\StoreLogo.png", d => Directory.GetFiles(d).Select(Path.GetFileName)) == Path.Combine(pkg, "Assets", "StoreLogo.scale-200.png"), "logo: found on disk (temp folder)");
            // matching rows to packages
            var list = Demo.StorePackages().List;
            Func<Pkg, StorePackage> m = p => StoreIcons.Match(p, list);
            var spotify = new Pkg { Name = "Spotify Music", Id = "9NCBCSZSJRSB", Source = "msstore", Version = "1.2.74.477.0", Available = "1.2.76.298.0" };
            Ok(m(spotify) != null && m(spotify).Identity == "SpotifyAB.SpotifyMusic", "a Store row: its package");
            Ok(m(new Pkg { Name = "Spotify Music", Id = "Spotify.Spotify", Source = "winget", Version = "1" }) == null, "an app installer row never takes a Store package's logo");
            Ok(m(new Pkg { Name = "Spotify Music (Beta)", Id = "9X", Source = "msstore", Version = "1" }) != null, "the name without brackets matches too");
            Ok(m(new Pkg { Name = "Unknown Store App", Id = "9Y", Source = "msstore", Version = "1" }) == null, "no package: no logo");
            var two = new List<StorePackage> {
                new StorePackage { FullName = "A.Notes_1.0.0.0_x64__a", Identity = "A.Notes", DisplayName = "Notes", Version = "1.0.0.0", LogoPath = "C:\\A\\1\\logo.png" },
                new StorePackage { FullName = "A.Notes_2.0.0.0_x64__a", Identity = "A.Notes", DisplayName = "Notes", Version = "2.0.0.0", LogoPath = "C:\\A\\2\\logo.png" } };
            var notes = new Pkg { Name = "Notes", Id = "9N", Source = "msstore", Version = "1.0.0.0" };
            Ok(StoreIcons.Match(notes, two).Version == "1.0.0.0" && StoreIcons.Match(new Pkg { Name = "Notes", Id = "9N", Source = "msstore", Version = "?" }, two).Version == "2.0.0.0", "one app listed twice: the installed version, else the newest");
            two.Add(new StorePackage { FullName = "B.Notes_5.0.0.0_x64__b", Identity = "B.Notes", DisplayName = "Notes", Version = "5.0.0.0", LogoPath = "C:\\B\\logo.png" });
            Ok(StoreIcons.Match(notes, two) == null, "two different apps with the same name: no guess");
            // the controller
            bool threw = false; try { new RealStorePackages().Packages(); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the real package list is never read in test mode");
            var c = Demo12(false, null); var fsp = Demo.StorePackages(); c.StoreApps = fsp;
            var sp = c.Last.Items.First(p => p.IsStore);
            Ok(c.LoadIcons(c.Last.Items) == 7 && c.IconFor(sp) != null && fsp.Reads == 1, "the Store row gets its logo (the other icons as before)");
            Ok(((FakeIconLoader)c.IconLoader).Loaded.Any(x => x.StartsWith(list[0].LogoPath)), "the logo file is what's loaded");
            var c2 = new Controller(new Winget(new FakeRunner().On("upgrade", 0, Demo.Table(true, new[] { "Demo Tool", "Demo.Tool", "1.0", "2.0", "winget" })), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            var fsp2 = new FakeStorePackages(); c2.StoreApps = fsp2; c2.IconLoader = new FakeIconLoader(); c2.CheckNow(); c2.LoadIcons(c2.Last.Items);
            Ok(fsp2.Reads == 0, "no Store row: the package list isn't read");
            // a Store app with a classic installer has an Uninstall entry instead
            var c3 = new Controller(new Winget(new FakeRunner().On("upgrade", 0, Demo.Table(true, new[] { "Contoso Classic", "XPDEMO123", "1.0", "2.0", "msstore" })), "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
            c3.StoreApps = new FakeStorePackages(); c3.IconLoader = new FakeIconLoader();
            c3.Uninstall = new FakeUninstall { List = { new UninstallEntry { DisplayName = "Contoso Classic", DisplayIcon = "C:\\Contoso\\classic.exe,0", DisplayVersion = "1.0" } } };
            c3.CheckNow();
            Ok(c3.LoadIcons(c3.Last.Items) == 1 && ((FakeIconLoader)c3.IconLoader).Loaded.Contains("C:\\Contoso\\classic.exe|0"), "a Store app without a package logo: its Uninstall entry's icon");
            var c4 = Demo12(false, null); c4.Uninstall = null; c4.StoreApps = Demo.StorePackages();
            Ok(c4.LoadIcons(c4.Last.Items) == 1, "Store logos work without the Uninstall list");
            var w = new MainWindow(c); c.Win = w; w.Go("updates");
            var imgs = Tree(w).OfType<System.Windows.Controls.Image>().Select(x => x.Source).ToList();
            Ok(imgs.Contains(c.IconFor(sp)), "the Store row shows the logo");
            w.ClosingForQuit = true; w.Close();
            foreach (var n in new[] { "StoreLogo.scale-100.png", "StoreLogo.scale-200.png", "StoreLogo.scale-200_contrast-black.png" }) File.Delete(Path.Combine(pkg, "Assets", n));
            Directory.Delete(Path.Combine(pkg, "Assets")); Directory.Delete(pkg);
            Ok(Program.Version == "1.5" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.0.0", "version 1.5 (1.5.0.0)");
        }
    }
}
