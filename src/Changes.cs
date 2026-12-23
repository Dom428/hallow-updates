// Hallow Updates - v1.4: a clearer update list. What kind of change each update is (major / minor / a small fix, read from the two
// version numbers), the release notes the manifest carries ("What's new", from the same read-only "winget show" as v1.2's sizes),
// the total download size of what's ticked, search and sort. All pure functions on the list - nothing here runs anything.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowUpdates
{
    // Dated = calendar versions (2026.01.13 -> 2026.11.23): the numbers say when, not how much
    public enum ChangeKind { Unknown, Build, Patch, Minor, Major, Dated }

    public static class Changes
    {
        // the leading numbers of a version: "v1.2.3-beta" -> 1, 2, 3; "2026.01.13-e6eb932" -> 2026, 1, 13. Null when there are none
        // or the version is a range ("< 1.2") / "Unknown".
        public static List<long> Parts(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var s = v.Trim();
            if (s.StartsWith("<") || s.StartsWith(">")) return null;
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            var m = Regex.Match(s, @"^\d+(\.\d+)*");
            if (!m.Success) return null;
            var list = new List<long>();
            foreach (var p in m.Value.Split('.')) { long n; if (!long.TryParse(p.Length > 15 ? p.Substring(0, 15) : p, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return null; list.Add(n); }
            return list;
        }
        static bool IsYear(long n) { return n >= 1990 && n <= 2100; }

        public static ChangeKind Kind(string from, string to)
        {
            var a = Parts(from); var b = Parts(to);
            if (a == null || b == null) return ChangeKind.Unknown;
            if (IsYear(a[0]) && IsYear(b[0]) && a.Count >= 2 && b.Count >= 2) return ChangeKind.Dated;
            int n = Math.Max(a.Count, b.Count);
            for (int i = 0; i < n; i++)
            {
                long x = i < a.Count ? a[i] : 0, y = i < b.Count ? b[i] : 0;
                if (x == y) continue;
                if (y < x) return ChangeKind.Unknown;   // "newer" with a smaller number: the numbers don't tell us anything
                return i == 0 ? ChangeKind.Major : i == 1 ? ChangeKind.Minor : i == 2 ? ChangeKind.Patch : ChangeKind.Build;
            }
            return ChangeKind.Unknown;   // same numbers, different text after them (1.2-beta -> 1.2): can't say
        }
        public static ChangeKind Kind(Pkg p) { return p == null || p.UnknownVersion ? ChangeKind.Unknown : Kind(p.Version, p.Available); }

        // the words on a row (null = say nothing)
        public static string Label(ChangeKind k)
        {
            switch (k)
            {
                case ChangeKind.Major: return "Major update";
                case ChangeKind.Minor: return "Minor update";
                case ChangeKind.Patch: return "Small fix";
                case ChangeKind.Build: return "Small fix";
                case ChangeKind.Dated: return "New release";
                default: return null;
            }
        }
        // "change" sort: biggest first
        public static int Rank(ChangeKind k)
        {
            switch (k) { case ChangeKind.Major: return 0; case ChangeKind.Minor: return 1; case ChangeKind.Dated: return 2; case ChangeKind.Patch: return 3; case ChangeKind.Build: return 4; default: return 5; }
        }

        // ---- the total download of a set of updates: only sizes the download server told us; the rest are counted as unknown
        public static long TotalSize(IEnumerable<Pkg> pkgs, out int unknown)
        {
            long sum = 0; unknown = 0;
            foreach (var p in pkgs ?? new List<Pkg>()) { if (p.SizeBytes >= 0) sum += p.SizeBytes; else unknown++; }
            return sum;
        }
        // "108 MB to download", "108 MB to download (+2 not known)", "" when nothing is known
        public static string SizeLine(IEnumerable<Pkg> pkgs)
        {
            var list = (pkgs ?? new List<Pkg>()).ToList(); int unknown;
            var sum = TotalSize(list, out unknown);
            if (list.Count == 0 || unknown == list.Count) return "";
            return Fmt.Size(sum) + " to download" + (unknown > 0 ? " (+" + unknown + " not known)" : "");
        }

        // ---- search: every word must be in the name, id, source or Hallow name (case-insensitive)
        public static bool Matches(Pkg p, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            var hay = ((p.Name ?? "") + "\n" + (p.Id ?? "") + "\n" + (p.SourceLabel ?? "") + "\n" + (p.HallowName ?? "")).ToLowerInvariant();
            foreach (var w in query.ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) return false;
            return true;
        }
        public static List<Pkg> Filter(IEnumerable<Pkg> pkgs, string query) { return (pkgs ?? new List<Pkg>()).Where(p => Matches(p, query)).ToList(); }

        // ---- sort: "name" (explicit-targeting apps after the rest, as before), "size" (biggest download first, unknown last),
        // "change" (major first). Ties by name.
        public static readonly string[] SortKeys = { "name", "size", "change" };
        public static string SortLabel(string by) { return by == "size" ? "Download size" : by == "change" ? "Biggest change" : "Name"; }
        public static string NormalizeSort(string by) { return SortKeys.Contains(by ?? "") ? by : "name"; }
        public static List<Pkg> Sort(IEnumerable<Pkg> pkgs, string by)
        {
            var list = (pkgs ?? new List<Pkg>()).ToList();
            var cmp = StringComparer.OrdinalIgnoreCase;
            switch (NormalizeSort(by))
            {
                case "size": return list.OrderBy(p => p.SizeBytes < 0 ? 1 : 0).ThenByDescending(p => p.SizeBytes).ThenBy(p => p.Name ?? "", cmp).ToList();
                case "change": return list.OrderBy(p => Rank(Kind(p))).ThenBy(p => p.Name ?? "", cmp).ToList();
                default: return list.OrderBy(p => p.Section).ThenBy(p => p.Name ?? "", cmp).ToList();
            }
        }

        // ---- "What's new": the manifest's "Release Notes:" text (winget show), tidied for a row: no blank runs, no markdown headings'
        // hashes, at most MaxLines lines / MaxChars characters (the full notes stay behind the release-notes link).
        public const int MaxLines = 14, MaxChars = 1400;
        public static string Tidy(string notes, out bool cut)
        {
            cut = false;
            if (string.IsNullOrWhiteSpace(notes)) return null;
            var lines = new List<string>(); bool blank = false;
            foreach (var raw in notes.Replace("\r\n", "\n").Split('\n'))
            {
                var l = Regex.Replace(raw.TrimEnd(), @"^\s*#{1,6}\s+", "");
                l = Regex.Replace(l, @"^\s*[\*\-\u2022]\s+", "\u2022 ");     // bullets
                l = Regex.Replace(l, @"\*\*(.+?)\*\*", "$1");                // **bold**
                if (l.Trim().Length == 0) { if (lines.Count > 0) blank = true; continue; }
                if (blank) { lines.Add(""); blank = false; }
                lines.Add(l.Trim());
            }
            if (lines.Count == 0) return null;
            if (lines.Count > MaxLines) { lines = lines.Take(MaxLines).ToList(); cut = true; }
            var s = string.Join("\n", lines).TrimEnd();
            if (s.Length > MaxChars) { s = s.Substring(0, MaxChars).TrimEnd(); cut = true; }
            if (cut) s += " \u2026";
            return s;
        }
    }
}
