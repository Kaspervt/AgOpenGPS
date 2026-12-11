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

        private sealed class Staat { public int LaatsteY; }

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
                    // AutoScrollPosition reads negative and is set positive; the setter clamps to the content
                    int nu = -panel.AutoScrollPosition.Y;
                    panel.AutoScrollPosition = new Point(-panel.AutoScrollPosition.X, Math.Max(0, nu - dy));
                }
            }
            st.LaatsteY = gi.y;
            CloseGestureInfoHandle(m.LParam);
            m.Result = IntPtr.Zero;
            return true;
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
                base.WndProc(ref m);
            }
        }
    }
}
