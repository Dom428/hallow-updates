// Hallow Updates - the window: Updates (every app with an update, tick and update; the source-agreement card; Hallow apps), Updating
// (one at a time, live progress, Pause / Cancel the rest, then the results - with the package-agreement card and Try again), History,
// Settings (look, what to check, tray mode, the ignore list, about). All built in code; colours come from Theme.xaml.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowUpdates
{
    public static class Fmt
    {
        public static string Size(long b)
        {
            if (b < 0) return null;
            if (b < 1024 * 1024) return Math.Max(1, b / 1024) + " KB";
            if (b < 1024L * 1024 * 1024) return (b / 1024.0 / 1024).ToString(b < 10L * 1024 * 1024 ? "0.0" : "0", CultureInfo.InvariantCulture) + " MB";
            return (b / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        }
        public static string Count(int n, string one) { return n + " " + (n == 1 ? one : one + "s"); }
        public static string Time(DateTime t) { return t.ToString("HH:mm", CultureInfo.InvariantCulture); }
    }

    public class MainWindow : Window
    {
        readonly Controller C; public bool ClosingForQuit;
        public string Page = "updates";
        public readonly HashSet<string> Ticks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> AgreementOpen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool ticksDefaulted;
        ScrollViewer listScroll; double keepScroll;
        readonly DispatcherTimer soon;
        // v1.4: search the list (the same box across rebuilds, so typing keeps its focus), rows whose "What's new" is open
        public readonly TextBox SearchBox;
        public string Query { get { return SearchBox.Text ?? ""; } set { SearchBox.Text = value ?? ""; } }
        public readonly HashSet<string> Expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TextBlock searchHint;

        public MainWindow(Controller c)
        {
            C = c; Title = "Hallow Updates"; Width = 1200; Height = 780; MinWidth = 860; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; soon.Tick += (s, e) => { soon.Stop(); Refresh(); };
            SearchBox = new TextBox { Style = Ui.St("Search"), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationName(SearchBox, "Search updates");
            SearchBox.TextChanged += (s, e) => { if (searchHint != null) searchHint.Visibility = Query.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (C.SnapMode) Rebuild(); else { soon.Stop(); soon.Start(); } };
            SearchBox.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && Query.Length > 0) { Query = ""; e.Handled = true; } };
            Rebuild();
            c.Changed += () => { if (!c.SnapMode) Dispatcher.BeginInvoke(new Action(() => { if (!soon.IsEnabled) soon.Start(); })); };
            Closing += (s, e) =>
            {
                if (ClosingForQuit) return;
                e.Cancel = true;
                if (C.TrayActive) { Hide(); return; }   // tray mode: keeps running for the daily check
                if (C.Busy && !Ask.Confirm(this, "Close Hallow Updates?", "Updates are still running. The app being updated right now finishes on its own; the rest are not started.", "Close and stop the rest", "Keep updating", AskTone.Danger)) return;
                if (C.Busy) C.CancelRest();
                Dispatcher.BeginInvoke(new Action(C.Quit));   // 1.3.2: after Closing is over - Quit closes this window itself, which WPF refuses while it is closing (the crash on quit)
            };
            KeyDown += (s, e) => { if (e.Key == Key.F5) C.Check(false, null); };
            PreviewKeyDown += (s, e) => { if (Shortcut(e.Key, Keyboard.Modifiers, e.OriginalSource is TextBox)) e.Handled = true; };
        }
        // v1.4 keyboard: Ctrl+F search, Ctrl+A tick every app shown, Ctrl+Enter update the ticked ones, Ctrl+Z undo a skip / ignore
        public bool Shortcut(Key k, ModifierKeys m, bool inTextBox)
        {
            if (m != ModifierKeys.Control) return false;
            if (k == Key.F) { if (Page != "updates") Go("updates"); SearchBox.Focus(); SearchBox.SelectAll(); return true; }
            if (Page != "updates" && !(Page == "progress" && C.Queue == null)) return false;
            if (k == Key.A && !inTextBox) { TickShown(); return true; }
            if (k == Key.Enter) { var sel = Selected(); if (sel.Count > 0 && !C.Busy && !C.Checking) C.StartUpdates(sel, false); return true; }
            if (k == Key.Z && !inTextBox && C.CanUndoIgnore) { C.UndoIgnore(); return true; }
            return false;
        }
        public List<Pkg> Shown() { return Changes.Filter(C.Updatable, Query); }
        public void TickShown() { foreach (var p in Shown().Where(x => Controller.CanUpdate(x) && !x.HallowNeedsWindow)) Ticks.Add(p.Key); Rebuild(); }
        public void Bring() { if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Normal; Show(); Activate(); }
        public void Go(string page) { Page = page; Rebuild(); }
        void Refresh() { if (listScroll != null) keepScroll = listScroll.VerticalOffset; Rebuild(); }

        public void Rebuild()
        {
            bool searching = SearchBox.IsKeyboardFocusWithin;
            var old = SearchBox.Parent as Panel; if (old != null) old.Children.Remove(SearchBox);
            SearchBox.Style = Ui.St("Search");   // the look may have changed
            Ui.Prepare(this);
            // first list: everything that can go with "Update all" starts ticked
            if (!ticksDefaulted && C.Last != null && !C.Checking) { ticksDefaulted = true; foreach (var p in C.AllForUpdateAll) Ticks.Add(p.Key); }
            // v1.1: text tabs along the top (settings behind the gear), a slim status bar at the bottom
            var right = new DockPanel { LastChildFill = true };
            var top = Nav(); DockPanel.SetDock(top, Dock.Top); right.Children.Add(top);
            var bar = StatusBar(); DockPanel.SetDock(bar, Dock.Bottom); right.Children.Add(bar);
            if (!string.IsNullOrEmpty(C.Message)) { var m = MessageBar(C.Message, () => C.Say(null), C.CanUndoIgnore ? (Action)(() => C.UndoIgnore()) : null); DockPanel.SetDock(m, Dock.Top); right.Children.Add(m); }
            UIElement body;
            switch (Page)
            {
                case "progress": body = C.Queue == null ? UpdatesPage() : ProgressPage(); break;
                case "history": body = HistoryPage(); break;
                case "settings": body = SettingsPage(); break;
                default: body = UpdatesPage(); break;
            }
            right.Children.Add(body);
            Content = right;
            if (listScroll != null && keepScroll > 0) { var k = keepScroll; listScroll.Loaded += (s, e) => listScroll.ScrollToVerticalOffset(k); listScroll.ScrollToVerticalOffset(k); }
            keepScroll = 0;
            if (searching && SearchBox.Parent != null) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => SearchBox.Focus()));
        }

        // ================================================================ parts
        static TextBlock T(string text, double size, string brushKey, FontWeight w) { return new TextBlock { Text = text, FontSize = size, Foreground = Ui.Res(brushKey), FontWeight = w, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; }
        static TextBlock Muted(string text) { return T(text, 11.5, "Muted", FontWeights.Normal); }
        static TextBlock Wrap(string text, string brushKey) { return new TextBlock { Text = text, FontSize = 12, Foreground = Ui.Res(brushKey), TextWrapping = TextWrapping.Wrap }; }
        static FrameworkElement Ic(string name, double size, Brush b) { var i = Icons.Make(name, size, b); i.VerticalAlignment = VerticalAlignment.Center; return i; }
        static void AutomationName(UIElement e, string name) { System.Windows.Automation.AutomationProperties.SetName(e, name); }
        Border MessageBar(string text, Action close, Action undo)
        {
            var g = new DockPanel();
            var x = Ui.IconBtn("x", "Dismiss", close); DockPanel.SetDock(x, Dock.Right); g.Children.Add(x);
            if (undo != null) { var u = Ui.Ghost("Undo", "Undo (Ctrl+Z)", undo); u.Padding = new Thickness(10, 4, 10, 4); u.Margin = new Thickness(8, 0, 4, 0); u.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(u, Dock.Right); g.Children.Add(u); }
            var ic = Ic("circle-info", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var tb = Wrap(text, "Text"); tb.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(tb);
            return new Border { Child = g, Background = Ui.Res("Panel"), Padding = new Thickness(24, 8, 16, 8) };
        }
        UIElement Header(string title, string sub, params UIElement[] right)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var sp = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var r in right) { var fe = r as FrameworkElement; if (fe != null) fe.Margin = new Thickness(8, 0, 0, 4); sp.Children.Add(r); }
            DockPanel.SetDock(sp, Dock.Right); dp.Children.Add(sp);
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub != null) { var s = Wrap(sub, "Muted"); s.Margin = new Thickness(0, 3, 12, 0); left.Children.Add(s); }
            dp.Children.Add(left);
            return dp;
        }
        static Border Chip(string text, string fg, string bgHex, byte alpha)
        {
            var c = Pal.C(bgHex);
            return new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), Background = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Pal.B(fg) } };
        }
        static Border OutcomeChip(UpdateResult r)
        {
            if (r == null) return Chip("Queued", "#8F88A0", "#8F88A0", 0x22);
            if (r.Outcome == Outcome.NotApplicable) return Chip(r.Label, "#8F88A0", "#8F88A0", 0x22);   // 1.4.1: nothing was installed - not green
            if (r.Good) return Chip(r.Label, "#6ED28C", "#6ED28C", 0x26);
            if (r.Outcome == Outcome.Cancelled || r.Outcome == Outcome.Skipped) return Chip(r.Label, "#8F88A0", "#8F88A0", 0x22);
            if (r.Outcome == Outcome.Failed) return Chip(r.Label, "#E05A64", "#E05A64", 0x30);
            return Chip(r.Label, "#FFB060", "#E0A030", 0x26);
        }
        Border Notice(string icon, string iconHex, UIElement content, string borderHex)
        {
            var dp = new DockPanel();
            var ic = Ic(icon, 15, Pal.B(iconHex)); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 2, 12, 0); DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            dp.Children.Add(content);
            return new Border { Child = dp, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 12) };
        }
        ScrollViewer Scroller(UIElement child) { var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = child, Focusable = false }; listScroll = sv; return sv; }
        FrameworkElement Tile(Pkg p, double size)
        {
            if (p.IsHallow) { var im = new Image { Source = Program.AppIcon(), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.95 }; return im; }
            // v1.2: the app's own icon (its Uninstall entry's DisplayIcon) when one was found; else the letter tile
            var real = C.IconFor(p);
            if (real != null)
            {
                var ri = new Image { Source = real, Width = size - 2, Height = size - 2, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 0, 0, 0) };
                RenderOptions.SetBitmapScalingMode(ri, BitmapScalingMode.HighQuality);
                return ri;
            }
            var h =Math.Abs((p.Name ?? "?").GetHashCode());
            var hues = new[] { "#7FB5E8", "#8FD3C8", "#E8A87F", "#C59BE8", "#E87F9F", "#A8D37F", "#E8D37F", "#7FD3E8" };
            var col = Look.IsLight ? Look.Darken(hues[h % hues.Length], 3.0, "#FFFFFF") : hues[h % hues.Length];
            var cc = Look.C(col);
            var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.25), Background = new SolidColorBrush(Color.FromArgb(0x30, cc.R, cc.G, cc.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, cc.R, cc.G, cc.B)), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
            var letter = (p.Name ?? "?").Trim(); letter = letter.Length > 0 ? char.ConvertFromUtf32(char.ConvertToUtf32(letter, 0)).ToUpperInvariant() : "?";
            tile.Child = new TextBlock { Text = letter, FontSize = size * 0.46, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(cc), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return tile;
        }
        // "old -> new": the new version is always shown whole; the old one gives way (trimmed) when space is short
        static FrameworkElement VersionText(Pkg p)
        {
            var dp = new DockPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, LastChildFill = true };
            var nw = new TextBlock { Text = p.Available ?? "?", FontSize = 12, Foreground = Ui.Res("Text"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var ar = new TextBlock { Text = "  →  ", FontSize = 12, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center };
            var old = new TextBlock { Text = p.Version ?? "?", FontSize = 12, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(nw, Dock.Right); DockPanel.SetDock(ar, Dock.Right);
            dp.Children.Add(nw); dp.Children.Add(ar); dp.Children.Add(old);
            dp.ToolTip = (p.Version ?? "?") + " → " + (p.Available ?? "?");
            return dp;
        }

        // ================================================================ navigation
        // v1.1: the top bar - the app's name, text tabs (accent underline on the open page), the settings gear on the right
        UIElement Nav()
        {
            var g = new Grid { Height = 52 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Image { Source = Program.AppIcon(), Width = 22, Height = 22, Margin = new Thickness(0, 0, 9, 0) });
            brand.Children.Add(T("Hallow Updates", 14, "Text", FontWeights.SemiBold));
            g.Children.Add(brand);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, ClipToBounds = true };
            tabs.Children.Add(NavItem("updates", "Updates", C.Last == null && !C.HallowChecked ? null : C.Updatable.Count.ToString()));
            if (C.Queue != null) tabs.Children.Add(NavItem("progress", C.Busy ? "Updating" : "Last run", C.Busy ? (C.Queue.Done + "/" + C.Queue.Items.Count) : null));
            tabs.Children.Add(NavItem("history", "History", C.History.Entries.Count.ToString()));
            Grid.SetColumn(tabs, 1); g.Children.Add(tabs);
            var gear = new SwitchToggle { Content = "Settings", Tag = "icon", Style = Ui.St("Ghost"), Padding = new Thickness(9, 8, 9, 8), ToolTip = "Settings", IsChecked = Page == "settings", Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            gear.Click += (s, e) => Go("settings");
            AutomationName(gear, "Settings");
            Grid.SetColumn(gear, 2); g.Children.Add(gear);
            return new Border { Background = Ui.Res("Bg"), Child = g };
        }
        UIElement NavItem(string page, string label, string count)
        {
            bool on = Page == page || (page == "updates" && Page == "progress" && C.Queue == null);
            var tb = new TextBlock(); tb.Inlines.Add(new System.Windows.Documents.Run(label));
            if (count != null) tb.Inlines.Add(new System.Windows.Documents.Run("  " + count) { FontWeight = FontWeights.Normal, Foreground = Ui.Res("Muted") });
            var b = new SwitchToggle { Content = tb, Style = Ui.St("Tab"), IsChecked = on };
            b.Click += (s, e) => Go(page);
            AutomationName(b, label);
            return b;
        }
        // v1.1: the slim status bar (was the sidebar's foot): a running game, the last check, winget's version, this version
        UIElement StatusBar()
        {
            var dp = new DockPanel { Margin = new Thickness(20, 0, 20, 0) };
            var v = Muted("v" + Program.Version + (C.TrayActive ? "  ·  tray mode" : "")); v.FontSize = 11; DockPanel.SetDock(v, Dock.Right); dp.Children.Add(v);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (C.GameNow)
            {
                var gi = Ic("gamepad", 12, Pal.B("#FFB060")); gi.Margin = new Thickness(0, 0, 6, 0); left.Children.Add(gi);
                var gt = T("A game is running", 11, "Text", FontWeights.Normal); gt.Foreground = Pal.B("#FFB060"); gt.Margin = new Thickness(0, 0, 14, 0); left.Children.Add(gt);
            }
            var bits = new List<string>();
            if (C.Checking) bits.Add("Checking...");
            else if (C.LastCheck.HasValue) bits.Add("Checked " + Fmt.Time(C.LastCheck.Value) + "  ·  F5 checks again");
            if (!string.IsNullOrEmpty(C.WingetVersion)) bits.Add("App installer " + C.WingetVersion);
            var r = Muted(string.Join("  ·  ", bits)); r.FontSize = 11; left.Children.Add(r);
            dp.Children.Add(left);
            return new Border { Background = Ui.Res("Panel"), Height = 28, Child = dp };
        }

        // ================================================================ Updates
        public List<Pkg> Selected() { return C.Updatable.Where(p => Ticks.Contains(p.Key) && Controller.CanUpdate(p) && !p.HallowNeedsWindow).ToList(); }
        UIElement UpdatesPage()
        {
            var dock = new DockPanel();
            var all = C.Updatable; var settled = C.SettledNow;   // 1.4.1: settled rows aren't updates on offer
            var winget = all.Where(p => !p.IsHallow).OrderBy(p => p.Section).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var hallow = all.Where(p => p.IsHallow).ToList();
            var sel = Selected();
            // v1.4: what the search shows, in the chosen order
            var q = Query.Trim(); var sortBy = Changes.NormalizeSort(C.S.SortBy);
            var wShown = Changes.Sort(Changes.Filter(winget, q), sortBy);
            var hShown = Changes.Sort(Changes.Filter(hallow, q), sortBy);
            var shownKeys = new HashSet<string>(wShown.Concat(hShown).Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
            int hiddenTicked = q.Length == 0 ? 0 : sel.Count(p => !shownKeys.Contains(p.Key));
            // the bar at the bottom
            if (!C.WingetMissing || hallow.Count > 0)
            {
                var bar = new DockPanel();
                var go = new Button { Content = sel.Count == 0 ? "Update selected" : "Update selected (" + sel.Count + ")", Style = Ui.St("Accent"), IsEnabled = sel.Count > 0 && !C.Busy && !C.Checking, Padding = new Thickness(16, 8, 16, 8) };
                go.Click += (s, e) => C.StartUpdates(Selected(), false);
                DockPanel.SetDock(go, Dock.Right); bar.Children.Add(go);
                var allList = C.AllForUpdateAll;
                var ua = Ui.Btn("Update all (" + allList.Count + ")", "Every app in the list, one at a time" + (all.Any(p => p.Section == Section.Explicit) ? " - apps the Windows app installer keeps for explicit targeting are left out; tick them to include them" : ""), () => C.StartUpdates(C.AllForUpdateAll, false));
                ua.IsEnabled = allList.Count > 0 && !C.Busy && !C.Checking; ua.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(ua, Dock.Right); bar.Children.Add(ua);
                var left = new DockPanel { VerticalAlignment = VerticalAlignment.Center, LastChildFill = true };   // v1.4: the info line gives way (trimmed) when narrow
                var sa = Ui.Ghost(q.Length > 0 ? "Select shown" : "Select all", (q.Length > 0 ? "Tick every app the search shows" : "Tick every app") + " (Ctrl+A)", TickShown); sa.Padding = new Thickness(10, 5, 10, 5);
                var sn = Ui.Ghost("Select none", null, () => { Ticks.Clear(); Rebuild(); }); sn.Padding = new Thickness(10, 5, 10, 5); sn.Margin = new Thickness(8, 0, 12, 0);
                DockPanel.SetDock(sa, Dock.Left); DockPanel.SetDock(sn, Dock.Left); left.Children.Add(sa); left.Children.Add(sn);
                // v1.4: how much the ticked updates download (only sizes the download server told us)
                var size = Changes.SizeLine(sel);
                var info = Muted(C.GameNow ? "A game is running - updates wait until it ends." : Fmt.Count(sel.Count, "app") + " selected" + (size.Length > 0 ? "  ·  " + size : "") + (hiddenTicked > 0 ? "  ·  " + hiddenTicked + " not shown by the search" : ""));
                info.ToolTip = sel.Count == 0 ? null : info.Text + " - " + "Ctrl+Enter updates the selected apps" + (size.Length > 0 ? ". Sizes come from the download servers; some apps don't say." : ".");
                info.Margin = new Thickness(0, 0, 12, 0); if (C.GameNow) info.Foreground = Pal.B("#FFB060");
                left.Children.Add(info);
                bar.Children.Add(left);
                var bb = new Border { Child = bar, Background = Ui.Res("Bg"), Padding = new Thickness(24, 10, 24, 10) };
                DockPanel.SetDock(bb, Dock.Bottom); dock.Children.Add(bb);
            }
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            string sub;
            if (C.WingetMissing) sub = "The Windows app installer isn't available on this PC.";
            else if (C.Checking && C.Last == null) sub = "Asking the Windows app installer what's out of date...";
            else if (all.Count == 0 && settled.Count > 0) sub = "Nothing here can be updated right now - " + Fmt.Count(settled.Count, "app") + " the Windows app installer keeps offering can't be updated from here (below).";
            else if (all.Count == 0) sub = C.Last == null ? null : "Everything is up to date" + (C.LastCheck.HasValue ? " (checked " + Fmt.Time(C.LastCheck.Value) + ")" : "") + ".";
            else sub = Fmt.Count(all.Count, "update") + " available - " + string.Join(", ", new[] { winget.Count(p => !p.IsStore) > 0 ? winget.Count(p => !p.IsStore) + " from the app installer" : null, winget.Count(p => p.IsStore) > 0 ? winget.Count(p => p.IsStore) + " from the Microsoft Store" : null, hallow.Count > 0 ? hallow.Count + " Hallow" : null }.Where(x => x != null)) + ". One app at a time, never during a game.";
            var check = Ui.Ghost(C.Checking ? "Checking..." : "Check again", "Ask the Windows app installer again (F5) - read only", () => C.Check(false, null)); check.IsEnabled = !C.Checking && !C.Busy;
            sp.Children.Add(Header("Updates", sub, check));
            if (C.Busy) sp.Children.Add(Notice("spinner", "#A98BE0", WithButton(Wrap("Updates are being installed (" + C.Queue.Done + " of " + C.Queue.Items.Count + " done).", "Text"), Ui.Ghost("Show progress", null, () => Go("progress"))), null));
            // v1.2: updates that asked for a restart (Hallow Updates never restarts Windows itself)
            if (C.RestartNeeded > 0 && !C.RestartHidden && !C.Busy)
                sp.Children.Add(Notice("rotate-left", "#FFB060", WithButton(Wrap(Controller.RestartText(C.RestartNeeded) + " Hallow Updates never restarts it for you" + (C.TrayActive ? " - the tray reminds you once later." : "."), "Text"), Ui.Ghost("Not now", null, () => { C.RestartHidden = true; Rebuild(); })), null));
            if (C.WingetMissing) sp.Children.Add(MissingCard());
            if (C.Last != null && C.Last.Error != null) sp.Children.Add(Notice("triangle-exclamation", "#FFB060", Wrap(C.Last.Error, "Text"), "#E0A030"));
            if (C.SourceAgreement != null && !C.AgreementHidden) sp.Children.Add(SourceAgreementCard(C.SourceAgreement));
            if (all.Count > 0 || settled.Count > 0) sp.Children.Add(ListTools(sortBy));
            Func<int, int, string> count = (shown, total) => q.Length > 0 ? shown + " of " + total : total.ToString();
            if (winget.Count > 0 && (q.Length == 0 || wShown.Count > 0))
            {
                sp.Children.Add(SectionLabel("APPS  ·  " + count(wShown.Count, winget.Count)));
                foreach (var p in wShown) sp.Children.Add(UpdateRow(p));
            }
            if (C.S.ShowHallowApps && (hallow.Count > 0 || C.HallowChecked) && (q.Length == 0 || hShown.Count > 0))
            {
                sp.Children.Add(SectionLabel("HALLOW APPS  ·  " + count(hShown.Count, hallow.Count)));
                if (hallow.Count == 0) sp.Children.Add(Ui.Card(Wrap(C.HallowError ?? "Every Hallow app is up to date.", "Muted")));
                foreach (var p in hShown) sp.Children.Add(UpdateRow(p));
            }
            // 1.4.1: offered, tried here, and nothing changed - quiet and collapsed at the bottom, each with its reason and Try again
            var sShown = Changes.Sort(Changes.Filter(settled, q), sortBy);
            if (sShown.Count > 0) sp.Children.Add(SettledSection(sShown, count(sShown.Count, settled.Count)));
            if (q.Length > 0 && wShown.Count == 0 && hShown.Count == 0 && sShown.Count == 0 && (all.Count > 0 || settled.Count > 0))
            {
                var none = Wrap("No update matches \"" + q + "\". The search looks at app names, ids and where they come from.", "Muted");
                var clear = Ui.Ghost("Clear search", "Esc", () => { Query = ""; Rebuild(); });
                sp.Children.Add(Notice("magnifying-glass", "#8F88A0", WithButton(none, clear), null));
            }
            if (all.Count == 0 && settled.Count == 0 && C.Last != null && !C.WingetMissing && C.Last.Error == null && !C.Checking)
                sp.Children.Add(Notice("circle-check", "#6ED28C", Wrap("Nothing to update. Hallow Updates looks again whenever you open it" + (C.TrayActive ? ", and once a day in the tray." : "."), "Text"), null));
            // what isn't shown, and why
            var notes = new List<string>();
            if (C.Last != null && C.Last.UnknownHidden > 0 && !C.S.IncludeUnknown) notes.Add(Fmt.Count(C.Last.UnknownHidden, "app") + " with a version the app installer can't read " + (C.Last.UnknownHidden == 1 ? "isn't" : "aren't") + " shown - turn on \"Include unknown versions\" in Settings to see " + (C.Last.UnknownHidden == 1 ? "it" : "them") + ".");
            if (C.Last != null && C.Last.PinnedHidden > 0) notes.Add(Fmt.Count(C.Last.PinnedHidden, "app") + (C.Last.PinnedHidden == 1 ? " is" : " are") + " pinned in the Windows app installer (winget pin) and left alone.");
            var ign = C.IgnoredNow.Count; if (ign > 0) notes.Add(Fmt.Count(ign, "update") + " ignored - Settings > Ignored lists them.");
            if (C.S.IdleUpdate) { var idle = C.IdleNow.Count; notes.Add(C.TrayActive ? (idle == 0 ? "Update while idle is on - no app here has updated fine before yet, so none update by themselves." : Fmt.Count(idle, "app") + " that updated fine before can update while the PC is idle (never during a game).") : "Update while idle works in tray mode only (Settings > Tray)."); }
            if (winget.Any(p => p.Section == Section.Explicit)) notes.Add("\"Explicit\" apps are ones the Windows app installer leaves out of a full upgrade (they usually update themselves). They update only when ticked.");
            if (notes.Count > 0) { var n = Wrap(string.Join("\n", notes), "Muted"); n.FontSize = 11.5; n.Margin = new Thickness(2, 10, 0, 0); sp.Children.Add(n); }
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        public bool SettledOpen;
        UIElement SettledSection(List<Pkg> list, string count)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var head = new SwitchToggle { Style = Ui.St("Ghost"), IsChecked = SettledOpen, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(4, 4, 10, 4), Margin = new Thickness(-2, 0, 0, 4),
                ToolTip = "Updates the Windows app installer keeps offering, but trying them here changed nothing. They come back to the list by themselves when the offered or the installed version changes." };
            var hc = new StackPanel { Orientation = Orientation.Horizontal };
            var chev = Ic(SettledOpen ? "chevron-down" : "chevron-right", 10, Ui.Res("Muted")); chev.Margin = new Thickness(0, 0, 8, 0); hc.Children.Add(chev);
            var lt = Ui.Label("Can't be updated from here  ·  " + count); lt.Margin = new Thickness(0); hc.Children.Add(lt);
            head.Content = hc;
            head.Click += (s, e) => { SettledOpen = !SettledOpen; Refresh(); };
            AutomationName(head, "Can't be updated from here");
            sp.Children.Add(head);
            if (!SettledOpen) return sp;
            foreach (var p in list) sp.Children.Add(SettledRow(p));
            return sp;
        }
        UIElement SettledRow(Pkg p)
        {
            var g = RowGrid(); g.MinHeight = 42;
            var ic = Ic("circle-info", 14, Ui.Res("Muted")); ic.HorizontalAlignment = HorizontalAlignment.Left; ic.Margin = new Thickness(2, 0, 0, 0); g.Children.Add(ic);
            var tile = Tile(p, 30); tile.Opacity = 0.8; Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 10, 2) };
            var nm = T(p.Name, 13, "Text", FontWeights.SemiBold); nm.ToolTip = p.Name; name.Children.Add(nm);
            var e = C.Settled(p);
            var why = Wrap(Controller.SettledReason(e), "Muted"); why.FontSize = 11.5; why.Margin = new Thickness(0, 1, 0, 0); name.Children.Add(why);
            DateTime t; if (e != null && DateTime.TryParse(e.Time, out t)) { var when = Muted(p.Id + "  ·  last tried " + t.ToString("d MMM HH:mm", CultureInfo.InvariantCulture)); when.FontSize = 11; name.Children.Add(when); }
            Grid.SetColumn(name, 2); g.Children.Add(name);
            var v = VersionText(p); v.Margin = new Thickness(0, 0, 12, 0); Grid.SetColumn(v, 3); g.Children.Add(v);
            var again = Ui.Ghost("Try again", "Run the Windows app installer for " + p.Name + " once more (just this app)", () => C.StartUpdates(new List<Pkg> { p }, false));
            again.Padding = new Thickness(10, 4, 10, 4); again.HorizontalAlignment = HorizontalAlignment.Right; again.VerticalAlignment = VerticalAlignment.Center; again.IsEnabled = !C.Busy && !C.Checking && Controller.CanUpdate(p);
            AutomationName(again, "Try " + p.Name + " again");
            Grid.SetColumn(again, 4); g.Children.Add(again);
            return new Border { Child = g, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 5), Opacity = 0.92 };
        }
        // v1.4: the search box (Ctrl+F, Esc clears) and the sort order (Name / Download size / Biggest change, remembered)
        UIElement ListTools(string sortBy)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            var sorts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var sl = Muted("Sort"); sl.Margin = new Thickness(0, 0, 6, 0); sorts.Children.Add(sl);
            foreach (var k in Changes.SortKeys)
            {
                var key = k;
                var b = new SwitchToggle { Content = Changes.SortLabel(k), Style = Ui.St("Pill"), IsChecked = sortBy == k, FontSize = 12, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(2, 0, 0, 0),
                    ToolTip = k == "size" ? "Biggest download first (apps whose size isn't known go last)" : k == "change" ? "Major updates first, then minor ones, then small fixes" : "By name" };
                b.Click += (s, e) => { C.S.SortBy = key; C.S.Save(); Rebuild(); };
                AutomationName(b, "Sort by " + Changes.SortLabel(k));
                sorts.Children.Add(b);
            }
            DockPanel.SetDock(sorts, Dock.Right); dp.Children.Add(sorts);
            var box = new Grid { MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 200 };
            box.Children.Add(SearchBox);
            var ic = Ic("magnifying-glass", 13, Ui.Res("Muted")); ic.HorizontalAlignment = HorizontalAlignment.Left; ic.Margin = new Thickness(13, 0, 0, 0); ic.IsHitTestVisible = false; box.Children.Add(ic);
            searchHint = new TextBlock { Text = "Search updates  (Ctrl+F)", FontSize = 12.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 10, 0), IsHitTestVisible = false,
                Visibility = Query.Length == 0 ? Visibility.Visible : Visibility.Collapsed, TextTrimming = TextTrimming.CharacterEllipsis };
            box.Children.Add(searchHint);
            dp.Children.Add(box);
            return dp;
        }
        static UIElement WithButton(UIElement text, Button b)
        {
            var dp = new DockPanel(); b.Padding = new Thickness(10, 4, 10, 4); b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); dp.Children.Add(b);
            var fe = text as FrameworkElement; if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center; dp.Children.Add(text); return dp;
        }
        static TextBlock SectionLabel(string text) { var l = Ui.Label(text); l.Margin = new Thickness(2, 6, 0, 8); return l; }
        UIElement MissingCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(T("Windows' App Installer is missing", 14, "Text", FontWeights.SemiBold));
            var w = Wrap(Winget.MissingHelp, "Muted"); w.Margin = new Thickness(0, 4, 0, 10); sp.Children.Add(w);
            var b = new StackPanel { Orientation = Orientation.Horizontal };
            // the Store's own App Installer page; the Store downloads it, not Hallow Updates
            b.Children.Add(Ui.Ghost("Open the Microsoft Store", "Opens App Installer's page in the Microsoft Store", () => C.OpenUrl("ms-windows-store://pdp/?productid=9NBLGGH4NNS1")));
            var again = Ui.Ghost("Check again", null, () => C.Check(false, null)); again.Margin = new Thickness(8, 0, 0, 0); b.Children.Add(again);
            sp.Children.Add(b);
            return Notice("triangle-exclamation", "#FFB060", sp, "#E0A030");
        }
        UIElement AgreementBlock(Agreement a)
        {
            var sp = new StackPanel();
            var box = new TextBox { Style = Ui.St("Code"), Text = a.Text ?? "", TextWrapping = TextWrapping.Wrap, MaxHeight = 160, Margin = new Thickness(0, 8, 0, 8), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationName(box, "Agreement text");
            sp.Children.Add(box);
            if (a.Links.Count > 0)
            {
                var links = new WrapPanel();
                foreach (var u in a.Links.Distinct().Take(4))
                {
                    Uri uri; var host = Uri.TryCreate(u, UriKind.Absolute, out uri) ? uri.Host + uri.AbsolutePath.TrimEnd('/') : u;
                    var lb = Ui.Ghost("Open " + (host.Length > 48 ? host.Substring(0, 48) + "…" : host), u, () => C.OpenUrl(u)); lb.Padding = new Thickness(10, 4, 10, 4); lb.Margin = new Thickness(0, 0, 8, 6);
                    links.Children.Add(lb);
                }
                sp.Children.Add(links);
            }
            return sp;
        }
        UIElement SourceAgreementCard(Agreement a)
        {
            var sp = new StackPanel();
            sp.Children.Add(T("The " + Pkg.SourceName(a.Source) + " source asks you to accept its agreements", 14, "Text", FontWeights.SemiBold));
            var w = Wrap((a.Source == "msstore" ? "Until you do, Microsoft Store apps aren't checked (the other apps are). " : "Until you do, this source isn't checked. ") +
                "Hallow Updates never accepts agreements for you - read them, and press Accept only if you agree. The Windows app installer remembers your answer.", "Muted");
            w.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(w);
            sp.Children.Add(AgreementBlock(a));
            var b = new StackPanel { Orientation = Orientation.Horizontal };
            var acc = new Button { Content = "Accept " + Pkg.SourceName(a.Source) + " agreements", Style = Ui.St("Btn"), Padding = new Thickness(14, 7, 14, 7), IsEnabled = !C.Checking && !C.Busy, ToolTip = "Asks the Windows app installer once for the " + Pkg.SourceName(a.Source) + " source only. Details: winget --source " + a.Source + " --accept-source-agreements" };
            acc.Click += (s, e) => C.AcceptSource(a.Source, null);
            b.Children.Add(acc);
            var nn = Ui.Ghost("Not now", null, () => { C.AgreementHidden = true; Rebuild(); }); nn.Margin = new Thickness(8, 0, 0, 0); b.Children.Add(nn);
            sp.Children.Add(b);
            return Notice("file-lines", "#A98BE0", sp, "#A98BE0");
        }
        static Grid RowGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { 30.0, 42, -1, 236, 118 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        UIElement UpdateRow(Pkg p)
        {
            var g = RowGrid(); g.MinHeight = 42;
            bool can = Controller.CanUpdate(p) && !p.HallowNeedsWindow;
            var cb = new SwitchBox { Style = Ui.St("Tick"), IsChecked = can && Ticks.Contains(p.Key), IsEnabled = can && !C.Busy, VerticalAlignment = VerticalAlignment.Center };
            AutomationName(cb, "Update " + p.Name);
            cb.Click += (s, e) => { if (cb.IsChecked == true) Ticks.Add(p.Key); else Ticks.Remove(p.Key); Rebuild(); };
            g.Children.Add(cb);
            var tile = Tile(p, 30); Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var nt = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };   // chips sit right after the name; a long name gives way
            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            Action<Border> chip = ch => { ch.Margin = new Thickness(8, 0, 0, 0); chips.Children.Add(ch); };
            if (p.IsStore) chip(Chip("Store", "#A98BE0", "#A98BE0", 0x26));
            if (p.Section == Section.Explicit) { var ch = Chip("Explicit", "#8F88A0", "#8F88A0", 0x22); ch.ToolTip = "The Windows app installer leaves this out of a full upgrade; it updates only when ticked"; chip(ch); }
            if (p.UnknownVersion) chip(Chip("Unknown version", "#FFB060", "#E0A030", 0x26));
            // v1.4: what kind of change - a quiet chip only for major ones (the first number changes), words on the second line otherwise
            var kind = Changes.Kind(p);
            if (kind == ChangeKind.Major) { var ch = Chip("Major update", "#E8A87F", "#E8A87F", 0x26); ch.ToolTip = "The first number of the version changes (" + p.Version + " → " + p.Available + ") - bigger changes are more likely. The release notes say what's new."; chip(ch); }
            // v1.4: the manifest's own release notes, opened under the row
            bool open = Expanded.Contains(p.Key);
            if (!string.IsNullOrEmpty(p.ReleaseNotes))
            {
                var key = p.Key;
                var wn = new SwitchToggle { Content = open ? "Hide what's new" : "What's new", Style = Ui.St("Ghost"), IsChecked = open, FontSize = 11.5, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "What's new in " + p.Available + ", from the app's manifest" };
                wn.Click += (s, e) => { if (Expanded.Contains(key)) Expanded.Remove(key); else Expanded.Add(key); Refresh(); };
                AutomationName(wn, "What's new in " + p.Name);
                chips.Children.Add(wn);
            }
            DockPanel.SetDock(chips, Dock.Right); nt.Children.Add(chips);
            var nm = T(p.Name, 13, "Text", FontWeights.SemiBold); nm.ToolTip = p.Name; nt.Children.Add(nm);
            name.Children.Add(nt);
            var bits = new List<string> { p.IsHallow ? "Hallow Setup" : p.Id, p.IsHallow ? null : p.SourceLabel };
            if (kind != ChangeKind.Major && Changes.Label(kind) != null) bits.Add(Changes.Label(kind));
            var size = Fmt.Size(p.SizeBytes); if (size != null) bits.Add(size + " download");   // v1.2: only when the download server said it
            var line2 = Muted(string.Join("  ·  ", bits.Where(x => !string.IsNullOrEmpty(x)))); line2.ToolTip = line2.Text; name.Children.Add(line2);
            if (!Controller.CanUpdate(p)) { var w = Wrap("The app installer cut this id short - update it in a terminal (winget upgrade).", "Muted"); w.FontSize = 11.5; w.Foreground = Pal.B("#FFB060"); name.Children.Add(w); }
            if (p.HallowNeedsWindow) { var w = Wrap("Installs as admin - update it in Hallow Setup.", "Muted"); w.FontSize = 11.5; w.Foreground = Pal.B("#FFB060"); name.Children.Add(w); }
            Grid.SetColumn(name, 2); g.Children.Add(name);
            var v = VersionText(p); v.Margin = new Thickness(0, 0, 12, 0); Grid.SetColumn(v, 3); g.Children.Add(v);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            if (p.ReleaseNotesUrl != null)
            {
                var url = p.ReleaseNotesUrl;
                var rn = Ui.IconBtn("≡", "Release notes for " + p.Available + " (opens in your browser)", () => C.OpenUrl(url)); rn.Margin = new Thickness(0, 0, 6, 0); AutomationName(rn, "Release notes for " + p.Name);
                acts.Children.Add(rn);
            }
            var skip =Ui.IconBtn("↷", "Skip version " + p.Available + " (shown again when a newer one comes out)", () => C.Ignore(p, true)); skip.IsEnabled = !C.Busy; AutomationName(skip, "Skip this version of " + p.Name);
            var ign = Ui.IconBtn("⊘", "Ignore " + p.Name + " (every version)", () => C.Ignore(p, false)); ign.IsEnabled = !C.Busy; ign.Margin = new Thickness(6, 0, 0, 0); AutomationName(ign, "Ignore " + p.Name);
            acts.Children.Add(skip); acts.Children.Add(ign);
            Grid.SetColumn(acts, 4); g.Children.Add(acts);
            UIElement body = g;
            if (open && !string.IsNullOrEmpty(p.ReleaseNotes)) { var st = new StackPanel(); st.Children.Add(g); st.Children.Add(NotesPanel(p)); body = st; }
            return new Border { Child = body, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 5) };
        }
        UIElement NotesPanel(Pkg p)
        {
            bool cut; var text = Changes.Tidy(p.ReleaseNotes, out cut);
            var sp = new StackPanel { Margin = new Thickness(72, 4, 16, 6) };
            var l = Ui.Label("WHAT'S NEW IN " + p.Available); l.Margin = new Thickness(0, 2, 0, 6); sp.Children.Add(l);
            var tb = Wrap(text ?? "", "Text"); tb.LineHeight = 18; sp.Children.Add(tb);
            if (p.ReleaseNotesUrl != null)
            {
                var url = p.ReleaseNotesUrl;
                var ob = Ui.Ghost(cut ? "Open the full release notes" : "Open the release notes page", url, () => C.OpenUrl(url)); ob.Padding = new Thickness(10, 4, 10, 4); ob.Margin = new Thickness(-10, 6, 0, 0); ob.HorizontalAlignment = HorizontalAlignment.Left;
                sp.Children.Add(ob);
            }
            else if (cut) { var m = Ui.Small("Shortened - the manifest has more."); m.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(m); }
            return sp;
        }

        // ================================================================ Updating / results
        UIElement ProgressPage()
        {
            var q = C.Queue;
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            string title, sub; var btns = new List<UIElement>();
            if (q.Running)
            {
                title = "Updating";
                sub = q.WaitingForGame ? "Waiting - a game is running. The next app starts when it ends." : q.Paused ? "Paused after " + q.Done + " of " + q.Items.Count + "." : q.PauseRequested ? "Pausing after this app..." : q.CancelRequested ? "Stopping after this app..." :
                    (q.Done + 1 > q.Items.Count ? q.Items.Count : q.Done + 1) + " of " + q.Items.Count + " - one at a time. Windows may ask for admin for apps installed for everyone.";
                btns.Add(q.PauseRequested ? Ui.Ghost("Resume", null, () => C.Resume()) : Ui.Ghost("Pause", "Pause after the app being updated now", () => C.Pause()));
                var cr = Ui.Ghost("Cancel the rest", "The app being updated now finishes; the rest are not started", () => C.CancelRest()); cr.IsEnabled = !q.CancelRequested; btns.Add(cr);
            }
            else
            {
                title = "Results";
                var parts = new List<string>();
                if (q.Ok > 0) parts.Add(q.Ok + " updated"); if (q.Bad > 0) parts.Add(q.Bad + " need a look");
                if (q.NotApplicable > 0) parts.Add(Controller.NotApplicableCount(q.NotApplicable));   // 1.4.1
                var canc = q.Items.Count(i => i.Result != null && i.Result.Outcome == Outcome.Cancelled); if (canc > 0) parts.Add(canc + " not started");
                var skipped = q.Items.Count(i => i.Result != null && i.Result.Outcome == Outcome.Skipped); if (skipped > 0) parts.Add(skipped + " left for later");
                sub = (q.Idle ? "While you were away: " : "") + (parts.Count == 0 ? "Nothing ran." : string.Join(", ", parts) + ".") + (q.Items.Any(i => i.Result != null && i.Result.Outcome == Outcome.OkRestart) ? " Restart Windows to finish." : "");
                btns.Add(Ui.Ghost("Back to updates", null, () => Go("updates")));
                var ca = Ui.Ghost("Check again", null, () => { C.Check(false, null); Go("updates"); }); ca.IsEnabled = !C.Checking; btns.Add(ca);
            }
            sp.Children.Add(Header(title, sub, btns.ToArray()));
            if (q.Running && q.WaitingForGame) sp.Children.Add(Notice("gamepad", "#FFB060", Wrap("Updates never run while a full-screen game is open, so nothing slows your game down. They continue by themselves when it ends.", "Text"), "#E0A030"));
            foreach (var it in q.Items) sp.Children.Add(QueueRow(it));
            return Scroller(sp);
        }
        UIElement QueueRow(QueueItem it)
        {
            var p = it.P; var r = it.Result;
            var outer = new StackPanel();
            var g = new Grid { MinHeight = 40 };   // like RowGrid, but the last column fits the result chip ("Admin declined", "Needs your OK")
            foreach (var cw in new[] { 30.0, 42, -1, 220, -2 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = cw == -1 ? new GridLength(1, GridUnitType.Star) : cw == -2 ? GridLength.Auto : new GridLength(cw), MinWidth = cw == -2 ? 80 : 0 });
            string icon, hex;
            if (r != null && r.Outcome == Outcome.NotApplicable) { icon = "circle-info"; hex = "#8F88A0"; }
            else if (r != null) { icon = r.Good ? "circle-check" : r.Outcome == Outcome.Cancelled ? "ban" : r.Outcome == Outcome.PackageAgreement || r.Outcome == Outcome.SourceAgreement ? "file-lines" : r.Outcome == Outcome.Failed ? "circle-xmark" : "triangle-exclamation"; hex = r.Good ? "#6ED28C" : r.Outcome == Outcome.Cancelled ? "#8F88A0" : r.Outcome == Outcome.Failed ? "#E05A64" : "#FFB060"; }
            else if (it.State == "running") { icon = "spinner"; hex = "#A98BE0"; }
            else if (it.State == "waiting") { icon = "gamepad"; hex = "#FFB060"; }
            else { icon = "hourglass-half"; hex = "#8F88A0"; }
            var ic = Ic(icon, 15, Pal.B(hex)); ic.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(ic);
            var tile = Tile(p, 28); Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var nm = T(p.Name, 13, "Text", FontWeights.SemiBold); nm.ToolTip = p.Name; name.Children.Add(nm);
            string line2 = r != null ? r.Message : it.Progress ?? (it.State == "queued" ? "Waiting its turn" : null);
            if (!string.IsNullOrEmpty(line2)) { var l2 = Wrap(line2, "Muted"); l2.FontSize = 11.5; l2.Margin = new Thickness(0, 1, 0, 0); if (r != null && !r.Good && r.Outcome != Outcome.Cancelled) l2.Foreground = Ui.Res("Text"); name.Children.Add(l2); }
            Grid.SetColumn(name, 2); g.Children.Add(name);
            var v = VersionText(p); v.Margin = new Thickness(0, 0, 12, 0); Grid.SetColumn(v, 3); g.Children.Add(v);
            var chip = it.State == "running" ? Chip("Updating", "#A98BE0", "#A98BE0", 0x26) : it.State == "waiting" ? Chip("Waiting", "#FFB060", "#E0A030", 0x26) : OutcomeChip(r);
            chip.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(chip, 4); g.Children.Add(chip);
            outer.Children.Add(g);
            if (r != null && !C.Busy)
            {
                if (r.Outcome == Outcome.PackageAgreement && r.Agreement != null)
                {
                    var box = new StackPanel { Margin = new Thickness(72, 6, 0, 2) };
                    var w = Wrap(p.Name + " asks you to accept its license before it's installed. Hallow Updates never accepts it for you.", "Muted"); w.FontSize = 11.5; box.Children.Add(w);
                    box.Children.Add(AgreementBlock(r.Agreement));
                    var acc = new Button { Content = "Accept and update", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Updates " + p.Name + " once, accepting its license (this app only). Details: winget --accept-package-agreements" };
                    acc.Click += (s, e) => C.StartUpdates(new List<Pkg> { p }, true);
                    box.Children.Add(acc); outer.Children.Add(box);
                }
                else if (r.Outcome == Outcome.SourceAgreement && r.Agreement != null)
                {
                    var box = new StackPanel { Margin = new Thickness(72, 6, 0, 2) };
                    box.Children.Add(AgreementBlock(r.Agreement));
                    var acc = new Button { Content = "Accept " + Pkg.SourceName(r.Agreement.Source) + " agreements", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
                    acc.Click += (s, e) => { C.AcceptSource(r.Agreement.Source, null); Go("updates"); };
                    box.Children.Add(acc); outer.Children.Add(box);
                }
                else if (!r.Good && r.Outcome != Outcome.Cancelled && r.Outcome != Outcome.Pinned && Controller.CanUpdate(p) && !(p.IsHallow && r.Outcome == Outcome.NeedsAdmin))
                {
                    var again = Ui.Ghost("Try again", null, () => C.StartUpdates(new List<Pkg> { p }, false)); again.Padding = new Thickness(10, 4, 10, 4); again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(72, 6, 0, 2);
                    outer.Children.Add(again);
                }
            }
            return new Border { Child = outer, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5),
                BorderBrush = it.State == "running" ? Ui.Res("SelLine") : Brushes.Transparent, BorderThickness = new Thickness(1) };
        }

        // 1.4.1: entries 1.4 and older said "already up to date" for a try that installed nothing - shown with the honest words
        public static string HistoryMessage(HistoryEntry e)
        {
            if (e != null && e.Outcome == "NotApplicable" && (e.Message ?? "").StartsWith("Nothing to update any more", StringComparison.Ordinal)) return WingetParse.NotApplicableText;
            return e == null ? null : e.Message;
        }
        // ================================================================ History
        UIElement HistoryPage()
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var h = C.History.Entries;
            sp.Children.Add(Header("History", h.Count == 0 ? null : Fmt.Count(h.Count, "update") + " recorded - " + h.Count(e => UpdateResult.IsUpdated(e.Outcome)) + " installed. Kept on this PC only."));
            if (h.Count == 0) sp.Children.Add(Ui.Card(Wrap("Nothing updated yet.", "Muted")));
            string day = null;
            foreach (var e in h.Take(300))
            {
                DateTime t; var has = DateTime.TryParse(e.Time, out t);
                var d = has ? t.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture) : "Earlier";
                if (d != day) { day = d; sp.Children.Add(SectionLabel(d.ToUpperInvariant())); }
                var g = new Grid();
                foreach (var w in new[] { 56.0, -1, 236, 130 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                g.Children.Add(Muted(has ? Fmt.Time(t) : ""));
                var nm = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
                var n1 = T(e.Name, 13, "Text", FontWeights.SemiBold); n1.ToolTip = e.Name; nm.Children.Add(n1);
                var n2 = Wrap(string.Join("  ·  ", new[] { e.Source == "winget" ? Pkg.SourceName(e.Source) : e.Source, HistoryMessage(e) }.Where(x => !string.IsNullOrEmpty(x))), "Muted"); n2.FontSize = 11.5; nm.Children.Add(n2);
                Grid.SetColumn(nm, 1); g.Children.Add(nm);
                var v = VersionText(new Pkg { Version = e.From, Available = e.To }); v.Margin = new Thickness(0, 0, 12, 0); Grid.SetColumn(v, 2); g.Children.Add(v);
                Outcome o; Enum.TryParse(e.Outcome, out o);
                var chip = OutcomeChip(new UpdateResult { Outcome = o }); chip.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(chip, 3); g.Children.Add(chip);
                sp.Children.Add(new Border { Child = g, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 5) });
            }
            return Scroller(sp);
        }

        // ================================================================ Settings
        UIElement SettingsPage()
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Header("Settings", null));
            var look = new StackPanel();
            look.Children.Add(Ui.Label("LOOK"));
            var combo = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var x in new[] { new[] { "follow", "Follow the Hallow family" }, new[] { "light", "Light" }, new[] { "dark", "Dark" } }) combo.Items.Add(new ComboBoxItem { Content = x[1], Tag = x[0] });
            combo.SelectedIndex = Look.Normalize(C.S.Look) == "light" ? 1 : Look.Normalize(C.S.Look) == "dark" ? 2 : 0;
            combo.SelectionChanged += (s, e) => { var it = combo.SelectedItem as ComboBoxItem; if (it == null) return; C.S.Look = (string)it.Tag; C.S.Save(); C.ApplyLook(true); };
            look.Children.Add(combo);
            look.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", C.S.UseHallowAccent, v => { C.S.UseHallowAccent = v; C.S.Save(); C.ApplyLook(true); }));
            sp.Children.Add(Ui.Card(look));
            var chk = new StackPanel();
            chk.Children.Add(Ui.Label("CHECKING"));
            chk.Children.Add(Ui.Switch("Include unknown versions (apps whose installed version the app installer can't read - their update may not be newer)", C.S.IncludeUnknown, v => { C.S.IncludeUnknown = v; C.S.Save(); C.Check(false, null); }));
            chk.Children.Add(Ui.Switch("Show Hallow apps' own updates (asks Hallow Setup)", C.S.ShowHallowApps, v => { C.S.ShowHallowApps = v; C.S.Save(); C.Check(false, null); }));
            chk.Children.Add(Ui.Switch("Show download sizes and release notes where the app installer can tell (one look at the app's details, and one size-only request to the download server - nothing is downloaded)", C.S.ShowDetails, v =>
            {
                C.S.ShowDetails = v; C.S.Save();
                if (C.Last != null) { C.ApplyDetails(C.Last.Items); if (v) C.Check(false, null); }
                Rebuild();
            }));
            chk.Children.Add(Ui.Small(C.Hallow != null && C.Hallow.Available ? "Hallow Setup found - it checks each Hallow app's release page." : "Hallow Setup wasn't found, so Hallow apps aren't checked here."));
            chk.Children.Add(Ui.Small("Updates run one at a time, silently, never during a full-screen game. Hallow Updates never asks for admin itself - the Windows app installer asks Windows when an installer needs it - and never accepts an agreement for you."));
            sp.Children.Add(Ui.Card(chk));
            var tray = new StackPanel();
            tray.Children.Add(Ui.Label("TRAY"));
            // v1.3: the user's Run key "HallowUpdates" = "<exe>" --tray - the same switch as Hallow Setup's (off until you turn it on)
            var sww = Ui.Switch("Start Hallow Updates in the tray with Windows (it checks once a day and never during a game - no window at sign-in)", C.StartsWithWindows, v => { C.SetStartWithWindows(v); Rebuild(); });
            sww.IsEnabled = C.RunKey != null; AutomationName(sww, "Start Hallow Updates in the tray with Windows");
            tray.Children.Add(sww);
            if (C.StartsWithWindows && StartWithWindows.OtherCopy(C.RunKey, C.StartupExe))
            {
                var oc = Ui.Small("Windows starts a copy of Hallow Updates from another folder. Turn this off and on again to start this copy instead."); oc.Margin = new Thickness(0, 0, 0, 6); tray.Children.Add(oc);
            }
            tray.Children.Add(Ui.Switch("Keep running in the tray when the window closes", C.S.TrayMode, v =>
            {
                C.S.TrayMode = v; C.S.Save();
                if (v && !C.TrayActive) { C.TrayActive = true; if (!C.SnapMode) C.TrayIcon = new Tray(C); }
                else if (!v && C.TrayActive) { C.TrayActive = false; if (C.TrayIcon != null) { C.TrayIcon.Dispose(); C.TrayIcon = null; } }
                Rebuild();
            }));
            tray.Children.Add(Ui.Switch("Check once a day in the tray (never during a game) and tell me quietly when updates are available", C.S.DailyCheck, v => { C.S.DailyCheck = v; C.S.Save(); }));
            var idleSw = Ui.Switch("Update while idle: when nobody has used the PC for " + Controller.IdleMinutes + " minutes, update the apps that updated fine here before - one at a time, never during a game - then tell me what happened", C.S.IdleUpdate, v => { C.S.IdleUpdate = v; C.S.Save(); Rebuild(); });
            idleSw.IsEnabled = C.S.TrayMode || C.TrayActive || C.S.IdleUpdate;
            tray.Children.Add(idleSw);
            tray.Children.Add(Ui.Small("Off by default. Start with Windows is one entry in your own startup list (no admin) - Hallow Setup shows the same switch, and uninstalling removes it. Update while idle needs tray mode; it stops as soon as you come back or a game starts, never accepts an agreement, and leaves out Hallow apps and apps the app installer keeps for explicit targeting."));
            sp.Children.Add(Ui.Card(tray));
            var ig = new StackPanel();
            ig.Children.Add(Ui.Label("IGNORED  ·  " + C.S.Ignored.Count));
            if (C.S.Ignored.Count == 0) ig.Children.Add(Ui.Small("Nothing ignored. Use the buttons on an update's row to skip one version, or ignore an app for good."));
            foreach (var r in C.S.Ignored.OrderBy(x => x.Name ?? x.Id, StringComparer.OrdinalIgnoreCase))
            {
                var dp = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var key = r.Id;
                var b = Ui.Ghost("Stop ignoring", null, () => C.Unignore(key)); b.Padding = new Thickness(10, 4, 10, 4); DockPanel.SetDock(b, Dock.Right); dp.Children.Add(b);
                var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                t.Children.Add(T(r.Name ?? r.Id, 13, "Text", FontWeights.SemiBold));
                t.Children.Add(Muted(r.Id + "  ·  " + (r.Version == null ? "every version" : "only version " + r.Version)));
                dp.Children.Add(t);
                ig.Children.Add(dp);
            }
            sp.Children.Add(Ui.Card(ig));
            var about = new StackPanel();
            about.Children.Add(Ui.Label("ABOUT"));
            about.Children.Add(Wrap("Hallow Updates " + Program.Version + " - every app update in one place, using Windows' own app installer. Your app list stays on this PC; other Hallow apps only see counts.", "Text"));
            var ub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var upd = C.HasUpdate ? Ui.Btn("Update now", null, () => C.InstallUpdate(this)) : Ui.Ghost("Check for updates", null, () => C.CheckForUpdate(true));
            upd.Margin = new Thickness(0, 0, 8, 0); ub.Children.Add(upd);
            ub.Children.Add(Ui.Ghost("Crash reports", Crash.Files().Count + " saved on this PC", () => C.OpenFolder(Crash.Dir)));
            about.Children.Add(ub);
            if (C.UpdateText != null) { var u = Ui.Small(C.UpdateText); u.Margin = new Thickness(0, 8, 0, 0); about.Children.Add(u); }
            // 1.2.1: the one place that names everything Hallow Updates is built on (everyday screens use Hallow's own words)
            var pw = Ui.Label("What powers Hallow Updates"); pw.Margin = new Thickness(0, 16, 0, 6); about.Children.Add(pw);
            about.Children.Add(Bullets(PoweredBy));
            var tech = Ui.Small((string.IsNullOrEmpty(C.WingetVersion) ? "" : "winget " + C.WingetVersion + ". ") +
                (C.Last != null && C.Last.FromJson ? "Its list is read as JSON (upgrade --output json)." : "Its list is read from its table" + (C.W.JsonSupport == true ? " (JSON wasn't readable this time)." : " - this winget has no JSON output for upgrade yet.")));
            tech.Margin = new Thickness(0, 8, 0, 0); about.Children.Add(tech);
            sp.Children.Add(Ui.Card(about));
            return Scroller(sp);
        }
        public static readonly string[] PoweredBy = {
            "App updates: winget, Windows' App Installer from Microsoft (it only lists updates until you press Update). Each installer comes from its publisher or the Microsoft Store.",
            "Hallow apps: Hallow Setup, which checks each Hallow app's GitHub release.",
            "Download sizes and release notes: winget show, plus one size-only request (HEAD) to the download server.",
            "App icons: each app's own icon from Windows' list of installed apps (read only); Microsoft Store apps show their package's own logo (Windows' list of app packages, read only).",
            "Start with Windows: one value in your own startup list (HKCU Run), only when you turn it on.",
            "Game check: Windows' full-screen state and game library folders (Steam, Xbox, Epic, Riot, EA, Ubisoft).",
            "Updates to Hallow Updates: GitHub releases, checked with SHA-256 before installing.",
            "Icons: Font Awesome Free (CC BY 4.0, licence in FontAwesome-LICENSE.txt)." };
        static UIElement Bullets(IEnumerable<string> lines)
        {
            var sp = new StackPanel();
            foreach (var l in lines)
            {
                var d = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var dot = Muted("•"); dot.Width = 14; dot.FontSize = 12; d.Children.Add(dot);
                d.Children.Add(Wrap(l, "Text"));
                sp.Children.Add(d);
            }
            return sp;
        }
    }
}
