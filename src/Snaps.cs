// Hallow Updates - "--snap <folder>": every page drawn to PNGs in dark and light, at 1200 and 880 px wide, from a made-up PC (a fake
// winget and a fake Hallow Setup - nothing is run, nothing is saved, no pipe).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowUpdates
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                foreach (var wide in new[] { 1200, 880 })
                {
                    double h = wide == 1200 ? 780 : 680; var tag = look + "-" + wide;
                    Controller c; MainWindow w;
                    // the list with updates (winget + Microsoft Store + Hallow apps)
                    Make(false, out c, out w); w.Go("updates");
                    Save(w, dir, "updates-" + tag, wide, h); Save(w, dir, "updates-full-" + tag, wide, 0); Done(w);
                    // v1.4: "What's new" opened, sorted by download size; a search; a search that finds nothing; a skip with Undo
                    Make(false, out c, out w); c.S.SortBy = "size"; w.Expanded.Add("Mozilla.Firefox"); w.Go("updates");
                    Save(w, dir, "updates-notes-" + tag, wide, h); Done(w);
                    Make(false, out c, out w); w.Go("updates"); w.Query = "py";
                    Save(w, dir, "updates-search-" + tag, wide, h); w.Query = "zzz";
                    Save(w, dir, "updates-search-none-" + tag, wide, h); Done(w);
                    // 1.4.1: offered, tried, nothing changed - the quiet section, closed and opened; then a "doesn't apply" result
                    Make(false, out c, out w); Settle(c); w.Go("updates");
                    Save(w, dir, "settled-closed-" + tag, wide, h); w.SettledOpen = true; w.Rebuild();
                    Save(w, dir, "settled-open-" + tag, wide, 0); Done(w);
                    Make(false, out c, out w); Settle(c);
                    c.StartUpdates(new List<Pkg> { c.SettledNow.First(p => p.Id == "CinderStudios.Cinders"), c.Updatable.First(p => p.Id == "7zip.7zip") }, false);
                    w.Go("progress"); Save(w, dir, "settled-results-" + tag, wide, h); w.Go("history");
                    Save(w, dir, "settled-history-" + tag, wide, h); Done(w);
                    Make(false, out c, out w); w.Go("updates"); c.Ignore(c.Updatable.First(p => p.Id == "Notepad++.Notepad++"), true); w.Rebuild();
                    Save(w, dir, "updates-undo-" + tag, wide, h); Done(w);
                    // the Microsoft Store source wants its agreements accepted
                    Make(true, out c, out w); w.Go("updates");
                    Save(w, dir, "agreement-" + tag, wide, h); Done(w);
                    // updating: two done, one downloading, the rest queued
                    Make(false, out c, out w);
                    var pk = c.AllForUpdateAll.Take(6).ToList();
                    var q = c.MakeQueue(pk.Select(p => new QueueItem { P = p }));
                    q.Items[0].State = "done"; q.Items[0].Result = new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." };
                    q.Items[1].State = "done"; q.Items[1].Result = new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." };
                    q.Items[2].State = "running"; q.Items[2].Progress = "Downloading 12.4 MB / 31.0 MB";
                    q.Running = true; c.Queue = q; w.Go("progress");
                    Save(w, dir, "updating-" + tag, wide, h);
                    // v1.3.1: the app's own dialogs - closing while updating (red, the safe choice focused), the update prompt, a notice
                    Ask.SnapOver(w, new AskSpec { Title = "Close Hallow Updates?", Text = "Updates are still running. The app being updated right now finishes on its own; the rest are not started.", Go = "Close and stop the rest", Stay = "Keep updating", Tone = AskTone.Danger });
                    Save(w, dir, "dialog-close-" + tag, wide, h); Done(w);
                    Make(false, out c, out w); w.Go("settings");
                    Ask.SnapOver(w, new AskSpec { Title = "Update Hallow Updates", Text = "Install Hallow Updates v1.4.2 now?\n\nIt downloads from Hallow's release page, checks the file, and reopens by itself.", Go = "Install now", Stay = "Not now" });
                    Save(w, dir, "dialog-update-" + tag, wide, h); Done(w);
                    Make(false, out c, out w); w.Go("updates");
                    Ask.SnapOver(w, new AskSpec { Title = "Update Hallow Updates", Text = "Updates are still running - update Hallow Updates when they're done.", Go = "Close", Icon = "circle-info" });
                    Save(w, dir, "dialog-notice-" + tag, wide, h); Done(w);
                    if (wide == 1200)
                    {
                        // tray mode (no window to sit on): the card on its own
                        var tw = new Window(); Ui.Prepare(tw);
                        tw.Content = Ask.Build(new AskSpec { Title = "Update Hallow Updates", Text = "Install Hallow Updates v1.4.2 now?\n\nIt downloads from Hallow's release page, checks the file, and reopens by itself.", Go = "Install now", Stay = "Not now" }, false).Root;
                        Snap.Save(tw, Path.Combine(dir, "dialog-tray-" + look + ".png"), 492, 0); tw.Close();
                    }
                    // waiting for a game
                    Make(false, out c, out w);
                    q = c.MakeQueue(c.AllForUpdateAll.Take(4).Select(p => new QueueItem { P = p }));
                    q.Items[0].State = "done"; q.Items[0].Result = new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." };
                    q.Items[1].State = "waiting"; q.Items[1].Progress = "Waiting - a game is running. Updates continue when it ends.";
                    q.Running = true; q.WaitingForGame = true; c.Queue = q; c.GameNow = true; w.Go("progress");
                    Save(w, dir, "updating-game-" + tag, wide, h); Done(w);
                    // results: everything run (fake winget: in use, installer failed, a package agreement, admin declined, the rest fine)
                    Make(false, out c, out w);
                    c.StartUpdates(c.Updatable.Where(Controller.CanUpdate).Where(p => !p.HallowNeedsWindow).ToList(), false);
                    w.Go("progress");
                    Save(w, dir, "results-" + tag, wide, h); Save(w, dir, "results-full-" + tag, wide, 0);
                    // history from that run
                    w.Go("history"); Save(w, dir, "history-" + tag, wide, h); Done(w);
                    // settings, with two ignore rules
                    Make(false, out c, out w);
                    c.S.Ignored.Add(new IgnoreRule { Id = "Discord.Discord", Name = "Discord", Version = null });
                    c.S.Ignored.Add(new IgnoreRule { Id = "CinderStudios.Cinders", Name = "Cinder Launcher", Version = "2026.11.23-8717529" });
                    c.WingetVersion = "v1.29.380"; w.Go("settings");
                    Save(w, dir, "settings-" + tag, wide, h); Save(w, dir, "settings-full-" + tag, wide, 0); Done(w);
                    // v1.2: tray mode with "update while idle" on: the settings, the list (a restart pending), and an idle run's results
                    Make(false, out c, out w);
                    c.TrayActive = true; c.S.TrayMode = true; c.S.IdleUpdate = true; w.Go("settings");
                    Save(w, dir, "settings-idle-" + tag, wide, h); Save(w, dir, "settings-idle-full-" + tag, wide, 0); Done(w);
                    // v1.3: Start with Windows switched on (the in-memory stand-in for the Run key)
                    Make(false, out c, out w);
                    c.StartupExe = @"C:\Users\Demo\AppData\Local\Programs\Hallow Updates\HallowUpdates.exe"; c.SetStartWithWindows(true); c.TrayActive = true; w.Go("settings");
                    Save(w, dir, "settings-startup-" + tag, wide, h); Save(w, dir, "settings-startup-full-" + tag, wide, 0); Done(w);
                    Make(false, out c, out w);
                    c.TrayActive = true; c.S.TrayMode = true; c.S.IdleUpdate = true;
                    foreach (var id in new[] { "Mozilla.Firefox", "7zip.7zip", "Notepad++.Notepad++" })
                        c.History.Record(Earlier(c.Updatable.First(p => p.Id == id)), new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." }, Demo.Today.AddDays(-7));
                    c.RestartNeeded = 1; c.RestartSince = Demo.Today; w.Go("updates");
                    Save(w, dir, "updates-idle-" + tag, wide, h); Done(w);
                    Make(false, out c, out w);
                    c.TrayActive = true; c.S.IdleUpdate = true; c.Idle = new FakeIdle { Idle = TimeSpan.FromMinutes(40) };
                    foreach (var id in new[] { "Mozilla.Firefox", "7zip.7zip", "Notepad++.Notepad++" })
                        c.History.Record(Earlier(c.Updatable.First(p => p.Id == id)), new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." }, Demo.Today.AddDays(-7));
                    c.TryIdleUpdate(false, TimeSpan.FromMinutes(40), Demo.Today); w.Go("progress");
                    Save(w, dir, "idle-results-" + tag, wide, h); Done(w);
                    // no winget on this PC
                    c = new Controller(new Winget(new FakeRunner(), null), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings(), true);
                    c.CheckNow(); w = new MainWindow(c); c.Win = w; w.Go("updates");
                    Save(w, dir, "no-winget-" + tag, wide, h); Done(w);
                    // all up to date
                    var f = new FakeRunner(); f.On("upgrade", WingetCodes.UpdateNotApplicable, "No available upgrade found.\r\nNo newer package versions are available from the configured sources.\r\n");
                    c = new Controller(new Winget(f, "winget.exe"), new FakeHallow { Json = "{\"items\":[]}" }, new FakeGames(), new UpdatesSettings(), true);
                    c.CheckNow(); w = new MainWindow(c); c.Win = w; w.Go("updates");
                    Save(w, dir, "up-to-date-" + tag, wide, h); Done(w);
                }
            }
        }
        static void Save(MainWindow w, string dir, string name, double wide, double h) { Snap.Save(w, Path.Combine(dir, name + ".png"), wide, h); }
        static void Make(bool storeAgreement, out Controller c, out MainWindow w)
        {
            c = new Controller(new Winget(Demo.Runner(storeAgreement), "winget.exe"), Demo.Hallow(), new FakeGames(), new UpdatesSettings(), true);
            c.CheckNow(); c.WingetVersion = "v1.29.380";
            c.Uninstall = Demo.Uninstall(); c.IconLoader = new FakeIconLoader(); c.Sizes = Demo.Sizes(); c.Idle = new FakeIdle();
            c.StoreApps = Demo.StorePackages(); c.RunKey = new FileRunKey(null);   // v1.3: a made-up Store logo; Start with Windows in memory only
            c.ExtrasNow();   // v1.2: made-up icons, sizes and release-notes links
            w = new MainWindow(c); c.Win = w;
        }
        // 1.4.1: Cinder's installer "doesn't apply" (tried twice), the VC++ redistributable "updated" yet still listed at the same version
        static void Settle(Controller c)
        {
            var cin = c.Updatable.First(p => p.Id == "CinderStudios.Cinders"); var vc = c.Updatable.First(p => p.Id == "Microsoft.VCRedist.2015+.x64");
            c.History.Record(cin, new UpdateResult { Outcome = Outcome.NotApplicable, Message = WingetParse.NotApplicableText }, Demo.Today.AddDays(-3));
            c.History.Record(vc, new UpdateResult { Outcome = Outcome.Ok, Message = "Updated." }, Demo.Today.AddDays(-2));
            c.History.Record(cin, new UpdateResult { Outcome = Outcome.NotApplicable, Message = WingetParse.NotApplicableText }, Demo.Today.AddDays(-1));
            if (c.Win != null) { c.Win.Ticks.Remove(cin.Key); c.Win.Ticks.Remove(vc.Key); }
            var f = c.W.R as FakeRunner; if (f != null) f.Rules.Insert(0, new FakeRunner.Rule { Match = "upgrade --id \"CinderStudios.Cinders\"", Answer = () => new RunOutput { ExitCode = WingetCodes.UpdateNotApplicable, Text = "No applicable upgrade found.\r\n" } });
        }
        // an earlier update of the same app (same From and To as now would settle it, 1.4.1)
        static Pkg Earlier(Pkg p) { var e = p.Copy(); e.Available = p.Version; e.Version = "0.9"; return e; }
        static void Done(MainWindow w) { w.ClosingForQuit = true; w.Close(); }
    }
}
