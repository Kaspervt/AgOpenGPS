using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using AgLibrary.Logging;

namespace AgLibrary.Johan
{
    // Johan fork: one colour theme over every window AgOpenGPS or AgIO opens.
    // Nothing in the upstream forms is rewritten: a sweeper runs whenever a
    // window appears (modal or not) and recolours it. Neutral colours (greys,
    // whites, the lavender frame) become the dark canvas palette; signal
    // colours (green on, red off, yellow warning) are left alone.
    public static class JohanTheme
    {
        // palette from the canvas; Init() switches to the light set
        public static Color Bg = Color.FromArgb(15, 23, 42);
        public static Color Bar = Color.FromArgb(17, 28, 51);
        public static Color Panel = Color.FromArgb(30, 41, 59);
        public static Color PanelLight = Color.FromArgb(51, 65, 85);
        public static Color Text = Color.FromArgb(248, 250, 252);
        public static Color Muted = Color.FromArgb(148, 163, 184);
        public static bool IsLight { get; private set; }

        // Screen scale: the fork's own screens are designed in 96-dpi pixels; on a display set to
        // 125 or 150 % every size goes through S() so buttons keep their finger size and the
        // map (a DPI-aware process) is drawn pixel sharp instead of stretched by Windows.
        public static float Schaal { get; private set; } = 1f;
        public static int S(int px) => (int)Math.Round(px * Schaal);

        // Called once at start, before any form is built; a switch at runtime restarts the program
        public static void Init(bool light)
        {
            IsLight = light;
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Schaal = g.DpiX / 96f; } catch { Schaal = 1f; }
            if (Schaal < 1f) Schaal = 1f;
            if (light)
            {
                Bg = Color.FromArgb(241, 245, 249);
                Bar = Color.White;
                Panel = Color.FromArgb(226, 232, 240);
                PanelLight = Color.FromArgb(203, 213, 225);
                Text = Color.FromArgb(15, 23, 42);
                Muted = Color.FromArgb(71, 85, 105);
            }
            else
            {
                Bg = Color.FromArgb(15, 23, 42);
                Bar = Color.FromArgb(17, 28, 51);
                Panel = Color.FromArgb(30, 41, 59);
                PanelLight = Color.FromArgb(51, 65, 85);
                Text = Color.FromArgb(248, 250, 252);
                Muted = Color.FromArgb(148, 163, 184);
            }
        }

        // Switch while running: new palette, every open window recoloured and its pictures re-resolved.
        // The host rebuilds its own screens afterwards (they are skipped here, as always).
        public static void SwitchLive(bool light)
        {
            Init(light);
            WriteLightToRegistry(light);
            var open = new List<Form>();
            try { foreach (Form f in Application.OpenForms) open.Add(f); } catch { }
            lock (tabIcons) { foreach (var b in tabIcons.Values) b.Dispose(); tabIcons.Clear(); }
            JohanSkinCore.ReskinAll(open);
            foreach (Form f in open)
            {
                if (f.IsDisposed || IsOwn(f)) continue;
                try { Apply(f); if (f.FormBorderStyle != FormBorderStyle.None) DarkTitleBar(f); f.Invalidate(true); }
                catch (Exception ex) { Log.EventWriter("Johan theme switch: " + f.Name + ": " + ex.Message); }
            }
            Log.EventWriter("Johan theme switched live, light = " + light);
        }
        public static readonly Color Green = Color.FromArgb(22, 163, 74);
        public static readonly Color Red = Color.FromArgb(220, 38, 38);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Blue = Color.FromArgb(29, 78, 216);
        public static readonly Color Grey = Color.FromArgb(71, 85, 105);
        public static readonly Color FieldGround = Color.FromArgb(63, 74, 58);

        public static Font Font(float size, FontStyle style = FontStyle.Regular)
            => new Font("Segoe UI", size, style, GraphicsUnit.Point);

        public static bool IsInstalled { get; private set; }

        private static readonly HashSet<Form> themed = new HashSet<Form>();
        private static readonly HashSet<Control> watched = new HashSet<Control>();
        private static Timer sweeper;

        // Forms built for this fork already draw in the theme; the host program says which
        public static Func<Form, bool> IsOwnForm = f => false;
        private static bool IsOwn(Form f) => IsOwnForm != null && IsOwnForm(f);

        // Light or dark is chosen in AgOpenGPS and shared with AgIO through the registry key both already use
        private const string RegPath = @"SOFTWARE\AgOpenGPS", RegLight = "JohanLight";

        public static bool ReadLightFromRegistry()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegPath))
                    return key != null && string.Equals(key.GetValue(RegLight) as string, "1");
            }
            catch { return false; }
        }

        public static void WriteLightToRegistry(bool light)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RegPath))
                    key.SetValue(RegLight, light ? "1" : "0");
            }
            catch { }
        }

        // Windows 10/11: dark title bar and frame for the dialogs that keep a border
        [System.Runtime.InteropServices.DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private static void DarkTitleBar(Form f)
        {
            try
            {
                if (!f.IsHandleCreated) return;
                int on = 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                int caption = ColorTranslator.ToWin32(Bar);     // DWMWA_CAPTION_COLOR, Windows 11
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Text);       // DWMWA_TEXT_COLOR
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);
            }
            catch { }
        }

        public static void Install()
        {
            if (IsInstalled) return;
            IsInstalled = true;

            // A window gets its colours in the CBT hook, before Windows paints it the first time,
            // so there is no flash of the original grey. The sweeper is the safety net.
            try
            {
                hookRef = CbtProc;
                hook = SetWindowsHookEx(WH_CBT, hookRef, IntPtr.Zero, GetCurrentThreadId());
            }
            catch (Exception ex) { Log.EventWriter("Johan theme: CBT hook failed: " + ex.Message); }

            // No Application.Idle handler: that fires after every message (GPS data arrives
            // ten times a second), the CBT hook already catches new windows. The timer is the net.
            Application.EnterThreadModal += (s, e) => Sweep();
            sweeper = new Timer { Interval = 500 };
            sweeper.Tick += (s, e) => Sweep();
            sweeper.Start();
            Log.EventWriter("Johan theme installed" + (hook == IntPtr.Zero ? " (no hook)" : ""));
        }

        private static void Sweep()
        {
            // nothing new: no list, no work
            try { if (Application.OpenForms.Count == themed.Count) return; }
            catch { return; }
            var open = new List<Form>();
            try { foreach (Form f in Application.OpenForms) open.Add(f); }
            catch { return; }
            foreach (Form f in open) ThemeForm(f);
        }

        private static void ThemeForm(Form f)
        {
            if (f == null || f.IsDisposed || themed.Contains(f)) return;
            themed.Add(f);
            // FormTimedMessage disposes before it closes, so FormClosed never fires there
            f.FormClosed += (s, e) => themed.Remove((Form)s);
            f.Disposed += (s, e) => themed.Remove((Form)s);
            if (IsOwn(f)) return;
            try { Apply(f); }
            catch (Exception ex) { Log.EventWriter("Johan theme: " + f.Name + ": " + ex.Message); }
        }

        #region CBT hook

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        private const int WH_CBT = 5, HCBT_ACTIVATE = 5, HCBT_CREATEWND = 3;
        private static HookProc hookRef;
        private static IntPtr hook;

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void DonkerThema(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        private static void KaalThema(Control c)
        {
            try
            {
                SetWindowTheme(c.Handle, "", "");
                // PBM_SETBKCOLOR / PBM_SETBARCOLOR take a COLORREF (0x00BBGGRR)
                SendMessage(c.Handle, 0x2001, IntPtr.Zero, (IntPtr)ColorTranslator.ToWin32(c.BackColor));
                SendMessage(c.Handle, 0x0409, IntPtr.Zero, (IntPtr)ColorTranslator.ToWin32(c.ForeColor));
            }
            catch { }
        }

        private static IntPtr CbtProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode == HCBT_ACTIVATE)
            {
                try { ThemeForm(Control.FromHandle(wParam) as Form); } catch { }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        #endregion

        // Greys, whites, near-blacks and the pale AgOpenGPS frame colours
        public static bool IsNeutral(Color c)
        {
            if (c.A == 0) return false;
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            return max - min <= 48;
        }

        // ---- colour translation for the original AgOpenGPS windows (tablet 11-12) ------------------
        // Upstream marks "on" with pale LightGreen/PaleGreen/MediumAquamarine, the open menu with
        // light-blue caption colours and sets these again at runtime (Configuration menu, toggles).
        // A pale colour on the dark theme gives white text on mint and light-blue blocks. Every
        // pale colour becomes the theme colour of the same family, also when code sets it later.

        private static double Lum(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

        // family of a coloured value: g green, r red/pink, b blue/cyan/teal, a amber/yellow/orange, n neutral
        private static char Familie(Color c)
        {
            if (IsNeutral(c)) return 'n';
            float h = c.GetHue();
            if (h < 20 || h >= 330) return 'r';
            if (h < 65) return 'a';
            if (h < 165) return 'g';
            return 'b';
        }

        // background: pale or loud colours become the calm theme colour; dark ones stay
        public static Color Achter(Color c, bool knop)
        {
            if (c.A == 0) return c;
            if (IsNeutral(c)) return Lum(c) > 0.35 ? (knop ? Panel : Bg) : c;
            // only pale colours: loud ones (LimeGreen, Tomato, Yellow) are compared in code as a state
            // (AgIO FormUDP, FormSteerWiz, the sim panel) and must stay exactly what was set
            // the exact colours the code compares as a state stay; dark ones stay too
            int argb = c.ToArgb();
            if (argb == Color.Yellow.ToArgb() || argb == Color.LimeGreen.ToArgb() || argb == Color.Tomato.ToArgb() || argb == Color.Green.ToArgb() || Lum(c) < 0.4) return c;
            // calm deep tint of the family with a light border (set in Vertaal): icons stay readable on it
            return Diep(Familie(c));
        }

        public static Color Diep(char f)
        {
            switch (f)
            {
                case 'g': return Color.FromArgb(22, 92, 52);
                case 'r': return Color.FromArgb(120, 34, 34);
                case 'a': return Color.FromArgb(110, 78, 18);
                default: return Color.FromArgb(30, 58, 120);
            }
        }

        private static Color Rand(char f)
        {
            switch (f)
            {
                case 'g': return Color.FromArgb(74, 222, 128);
                case 'r': return Color.FromArgb(248, 113, 113);
                case 'a': return Color.FromArgb(252, 211, 77);
                default: return Color.FromArgb(96, 165, 250);
            }
        }

        // text: too dark to read on the dark theme becomes a light variant of its family
        public static Color Voor(Color c)
        {
            if (c.A == 0 || IsLight) return c;
            if (IsNeutral(c)) return Lum(c) < 0.6 ? Text : c;
            if (Lum(c) >= 0.5) return c;
            switch (Familie(c))
            {
                case 'g': return Color.FromArgb(134, 239, 172);
                case 'r': return Color.FromArgb(248, 113, 113);
                case 'a': return Color.FromArgb(252, 211, 77);
                default: return Color.FromArgb(147, 197, 253);
            }
        }

        [ThreadStatic] private static bool bezig;
        private static readonly HashSet<Control> kleurWacht = new HashSet<Control>();

        private static void Vertaal(Control c)
        {
            if (IsLight || c is Form) return;
            bool knop = c is ButtonBase;
            bezig = true;
            try
            {
                var a = Achter(c.BackColor, knop);
                if (a != c.BackColor) c.BackColor = a;
                var v = Voor(c.ForeColor);
                if (v != c.ForeColor) c.ForeColor = v;
                if (c is ButtonBase bb && bb.FlatStyle == FlatStyle.Flat)
                {
                    var ch = bb.FlatAppearance.CheckedBackColor;
                    if (ch.A != 0) { var n = Achter(ch, true); if (n != ch) bb.FlatAppearance.CheckedBackColor = n; }
                    // on touch the last tapped button keeps its hover colour; the system default is a
                    // pale grey that showed as a white tile (tablet 11-12, Type werktuig)
                    var mo = bb.FlatAppearance.MouseOverBackColor;
                    if (mo.IsEmpty || (mo.A != 0 && IsNeutral(mo) && Lum(mo) > 0.35)) bb.FlatAppearance.MouseOverBackColor = PanelLight;
                    var md = bb.FlatAppearance.MouseDownBackColor;
                    if (md.IsEmpty || (md.A != 0 && IsNeutral(md) && Lum(md) > 0.35)) bb.FlatAppearance.MouseDownBackColor = PanelLight;
                    // a tinted (aan) button gets a light border of its family
                    // not for plain blue buttons: the settings side menu then looked all selected (tablet v22)
                    foreach (char f in "grab") if (bb.BackColor.ToArgb() == Diep(f).ToArgb() && !(f == 'b' && bb is Button)) { bb.FlatAppearance.BorderColor = Rand(f); bb.FlatAppearance.BorderSize = Math.Max(2, bb.FlatAppearance.BorderSize); }
                }
            }
            finally { bezig = false; }
            if (kleurWacht.Add(c))
            {
                c.BackColorChanged += (s, e) => { if (!bezig) Vertaal((Control)s); };
                c.ForeColorChanged += (s, e) => { if (!bezig) Vertaal((Control)s); };
                c.Disposed += (s, e) => kleurWacht.Remove((Control)s);
            }
        }

        public static void Apply(Control c)
        {
            if (c == null || c.IsDisposed) return;
            try { ApplyEen(c); } finally { if (!(c.GetType().Name.Contains("GLControl"))) try { Vertaal(c); } catch { } }
            if (c.GetType().Name.Contains("GLControl")) return;

            // one stubborn control must not leave the rest of the window unthemed
            foreach (Control child in c.Controls)
            {
                try { Apply(child); }
                catch (Exception ex) { Log.EventWriter("Johan theme: " + child.GetType().Name + " " + child.Name + ": " + ex.Message); }
            }

            // controls added later (dynamic buttons, lists) get themed too
            if (c.HasChildren || c is Form || c is Panel || c is TabPage || c is GroupBox)
            {
                if (watched.Add(c))
                {
                    c.ControlAdded += (s, e) => { try { Apply(e.Control); } catch { } };
                    c.Disposed += (s, e) => watched.Remove((Control)s);
                }
            }
        }

        // the few upstream texts that are fixed in the designer instead of the language files
        private static readonly Dictionary<string, string> engels = new Dictionary<string, string>
        {
            { "Antenna Type", "Antennetype" },
            { "Fix Jump Distance", "Maximale fixsprong" },
            { "0 to Disable", "0 = uit" },
        };

        private static void ApplyEen(Control c)
        {
            if (!string.IsNullOrEmpty(c.Text) && engels.TryGetValue(c.Text, out string nl)) c.Text = nl;

            // a short text centred over a centred picture runs through the picture (tablet v23, "Dual"
            // and "Fix" over the antenna drawings): picture to the top, text to the bottom when it fits
            if (c is ButtonBase bt && bt.Image != null && !string.IsNullOrEmpty(bt.Text)
                && bt.ImageAlign == ContentAlignment.MiddleCenter && bt.TextAlign == ContentAlignment.MiddleCenter
                && bt.TextImageRelation == TextImageRelation.Overlay
                && bt.Text.Length <= 12 && bt.Height > bt.Font.Height * 3
                // only when picture and text cannot stand side by side (tablet v25: Hervat and Easy Drive fit in width)
                && bt.Width < bt.Image.Width + TextRenderer.MeasureText(bt.Text, bt.Font).Width + 16)
            {
                // picture too tall for both (tablet v24): a smaller copy makes room for the text
                int ruimte = bt.Height - bt.Font.Height - 8;
                if (bt.Image.Height > ruimte)
                {
                    try
                    {
                        float f = (float)ruimte / bt.Image.Height;
                        var klein = new Bitmap(Math.Max(1, (int)(bt.Image.Width * f)), ruimte);
                        using (var g = Graphics.FromImage(klein))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(bt.Image, 0, 0, klein.Width, klein.Height);
                        }
                        bt.Image = klein;
                    }
                    catch { }
                }
                bt.ImageAlign = ContentAlignment.TopCenter;
                bt.TextAlign = ContentAlignment.BottomCenter;
            }

            // a disabled button draws its text in the system's dark grey, unreadable on the dark
            // canvas (tablet 12-12, Schakelaars: "Secties: Manueel"); redraw it dimmed instead
            if (c is ButtonBase knop && !IsLight && uitGezet.Add(knop))
            {
                knop.Paint += UitTekenen;
                knop.EnabledChanged += (s, e) => ((Control)s).Invalidate();
                knop.Disposed += (s, e) => uitGezet.Remove((ButtonBase)s);
            }

            // the OpenGL views draw themselves
            string type = c.GetType().Name;
            if (type.Contains("GLControl")) return;

            // one typeface like the Johan screens: the upstream windows mix Tahoma and MS Sans Serif.
            // Same size and style, so the layout stays; containers keep theirs (a font change there rescales).
            if (!(c is ContainerControl) && c.Font != null && c.Font.FontFamily.Name != "Segoe UI"
                && (c.Font.FontFamily.Name == "Tahoma" || c.Font.FontFamily.Name.StartsWith("Microsoft Sans")))
            {
                try { c.Font = new Font("Segoe UI", c.Font.Size, c.Font.Style, c.Font.Unit); } catch { }
            }

            // group boxes as the flat cards of the Johan screens: no thin white frame, title in bold
            if (c is GroupBox gb && !IsLight && kaartGezet.Add(gb))
            {
                gb.Paint += KaartTekenen;
                gb.Invalidate();
            }

            if (c is Form form)
            {
                form.BackColor = Bg;
                form.ForeColor = Text;
                if (form.FormBorderStyle != FormBorderStyle.None)
                {
                    if (form.IsHandleCreated) DarkTitleBar(form);
                    else form.HandleCreated += (s, e) => DarkTitleBar((Form)s);
                }
            }
            else if (c is ToolStrip strip)
            {
                strip.BackColor = Bar;
                strip.ForeColor = Text;
                strip.Renderer = new ToolStripProfessionalRenderer(new JohanColorTable());
                foreach (ToolStripItem item in strip.Items) ApplyItem(item);
            }
            else if (c is Button b)
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = PanelLight;
                b.FlatAppearance.MouseDownBackColor = Blue;
                if (IsNeutral(b.BackColor)) b.BackColor = Panel;
                if (IsNeutral(b.ForeColor)) b.ForeColor = Text;
                b.UseVisualStyleBackColor = false;
            }
            else if (c is CheckBox || c is RadioButton)
            {
                var bb = (ButtonBase)c;
                if (IsNeutral(bb.ForeColor)) bb.ForeColor = Text;
                if (bb is CheckBox cb && cb.Appearance == Appearance.Button || bb is RadioButton rb && rb.Appearance == Appearance.Button)
                {
                    bb.FlatStyle = FlatStyle.Flat;
                    bb.FlatAppearance.BorderSize = 0;
                    if (IsNeutral(bb.BackColor)) bb.BackColor = Panel;
                    bb.UseVisualStyleBackColor = false;
                }
                else if (IsNeutral(bb.BackColor)) bb.BackColor = Color.Transparent;
            }
            else if (c is TextBoxBase || c is NumericUpDown || c is ComboBox || c is ListBox || c is ListView
                     || c is TreeView || c is DataGridView || c is DateTimePicker || c is PropertyGrid)
            {
                if (IsNeutral(c.BackColor)) c.BackColor = Panel;
                if (IsNeutral(c.ForeColor)) c.ForeColor = Text;
                // flat filled fields like the Johan screens instead of a thin white frame (the 2000s look)
                if (!IsLight && (c is TextBox || c is NumericUpDown))
                {
                    if (IsNeutral(c.BackColor) || c.BackColor == Panel) c.BackColor = PanelLight;
                    // a disabled field shows its value in the system grey: on the light field that was
                    // grey on grey (tablet v22, Antenne); the field goes to the canvas colour instead
                    if (veldGezet.Add(c))
                    {
                        EventHandler zet = (s, e) =>
                        {
                            var v = (Control)s;
                            if (v.BackColor.ToArgb() == PanelLight.ToArgb() || v.BackColor.ToArgb() == Bg.ToArgb())
                                v.BackColor = v.Enabled ? PanelLight : Bg;
                        };
                        c.EnabledChanged += zet;
                        c.Disposed += (s, e) => veldGezet.Remove((Control)s);
                        zet(c, EventArgs.Empty);
                    }
                    if (c is TextBox t1) t1.BorderStyle = BorderStyle.None;
                    else
                    {
                        ((NumericUpDown)c).BorderStyle = BorderStyle.None;
                        // the field without spin buttons leaves a few pixels beside its text box in the
                        // system colour: a white or yellow tick next to the number (tablet 12-12)
                        if (randGezet.Add(c))
                        {
                            c.Paint += (s, e) =>
                            {
                                var n = (Control)s;
                                Color k = n.Controls.Count > 1 ? n.Controls[1].BackColor : n.BackColor;
                                using (var f = new SolidBrush(k)) e.Graphics.FillRectangle(f, n.ClientRectangle);
                            };
                            c.Disposed += (s, e) => randGezet.Remove((Control)s);
                            c.Invalidate();
                        }
                    }
                }
                else if (c is TextBoxBase tb) tb.BorderStyle = BorderStyle.FixedSingle;
                if (c is ListView lv && !IsLight) LijstDonker(lv);
                if (c is DataGridView g)
                {
                    g.BackgroundColor = Bg;
                    g.DefaultCellStyle.BackColor = Panel;
                    g.DefaultCellStyle.ForeColor = Text;
                    g.ColumnHeadersDefaultCellStyle.BackColor = Bar;
                    g.ColumnHeadersDefaultCellStyle.ForeColor = Text;
                    g.EnableHeadersVisualStyles = false;
                }
            }
            else if (c is Label || c is LinkLabel)
            {
                if (IsNeutral(c.BackColor)) c.BackColor = Color.Transparent;
                if (IsNeutral(c.ForeColor)) c.ForeColor = Text;
                if (c is LinkLabel ll) { ll.LinkColor = Muted; ll.ActiveLinkColor = Text; }
            }
            else if (c is TabControl tabs)
            {
                InstallTabDrawing(tabs);
            }
            else if (c is ProgressBar pb)
            {
                // the themed bar is always white with a green fill (tablet 11-12, stuurwizard);
                // without the visual style the bar takes BackColor and ForeColor
                pb.BackColor = PanelLight;
                pb.ForeColor = Color.FromArgb(74, 222, 128);
                if (pb.IsHandleCreated) KaalThema(pb);
                pb.HandleCreated += (s, e) => KaalThema((Control)s);
            }
            else if (c is ScrollBar sb)
            {
                // a scroll bar ignores BackColor; the Windows dark style draws it dark (stuurwizard gains, tablet v15)
                if (IsNeutral(sb.BackColor)) sb.BackColor = Bg;
                if (sb.IsHandleCreated) DonkerThema(sb);
                sb.HandleCreated += (s, e) => DonkerThema((Control)s);
                // the dark style does not reach a stand-alone bar (tablet v17): lay a themed bar over it,
                // later, so no control collection changes while the theme walks through it
                EventHandler leg = null;
                leg = (s, e) =>
                {
                    var balk = (ScrollBar)s;
                    balk.HandleCreated -= leg;
                    try { balk.BeginInvoke(new Action(() => JohanSchuifbalk.Over(balk))); } catch { }
                };
                if (sb.IsHandleCreated) leg(sb, EventArgs.Empty); else sb.HandleCreated += leg;
            }
            else if (c is TrackBar)
            {
                if (IsNeutral(c.BackColor)) c.BackColor = Bg;
            }
            else
            {
                // panels, group boxes, tab pages, split containers, user controls
                // a group box is a card: its own colour is the card, so transparent labels inside match
                if (IsNeutral(c.BackColor)) c.BackColor = (c is TabPage || (c is GroupBox && !IsLight)) ? Panel : Bg;
                if (IsNeutral(c.ForeColor)) c.ForeColor = Text;
            }
        }

        private static readonly HashSet<GroupBox> kaartGezet = new HashSet<GroupBox>();

        private static readonly HashSet<ButtonBase> uitGezet = new HashSet<ButtonBase>();
        private static readonly HashSet<Control> randGezet = new HashSet<Control>();
        private static readonly HashSet<Control> lijstGezet = new HashSet<Control>();

        // a list keeps a white header and white scroll bars on the dark pages (Laad bestand, tablet v27):
        // the dark Explorer style darkens the bars, the header is drawn here
        private static void LijstDonker(ListView lv)
        {
            if (!lijstGezet.Add(lv)) return;
            lv.Disposed += (s, e) => lijstGezet.Remove((Control)s);
            if (lv.IsHandleCreated) DonkerThema(lv);
            lv.HandleCreated += (s, e) => DonkerThema((Control)s);
            if (lv.View != View.Details) return;
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += (s, e) =>
            {
                var l = (ListView)s;
                using (var f = new SolidBrush(Bar)) e.Graphics.FillRectangle(f, e.Bounds);
                using (var pen = new Pen(Bg)) e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
                var r = new Rectangle(e.Bounds.X + S(6), e.Bounds.Y, Math.Max(1, e.Bounds.Width - S(10)), e.Bounds.Height);
                var fl = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
                    | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right
                       : e.Header.TextAlign == HorizontalAlignment.Center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, l.Font, r, Text, fl);
            };
            lv.DrawItem += (s, e) => e.DrawDefault = true;
            lv.DrawSubItem += (s, e) => e.DrawDefault = true;
        }
        private static readonly HashSet<Control> veldGezet = new HashSet<Control>();

        // a disabled button the way the Johan screens show it: its own colour faded into the canvas,
        // picture at half strength, text in the muted grey; same places as the enabled button
        private static void UitTekenen(object s, PaintEventArgs e)
        {
            var b = (ButtonBase)s;
            if (b.Enabled || IsLight) return;
            if ((b is CheckBox cb0 && cb0.Appearance != Appearance.Button) || (b is RadioButton rb0 && rb0.Appearance != Appearance.Button))
            {
                // the box keeps its system look; only the grey text is redrawn
                if (string.IsNullOrEmpty(b.Text)) return;
                var tv = new Rectangle(S(18), 0, b.Width - S(18), b.Height);
                Color ac = b.BackColor.A == 0 ? (b.Parent?.BackColor ?? Bg) : b.BackColor;
                if (ac.A == 0) ac = Bg;
                using (var f = new SolidBrush(ac)) e.Graphics.FillRectangle(f, tv);
                TekstUit(b, e.Graphics, tv);
                return;
            }
            var g = e.Graphics;
            Color eigen = b.BackColor.A == 0 ? (b.Parent?.BackColor ?? Bg) : b.BackColor;
            Color ouder = b.Parent?.BackColor ?? Bg;
            if (ouder.A == 0) ouder = Bg;
            Color vlak = Color.FromArgb((eigen.R * 3 + ouder.R * 2) / 5, (eigen.G * 3 + ouder.G * 2) / 5, (eigen.B * 3 + ouder.B * 2) / 5);   // a chosen (green) option stays recognisable
            using (var f = new SolidBrush(vlak)) g.FillRectangle(f, b.ClientRectangle);
            var binnen = new Rectangle(b.Padding.Left, b.Padding.Top, b.Width - b.Padding.Horizontal, b.Height - b.Padding.Vertical);
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.45f });
                if (b.BackgroundImage != null) PlaatjeUit(g, b.BackgroundImage, Achtergrondvak(b.BackgroundImage, b.BackgroundImageLayout, b.ClientRectangle), ia);
                if (b.Image != null) PlaatjeUit(g, b.Image, Uitlijnen(b.Image.Size, b.ImageAlign, binnen), ia);
            }
            // keep the text beside or under the picture as the button asks (tablet v26: Hervat, Easy Drive)
            var tekstvak = binnen;
            if (b.Image != null)
            {
                int iw = b.Image.Width + S(4), ih = b.Image.Height + S(2);
                switch (b.TextImageRelation)
                {
                    case TextImageRelation.ImageBeforeText: tekstvak = new Rectangle(binnen.X + iw, binnen.Y, Math.Max(1, binnen.Width - iw), binnen.Height); break;
                    case TextImageRelation.TextBeforeImage: tekstvak = new Rectangle(binnen.X, binnen.Y, Math.Max(1, binnen.Width - iw), binnen.Height); break;
                    case TextImageRelation.ImageAboveText: tekstvak = new Rectangle(binnen.X, binnen.Y + ih, binnen.Width, Math.Max(1, binnen.Height - ih)); break;
                    case TextImageRelation.TextAboveImage: tekstvak = new Rectangle(binnen.X, binnen.Y, binnen.Width, Math.Max(1, binnen.Height - ih)); break;
                }
            }
            if (!string.IsNullOrEmpty(b.Text)) TekstUit(b, g, tekstvak);
        }

        private static void PlaatjeUit(Graphics g, Image img, Rectangle r, ImageAttributes ia)
        {
            try { g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia); } catch { }
        }

        private static void TekstUit(ButtonBase b, Graphics g, Rectangle r)
        {
            var fl = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            int a = (int)b.TextAlign;
            fl |= a <= 0x004 ? TextFormatFlags.Top : a <= 0x040 ? TextFormatFlags.VerticalCenter : TextFormatFlags.Bottom;   // rows, not columns
            if ((a & (0x001 | 0x010 | 0x100)) != 0) fl |= TextFormatFlags.Left;
            else if ((a & (0x002 | 0x020 | 0x200)) != 0) fl |= TextFormatFlags.HorizontalCenter;
            else fl |= TextFormatFlags.Right;
            TextRenderer.DrawText(g, b.Text, b.Font, r, IsLight ? Muted : Color.FromArgb(176, 186, 202), fl);   // lighter than Muted: still read as off, but readable
        }

        private static Rectangle Uitlijnen(Size z, ContentAlignment al, Rectangle r)
        {
            int a = (int)al;
            int x = (a & 0x111) != 0 ? r.X : (a & 0x222) != 0 ? r.X + (r.Width - z.Width) / 2 : r.Right - z.Width;
            int y = a <= 0x004 ? r.Y : a <= 0x040 ? r.Y + (r.Height - z.Height) / 2 : r.Bottom - z.Height;
            return new Rectangle(x, y, z.Width, z.Height);
        }

        private static Rectangle Achtergrondvak(Image img, ImageLayout lay, Rectangle r)
        {
            switch (lay)
            {
                case ImageLayout.Stretch: return r;
                case ImageLayout.Center: return new Rectangle(r.X + (r.Width - img.Width) / 2, r.Y + (r.Height - img.Height) / 2, img.Width, img.Height);
                case ImageLayout.Zoom:
                    float f = Math.Min((float)r.Width / img.Width, (float)r.Height / img.Height);
                    int w = (int)(img.Width * f), h = (int)(img.Height * f);
                    return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
                default: return new Rectangle(r.X, r.Y, img.Width, img.Height);
            }
        }

        private static void KaartTekenen(object s, PaintEventArgs e)
        {
            var gb = (GroupBox)s;
            var g = e.Graphics;
            Color ouder = gb.Parent?.BackColor ?? Bg;
            if (ouder.A == 0) ouder = Bg;
            using (var f = new SolidBrush(ouder)) g.FillRectangle(f, gb.ClientRectangle);
            int kop = string.IsNullOrEmpty(gb.Text) ? 0 : gb.Font.Height / 2;
            var vlak = new Rectangle(0, kop, gb.Width, gb.Height - kop);
            using (var f = new SolidBrush(Panel)) g.FillRectangle(f, vlak);
            if (!string.IsNullOrEmpty(gb.Text))
            {
                using (var titel = new Font("Segoe UI", gb.Font.Size, FontStyle.Bold, gb.Font.Unit))
                {
                    var maat = TextRenderer.MeasureText(gb.Text, titel);
                    using (var f = new SolidBrush(Panel)) g.FillRectangle(f, new Rectangle(0, 0, maat.Width + 12, maat.Height));
                    TextRenderer.DrawText(g, gb.Text, titel, new Point(6, 0), Muted, TextFormatFlags.NoPadding);
                }
            }
        }

        private static void ApplyItem(ToolStripItem item)
        {
            item.ForeColor = Text;
            if (IsNeutral(item.BackColor)) item.BackColor = Bar;
            if (item is ToolStripDropDownItem dd)
            {
                dd.DropDown.BackColor = Bar;
                dd.DropDown.ForeColor = Text;
                if (dd.DropDown is ToolStrip ds) ds.Renderer = new ToolStripProfessionalRenderer(new JohanColorTable());
                foreach (ToolStripItem sub in dd.DropDownItems) ApplyItem(sub);
            }
        }

        private static void InstallTabDrawing(TabControl tabs)
        {
            // Upstream hides some tab strips on purpose (FormConfig tab1, FormSteerWiz tabWiz:
            // ItemSize height 0 or 1, the side buttons do the navigation). Drawing them ourselves
            // would show the cryptic page names (tSum, vConfig, ...) again, so leave those alone.
            if (tabs.ItemSize.Height <= 1) return;
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.SizeMode = TabSizeMode.Fixed;
            if (tabs.ItemSize.Height < 36) tabs.ItemSize = new Size(Math.Max(tabs.ItemSize.Width, 110), 36);
            tabs.DrawItem += (s, e) =>
            {
                var tc = (TabControl)s;
                bool sel = e.Index == tc.SelectedIndex;
                // the first item paints the whole strip, so the native white never shows between tabs
                if (e.Index == 0)
                    using (var strip = new SolidBrush(Bg))
                        e.Graphics.FillRectangle(strip, new Rectangle(0, 0, tc.Width, Math.Max(0, tc.DisplayRectangle.Top)));
                using (var back = new SolidBrush(sel ? Panel : Bg))
                    e.Graphics.FillRectangle(back, e.Bounds);
                var page = tc.TabPages[e.Index];
                Image img = null;
                if (tc.ImageList != null)
                {
                    if (page.ImageIndex >= 0 && page.ImageIndex < tc.ImageList.Images.Count) img = tc.ImageList.Images[page.ImageIndex];
                    else if (!string.IsNullOrEmpty(page.ImageKey) && tc.ImageList.Images.ContainsKey(page.ImageKey)) img = tc.ImageList.Images[page.ImageKey];
                }
                // tab pictures come from the form's own image list, not from Resources: restyle them here
                if (img != null) img = MonoTab(tc, e.Index, img);
                if (img != null)
                {
                    int sz = Math.Min(img.Width, Math.Min(e.Bounds.Width, e.Bounds.Height) - 6);
                    var r = new Rectangle(e.Bounds.X + (e.Bounds.Width - sz) / 2, e.Bounds.Y + (e.Bounds.Height - sz) / 2, sz, sz);
                    if (!string.IsNullOrEmpty(page.Text)) r.Offset(0, -8);
                    e.Graphics.DrawImage(img, r);
                    if (!string.IsNullOrEmpty(page.Text))
                        TextRenderer.DrawText(e.Graphics, page.Text, tc.Font, new Rectangle(e.Bounds.X, e.Bounds.Bottom - 20, e.Bounds.Width, 18),
                            sel ? Text : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                else
                {
                    TextRenderer.DrawText(e.Graphics, page.Text, tc.Font, e.Bounds,
                        sel ? Text : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            };
            // the native control paints the strip behind the tabs white; paint over it after each WM_PAINT
            if (tabs.IsHandleCreated) new TabStripPainter(tabs);
            else tabs.HandleCreated += (s, e) => new TabStripPainter((TabControl)s);
        }

        private static readonly Dictionary<string, Bitmap> tabIcons = new Dictionary<string, Bitmap>();

        private static Image MonoTab(TabControl tc, int index, Image img)
        {
            string key = tc.Name + "#" + tc.GetHashCode() + "#" + index;
            lock (tabIcons)
            {
                if (tabIcons.TryGetValue(key, out Bitmap hit)) return hit;
                try
                {
                    var mono = JohanSkinCore.Mono(img, Text);
                    tabIcons[key] = mono;
                    return mono;
                }
                catch { return img; }
            }
        }

        private class TabStripPainter : NativeWindow
        {
            private const int WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014;
            private readonly TabControl tabs;

            public TabStripPainter(TabControl t)
            {
                tabs = t;
                AssignHandle(t.Handle);
                t.HandleDestroyed += (s, e) => ReleaseHandle();
            }

            private const int WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (tabs.IsDisposed) return;
                bool print = m.Msg == WM_PRINT || m.Msg == WM_PRINTCLIENT;   // DrawToBitmap path
                if (m.Msg != WM_PAINT && !print) return;
                try
                {
                    using (var g = print ? Graphics.FromHdc(m.WParam) : Graphics.FromHwnd(tabs.Handle))
                    using (var back = new SolidBrush(Bg))
                    {
                        var strip = new Region(new Rectangle(0, 0, tabs.Width, Math.Max(0, tabs.DisplayRectangle.Top)));
                        for (int i = 0; i < tabs.TabCount; i++) strip.Exclude(tabs.GetTabRect(i));
                        g.FillRegion(back, strip);
                        // the page border the native control draws around the display area
                        var d = tabs.DisplayRectangle;
                        using (var pen = new Pen(Bg, 4)) g.DrawRectangle(pen, d.X - 2, d.Y - 2, d.Width + 3, d.Height + 3);
                    }
                }
                catch { }
            }
        }

        private class JohanColorTable : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin => Bar;
            public override Color MenuStripGradientEnd => Bar;
            public override Color MenuItemSelected => PanelLight;
            public override Color MenuItemSelectedGradientBegin => PanelLight;
            public override Color MenuItemSelectedGradientEnd => PanelLight;
            public override Color MenuItemPressedGradientBegin => Panel;
            public override Color MenuItemPressedGradientEnd => Panel;
            public override Color MenuItemBorder => PanelLight;
            public override Color MenuBorder => PanelLight;
            public override Color ToolStripDropDownBackground => Bar;
            public override Color ImageMarginGradientBegin => Bar;
            public override Color ImageMarginGradientMiddle => Bar;
            public override Color ImageMarginGradientEnd => Bar;
            public override Color SeparatorDark => PanelLight;
            public override Color SeparatorLight => Bar;
            public override Color ToolStripGradientBegin => Bar;
            public override Color ToolStripGradientMiddle => Bar;
            public override Color ToolStripGradientEnd => Bar;
            public override Color StatusStripGradientBegin => Bar;
            public override Color StatusStripGradientEnd => Bar;
            public override Color ToolStripBorder => Bar;
            public override Color ButtonSelectedHighlight => PanelLight;
            public override Color ButtonSelectedGradientBegin => PanelLight;
            public override Color ButtonSelectedGradientEnd => PanelLight;
            public override Color ButtonPressedGradientBegin => Panel;
            public override Color ButtonPressedGradientEnd => Panel;
        }
    }
}
