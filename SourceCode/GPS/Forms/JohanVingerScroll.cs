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

        // Wacht: finger movement not yet applied; Gepland: an apply is already queued
        private sealed class Staat { public int LaatsteY, Wacht; public bool Gepland; public Timer Klok; public int Stappen; public double Ms, MaxMs; }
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
            if (panel.IsHandleCreated) haak.AssignHandle(panel.Handle);
            panel.HandleCreated += (s, e) => { if (haak.Handle == IntPtr.Zero) haak.AssignHandle(panel.Handle); };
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
            if ((gi.dwFlags & GF_END) != 0) Meld(panel, st);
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
                st.Klok = new Timer { Interval = 15 };
                st.Klok.Tick += (s, e) => { st.Klok.Stop(); Pas(panel, st); };
                panel.Disposed += (s, e) => st.Klok.Dispose();
            }
            st.Klok.Start();
        }

        private const int WM_SETREDRAW = 0x000B, WM_MOUSEWHEEL = 0x020A;
        private const uint RDW_INVALIDATE = 0x1, RDW_ERASE = 0x4, RDW_ALLCHILDREN = 0x80, RDW_UPDATENOW = 0x100, RDW_FRAME = 0x400;
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr rgn, uint flags);

        private static void Pas(ScrollableControl panel, Staat st)
        {
            st.Gepland = false;
            int dy = st.Wacht;
            st.Wacht = 0;
            if (dy == 0 || panel.IsDisposed || !panel.IsHandleCreated) return;
            long t0 = meet.ElapsedTicks;
            // Move with drawing off and draw the page once afterwards. Otherwise Windows shifts the
            // old pixels and every row and button repaints on its own: the page moved in pieces and
            // left coloured edges of buttons behind (seen on the tablet, 11-12).
            SendMessage(panel.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            try
            {
                // AutoScrollPosition reads negative and is set positive; the setter clamps to the content
                int nu = -panel.AutoScrollPosition.Y;
                panel.AutoScrollPosition = new Point(-panel.AutoScrollPosition.X, Math.Max(0, nu - dy));
            }
            finally
            {
                SendMessage(panel.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            }
            RedrawWindow(panel.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW);
            double ms = (meet.ElapsedTicks - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            st.Stappen++;
            st.Ms += ms;
            if (ms > st.MaxMs) st.MaxMs = ms;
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
