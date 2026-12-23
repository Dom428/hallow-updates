// Hallow Updates - every app update in one place, using Windows' own winget. Part of the Hallow family: a normal window (a tray icon
// only in tray mode), the family pipe "HallowFamily.Updates.<user>" (counts only), status.json, theme.json light / dark + accent,
// crash reports that stay on this PC (paths scrubbed), updates from GitHub that ask first, --snap for developer screenshots.
//   HallowUpdates.exe                    the window (a second start brings the first one up)
//   HallowUpdates.exe --tray             tray mode for this run: no window at start, a daily check (never during a game), one quiet
//                                        notification when updates are available. Off by default; Hallow Setup can start it with Windows.
//                                        v1.2: optional "update while idle" (off by default) and a restart reminder.
//                                        v1.3: Settings > Tray can start it like this with Windows (HKCU Run, off by default).
//   HallowUpdates.exe --cmd <line>       a family-pipe command (ping / status / open / check / menu / invoke / quit)
//   HallowUpdates.exe --snap <folder>    PNGs of every page, dark and light, from a made-up PC (fake winget - nothing is run)
// Never elevates by itself, never accepts an agreement by itself, never updates while a full-screen game runs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Hallow Updates")]
[assembly: AssemblyProduct("Hallow Updates")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("Every app update in one place, using Windows' own app installer")]
[assembly: AssemblyVersion("1.4.1.0")]
[assembly: AssemblyFileVersion("1.4.1.0")]

namespace HallowUpdates
{
    public static class Program
    {
        public const string Version = "1.4.1";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; UpdatesSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            bool tray = args.Contains("--tray");
            var startS = UpdatesSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowUpdates" + leaf, out created);
            if (!created)
            {
                if (tray) return 0;   // started with Windows while it already runs
                var page = args.FirstOrDefault(a => !a.StartsWith("--"));
                for (int i = 0; i < 12; i++) { var r = Family.Send("Updates", "open" + (page != null ? " " + page : ""), 5000); if (r != null) return r.StartsWith("ok") ? 0 : 1; Thread.Sleep(250); }
                return 2;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            Controller c;
            if (Paths.TestMode)
            {
                c = new Controller(new Winget(Demo.Runner(File.Exists(Path.Combine(Paths.TestDir, "store-agreement"))), "winget.exe"), Demo.Hallow(), new FakeGames(), startS, false);
                c.Uninstall = Demo.Uninstall(); c.IconLoader = new FakeIconLoader(); c.Sizes = Demo.Sizes(); c.Idle = new FakeIdle();
                c.StoreApps = Demo.StorePackages(); c.RunKey = new FileRunKey(Path.Combine(Paths.TestDir, "run-key.json"));   // v1.3: never the real Run key
            }
            else
            {
                var runner = new RealRunner();
                c = new Controller(new Winget(runner, Winget.Find()), new RealHallowSource(runner, HallowApps.FindSetup()), new RealGames(), startS, false);
                c.Uninstall = new RealUninstall(); c.IconLoader = new RealIconLoader(); c.Sizes = new RealSizeProbe(); c.Idle = new RealIdle();
                c.StoreApps = new RealStorePackages(); c.RunKey = new RealRunKey();
            }
            c.Start(tray || startS.TrayMode, !tray);
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowUpdates.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowUpdates\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                var fill = (Color)ColorConverter.ConvertFromString(Accent.FillHex); var line = (Color)ColorConverter.ConvertFromString(Accent.TextHex);
                d["SelBg"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x38 : 0x40), fill.R, fill.G, fill.B));
                d["SelLine"] = Frozen(Color.FromArgb(0xB0, line.R, line.G, line.B));
                d["HoverBg"] = Frozen(Look.IsLight ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x10, 255, 255, 255));
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowUpdates.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }
    }

    public static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    }

    public class Controller
    {
        public static Controller Current;
        public readonly UpdatesSettings S;
        public readonly Winget W;
        public readonly IHallowSource Hallow;
        public readonly IGameCheck Games;
        public readonly bool SnapMode;
        public HistoryStore History;
        public ListResult Last;                         // the last winget list
        public List<Pkg> HallowItems = new List<Pkg>(); public string HallowError; public bool HallowChecked;
        public bool Checking; public DateTime? LastCheck;
        public string WingetVersion;
        public UpdateQueue Queue;                       // the current or last run
        public bool AgreementHidden;                    // "Not now" on the source-agreement card (this session)
        public bool GameNow;                            // refreshed every few seconds (read only)
        public bool TrayActive; public Tray TrayIcon;
        public MainWindow Win;
        public event Action Changed;
        public string Message;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        DispatcherTimer statusSoon; string lastStatus; bool exiting;
        public Action ShutdownApp; public bool Exiting { get { return exiting; } }   // 1.3.2: tests (closing the window without ending the test run)

        public Controller(Winget w, IHallowSource hallow, IGameCheck games, UpdatesSettings s, bool snap)
        {
            Current = this; W = w; Hallow = hallow; Games = games; S = s ?? new UpdatesSettings(); SnapMode = snap;
            History = snap ? new HistoryStore(null) : HistoryStore.Load(Paths.History);
        }
        public void Start(bool tray, bool showWindow)
        {
            Family.Serve("Updates", Command);
            Win = new MainWindow(this);
            if (showWindow) Win.Show();
            if (tray) { TrayActive = true; TrayIcon = new Tray(this); }
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            var game = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) }; game.Tick += (s, e) => PollGame(); game.Start();
            var daily = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) }; daily.Tick += (s, e) => { DailyTick(); RestartTick(); }; daily.Start();
            var idle = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) }; idle.Tick += (s, e) => IdleTick(); idle.Start();
            ShowCrashNotice();
            new Thread(() => { var v = W.VersionText(); ui.BeginInvoke(new Action(() => { WingetVersion = v; Fire(); })); }) { IsBackground = true }.Start();
            if (showWindow) Check(false, null); else DailyTick();
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
        }
        void Fire() { var h = Changed; if (h != null) h(); WriteStatus(false); }
        public void Say(string msg) { Message = msg; Fire(); }
        void PollGame()
        {
            if (SnapMode) return;
            new Thread(() => { bool g = false; try { g = Games.Running(); } catch { } ui.BeginInvoke(new Action(() => { if (g != GameNow) { GameNow = g; Fire(); } })); }) { IsBackground = true }.Start();
        }

        // ================================================================ what can be updated
        public bool WingetMissing { get { return W.Exe == null || (Last != null && Last.WingetMissing); } }
        public bool Busy { get { return Queue != null && Queue.Running; } }
        public Agreement SourceAgreement { get { return Last == null ? null : Last.SourceAgreement; } }
        public IEnumerable<Pkg> AllFound
        {
            get
            {
                var w = Last == null ? new List<Pkg>() : Last.Items.Where(p => p.Section != Section.Pinned && (S.IncludeUnknown || !p.UnknownVersion));
                return w.Concat(S.ShowHallowApps ? HallowItems : new List<Pkg>());
            }
        }
        public List<Pkg> Updatable { get { return AllFound.Where(p => !S.IsIgnored(p) && Settled(p) == null).ToList(); } }
        // 1.4.1: "settled" - offered by winget, tried here, and nothing changed: the newest history entry for this app has the same
        // From and To as the row now, and it said NotApplicable (doesn't apply to this copy) or Ok (yet the old version is still
        // listed). Such rows leave the list (never ticked, never counted, never updated by themselves) and come back by themselves
        // as soon as the offered or the installed version changes. OkRestart, failures, in use, declined... are not settled.
        public static HistoryEntry SettledBy(Pkg p, HistoryStore h)
        {
            if (p == null || p.IsHallow || h == null || string.IsNullOrEmpty(p.Key)) return null;
            var e = h.Newest(p.Key);   // newest first
            if (e == null || (e.Outcome != Outcome.NotApplicable.ToString() && e.Outcome != Outcome.Ok.ToString())) return null;
            if (!string.Equals(e.From ?? "", p.Version ?? "", StringComparison.OrdinalIgnoreCase) || !string.Equals(e.To ?? "", p.Available ?? "", StringComparison.OrdinalIgnoreCase)) return null;
            return e;
        }
        public HistoryEntry Settled(Pkg p) { return SettledBy(p, History); }
        public static string SettledReason(HistoryEntry e)
        {
            if (e == null) return null;
            return e.Outcome == Outcome.NotApplicable.ToString()
                ? "Windows' app installer offers this version but says it doesn't apply to the copy you have. Open the app itself - launchers like this usually update themselves."
                : "It was updated, but Windows still lists the old version " + (e.From ?? "") + ". The app may keep its own record - open it to check.";
        }
        // not ignored, but settled (shown in the quiet "Can't be updated from here" section)
        public List<Pkg> SettledNow { get { return AllFound.Where(p => !S.IsIgnored(p) && Settled(p) != null).ToList(); } }
        public List<Pkg> IgnoredNow { get { return AllFound.Where(p => S.IsIgnored(p)).ToList(); } }
        public static bool CanUpdate(Pkg p) { return p.IsHallow || !p.IdCut; }
        // "Update all": every updatable app except the ones winget keeps for explicit targeting
        public List<Pkg> AllForUpdateAll { get { return Updatable.Where(p => CanUpdate(p) && p.Section != Section.Explicit && !p.HallowNeedsWindow).ToList(); } }

        // ================================================================ checking (read only)
        public void Check(bool quiet, Action done)
        {
            if (Checking || Busy) { if (done != null) done(); return; }
            Checking = true; Fire();
            if (SnapMode) { CheckNow(); Checking = false; Fire(); if (done != null) done(); return; }
            new Thread(() =>
            {
                ListResult r = null; List<Pkg> h = null; string herr = null; bool hasked = false;
                try { if (W.JsonSupport == null) W.DetectJson(); } catch { }
                try { r = W.List(S.IncludeUnknown); if (r.Items.Any(p => p.IdCut)) W.ResolveCutIds(r.Items); } catch (Exception e) { r = new ListResult { Error = "The check didn't finish: " + Crash.NoPaths(e.Message) }; }
                try { if (S.ShowHallowApps && Hallow != null && Hallow.Available) { hasked = true; h = HallowApps.FromSetupJson(Hallow.ListJson(), out herr); } } catch { herr = "Hallow Setup didn't answer."; }
                ui.BeginInvoke(new Action(() =>
                {
                    Checking = false; Last = r; LastCheck = DateTime.Now; HallowChecked = hasked; HallowItems = h ?? new List<Pkg>(); HallowError = herr;
                    if (!quiet && r.Error != null) Message = null;
                    ApplyDetails(r.Items);
                    Fire(); if (done != null) done();
                    StartExtras(r.Items.ToList());
                }));
            }) { IsBackground = true, Name = "check" }.Start();
        }
        public void CheckNow()
        {
            Last = W.List(S.IncludeUnknown); LastCheck = SnapMode ? Demo.Today : DateTime.Now;
            if (S.ShowHallowApps && Hallow != null && Hallow.Available) { HallowChecked = true; HallowItems = HallowApps.FromSetupJson(Hallow.ListJson(), out HallowError); } else { HallowChecked = false; HallowItems = new List<Pkg>(); }
        }
        // ================================================================ v1.2: icons, download sizes, release notes (all read only)
        public IUninstallSource Uninstall; public IIconLoader IconLoader; public ISizeProbe Sizes; public IIdleCheck Idle;
        public IStorePackages StoreApps;   // v1.3: Store rows' logos
        public IRunKey RunKey;             // v1.3: Start with Windows (the user's Run key; a stand-in in tests, test mode and --snap)
        public string StartupExe = Program.ExePath;
        public bool StartsWithWindows { get { return StartWithWindows.IsOn(RunKey); } }
        // the switch in Settings > Tray: writes / removes "HallowUpdates" = "<exe>" --tray (null = done, else a sentence)
        public string SetStartWithWindows(bool on)
        {
            var err = StartWithWindows.Set(RunKey, on, StartupExe);
            if (err != null) Message = err;
            Fire();
            return err;
        }
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);      // app key -> icon
        readonly Dictionary<string, ImageSource> iconFiles = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);  // "path|index" -> icon or null
        readonly Dictionary<string, PkgDetails> details = new Dictionary<string, PkgDetails>(StringComparer.OrdinalIgnoreCase);      // "id|new version"
        public ImageSource IconFor(Pkg p) { ImageSource i; lock (icons) return p != null && icons.TryGetValue(p.Key, out i) ? i : null; }
        public PkgDetails DetailsFor(Pkg p) { PkgDetails d; lock (details) return p != null && details.TryGetValue(DetailsParse.Key(p), out d) ? d : null; }
        // each listed app -> its Uninstall entry -> its DisplayIcon (a worker thread in the app; directly in tests and --snap)
        public int LoadIcons(List<Pkg> pkgs)
        {
            if ((Uninstall == null && StoreApps == null) || IconLoader == null || pkgs == null) return 0;
            List<UninstallEntry> entries = null; try { if (Uninstall != null) entries = Uninstall.Entries(); } catch { }
            // v1.3: Microsoft Store rows - the package's own logo (asked only when there's a Store row)
            List<StorePackage> store = null; if (StoreApps != null && pkgs.Any(p => p.IsStore && !p.IsHallow)) { try { store = StoreApps.Packages(); } catch { } }
            if (entries == null && store == null) return 0;
            int n = 0;
            foreach (var p in pkgs)
            {
                if (p.IsHallow || exiting) continue;
                string path = null; int idx = 0;
                var sp = p.IsStore ? StoreIcons.Match(p, store) : null;
                if (sp != null) path = sp.LogoPath;
                else { var e = AppIcons.Match(p, entries); if (e != null) path = AppIcons.ParseDisplayIcon(e.DisplayIcon, out idx); }   // a Store app with a classic installer has an Uninstall entry
                if (path == null) continue;
                var k = path + "|" + idx; ImageSource img; bool have;
                lock (iconFiles) have = iconFiles.TryGetValue(k, out img);
                if (!have) { try { img = IconLoader.Load(path, idx, AppIcons.Size); } catch { img = null; } lock (iconFiles) iconFiles[k] = img; }
                if (img != null) { lock (icons) icons[p.Key] = img; n++; }
            }
            return n;
        }
        // "winget show" (read only) for each winget-source app, then one HEAD request for its installer's size. Asked once per app version.
        public int FetchDetails(List<Pkg> pkgs, Action<Pkg> each)
        {
            if (!S.ShowDetails || pkgs == null) return 0;
            int n = 0;
            foreach (var p in pkgs.Where(DetailsParse.Wanted))
            {
                if (exiting) break;
                var key = DetailsParse.Key(p);
                lock (details) if (details.ContainsKey(key)) continue;
                PkgDetails d = null; try { d = W.Show(p); } catch { }
                if (d == null) d = new PkgDetails();
                if (d.InstallerUrl != null && Sizes != null) { try { d.SizeBytes = Sizes.Size(d.InstallerUrl); } catch { d.SizeBytes = -1; } }
                lock (details) details[key] = d;
                n++; if (each != null) each(p);
            }
            return n;
        }
        public void ApplyDetails(IEnumerable<Pkg> pkgs)
        {
            if (pkgs == null) return;
            foreach (var p in pkgs) { var d = S.ShowDetails ? DetailsFor(p) : null; p.SizeBytes = d == null ? -1 : d.SizeBytes; p.ReleaseNotesUrl = d == null ? null : d.ReleaseNotesUrl; p.ReleaseNotes = d == null ? null : d.ReleaseNotes; }
        }
        // --snap and tests: icons and details straight away
        public void ExtrasNow() { var list = Last == null ? new List<Pkg>() : Last.Items; LoadIcons(list); FetchDetails(list, null); ApplyDetails(list); }
        void StartExtras(List<Pkg> pkgs)
        {
            if (SnapMode || pkgs.Count == 0) return;
            var t = new Thread(() =>
            {
                try { if (LoadIcons(pkgs) > 0) ui.BeginInvoke(new Action(Fire)); } catch { }
                try { FetchDetails(pkgs, p => ui.BeginInvoke(new Action(() => { if (Last != null) ApplyDetails(Last.Items); Fire(); }))); } catch { }
            }) { IsBackground = true, Name = "icons and sizes" };
            t.SetApartmentState(ApartmentState.STA);   // icons are made into WPF bitmaps here (frozen, then handed to the window)
            t.Start();
        }

        // the USER clicked "Accept" for this one source (the only place --accept-source-agreements is ever used), then a fresh check
        public void AcceptSource(string source, Action done)
        {
            if (string.IsNullOrEmpty(source) || Checking || Busy) return;
            Checking = true; Fire();
            Action<ListResult> after = r =>
            {
                Checking = false;
                if (r.SourceAgreement != null || r.Error != null) Message = "The Windows app installer still didn't accept the " + Pkg.SourceName(source) + " agreements" + (r.Error != null ? ". Details: " + r.Error : ".");
                Fire(); Check(false, done);
            };
            if (SnapMode) { after(W.AcceptSource(source)); return; }
            new Thread(() => { ListResult r; try { r = W.AcceptSource(source); } catch (Exception e) { r = new ListResult { Error = Crash.NoPaths(e.Message) }; } ui.BeginInvoke(new Action(() => after(r))); }) { IsBackground = true }.Start();
        }

        // ================================================================ updating
        public UpdateQueue MakeQueue(IEnumerable<QueueItem> items)
        {
            var q = new UpdateQueue(items, (it, progress) => it.P.IsHallow ? Hallow.Update(it.P.HallowName, progress) : W.Upgrade(it.P, it.AcceptPackage, progress), Games);
            q.Changed += () => OnUi(Fire);
            q.ItemDone += it => OnUi(() => { History.Record(it.P, it.Result, SnapMode ? Demo.Today : DateTime.Now); });
            q.Finished += () => OnUi(() => AfterRun(q));
            return q;
        }
        void OnUi(Action a) { if (ui.CheckAccess()) a(); else ui.BeginInvoke(a); }
        public string StartUpdates(List<Pkg> pkgs, bool acceptPackage)
        {
            if (Busy) return "Updates are already running.";
            var list = pkgs.Where(CanUpdate).ToList();
            if (list.Count == 0) return "Nothing to update.";
            Queue = MakeQueue(list.Select(p => new QueueItem { P = p, AcceptPackage = acceptPackage }));
            if (Win != null) Win.Go("progress");
            if (SnapMode) Queue.RunSync(); else Queue.Start();
            Fire(); return null;
        }
        void AfterRun(UpdateQueue q)
        {
            // what was updated leaves the list; a fresh check later shows what's still out there
            // 1.4.1: a winget app whose installer "doesn't apply" stays listed (its history now settles it into "Can't be updated from here")
            var done = new HashSet<string>(q.Items.Where(i => i.Result != null && (i.Result.Updated || (i.Result.Good && i.P.IsHallow))).Select(i => i.P.Key), StringComparer.OrdinalIgnoreCase);
            if (Last != null) Last.Items.RemoveAll(p => done.Contains(p.Key));
            HallowItems.RemoveAll(p => done.Contains(p.Key));
            // v1.2: updates that asked for a restart - remembered until Hallow Updates stops (a restart ends it too), reminded once in the tray
            var rs = q.Items.Count(i => i.Result != null && i.Result.Outcome == Outcome.OkRestart);
            if (rs > 0) { RestartNeeded += rs; RestartSince = SnapMode ? Demo.Today : DateTime.Now; restartReminded = false; RestartHidden = false; if (TrayIcon != null) TrayIcon.SetRestart(RestartNeeded); }
            if (q.Idle)
            {
                var text = IdleSummary(q);
                if (TrayIcon != null && text != null) TrayIcon.Notify(text);
            }
            else if (TrayActive && (Win == null || !Win.IsVisible) && TrayIcon != null && q.Items.Count > 0)
                TrayIcon.Notify(RunSummary(q));
            Fire();
        }

        // 1.4.1: the tray's words after a run - "doesn't apply" is never counted as updated
        public static string NotApplicableCount(int n) { return n + (n == 1 ? " wasn't" : " weren't") + " installed (the update doesn't apply to the copy on this PC)"; }
        public static string RunSummary(UpdateQueue q)
        {
            var t = q.Ok + " of " + q.Items.Count + " updated";
            var more = new List<string>();
            if (q.Bad > 0) more.Add(q.Bad + " need" + (q.Bad == 1 ? "s" : "") + " a look");
            if (q.NotApplicable > 0) more.Add(NotApplicableCount(q.NotApplicable));
            if (more.Count > 0) t += " - " + string.Join(", ", more);
            t += ".";
            if (q.Items.Any(i => i.Result != null && i.Result.Outcome == Outcome.OkRestart)) t += " Restart Windows to finish.";
            return t;
        }

        // ================================================================ v1.2: restart reminder
        public int RestartNeeded; public DateTime? RestartSince; public bool RestartHidden; bool restartReminded;
        public const double RestartRemindHours = 4;
        public static string RestartText(int n) { return "Restart Windows to finish " + (n == 1 ? "1 update." : n + " updates."); }
        public static bool RestartReminderDue(DateTime? since, bool reminded, DateTime now) { return since.HasValue && !reminded && (now - since.Value).TotalHours >= RestartRemindHours; }
        // one reminder, a few hours after updates asked for a restart (never during a game; Hallow Updates never restarts Windows itself)
        public string RestartTick() { return RestartTick(DateTime.Now); }
        public string RestartTick(DateTime now)
        {
            if (!TrayActive || RestartNeeded == 0 || GameNow || Busy || !RestartReminderDue(RestartSince, restartReminded, now)) return null;
            restartReminded = true; var t = RestartText(RestartNeeded) + " Hallow Updates never restarts it for you.";
            if (TrayIcon != null) TrayIcon.Notify(t);
            return t;
        }

        // ================================================================ v1.2: update while idle (tray mode, off by default)
        // Only when nobody has touched the PC for IdleMinutes, never during a game (checked again before every app - a game or the user
        // coming back stops the rest), only apps whose last update here went fine, one at a time, at most once an hour, never an
        // agreement, then one summary notification.
        public const int IdleMinutes = 15;
        public static bool LastWentFine(Pkg p, HistoryStore h)
        {
            var e = h == null ? null : h.Entries.FirstOrDefault(x => string.Equals(x.Id, p.Key, StringComparison.OrdinalIgnoreCase));   // newest first
            return e != null && e.Outcome == Outcome.Ok.ToString();
        }
        // winget apps (not Hallow apps, not explicit-targeting, not unknown versions, a full id) whose last update here was "Updated"
        public static List<Pkg> IdleCandidates(IEnumerable<Pkg> updatable, HistoryStore h)
        {
            return updatable.Where(p => !p.IsHallow && CanUpdate(p) && p.Section == Section.Normal && !p.UnknownVersion && LastWentFine(p, h)).ToList();
        }
        public List<Pkg> IdleNow { get { return IdleCandidates(Updatable, History); } }
        // why it shouldn't start now (null = it may)
        public string IdleBlock(bool game, TimeSpan idle, DateTime now)
        {
            if (!S.IdleUpdate) return "off";
            if (!TrayActive) return "not in tray mode";
            if (Busy || Checking) return "busy";
            if (game) return "a game is running";
            if (idle < TimeSpan.FromMinutes(IdleMinutes)) return "the PC is in use";
            DateTime last; if (DateTime.TryParse(S.LastIdleRun, out last) && (now - last).TotalMinutes < 60 && now >= last) return "ran less than an hour ago";
            if (Last == null || Last.Error != null || WingetMissing) return "no list yet";
            if (IdleNow.Count == 0) return "nothing that updated fine before";
            return null;
        }
        public string TryIdleUpdate(bool game, TimeSpan idle, DateTime now)
        {
            var why = IdleBlock(game, idle, now); if (why != null) return why;
            S.LastIdleRun = now.ToString("s"); S.Save();
            Queue = MakeQueue(IdleNow.Select(p => new QueueItem { P = p }));
            Queue.Idle = true;
            Queue.StopBefore = () =>
            {
                bool g; try { g = Games.Running(); } catch { g = true; }
                if (g) return "a game started";
                var i = Idle == null ? TimeSpan.Zero : Idle.IdleFor();
                return i < TimeSpan.FromMinutes(IdleMinutes) ? "you came back" : null;
            };
            if (SnapMode) Queue.RunSync(); else Queue.Start();
            Fire(); return null;
        }
        public static string IdleSummary(UpdateQueue q)
        {
            int ran = q.Items.Count(i => i.Result != null && i.Result.Outcome != Outcome.Skipped && i.Result.Outcome != Outcome.Cancelled);
            if (ran == 0) return null;
            var t = "While you were away: " + q.Ok + " of " + Fmt.Count(ran, "app") + " updated";
            if (q.Bad > 0) t += " - " + q.Bad + " need" + (q.Bad == 1 ? "s" : "") + " a look";
            if (q.NotApplicable > 0) t += (q.Bad > 0 ? ", " : " - ") + NotApplicableCount(q.NotApplicable);
            var left = q.Items.Count(i => i.Result != null && i.Result.Outcome == Outcome.Skipped);
            if (left > 0) t += " (" + left + " left for later: " + q.StoppedBecause + ")";
            t += ".";
            if (q.Items.Any(i => i.Result != null && i.Result.Outcome == Outcome.OkRestart)) t += " Restart Windows to finish.";
            return t;
        }
        void IdleTick()
        {
            if (!TrayActive || !S.IdleUpdate || Busy || Checking || SnapMode || Idle == null) return;
            new Thread(() =>
            {
                bool game; try { game = Games.Running(); } catch { game = true; }
                TimeSpan idle; try { idle = Idle.IdleFor(); } catch { idle = TimeSpan.Zero; }
                ui.BeginInvoke(new Action(() =>
                {
                    // a list older than a day: look again first (read only); the next tick decides
                    if (!game && idle >= TimeSpan.FromMinutes(IdleMinutes) && (!LastCheck.HasValue || (DateTime.Now - LastCheck.Value).TotalHours > 24)) { Check(true, null); return; }
                    TryIdleUpdate(game, idle, DateTime.Now);
                }));
            }) { IsBackground = true }.Start();
        }
        public void Pause() { if (Queue != null) { Queue.PauseRequested = true; Fire(); } }
        public void Resume() { if (Queue != null) { Queue.PauseRequested = false; Fire(); } }
        public void CancelRest() { if (Queue != null) { Queue.CancelRequested = true; Fire(); } }

        // ================================================================ the ignore list
        // v1.4: skipping / ignoring says what happened, with Undo (the rule it replaced comes back, and the tick too)
        public class IgnoreUndo { public string Key, Name, Text; public IgnoreRule Before; public bool WasTicked; }
        public IgnoreUndo LastIgnore;
        public void Ignore(Pkg p, bool thisVersionOnly)
        {
            var before = S.Ignored.FirstOrDefault(r => string.Equals(r.Id, p.Key, StringComparison.OrdinalIgnoreCase));
            LastIgnore = new IgnoreUndo { Key = p.Key, Name = p.Name, WasTicked = Win != null && Win.Ticks.Contains(p.Key),
                Before = before == null ? null : new IgnoreRule { Id = before.Id, Name = before.Name, Version = before.Version } };
            S.Ignore(p, thisVersionOnly); S.Save(); if (Win != null) Win.Ticks.Remove(p.Key);
            Message = LastIgnore.Text = thisVersionOnly ? "Skipped " + p.Name + " " + p.Available + " - it shows again when a newer version comes out." : "Ignoring " + p.Name + " (every version) - Settings > Ignored lists it.";
            Fire();
        }
        public bool CanUndoIgnore { get { return LastIgnore != null && Message != null && Message == LastIgnore.Text; } }
        public bool UndoIgnore()
        {
            var u = LastIgnore; if (u == null) return false;
            LastIgnore = null;
            S.Unignore(u.Key); if (u.Before != null) S.Ignored.Add(u.Before);
            S.Save();
            if (u.WasTicked && Win != null) Win.Ticks.Add(u.Key);
            Message = null; Fire();
            return true;
        }
        public void Unignore(string key) { S.Unignore(key); S.Save(); if (LastIgnore != null && string.Equals(LastIgnore.Key, key, StringComparison.OrdinalIgnoreCase)) LastIgnore = null; Fire(); }

        // ================================================================ tray mode: the daily check
        public static bool DailyDue(string lastDaily, DateTime now) { DateTime t; return !DateTime.TryParse(lastDaily, out t) || (now - t).TotalHours >= 24; }
        public static string NotifyKey(IEnumerable<Pkg> pkgs) { return string.Join(",", pkgs.Select(p => p.Key + "=" + p.Available).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)); }
        // returns the notification text, or null for none (nothing new since the last one)
        public string DailyNotice()
        {
            var list = Updatable; if (list.Count == 0) return null;
            var key = NotifyKey(list); if (key == S.LastNotified) return null;
            S.LastNotified = key; S.Save();
            return list.Count == 1 ? "1 app update is available." : list.Count + " app updates are available.";
        }
        public void DailyTick()
        {
            if (!TrayActive || !S.DailyCheck || Busy || Checking || SnapMode) return;
            if (!DailyDue(S.LastDailyCheck, DateTime.Now)) return;
            new Thread(() =>
            {
                bool game = false; try { game = Games.Running(); } catch { }
                if (game) return;   // never during a game - the next tick tries again
                ui.BeginInvoke(new Action(() => Check(true, () =>
                {
                    S.LastDailyCheck = DateTime.Now.ToString("s"); S.Save();
                    var text = DailyNotice(); if (text != null && TrayIcon != null) TrayIcon.Notify(text);
                })));
            }) { IsBackground = true }.Start();
        }

        // ================================================================ look
        public void ApplyLook(bool force)
        {
            var light = Look.Resolve(S.Look, Accent.FilePath); var acc = Accent.Pick(S.UseHallowAccent);
            if (!force && light == Look.IsLight && acc == Accent.Hex) return;
            Look.IsLight = light; Accent.Hex = acc; Program.LoadTheme(Application.Current); Look.TitleBars();
            if (Win != null) Win.Rebuild();
            WriteStatus(false);
        }
        void ShowCrashNotice()
        {
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Message = "Hallow Updates closed unexpectedly last time. A crash report was saved on this PC (Settings > About). Nothing was sent anywhere.";
        }
        public void OpenUrl(string url)
        {
            if (SnapMode || Paths.TestMode || url == null || !(url.StartsWith("https://") || url.StartsWith("http://") || url.StartsWith("ms-windows-store://"))) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
        public void OpenFolder(string dir) { if (SnapMode || Paths.TestMode) return; try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } }

        // ================================================================ the family pipe (counts only)
        bool OnUiWait(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public string Command(string line)
        {
            var l = (line ?? "").Trim(); if (l.Length == 0) return "error no command";
            int sp = l.IndexOf(' '); var cmd = (sp < 0 ? l : l.Substring(0, sp)).ToLowerInvariant(); var arg = sp < 0 ? "" : l.Substring(sp + 1).Trim().ToLowerInvariant();
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Updates" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUiWait(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open") { string err = null; if (!OnUiWait(() => err = Open(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "check") { string err = null; if (!OnUiWait(() => err = CheckCmd())) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "menu") { List<object> items = null; return OnUiWait(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Updates" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; if (!OnUiWait(() => err = Invoke(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { if (Busy) return "error busy updating"; new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        string CheckCmd() { if (Busy) return "busy updating"; if (W.Exe == null) return "winget missing"; Check(true, null); return null; }
        public string Open(string page)
        {
            var p = string.IsNullOrEmpty(page) ? "updates" : page;
            if (p != "updates" && p != "progress" && p != "history" && p != "settings") return "unknown page";
            if (Win == null) return "no window";
            if (p == "progress" && Queue == null) p = "updates";
            Win.Go(p); Win.Bring(); return null;
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            var n = Updatable.Count;
            var items = new List<object> { it("updates", "Updates (" + n + ")") };
            if (Queue != null) items.Add(it("progress", Busy ? "Updating..." : "Last run"));
            items.Add(it("history", "History"));
            items.Add(new Dictionary<string, object> { { "id", "-" } });
            items.Add(it("check", "Check now")); items.Add(it("settings", "Settings"));
            return items;
        }
        public string Invoke(string id)
        {
            switch (id)
            {
                case "updates": case "progress": case "history": case "settings": return Open(id);
                case "check": return CheckCmd();
            }
            return "unknown item";
        }
        public string StatusJson()
        {
            var up = Updatable; var q = Queue;
            return Family.Json(new Dictionary<string, object> {
                { "app", "Updates" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "wingetFound", !WingetMissing }, { "updatesAvailable", up.Count },
                { "wingetUpdates", up.Count(p => !p.IsHallow && !p.IsStore) }, { "storeUpdates", up.Count(p => p.IsStore) }, { "hallowUpdates", up.Count(p => p.IsHallow) },
                { "explicitTargeting", up.Count(p => p.Section == Section.Explicit) }, { "ignored", IgnoredNow.Count }, { "ignoreRules", S.Ignored.Count },
                { "unknownVersionHidden", Last == null ? 0 : Last.UnknownHidden }, { "pinned", Last == null ? 0 : Last.PinnedHidden },
                { "agreementsNeeded", SourceAgreement != null }, { "checking", Checking }, { "lastCheck", LastCheck.HasValue ? Family.Time(LastCheck.Value) : null },
                { "updating", Busy }, { "queued", q == null ? 0 : q.Left }, { "doneThisRun", q == null ? 0 : q.Ok }, { "failedThisRun", q == null ? 0 : q.Bad },
                { "paused", q != null && q.Paused }, { "waitingForGame", q != null && q.WaitingForGame }, { "gameRunning", GameNow },
                { "historyEntries", History.Entries.Count }, { "trayMode", TrayActive },
                { "idleUpdate", S.IdleUpdate }, { "updatingWhileIdle", Busy && q.Idle }, { "restartNeeded", RestartNeeded },
                { "startWithWindows", StartsWithWindows },   // v1.3
                { "majorUpdates", up.Count(p => Changes.Kind(p) == ChangeKind.Major) },   // v1.4: updates whose first version number changes (a count only)
                { "cantUpdateHere", SettledNow.Count },   // 1.4.1: offered, tried, and nothing changed (not in updatesAvailable; a count only)
                { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); var key = System.Text.RegularExpressions.Regex.Replace(json, "\"updated\":\"[^\"]*\"", ""); if (key == lastStatus && !force) return; lastStatus = key; new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            if (force) lastStatus = null;
            statusSoon.Stop(); statusSoon.Start();
        }
        public void Quit()
        {
            if (exiting) return; exiting = true;
            try { Family.WriteStatus(StatusJson()); } catch { }
            Family.Stopping = true;
            if (TrayIcon != null) TrayIcon.Dispose();
            if (Win != null) { Win.ClosingForQuit = true; Win.Close(); }
            if (ShutdownApp != null) ShutdownApp(); else Application.Current.Shutdown();
        }

        // ================================================================ Hallow Updates' own updates
        GhRelease pending; public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking the update server for a newer Hallow Updates...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach the update server - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Updates v" + Updater.Ver(r.Version) + " is available."; if (!manual) Message = UpdateText + " Settings > About installs it."; }
                    Fire();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (Busy) { Ask.Tell(owner, "Update Hallow Updates", "Updates are still running - update Hallow Updates when they're done."); return; }
            if (!Ask.Confirm(owner, "Update Hallow Updates", "Install Hallow Updates v" + Updater.Ver(pending.Version) + " now?\n\nIt downloads from Hallow's release page, checks the file, and reopens by itself.", "Install now", "Not now", AskTone.Plain)) return;
            var r = pending; UpdateText = "Updating..."; Fire();
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Updates reopens by itself."; Fire(); })); }) { IsBackground = true }.Start();
        }
    }
}
