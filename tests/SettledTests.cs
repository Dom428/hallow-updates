// Hallow Updates 1.4.1 tests: updates the Windows app installer keeps offering but that change nothing when tried ("settled") leave
// the list, sit in a quiet "Can't be updated from here" section, and come back by themselves when a version changes. "Doesn't
// apply" is never counted as updated. Made-up apps with the same version shapes as the real cases; fake winget only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace HallowUpdates.Tests
{
    public static partial class Run
    {
        static readonly string[] Ember = { "Ember Games Launcher", "EmberGames.Launcher", "0.131.0", "1.3.210.0", "winget" };      // its installer doesn't fit this copy
        static readonly string[] Kiln = { "Kiln Online", "KilnStudios.Kiln", "2026.01.13-e6eb932", "2026.12.16-87a7459", "winget" };  // updates itself; Windows' record is stale
        static readonly string[] Plain = { "Demo Notes", "Demo.Notes", "2.0", "2.1", "winget" };
        static readonly string[] Store1 = { "Demo Store App", "9DEMOSTORE01", "1.0.1.0", "1.0.2.0", "msstore" };

        static Controller SettledPc(FakeRunner f, HistoryStore h, params string[][] rows)
        {
            f.On("upgrade --id", 0, string.Format(Demo.OkText, "App", "Id", "1.0"));
            f.Rules.Insert(0, new FakeRunner.Rule { Match = "upgrade --disable", Answer = () => new RunOutput { ExitCode = 0, Text = Demo.Table(true, rows) } });
            f.Rules.Insert(0, new FakeRunner.Rule { Match = "upgrade --include-unknown", Answer = () => new RunOutput { ExitCode = 0, Text = Demo.Table(true, rows) } });
            var c = new Controller(new Winget(f, "winget.exe"), new FakeHallow { Present = false }, new FakeGames(), new UpdatesSettings { ShowDetails = false }, true);
            if (h != null) c.History = h;
            c.CheckNow();
            return c;
        }
        static HistoryEntry Tried(string[] row, string outcome, DateTime when)
        {
            return new HistoryEntry { Time = when.ToString("s"), Id = row[1], Name = row[0], From = row[2], To = row[3], Source = "App installer", Outcome = outcome,
                Message = outcome == "NotApplicable" ? "Nothing to update any more (already up to date, or the Windows app installer no longer offers it)." : "Updated.", Good = true };
        }
        static HistoryStore Past(params HistoryEntry[] newestFirst) { var h = new HistoryStore(null); h.Entries.AddRange(newestFirst); return h; }

        static void SettledUpdates()
        {
            var t0 = new DateTime(2026, 12, 17, 9, 0, 0);
            // ---- the two real cases: four "doesn't apply" tries each since 17 Dec, nothing ever installed
            var h = Past(Tried(Ember, "NotApplicable", t0.AddDays(4)), Tried(Kiln, "NotApplicable", t0.AddDays(4)), Tried(Ember, "NotApplicable", t0.AddDays(3)), Tried(Kiln, "NotApplicable", t0.AddDays(3)),
                Tried(Ember, "NotApplicable", t0.AddDays(1)), Tried(Kiln, "NotApplicable", t0.AddDays(1)), Tried(Ember, "NotApplicable", t0), Tried(Kiln, "NotApplicable", t0));
            var f = new FakeRunner();
            var c = SettledPc(f, h, Ember, Kiln, Plain);
            Func<string, Pkg> by = id => c.Last.Items.First(p => p.Id == id);
            Ok(c.Settled(by("EmberGames.Launcher")) != null && c.Settled(by("KilnStudios.Kiln")) != null && c.Settled(by("Demo.Notes")) == null, "settled: both apps whose 4 past tries said \"doesn't apply\" (from the history that already exists)");
            Ok(c.Updatable.Count == 1 && c.Updatable[0].Id == "Demo.Notes" && c.SettledNow.Count == 2, "settled rows leave the normal list");
            Ok(c.AllForUpdateAll.Count == 1 && c.IdleNow.Count == 0, "not in Update all, not updated while idle");
            var notice = c.DailyNotice();
            Ok(notice == "1 app update is available.", "the tray's daily notice counts only real updates");
            var st = c.StatusJson();
            Ok(st.Contains("\"updatesAvailable\":1") && st.Contains("\"wingetUpdates\":1") && st.Contains("\"majorUpdates\":0") && st.Contains("\"cantUpdateHere\":2") && !st.Contains("Ember"), "status.json: settled rows aren't counted as updates (cantUpdateHere = 2, a count only)");
            Ok(Controller.SettledReason(c.Settled(by("EmberGames.Launcher"))).Contains("doesn't apply to the copy you have") && !Controller.SettledReason(c.Settled(by("EmberGames.Launcher"))).ToLowerInvariant().Contains("up to date"), "reason: offered but doesn't apply - never \"up to date\"");

            // ---- the window
            var w = new MainWindow(c); c.Win = w; w.Go("updates");
            var tx = Texts(w);
            Ok(tx.Contains("1 update available") && tx.Contains("CAN'T BE UPDATED FROM HERE  ·  2") && !tx.Contains("Ember Games Launcher"), "the page: one update, the quiet section collapsed (count only)");
            Ok(!w.Ticks.Contains("EmberGames.Launcher") && !w.Ticks.Contains("KilnStudios.Kiln") && w.Ticks.Contains("Demo.Notes"), "settled rows are never ticked");
            Ok(Tree(w).OfType<ToggleButton>().Any(x => (x.Content as string) == null && System.Windows.Automation.AutomationProperties.GetName(x) == "Can't be updated from here"), "the section has its own toggle");
            w.SettledOpen = true; w.Rebuild(); tx = Texts(w);
            Ok(tx.Contains("Ember Games Launcher") && tx.Contains("Kiln Online") && tx.Contains("launchers like this usually update themselves") && tx.Contains("last tried 21 Dec"), "opened: each row with its plain reason and when it was last tried");
            var tries = Tree(w).OfType<Button>().Where(x => (x.Content as string) == "Try again").ToList();
            Ok(tries.Count == 2, "each settled row has Try again");
            w.Ticks.Clear(); Ok(w.Shortcut(Key.A, ModifierKeys.Control, false) && w.Ticks.Count == 1 && w.Ticks.Contains("Demo.Notes"), "Ctrl+A never ticks a settled row");
            w.Ticks.Add("EmberGames.Launcher");
            Ok(w.Selected().All(p => p.Id == "Demo.Notes"), "even a stale tick on a settled row isn't updated");
            // search and sort with the section
            w.Query = "kiln"; w.Rebuild(); tx = Texts(w);
            Ok(tx.Contains("CAN'T BE UPDATED FROM HERE  ·  1 OF 2") && tx.Contains("Kiln Online") && !tx.Contains("Ember Games Launcher") && !tx.Contains("No update matches"), "search: the section is searched too");
            w.Query = "notes"; w.Rebuild(); tx = Texts(w);
            Ok(!tx.Contains("CAN'T BE UPDATED FROM HERE"), "search: no match there, no section");
            w.Query = ""; c.S.SortBy = "change"; w.Rebuild();
            var names = Tree(w).OfType<TextBlock>().Where(x => x.FontSize == 13 && x.FontWeight == System.Windows.FontWeights.SemiBold).Select(x => x.Text).ToList();
            Ok(names.IndexOf("Ember Games Launcher") >= 0 && names.IndexOf("Ember Games Launcher") < names.IndexOf("Kiln Online"), "sort applies inside the section (biggest change: Ember 0 -> 1 before Kiln's dated release)");
            c.S.SortBy = "name";
            // Try again runs just that one app
            f.Calls.Clear();
            f.Rules.Insert(0, new FakeRunner.Rule { Match = "upgrade --id \"EmberGames.Launcher\"", Answer = () => new RunOutput { ExitCode = WingetCodes.UpdateNotApplicable, Text = "No applicable upgrade found.\r\n" } });
            w.Go("updates"); w.SettledOpen = true; w.Rebuild();
            Tree(w).OfType<Button>().First(x => (x.Content as string) == "Try again" && System.Windows.Automation.AutomationProperties.GetName(x) == "Try Ember Games Launcher again").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            var ups = f.Calls.Where(x => x.StartsWith("upgrade --id")).ToList();
            Ok(ups.Count == 1 && ups[0].Contains("EmberGames.Launcher") && !ups[0].Contains("accept"), "Try again runs just that app (no accept flag)");
            var q = c.Queue;
            Ok(q.Ok == 0 && q.NotApplicable == 1 && q.Items[0].Result.Label == "Doesn't apply" && !q.Items[0].Result.Updated && q.Items[0].Result.Good, "\"doesn't apply\": not a problem, but not updated");
            Ok(!q.Items[0].Result.Message.ToLowerInvariant().Contains("up to date") && q.Items[0].Result.Message.Contains("Nothing was installed"), "its message doesn't claim the app is up to date");
            w.Rebuild(); tx = Texts(w);
            Ok(tx.Contains("1 wasn't installed (the update doesn't apply to the copy on this PC)") && !tx.Contains("1 updated"), "Results: not counted as updated");
            Ok(Controller.RunSummary(q) == "0 of 1 updated - 1 wasn't installed (the update doesn't apply to the copy on this PC).", "the tray summary says so too");
            Ok(c.Last.Items.Any(p => p.Id == "EmberGames.Launcher") && c.Settled(by("EmberGames.Launcher")) != null, "after the run it stays settled (not dropped and re-offered ticked)");
            w.Go("history"); tx = Texts(w);
            Ok(tx.Contains("9 updates recorded - 0 installed") && tx.Contains("Doesn't apply"), "History: \"doesn't apply\" isn't counted as installed");

            // ---- "Ok" but the same old version still listed
            var c2 = SettledPc(new FakeRunner(), Past(Tried(Plain, "Ok", t0)), Plain, Store1);
            var pl = c2.Last.Items.First(p => p.Id == "Demo.Notes");
            Ok(c2.Settled(pl) != null && Controller.SettledReason(c2.Settled(pl)).Contains("Windows still lists the old version 2.0") && c2.Updatable.Count == 1, "Ok, yet the same old version is still listed: settled, with its own reason");
            // OkRestart, failures, in use, declined: not settled
            bool anySettled = false;
            foreach (var o in new[] { "OkRestart", "Failed", "InUse", "AdminDeclined", "NeedsAdmin", "PackageAgreement", "Cancelled", "Skipped" })
            {
                var c3 = SettledPc(new FakeRunner(), Past(Tried(Plain, o, t0)), Plain);
                if (c3.Settled(c3.Last.Items[0]) != null) { anySettled = true; Console.WriteLine("     settled after " + o); }
            }
            Ok(!anySettled, "not settled after OkRestart (a restart is pending), a failure, in use, admin declined / needed, an agreement, cancelled or skipped");
            // only the NEWEST try counts
            var c4 = SettledPc(new FakeRunner(), Past(Tried(Plain, "Failed", t0.AddDays(1)), Tried(Plain, "NotApplicable", t0)), Plain);
            Ok(c4.Settled(c4.Last.Items[0]) == null, "only the newest try counts (a later failure un-settles it)");
            // a version change brings it back
            var moved = new[] { Ember[0], Ember[1], Ember[2], "1.3.211.0", "winget" };
            var c5 = SettledPc(new FakeRunner(), Past(Tried(Ember, "NotApplicable", t0)), moved);
            Ok(c5.Settled(c5.Last.Items[0]) == null && c5.Updatable.Count == 1, "a newer offered version: back in the normal list by itself");
            var newer = new[] { Kiln[0], Kiln[1], "2026.12.03-1111111", Kiln[3], "winget" };
            var c6 = SettledPc(new FakeRunner(), Past(Tried(Kiln, "NotApplicable", t0)), newer);
            Ok(c6.Settled(c6.Last.Items[0]) == null, "a changed installed version: back too");
            var w6 = new MainWindow(c6); c6.Win = w6; w6.Go("updates");
            Ok(w6.Ticks.Contains("KilnStudios.Kiln"), "and it's ticked like any update");
            w6.ClosingForQuit = true; w6.Close();
            // trimmed from history = offered once more
            var c7 = SettledPc(new FakeRunner(), Past(), Ember);
            Ok(c7.Settled(c7.Last.Items[0]) == null && c7.Updatable.Count == 1, "no history for it (trimmed): offered once more");
            // Hallow apps are never settled
            Ok(Controller.SettledBy(new Pkg { IsHallow = true, HallowName = "Mixer", Name = "Hallow Mixer", Version = "3.25", Available = "3.26" }, Past(new HistoryEntry { Id = "hallow:Mixer", From = "3.25", To = "3.26", Outcome = "NotApplicable" })) == null, "Hallow apps are never settled");
            // an ignored app stays in the ignore list, not in the section
            c.S.Ignored.Add(new IgnoreRule { Id = "KilnStudios.Kiln", Name = "Kiln Online" });
            Ok(c.SettledNow.Count == 1 && c.IgnoredNow.Count == 1, "ignored beats settled");
            c.S.Ignored.Clear();
            // only settled rows on the page: no "Everything is up to date"
            var c8 = SettledPc(new FakeRunner(), Past(Tried(Ember, "NotApplicable", t0)), Ember);
            var w8 = new MainWindow(c8); c8.Win = w8; w8.Go("updates"); var t8 = Texts(w8);
            Ok(!t8.Contains("Everything is up to date") && !t8.Contains("Nothing to update.") && t8.Contains("can't be updated from here (below)") && t8.Contains("CAN'T BE UPDATED FROM HERE  ·  1"), "only settled rows: the page doesn't claim everything is up to date");
            w8.ClosingForQuit = true; w8.Close();

            // ---- older files still load: 1.4 history (NotApplicable recorded Good = true) and a 1.4 settings file
            var oldHist = System.IO.Path.Combine(Dir, "history-1.4.json");
            System.IO.File.WriteAllText(oldHist, "[{\"Time\":\"2026-12-20T09:00:00\",\"Id\":\"EmberGames.Launcher\",\"Name\":\"Ember Games Launcher\",\"From\":\"0.131.0\",\"To\":\"1.3.210.0\",\"Source\":\"App installer\",\"Outcome\":\"NotApplicable\",\"Message\":\"Nothing to update any more (already up to date, or the Windows app installer no longer offers it).\",\"Good\":true}," +
                "{\"Time\":\"2026-11-01T09:00:00\",\"Id\":\"Old.App\",\"Name\":\"Old\",\"From\":\"1\",\"To\":\"2\",\"Source\":\"winget\",\"Outcome\":\"SomethingFromTheFuture\",\"Good\":false}]");
            var hs = HistoryStore.Load(oldHist);
            var c9 = SettledPc(new FakeRunner(), hs, Ember);
            Ok(hs.Entries.Count == 2 && c9.Settled(c9.Last.Items[0]) != null, "a 1.4 history.json loads, and its \"doesn't apply\" tries settle the row");
            var w9 = new MainWindow(c9); c9.Win = w9; w9.Go("history"); var t9 = Texts(w9);
            Ok(t9.Contains("2 updates recorded - 0 installed") && t9.Contains("Doesn't apply"), "old entries show honestly (an unknown outcome doesn't break the page)");
            Ok(!t9.Contains("already up to date") && t9.Contains("Nothing was installed"), "an old \"already up to date\" message is shown with the honest words");
            w9.ClosingForQuit = true; w9.Close();
            var s14 = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<UpdatesSettings>("{\"Look\":\"dark\",\"SortBy\":\"size\",\"Ignored\":[{\"Id\":\"Demo.Notes\",\"Name\":\"Demo Notes\",\"Version\":null}]}");
            Ok(s14.SortBy == "size" && s14.Ignored.Count == 1, "a 1.4 settings.json loads as before");
            System.IO.File.Delete(oldHist);

            // ---- the newest-entry lookup follows new tries
            var hh = Past(Tried(Plain, "NotApplicable", t0));
            Ok(hh.Newest("demo.notes") != null && hh.Newest("demo.notes").Outcome == "NotApplicable", "newest entry: found (any case)");
            hh.Entries.Insert(0, Tried(Plain, "Failed", t0.AddDays(1)));
            Ok(hh.Newest("Demo.Notes").Outcome == "Failed" && hh.Newest(null) == null && hh.Newest("nope") == null, "newest entry: a new try is seen straight away");
            w.ClosingForQuit = true; w.Close();
        }
    }
}
