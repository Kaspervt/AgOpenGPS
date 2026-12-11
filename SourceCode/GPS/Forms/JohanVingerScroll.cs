using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // Johan fork: scroll a list with the finger. Windows turns a finger drag into a pan gesture
    // (WM_GESTURE, the same message the map uses in JohanGestureWindow). A plain WinForms panel
    // ignores it, so on the tablet the settings page did not move under the finger. Koppel(panel)
    // lets a pan over the panel, or over anything inside it, scroll that panel with the finger,
    // including the coasting Windows adds after the finger lifts. Taps stay ordinary clicks.
    //
    // The gesture goes to the window under the finger (a button, a row) and climbs to its parents
    // when nobody handles it. Both routes are covered: a message filter sees it when it is posted,
    // and a hook on the panel itself sees it when it climbs.
    internal static class JohanVingerScroll
    {
        private const int WM_GESTURE = 0x0119;
        private const uint GID_PAN = 4;
        private const uint GF_BEGIN = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        private struct GESTUREINFO
        {
            public uint cbSize;
            public uint dwFlags;
            public uint dwID;
            public IntPtr hwndTarget;
            public short x;
            public short y;
            public uint dwInstanceID;
            public uint dwSequenceID;
            public ulong ullArguments;
            public uint cbExtraArgs;
        }

        [DllImport("user32.dll")] private static extern bool GetGestureInfo(IntPtr hGestureInfo, ref GESTUREINFO pGestureInfo);
        [DllImport("user32.dll")] private static extern bool CloseGestureInfoHandle(IntPtr hGestureInfo);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        private static bool fijneKlok;

        // the standard scrollbar is white on the dark pages (Percelen delen, tablet 11-12); the
        // dark Explorer theme gives a dark bar on Windows 10 1809 and later, elsewhere nothing changes
        private static void DonkereBalk(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        // While a finger scrolls, the Windows timer ticks every 1 ms instead of every 15.6 ms. With the
        // coarse tick a scroll step came 16 or 31 ms apart against a 59 Hz screen: some frames moved twice,
        // some not at all, which read as jerky (Kasper on the tablet, 11-12).
        private static void FijneKlok(bool aan)
        {
            if (aan == fijneKlok) return;
            fijneKlok = aan;
            try { if (aan) timeBeginPeriod(1); else timeEndPeriod(1); } catch { }
        }

        // Wacht: finger movement not yet applied; Gepland: an apply is already queued
        private sealed class Staat { public int LaatsteY, Wacht; public bool Gepland, Vinger; public Timer Klok; public int Stappen; public double Ms, MaxMs; }
        private const uint GF_END = 0x4;
        private static readonly System.Diagnostics.Stopwatch meet = System.Diagnostics.Stopwatch.StartNew();

        private static readonly Dictionary<ScrollableControl, Staat> panelen = new Dictionary<ScrollableControl, Staat>();
        private static Filter filter;

        // Let this panel scroll with the finger. Safe to call before the panel has a window.
        public static void Koppel(ScrollableControl panel)
        {
            if (panel == null || panelen.ContainsKey(panel)) return;
            panelen[panel] = new Staat();
            if (filter == null)
            {
                filter = new Filter();
                Application.AddMessageFilter(filter);
            }
            var haak = new Haak();
            if (panel.IsHandleCreated) { haak.AssignHandle(panel.Handle); DonkereBalk(panel); }
            panel.HandleCreated += (s, e) => { if (haak.Handle == IntPtr.Zero) haak.AssignHandle(panel.Handle); DonkereBalk(panel); };
            panel.Disposed += (s, e) => panelen.Remove(panel);
            Glad(panel);
        }

        // Double buffering on a panel and the panels inside it, so moving the page does not flicker
        public static void Glad(Control c)
        {
            if (c == null) return;
            if (c is Panel)
            {
                try
                {
                    typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(c, true, null);
                }
                catch { }
            }
            foreach (Control kind in c.Controls) Glad(kind);
        }

        // true when the message was a pan over a coupled panel and has been used
        private static bool Verwerk(ref Message m)
        {
            if (m.Msg != WM_GESTURE) return false;

            ScrollableControl panel = null;
            for (Control c = Control.FromChildHandle(m.HWnd); c != null; c = c.Parent)
            {
                if (c is ScrollableControl sc && panelen.ContainsKey(sc)) { panel = sc; break; }
            }
            if (panel == null || !panel.Visible) return false;

            var gi = new GESTUREINFO { cbSize = (uint)Marshal.SizeOf(typeof(GESTUREINFO)) };
            if (!GetGestureInfo(m.LParam, ref gi) || gi.dwID != GID_PAN) return false;

            var st = panelen[panel];
            if ((gi.dwFlags & GF_BEGIN) != 0) st.Vinger = true;
            if ((gi.dwFlags & GF_BEGIN) == 0)
            {
                int dy = gi.y - st.LaatsteY;
                if (dy != 0)
                {
                    // Gestures arrive faster than a slow tablet (i5 clocked down on battery) can redraw
                    // the page. Collect the movement and scroll once when the queue is empty, so every
                    // redraw shows the latest finger position instead of lagging behind a backlog.
                    // A timer message comes after all waiting input, so the backlog is drained first.
                    Plan(panel, st, dy);
                }
            }
            st.LaatsteY = gi.y;
            if ((gi.dwFlags & GF_END) != 0) { Meld(panel, st); st.Vinger = false; if (!st.Gepland) FijneKlok(false); }
            CloseGestureInfoHandle(m.LParam);
            m.Result = IntPtr.Zero;
            return true;
        }

        private static void Plan(ScrollableControl panel, Staat st, int dy)
        {
            st.Wacht += dy;
            if (st.Gepland) return;
            st.Gepland = true;
            if (st.Klok == null)
            {
                // timer messages come after all waiting input, so the backlog of gestures is drained first
                st.Klok = new Timer { Interval = 1 };
                st.Klok.Tick += (s, e) => { st.Klok.Stop(); Pas(panel, st); if (!st.Gepland && !st.Vinger) FijneKlok(false); };
                panel.Disposed += (s, e) => st.Klok.Dispose();
            }
            FijneKlok(true);
            st.Klok.Start();
        }

        private const int WM_MOUSEWHEEL = 0x020A;

        private static void Pas(ScrollableControl panel, Staat st)
        {
            st.Gepland = false;
            int dy = st.Wacht;
            st.Wacht = 0;
            if (dy == 0 || panel.IsDisposed || !panel.IsHandleCreated) return;
            long t0 = meet.ElapsedTicks;
            // Windows shifts the drawn page and only the strip that comes into view is painted: cheap
            // (about 1.5 ms on the tablet). Redrawing the whole page each step cost 70 to 100 ms there
            // (c572ec4b), so that is not done. The coloured edges seen after scrolling came from the
            // button corners, see JohanRoundButton.HoekKleur.
            // AutoScrollPosition reads negative and is set positive; the setter clamps to the content
            int nu = -panel.AutoScrollPosition.Y;
            panel.AutoScrollPosition = new Point(-panel.AutoScrollPosition.X, Math.Max(0, nu - dy));
            panel.Update();
            double ms = (meet.ElapsedTicks - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            st.Stappen++;
            st.Ms += ms;
            if (ms > st.MaxMs) st.MaxMs = ms;
            // wait for the screen to show this step, so there is exactly one step per frame
            // (movement that comes in meanwhile is added to the next step)
            try { DwmFlush(); } catch { }
        }

        // one log line per finger stroke: how long a scroll step took to draw (measured on the tablet)
        private static void Meld(Control panel, Staat st)
        {
            if (st.Stappen == 0) return;
            AgLibrary.Logging.Log.EventWriter(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Johan vegen {0}: {1} stappen, gem {2:0.0} ms, max {3:0.0} ms",
                panel.FindForm()?.Name ?? panel.Name, st.Stappen, st.Ms / st.Stappen, st.MaxMs));
            st.Stappen = 0; st.Ms = st.MaxMs = 0;
        }

        private sealed class Filter : IMessageFilter
        {
            public bool PreFilterMessage(ref Message m) => m.Msg == WM_GESTURE && Verwerk(ref m);
        }

        private sealed class Haak : NativeWindow
        {
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_GESTURE && Verwerk(ref m)) return;
                // the mouse wheel (a mouse on the tablet, or the laptop) takes the same clean route
                if (m.Msg == WM_MOUSEWHEEL)
                {
                    var panel = Control.FromHandle(Handle) as ScrollableControl;
                    if (panel != null && panelen.TryGetValue(panel, out Staat st))
                    {
                        int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
                        Plan(panel, st, delta * AgLibrary.Johan.JohanTheme.S(100) / 120);
                        m.Result = IntPtr.Zero;
                        return;
                    }
                }
                base.WndProc(ref m);
            }
        }
    }
}
