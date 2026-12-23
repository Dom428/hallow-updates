// Hallow Updates - the update queue: one app at a time, live progress text, never while a full-screen game runs (it waits until the
// game ends), and Pause / Cancel take effect BETWEEN apps (an installer that has started is never killed half-way).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace HallowUpdates
{
    public enum Outcome { Ok, OkRestart, NotApplicable, NeedsAdmin, AdminDeclined, InUse, SourceAgreement, PackageAgreement, Pinned, Cancelled, Failed, Skipped }

    public class UpdateResult
    {
        public Outcome Outcome; public string Message; public int ExitCode; public Agreement Agreement;
        public bool Good { get { return Outcome == Outcome.Ok || Outcome == Outcome.OkRestart || Outcome == Outcome.NotApplicable; } }   // not a problem
        // 1.4.1: really installed something. NotApplicable is not a problem, but nothing was updated - it never counts as "updated"
        public bool Updated { get { return Outcome == Outcome.Ok || Outcome == Outcome.OkRestart; } }
        public static bool IsUpdated(string outcome) { return outcome == "Ok" || outcome == "OkRestart"; }
        public string Label
        {
            get
            {
                switch (Outcome)
                {
                    case Outcome.Ok: return "Updated"; case Outcome.OkRestart: return "Updated - restart"; case Outcome.NotApplicable: return "Doesn't apply";
                    case Outcome.NeedsAdmin: return "Needs admin"; case Outcome.AdminDeclined: return "Admin declined"; case Outcome.InUse: return "App is open";
                    case Outcome.SourceAgreement: case Outcome.PackageAgreement: return "Needs your OK"; case Outcome.Pinned: return "Pinned";
                    case Outcome.Cancelled: return "Cancelled"; case Outcome.Skipped: return "Skipped"; default: return "Failed";
                }
            }
        }
    }

    // a full-screen game (or one from a game library) is running - read only
    public interface IGameCheck { bool Running(); }

    public class QueueItem
    {
        public Pkg P; public bool AcceptPackage;
        public string State = "queued";            // queued / waiting / running / done
        public string Progress; public UpdateResult Result; public DateTime? Finished;
    }

    public class UpdateQueue
    {
        public readonly List<QueueItem> Items = new List<QueueItem>();
        readonly Func<QueueItem, Action<string>, UpdateResult> update;
        readonly IGameCheck games;
        public Action<int> Sleep = ms => Thread.Sleep(ms);
        public int GamePollMs = 5000, PausePollMs = 500;
        public volatile bool PauseRequested, CancelRequested;
        public volatile bool Running, Paused, WaitingForGame;
        public QueueItem Current;
        // v1.2 "update while idle": asked before every app; a reason = stop here (the rest are Skipped with it), null = go on
        public Func<string> StopBefore; public bool Idle; public string StoppedBecause;
        public event Action Changed;
        public event Action<QueueItem> ItemDone;
        public event Action Finished;
        // how many apps were actually started at the same time (tests check it is never more than one)
        int active; public int MaxActive;

        public UpdateQueue(IEnumerable<QueueItem> items, Func<QueueItem, Action<string>, UpdateResult> update, IGameCheck games)
        {
            Items.AddRange(items); this.update = update; this.games = games;
        }
        public int Done { get { return Items.Count(i => i.State == "done"); } }
        public int Ok { get { return Items.Count(i => i.Result != null && i.Result.Updated); } }   // 1.4.1: updated only (was: anything not a problem)
        public int NotApplicable { get { return Items.Count(i => i.Result != null && i.Result.Outcome == Outcome.NotApplicable); } }
        public int Bad { get { return Items.Count(i => i.Result != null && !i.Result.Good && i.Result.Outcome != Outcome.Skipped && i.Result.Outcome != Outcome.Cancelled); } }
        public int Left { get { return Items.Count(i => i.State != "done"); } }
        void Fire() { var h = Changed; if (h != null) try { h(); } catch { } }

        public void Start() { Running = true; new Thread(RunSync) { IsBackground = true, Name = "update queue" }.Start(); }

        public void RunSync()
        {
            Running = true; Fire();
            foreach (var it in Items)
            {
                if (it.State == "done") continue;
                if (StopBefore != null) { string why = null; try { why = StopBefore(); } catch { why = "stopped"; } if (why != null) { StoppedBecause = why; break; } }
                // never while a game runs: wait (checked again before every app)
                while (!CancelRequested && Safe(games))
                {
                    if (!WaitingForGame) { WaitingForGame = true; it.State = "waiting"; it.Progress = "Waiting - a game is running. Updates continue when it ends."; Fire(); }
                    Sleep(GamePollMs);
                }
                if (WaitingForGame) { WaitingForGame = false; it.State = "queued"; it.Progress = null; Fire(); }
                while (!CancelRequested && PauseRequested)
                {
                    if (!Paused) { Paused = true; Fire(); }
                    Sleep(PausePollMs);
                }
                if (Paused) { Paused = false; Fire(); }
                if (CancelRequested) break;
                Current = it; it.State = "running"; it.Progress = "Starting..."; Fire();
                UpdateResult r;
                var n = Interlocked.Increment(ref active); if (n > MaxActive) MaxActive = n;
                try { r = update(it, p => { it.Progress = p; Fire(); }) ?? new UpdateResult { Outcome = Outcome.Failed, Message = "No result." }; }
                catch (Exception e) { r = new UpdateResult { Outcome = Outcome.Failed, Message = Crash.NoPaths(e.Message) }; }
                finally { Interlocked.Decrement(ref active); }
                it.Result = r; it.State = "done"; it.Progress = null; it.Finished = DateTime.Now; Current = null;
                var h = ItemDone; if (h != null) try { h(it); } catch { }
                Fire();
            }
            if (StoppedBecause != null && !CancelRequested)
                foreach (var it in Items.Where(i => i.State != "done")) { it.State = "done"; it.Progress = null; it.Result = new UpdateResult { Outcome = Outcome.Skipped, Message = "Not started - " + StoppedBecause + "." }; }
            if (CancelRequested)
                foreach (var it in Items.Where(i => i.State != "done")) { it.State = "done"; it.Progress = null; it.Result = new UpdateResult { Outcome = Outcome.Cancelled, Message = "Not started - you cancelled." }; }
            Running = false; WaitingForGame = false; Paused = false; Fire();
            var f = Finished; if (f != null) try { f(); } catch { }
        }
        static bool Safe(IGameCheck g) { try { return g != null && g.Running(); } catch { return false; } }
    }
}
