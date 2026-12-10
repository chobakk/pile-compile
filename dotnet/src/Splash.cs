// A small "opening…" window shown the moment the exe starts (before the DB upgrade, backups, update check and data pack),
// on its own thread so it keeps painting while the startup work runs. Closed when any other window appears.
// Users who saw nothing for a few seconds opened the app again; two copies starting together broke the backup (1.9.6).
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace PileCompile
{
    public static class Splash
    {
        static readonly object gate = new object();
        static Form form;
        static readonly ManualResetEvent shown = new ManualResetEvent(false);
        static bool closed;
        public static DateTime? ShownAt;

        /// <summary>Starts the window on its own thread and waits (max 2 s) until it is on screen, so the startup work that
        /// follows on this thread cannot hold it back.</summary>
        public static void Show()
        {
            var t = new Thread(() =>
            {
                var f = new Form { Text = "Pile Compile", ClientSize = new Size(420, 120), FormBorderStyle = FormBorderStyle.FixedSingle, StartPosition = FormStartPosition.CenterScreen,
                                   RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, ControlBox = false, ShowInTaskbar = true, TopMost = true,
                                   BackColor = Color.White, Font = new Font("Segoe UI", 10) };
                try { using (var ico = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) f.Icon = new Icon(ico); } catch { }
                f.Controls.Add(new Label { Text = "PILE COMPILE", Bounds = new Rectangle(16, 12, 388, 30), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 14, FontStyle.Bold) });
                f.Controls.Add(new Label { Text = "برنامه در حال باز شدن است… لطفاً صبر کنید و دوباره کلیک نکنید", Bounds = new Rectangle(16, 46, 388, 26), TextAlign = ContentAlignment.MiddleCenter });
                f.Controls.Add(new ProgressBar { Bounds = new Rectangle(16, 82, 388, 20), Style = ProgressBarStyle.Marquee });
                f.HandleCreated += (o, e) => { lock (gate) { if (closed) f.BeginInvoke((Action)f.Close); else form = f; } };
                f.Shown += (o, e) => { f.Refresh(); ShownAt = DateTime.Now; shown.Set(); };
                Application.Run(f);
            }) { IsBackground = true };  // never keeps the process alive
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            shown.WaitOne(2000);
        }

        /// <summary>Safe from any thread, any number of times, also before the window exists.</summary>
        public static void Close()
        {
            lock (gate)
            {
                closed = true;
                if (form == null) return;
                var f = form; form = null;
                try { f.BeginInvoke((Action)f.Close); } catch { }
            }
        }
    }
}
