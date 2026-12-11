using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AgLibrary.Johan
{
    // Johan fork: a stand-alone HScrollBar/VScrollBar always draws in the light Windows style; neither
    // BackColor nor the DarkMode_Explorer theme reaches it (stuurwizard gains, tablet v17). This control lies
    // exactly over the scroll bar and draws it in the theme: arrow fields at both ends, a track and a thumb.
    // It drives the original bar, so all code keeps reading and setting the scroll bar itself: a change goes
    // through OnScroll (the Scroll event) and then Value (the ValueChanged event), as Windows does.
    internal sealed class JohanSchuifbalk : Control
    {
        private readonly ScrollBar bar;
        private readonly bool horizontaal;
        private readonly Timer herhaal = new Timer();
        private int stap;              // +1/-1 small, +2/-2 large, 0 = dragging or nothing
        private bool slepen;
        private int sleepVan, sleepWaarde;

        public static void Over(ScrollBar sb)
        {
            // a layout panel would give the overlay a cell of its own
            if (sb == null || sb.Parent == null || sb.Parent is TableLayoutPanel || sb.Parent is FlowLayoutPanel) return;
            foreach (Control c in sb.Parent.Controls)
                if (c is JohanSchuifbalk j && j.bar == sb) return;
            var o = new JohanSchuifbalk(sb);
            sb.Parent.Controls.Add(o);
            o.Volg();
            o.Boven();
        }

        // directly above the scroll bar, not above everything that lay over it before
        private void Boven()
        {
            if (Parent == null || bar.Parent != Parent) return;
            Parent.Controls.SetChildIndex(this, Parent.Controls.GetChildIndex(bar));
        }

        private JohanSchuifbalk(ScrollBar sb)
        {
            bar = sb;
            horizontaal = sb is HScrollBar;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Name = sb.Name + "Johan";
            sb.ValueChanged += (s, e) => Invalidate();
            sb.EnabledChanged += (s, e) => { Enabled = bar.Enabled; Invalidate(); };
            sb.VisibleChanged += (s, e) => Volg();
            sb.LocationChanged += (s, e) => Volg();
            sb.SizeChanged += (s, e) => Volg();
            sb.ParentChanged += (s, e) => { if (bar.Parent != null && Parent != bar.Parent) { Parent?.Controls.Remove(this); bar.Parent.Controls.Add(this); Volg(); Boven(); } };
            sb.Disposed += (s, e) => { herhaal.Dispose(); Dispose(); };
            herhaal.Tick += (s, e) => { herhaal.Interval = 60; Stap(); };
        }

        private void Volg()
        {
            Bounds = bar.Bounds;
            Visible = bar.Visible;
            Enabled = bar.Enabled;
            Invalidate();
        }

        private int Lengte => horizontaal ? Width : Height;
        private int Dikte => horizontaal ? Height : Width;
        private int Pijl => Math.Min(Dikte, Lengte / 3);
        private int Hoogste => Math.Max(bar.Minimum, bar.Maximum - bar.LargeChange + 1);

        // the thumb: position and size along the bar, between the two arrow fields
        private void Duim(out int begin, out int lengte)
        {
            int baan = Math.Max(1, Lengte - 2 * Pijl);
            int bereik = Math.Max(1, bar.Maximum - bar.Minimum + 1);
            lengte = Math.Max(Math.Min(baan, Dikte), (int)((long)baan * Math.Max(1, bar.LargeChange) / bereik));
            lengte = Math.Min(lengte, baan);
            int span = Hoogste - bar.Minimum;
            begin = Pijl + (span <= 0 ? 0 : (int)((long)(baan - lengte) * (bar.Value - bar.Minimum) / span));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(JohanTheme.Bg);
            int p = Pijl, d = Dikte;
            Color kleur = Enabled ? JohanTheme.Text : JohanTheme.Muted;
            // track
            using (var b = new SolidBrush(JohanTheme.Panel))
                g.FillRectangle(b, horizontaal ? new Rectangle(p, 0, Lengte - 2 * p, d) : new Rectangle(0, p, d, Lengte - 2 * p));
            // arrow fields
            using (var b = new SolidBrush(JohanTheme.PanelLight))
            {
                g.FillRectangle(b, horizontaal ? new Rectangle(0, 0, p - 1, d) : new Rectangle(0, 0, d, p - 1));
                g.FillRectangle(b, horizontaal ? new Rectangle(Lengte - p + 1, 0, p - 1, d) : new Rectangle(0, Lengte - p + 1, d, p - 1));
            }
            using (var pen = new Pen(kleur, Math.Max(2f, d / 12f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float h = d / 5f, m = d / 2f;
                if (horizontaal)
                {
                    float a = p / 2f, z = Lengte - p / 2f;
                    g.DrawLines(pen, new[] { new PointF(a + h / 2, m - h), new PointF(a - h / 2, m), new PointF(a + h / 2, m + h) });
                    g.DrawLines(pen, new[] { new PointF(z - h / 2, m - h), new PointF(z + h / 2, m), new PointF(z - h / 2, m + h) });
                }
                else
                {
                    float a = p / 2f, z = Lengte - p / 2f;
                    g.DrawLines(pen, new[] { new PointF(m - h, a + h / 2), new PointF(m, a - h / 2), new PointF(m + h, a + h / 2) });
                    g.DrawLines(pen, new[] { new PointF(m - h, z - h / 2), new PointF(m, z + h / 2), new PointF(m + h, z - h / 2) });
                }
            }
            // thumb
            Duim(out int begin, out int lengte);
            int rand = Math.Max(2, d / 6);
            var r = horizontaal ? new Rectangle(begin + 1, rand, lengte - 2, d - 2 * rand) : new Rectangle(rand, begin + 1, d - 2 * rand, lengte - 2);
            if (r.Width > 0 && r.Height > 0)
                using (var b = new SolidBrush(Enabled ? Color.FromArgb(96, 165, 250) : JohanTheme.PanelLight))
                using (var pad = Rond(r, Math.Min(r.Width, r.Height) / 2))
                    g.FillPath(b, pad);
        }

        private static GraphicsPath Rond(Rectangle r, int straal)
        {
            var pad = new GraphicsPath();
            int dd = Math.Max(1, straal * 2);
            pad.AddArc(r.X, r.Y, dd, dd, 180, 90);
            pad.AddArc(r.Right - dd, r.Y, dd, dd, 270, 90);
            pad.AddArc(r.Right - dd, r.Bottom - dd, dd, dd, 0, 90);
            pad.AddArc(r.X, r.Bottom - dd, dd, dd, 90, 90);
            pad.CloseFigure();
            return pad;
        }

        private int Pos(MouseEventArgs e) => horizontaal ? e.X : e.Y;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            // the original bar may have its own MouseDown (FormSteer, FormSteerWiz)
            Raise(bar, "OnMouseDown", e);
            int x = Pos(e);
            Duim(out int begin, out int lengte);
            if (x < Pijl) stap = -1;
            else if (x >= Lengte - Pijl) stap = 1;
            else if (x < begin) stap = -2;
            else if (x >= begin + lengte) stap = 2;
            else { stap = 0; slepen = true; sleepVan = x; sleepWaarde = bar.Value; Capture = true; return; }
            Stap();
            herhaal.Interval = 400;
            herhaal.Start();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!slepen) return;
            Duim(out _, out int lengte);
            int baan = Math.Max(1, Lengte - 2 * Pijl - lengte);
            int span = Hoogste - bar.Minimum;
            int nieuw = sleepWaarde + (int)Math.Round((double)(Pos(e) - sleepVan) * span / baan);
            Zet(nieuw, ScrollEventType.ThumbTrack);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            herhaal.Stop();
            bool was = slepen || stap != 0;
            slepen = false; stap = 0; Capture = false;
            if (was) Zet(bar.Value, ScrollEventType.EndScroll);
            Raise(bar, "OnMouseUp", e);
        }

        private void Stap()
        {
            switch (stap)
            {
                case -1: Zet(bar.Value - bar.SmallChange, ScrollEventType.SmallDecrement); break;
                case 1: Zet(bar.Value + bar.SmallChange, ScrollEventType.SmallIncrement); break;
                case -2: Zet(bar.Value - bar.LargeChange, ScrollEventType.LargeDecrement); break;
                case 2: Zet(bar.Value + bar.LargeChange, ScrollEventType.LargeIncrement); break;
            }
        }

        private void Zet(int waarde, ScrollEventType soort)
        {
            waarde = Math.Max(bar.Minimum, Math.Min(Hoogste, waarde));
            var args = new ScrollEventArgs(soort, bar.Value, waarde, horizontaal ? ScrollOrientation.HorizontalScroll : ScrollOrientation.VerticalScroll);
            Raise(bar, "OnScroll", args);
            int uit = Math.Max(bar.Minimum, Math.Min(Hoogste, args.NewValue));
            if (bar.Value != uit) bar.Value = uit;
            Invalidate();
        }

        private static void Raise(Control c, string methode, EventArgs e)
        {
            try
            {
                var m = typeof(ScrollBar).GetMethod(methode, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { e.GetType() }, null)
                    ?? typeof(Control).GetMethod(methode, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { e.GetType() }, null);
                m?.Invoke(c, new object[] { e });
            }
            catch { }
        }
    }
}
