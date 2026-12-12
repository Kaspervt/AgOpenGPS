using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Windows.Forms;
using AgLibrary.Johan;
using AgLibrary.Logging;
using AgOpenGPS.Properties;

namespace AgOpenGPS
{
    // Johan fork: the sun/moon button in the top bar opens this small drawer: theme (dark, light, on the
    // clock) and the screen brightness of the tablet. Brightness was hard to find in Windows (Kasper 12-12)
    // and the A1/A2 buttons of the tablet cannot be set without the Panasonic tool. Closes itself after
    // 8 s without a tap or when something else is tapped.
    public class FormHelderheid : Form
    {
        private readonly FormGPS mf;
        private readonly Timer tick = new Timer { Interval = 500 };
        private readonly List<JohanRoundButton> thema = new List<JohanRoundButton>();
        private Label lblWaarde;
        private Panel balk;
        private int stil, helder = -1;

        private static int S(int px) => JohanTheme.S(px);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public FormHelderheid(FormGPS formGPS) : this(formGPS, formGPS.JohanThemaKnopRechthoek()) { }

        public FormHelderheid(FormGPS formGPS, Rectangle onder)
        {
            mf = formGPS;
            Name = "FormHelderheid";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = JohanTheme.Bar;
            ForeColor = JohanTheme.Text;
            Font = JohanTheme.Font(12F);
            ShowInTaskbar = false;

            // right edge under the button that opened it, kept on the screen
            var scr = Screen.FromControl(mf).WorkingArea;
            int w = S(460), h = S(314);
            int x = Math.Max(scr.Left + S(8), Math.Min(onder.Right - w, scr.Right - w - S(8)));
            Bounds = new Rectangle(x, onder.Bottom + S(12), w, h);
            BuildLayout();
            helder = LeesHelderheid();
            ToonHelderheid();

            tick.Tick += (s, e) => { if (++stil >= 16) Close(); };
            Load += (s, e) => tick.Start();
            Deactivate += (s, e) => { if (!IsDisposed) BeginInvoke((Action)(() => { if (!IsDisposed) Close(); })); };
            FormClosed += (s, e) => { tick.Stop(); tick.Dispose(); };
        }

        private void BuildLayout()
        {
            int pad = S(16), gap = S(10), bh = S(64);
            Controls.Add(new Label { Text = "Thema", Font = JohanTheme.Font(12F, FontStyle.Bold), ForeColor = JohanTheme.Muted, AutoSize = false, Bounds = new Rectangle(pad, pad - S(4), S(200), S(26)), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent });
            string[] namen = { "Donker", "Licht", "Op de klok" };
            int bw = (Width - 2 * pad - 2 * gap) / 3, y = pad + S(24);
            for (int i = 0; i < namen.Length; i++)
            {
                int keuze = i;
                var b = Knop(namen[i], new Rectangle(pad + i * (bw + gap), y, bw, bh), 12F);
                b.Click += (s, e) => KiesThema(keuze);
                thema.Add(b);
                Controls.Add(b);
            }
            KleurThema();

            y += bh + S(18);
            lblWaarde = new Label { Font = JohanTheme.Font(12F, FontStyle.Bold), ForeColor = JohanTheme.Muted, AutoSize = false, Bounds = new Rectangle(pad, y - S(4), S(300), S(26)), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            Controls.Add(lblWaarde);
            y += S(24);
            var min = Knop("−", new Rectangle(pad, y, bh, bh), 20F);
            var plus = Knop("+", new Rectangle(Width - pad - bh, y, bh, bh), 20F);
            min.Click += (s, e) => ZetHelderheid(helder - 10);
            plus.Click += (s, e) => ZetHelderheid(helder + 10);
            Controls.Add(min);
            Controls.Add(plus);

            // the bar itself can be tapped too: left is dark, right is full
            balk = new Panel { Bounds = new Rectangle(pad + bh + gap, y + bh / 2 - S(14), Width - 2 * pad - 2 * bh - 2 * gap, S(28)), BackColor = JohanTheme.Panel, Cursor = Cursors.Hand };
            balk.Paint += (s, e) =>
            {
                int v = Math.Max(0, helder);
                using (var f = new SolidBrush(JohanTheme.Green))
                    e.Graphics.FillRectangle(f, 0, 0, balk.Width * v / 100, balk.Height);
            };
            // the power button of the tablet did not switch the screen off (12-12); a tap on the screen wakes it
            y += bh + S(14);
            var uit = Knop("Scherm uit", new Rectangle(pad, y, Width - 2 * pad, bh), 12F);
            uit.Click += (s, e) => { Close(); SendMessage(mf.Handle, 0x0112, (IntPtr)0xF170, (IntPtr)2); };
            Controls.Add(uit);

            balk.MouseDown += (s, e) => ZetHelderheid((int)Math.Round(e.X * 100.0 / Math.Max(1, balk.Width) / 10.0) * 10);
            Controls.Add(balk);
        }

        private JohanRoundButton Knop(string tekst, Rectangle r, float pt)
        {
            var b = new JohanRoundButton
            {
                Bounds = r,
                Text = tekst,
                BackColor = JohanTheme.Panel,
                ForeColor = JohanTheme.Text,
                FlatStyle = FlatStyle.Flat,
                Font = JohanTheme.Font(pt, FontStyle.Bold)
            };
            b.FlatAppearance.BorderSize = 0;
            b.MouseDown += (s, e) => stil = 0;
            return b;
        }

        private static int HuidigThema() => Settings.Default.setDisplay_johanThemaKlok ? 2 : Settings.Default.setDisplay_isJohanLight ? 1 : 0;

        private void KleurThema()
        {
            int nu = HuidigThema();
            for (int i = 0; i < thema.Count; i++)
            {
                thema[i].BackColor = i == nu ? JohanTheme.Green : JohanTheme.Panel;
                thema[i].ForeColor = i == nu ? Color.White : JohanTheme.Text;
            }
        }

        // the same rule as Instellingen > Scherm en geluid: on the clock is light from 7 to 19 h
        private void KiesThema(int i)
        {
            stil = 0;
            Settings.Default.setDisplay_johanThemaKlok = i == 2;
            bool licht = i == 2 ? (DateTime.Now.Hour >= 7 && DateTime.Now.Hour < 19) : i == 1;
            Settings.Default.Save();
            if (licht == Settings.Default.setDisplay_isJohanLight) { KleurThema(); return; }
            // the drawer is in the old colours after the switch: open it again in the new ones
            var waar = mf.JohanThemaKnopRechthoek();
            Close();
            mf.JohanThemeLive(licht);
            mf.BeginInvoke((Action)(() => mf.JohanHelderheidOpen(waar)));
        }

        private void ToonHelderheid()
        {
            lblWaarde.Text = helder < 0 ? "Helderheid (niet te regelen)" : "Helderheid  " + helder + " %";
            balk.Invalidate();
        }

        private void ZetHelderheid(int waarde)
        {
            stil = 0;
            if (helder < 0) return;
            waarde = Math.Max(10, Math.Min(100, waarde));   // never fully dark: the screen must stay readable
            try
            {
                using (var mc = new ManagementClass("root\\wmi", "WmiMonitorBrightnessMethods", null))
                    foreach (ManagementObject m in mc.GetInstances())
                        using (m) m.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)waarde });
                helder = waarde;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Helderheid: " + ex.Message);
                helder = LeesHelderheid();
            }
            ToonHelderheid();
        }

        private static int LeesHelderheid()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("root\\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (ManagementObject m in s.Get())
                        using (m) return Convert.ToInt32(m["CurrentBrightness"]);
            }
            catch (Exception ex) { Log.EventWriter("Helderheid lezen: " + ex.Message); }
            return -1;   // an external monitor or a laptop without a panel driver
        }
    }
}
