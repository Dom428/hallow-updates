// Hallow Updates - where things live, the settings (with the ignore list), and the history of updates done.
//   %APPDATA%\HallowUpdates        settings.json, status.json (counts only), crashes\
//   %LOCALAPPDATA%\HallowUpdates   history.json (newest first, 500 kept)
// Test mode: HALLOW_UPDATES_TESTDIR = a folder; everything goes there and only FAKE runners are used (winget, Hallow Setup and the
// game check are never touched for real).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUpdates
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_UPDATES_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowUpdates"); } }
        public static string LocalDir { get { return TestMode ? Path.Combine(TestDir, "local") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HallowUpdates"); } }
        public static string History { get { return Path.Combine(LocalDir, "history.json"); } }
    }

    // skip an app (Version null) or only one version of it
    public class IgnoreRule { public string Id, Name, Version; }

    public class UpdatesSettings
    {
        public string Look = "follow";
        public bool UseHallowAccent = true;
        public bool IncludeUnknown;
        public bool TrayMode;            // keep running in the tray with a daily check (off by default; --tray turns it on for that run)
        public bool DailyCheck = true;   // in tray mode: look once a day, never during a game, one quiet notification
        public bool ShowHallowApps = true;
        public bool ShowDetails = true;  // v1.2: download sizes + release-notes links (winget show, read only, and one HEAD request per app)
        public bool IdleUpdate;          // v1.2: in tray mode, update apps that updated fine before while the PC is idle (off by default)
        public string LastUpdateCheck, LastCrashShown, LastDailyCheck, LastNotified, LastIdleRun;
        public string SortBy = "name";   // v1.4: the Updates list order - name / size / change (older settings files: name)
        public List<IgnoreRule> Ignored = new List<IgnoreRule>();

        public static bool Frozen;   // --snap: nothing is written
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        public static UpdatesSettings Load()
        {
            try { if (File.Exists(FilePath)) { var s = new JavaScriptSerializer().Deserialize<UpdatesSettings>(File.ReadAllText(FilePath)); if (s != null) { if (s.Ignored == null) s.Ignored = new List<IgnoreRule>(); return s; } } } catch { }
            return new UpdatesSettings();
        }
        public void Save()
        {
            if (Frozen) return;
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); } catch { }
        }

        // ---- the ignore list
        public IgnoreRule IgnoredBy(Pkg p)
        {
            if (p == null) return null;
            return Ignored.FirstOrDefault(r => string.Equals(r.Id, p.Key, StringComparison.OrdinalIgnoreCase) && (r.Version == null || string.Equals(r.Version, p.Available, StringComparison.OrdinalIgnoreCase)));
        }
        public bool IsIgnored(Pkg p) { return IgnoredBy(p) != null; }
        public void Ignore(Pkg p, bool thisVersionOnly)
        {
            Ignored.RemoveAll(r => string.Equals(r.Id, p.Key, StringComparison.OrdinalIgnoreCase));
            Ignored.Add(new IgnoreRule { Id = p.Key, Name = p.Name, Version = thisVersionOnly ? p.Available : null });
        }
        public void Unignore(string key) { Ignored.RemoveAll(r => string.Equals(r.Id, key, StringComparison.OrdinalIgnoreCase)); }
    }

    public class HistoryEntry { public string Time, Id, Name, From, To, Source, Outcome, Message; public bool Good; }

    public class HistoryStore
    {
        readonly string file;
        public List<HistoryEntry> Entries = new List<HistoryEntry>();
        public HistoryStore(string path) { file = path; }
        public static HistoryStore Load(string path)
        {
            var h = new HistoryStore(path);
            try { if (path != null && File.Exists(path)) h.Entries = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<List<HistoryEntry>>(File.ReadAllText(path)) ?? new List<HistoryEntry>(); } catch { }
            return h;
        }
        public void Save()
        {
            if (file == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var tmp = file + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Serialize(Entries.Take(500).ToList()), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            catch { }
        }
        // 1.4.1: the newest entry for an app (Entries are newest first); a lookup rebuilt only when the list changes
        Dictionary<string, HistoryEntry> newest; int newestCount = -1; HistoryEntry newestTop; List<HistoryEntry> newestList;
        public HistoryEntry Newest(string id)
        {
            if (id == null || Entries == null) return null;
            var top = Entries.Count > 0 ? Entries[0] : null;
            if (newest == null || newestCount != Entries.Count || !ReferenceEquals(newestTop, top) || !ReferenceEquals(newestList, Entries))
            {
                newest = new Dictionary<string, HistoryEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in Entries) if (e != null && e.Id != null && !newest.ContainsKey(e.Id)) newest[e.Id] = e;
                newestCount = Entries.Count; newestTop = top; newestList = Entries;
            }
            HistoryEntry x; return newest.TryGetValue(id, out x) ? x : null;
        }
        public HistoryEntry Record(Pkg p, UpdateResult r, DateTime when)
        {
            var e = new HistoryEntry { Time = when.ToString("s"), Id = p.Key, Name = p.Name, From = p.Version, To = p.Available, Source = p.SourceLabel, Outcome = r.Outcome.ToString(), Message = r.Message, Good = r.Good };
            Entries.Insert(0, e); Save();
            return e;
        }
    }
}
