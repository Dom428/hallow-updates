// Hallow Updates - tray mode (off by default; --tray or Settings > "Keep running in the tray"): an icon with Open / Check now / Quit,
// and one quiet notification when the daily check finds updates that weren't already announced.
using System;
using System.Reflection;
using WF = System.Windows.Forms;

namespace HallowUpdates
{
    public class Tray : IDisposable
    {
        readonly Controller c; WF.NotifyIcon icon;
        public Tray(Controller controller)
        {
            c = controller;
            icon = new WF.NotifyIcon { Text = "Hallow Updates", Visible = !Snap.On && !Paths.TestMode };
            try { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowUpdates.hallow.ico")) icon.Icon = new System.Drawing.Icon(s, 16, 16); } catch { }
            var m = new WF.ContextMenuStrip();
            m.Items.Add("Open Hallow Updates", null, (s, e) => c.Open("updates"));
            m.Items.Add("Check now", null, (s, e) => c.Check(false, () => { var t = c.DailyNotice(); if (t != null) Notify(t); }));
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add("Quit", null, (s, e) => { if (c.Busy) { Notify("Updates are running - quit when they're done (or cancel the rest first)."); return; } c.Quit(); });
            icon.ContextMenuStrip = m;
            icon.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) c.Open("updates"); };
            icon.BalloonTipClicked += (s, e) => c.Open("updates");
        }
        public string LastNotice;
        public void Notify(string text)
        {
            LastNotice = text;
            try { if (icon != null && icon.Visible) icon.ShowBalloonTip(4000, "Hallow Updates", text, WF.ToolTipIcon.None); } catch { }
        }
        public void Dispose() { try { if (icon != null) { icon.Visible = false; icon.Dispose(); icon = null; } } catch { } }
    }
}
