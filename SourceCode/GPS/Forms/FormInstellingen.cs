using System;
using AgLibrary.Johan;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AgLibrary.Logging;
using AgOpenGPS.Properties;

namespace AgOpenGPS
{
    // Johan fork: all settings on one page, in chapters ordered by how often they are needed
    // (canvas proposal D, 8-11). Each chapter lives in its own partial file FormInstellingen.<Naam>.cs
    // and only uses the row helpers below. Values are written into the AgOpenGPS settings objects
    // and applied with the same calls the configuration screen uses, never into mf.vehicle directly.
    public partial class FormInstellingen : Form
    {
        private readonly FormGPS mf;
        private Panel body;
        private FlowLayoutPanel chips;
        private readonly List<Action> verversers = new List<Action>();
        private readonly List<Panel> kaarten = new List<Panel>();
        private Control laatsteVeld;
        private JohanRoundButton btnGeavanceerd;

        // Gewoon = the chapters Johan uses; Geavanceerd (after the code) adds GPS en richting, Trekker,
        // Sturen, Machine en relais and the maintenance rows for Kasper. The code is asked once per session.
        protected bool Geavanceerd { get; private set; }

        private static int S(int px) => JohanTheme.S(px);
        private static string Komma(double v, int dec) => v.ToString(dec == 0 ? "0" : "0." + new string('0', dec), System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

        // Chapter order = order of use. Each method is in its own partial file.
        private void BouwHoofdstukken()
        {
            HoofdstukWerktuig();
            HoofdstukLijnenKopakker();
            HoofdstukVerbindingen();
            HoofdstukSchermGeluid();
            if (Geavanceerd)
            {
                HoofdstukGpsRichting();
                HoofdstukTrekker();
                HoofdstukVerbindingenInstellen();
                HoofdstukSturen();
                HoofdstukMachineRelais();
            }
            HoofdstukOnderhoud();
        }

        // Throw the cards away and build them again (after switching gewoon/geavanceerd)
        private void Herbouw()
        {
            int scroll = -body.AutoScrollPosition.Y;
            body.SuspendLayout();
            foreach (var k in kaarten) { body.Controls.Remove(k); k.Dispose(); }
            kaarten.Clear();
            verversers.Clear();
            foreach (Control c in chips.Controls.OfType<Control>().ToArray()) { chips.Controls.Remove(c); c.Dispose(); }
            BouwHoofdstukken();
            Stapel();
            body.ResumeLayout();
            body.AutoScrollPosition = new Point(0, Math.Min(scroll, Math.Max(0, body.DisplayRectangle.Height - body.ClientSize.Height)));
            Ververs();
        }

        public FormInstellingen(FormGPS formGPS)
        {
            mf = formGPS;
            Name = "FormInstellingen";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = JohanTheme.Bg;
            ForeColor = JohanTheme.Text;
            Font = JohanTheme.Font(12F);
            ShowInTaskbar = false;
            KeyPreview = true;
            Bounds = Screen.FromControl(mf).Bounds;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            // connection changes not yet applied with "Nu verbinden" are applied on leaving the page,
            // otherwise AgIO would write its old values over them when it closes
            FormClosed += (s, e) => { if (verbindingGewijzigd) VerbindingToepassen(); };
            BuildLayout();
        }

        private void BuildLayout()
        {
            int x = S(40);
            Controls.Add(new Label { Text = "Instellingen", Font = JohanTheme.Font(28F, FontStyle.Bold), AutoSize = true, Location = new Point(x, S(28)) });
            Controls.Add(new Label { Text = "Alles op één pagina. Tik een hoofdstuk om ernaartoe te springen.", Font = JohanTheme.Font(11F), ForeColor = JohanTheme.Muted, AutoSize = true, Location = new Point(x + S(2), S(80)) });

            // lock: gewoon <-> geavanceerd; the code is asked the first time per session
            btnGeavanceerd = new JohanRoundButton
            {
                Text = "Geavanceerd",
                Image = JohanSkin.Icon("settings_licht_64", 24),
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Bounds = new Rectangle(Width - x - S(230), S(28), S(230), S(52)),
                BackColor = JohanTheme.Panel,
                ForeColor = JohanTheme.Text,
                FlatStyle = FlatStyle.Flat,
                Font = JohanTheme.Font(13F, FontStyle.Bold)
            };
            btnGeavanceerd.FlatAppearance.BorderSize = 0;
            btnGeavanceerd.Click += (s, e) =>
            {
                if (!Geavanceerd && !mf.JohanCodeVragen(this, btnGeavanceerd)) return;
                Geavanceerd = !Geavanceerd;
                ZetSlot();
                Herbouw();
            };
            Controls.Add(btnGeavanceerd);
            Geavanceerd = false;
            ZetSlot();

            // chips wrap onto a second line when they do not fit (advanced view, 150 % screens)
            chips = new FlowLayoutPanel { Bounds = new Rectangle(x, S(112), Width - 2 * x, S(52)), BackColor = JohanTheme.Bg, WrapContents = true, AutoScroll = false };
            Controls.Add(chips);

            body = new Panel { Bounds = new Rectangle(x, S(176), Width - 2 * x, Height - S(176) - S(100)), AutoScroll = true, BackColor = JohanTheme.Bg };
            Controls.Add(body);
            JohanVingerScroll.Koppel(body);

            // measured on the tablet: opening this page froze the screen for a few seconds (11-12)
            var bouwKlok = System.Diagnostics.Stopwatch.StartNew();
            BouwHoofdstukken();
            long bouwMs = bouwKlok.ElapsedMilliseconds;
            Stapel();
            int telControls(Control c) { int n = 1; foreach (Control k in c.Controls) n += telControls(k); return n; }
            Log.EventWriter("Johan instellingen: hoofdstukken " + bouwMs + " ms, stapelen " + (bouwKlok.ElapsedMilliseconds - bouwMs) + " ms, " + telControls(body) + " onderdelen");
            Shown += (s, e) => Log.EventWriter("Johan instellingen: op het scherm na " + bouwKlok.ElapsedMilliseconds + " ms");
            JohanInEenKeer.Koppel(this);

            var terug = new JohanRoundButton
            {
                Text = "Klaar",
                Image = JohanSkin.Icon("check_licht_64", 28),
                Bounds = new Rectangle(Width - x - S(200), Height - S(88), S(200), S(64)),
                BackColor = JohanTheme.Green,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = JohanTheme.Font(14F, FontStyle.Bold)
            };
            terug.FlatAppearance.BorderSize = 0;
            terug.Click += (s, e) => Close();
            Controls.Add(terug);
            Ververs();
        }

        // Cards under each other in the scrolling body; a chip per card
        private void Stapel()
        {
            int y = 0, w = body.ClientSize.Width - S(24);
            foreach (var k in kaarten)
            {
                k.Location = new Point(0, y);
                k.Width = w;
                foreach (Control c in k.Controls) if (c.Tag is string t && t == "rij") c.Width = w - 2 * S(20);
                y += k.Height + S(16);
                body.Controls.Add(k);
                var kaart = k;
                var chip = new JohanRoundButton
                {
                    Text = (string)k.Controls[0].Text,
                    Size = new Size(TextRenderer.MeasureText((string)k.Controls[0].Text, JohanTheme.Font(12F, FontStyle.Bold)).Width + S(32), S(42)),
                    Margin = new Padding(0, 0, S(8), S(8)),
                    BackColor = JohanTheme.Panel,
                    ForeColor = JohanTheme.Text,
                    FlatStyle = FlatStyle.Flat,
                    Font = JohanTheme.Font(12F, FontStyle.Bold),
                    Radius = S(21)
                };
                chip.FlatAppearance.BorderSize = 0;
                chip.Click += (s, e) => { body.AutoScrollPosition = new Point(0, kaart.Top - body.AutoScrollPosition.Y - S(0)); };
                chips.Controls.Add(chip);
            }
            SchikKop();
            JohanVingerScroll.Glad(body);
        }

        // As many chip lines as needed; the scrolling body starts right under them
        private void SchikKop()
        {
            int hoogte = Math.Max(S(50), chips.GetPreferredSize(new Size(chips.Width, 0)).Height);
            chips.Height = hoogte;
            int top = chips.Bottom + S(6);
            body.SetBounds(body.Left, top, body.Width, Height - top - S(100));
        }

        // ---- card and rows -------------------------------------------------------------------

        // A chapter card. code = true: the rows ask for the code before the first change
        private Panel Hoofdstuk(string titel, string uitleg, bool code = false)
        {
            var k = new Panel { BackColor = JohanTheme.Panel, Height = S(88), Tag = code };
            k.Paint += (s, e) =>
            {
                using (var path = JohanRoundButton.Rounded(new Rectangle(0, 0, k.Width - 1, k.Height - 1), S(16)))
                using (var b = new SolidBrush(JohanTheme.Panel))
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.Clear(JohanTheme.Bg);
                    e.Graphics.FillPath(b, path);
                }
            };
            k.Controls.Add(new Label { Text = titel, Font = JohanTheme.Font(18F, FontStyle.Bold), AutoSize = true, Location = new Point(S(20), S(16)), BackColor = Color.Transparent });
            k.Controls.Add(new Label { Text = uitleg + (code ? "   •   Achter de code" : ""), Font = JohanTheme.Font(10.5F), ForeColor = JohanTheme.Muted, AutoSize = true, Location = new Point(S(22), S(52)), BackColor = Color.Transparent });
            kaarten.Add(k);
            return k;
        }

        // Row frame: label (and hint) left, a panel for the controls right. Returns the control area.
        private Panel Rij(Panel kaart, string label, string hint)
        {
            int y = kaart.Height - S(12);
            // a hint longer than one line gets a second line and a taller row (it was cut off at 150 %, tablet 11-12)
            var hintFont = JohanTheme.Font(10F);
            bool tweeRegels = hint != null && TextRenderer.MeasureText(hint, hintFont).Width > S(440);
            int rijH = tweeRegels ? S(84) : S(62);
            var rij = new Panel { Bounds = new Rectangle(S(20), y, kaart.Width - 2 * S(20), rijH), BackColor = JohanTheme.Bg, Tag = "rij" };
            rij.Paint += (s, e) =>
            {
                using (var path = JohanRoundButton.Rounded(new Rectangle(0, 0, rij.Width - 1, rij.Height - 1), S(12)))
                using (var b = new SolidBrush(JohanTheme.Bg))
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.Clear(JohanTheme.Panel);
                    e.Graphics.FillPath(b, path);
                }
            };
            rij.Controls.Add(new Label { Text = label, Font = JohanTheme.Font(14F), ForeColor = JohanTheme.Text, AutoSize = false, Bounds = new Rectangle(S(16), hint == null ? 0 : S(4), S(440), hint == null ? S(62) : S(34)), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent });
            if (hint != null)
                rij.Controls.Add(new Label { Text = hint, Font = hintFont, ForeColor = JohanTheme.Muted, AutoSize = false, AutoEllipsis = true, Bounds = new Rectangle(S(16), S(36), S(440), tweeRegels ? S(46) : S(24)), BackColor = Color.Transparent });
            var vak = new Panel { Bounds = new Rectangle(S(470), (rijH - S(62)) / 2, rij.Width - S(470), S(62)), BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            rij.Controls.Add(vak);
            kaart.Controls.Add(rij);
            kaart.Height = y + rijH + S(12) + S(8);
            return vak;
        }

        private JohanRoundButton Knop(Panel vak, int x, int w, string tekst, Action actie, bool groot = false)
        {
            var b = new JohanRoundButton
            {
                Bounds = new Rectangle(x, S(7), w, S(48)),
                Text = tekst,
                BackColor = JohanTheme.PanelLight,
                ForeColor = JohanTheme.Text,
                FlatStyle = FlatStyle.Flat,
                Font = JohanTheme.Font(groot ? 16F : 13F, FontStyle.Bold),
                Radius = S(10)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (s, e) => { laatsteVeld = b; if (Mag(vak)) { actie(); Ververs(); } };
            vak.Controls.Add(b);
            return b;
        }

        private void ZetSlot()
        {
            btnGeavanceerd.Text = Geavanceerd ? "Geavanceerd aan" : "Geavanceerd";
            btnGeavanceerd.BackColor = Geavanceerd ? JohanTheme.Blue : JohanTheme.Panel;
            btnGeavanceerd.ForeColor = Geavanceerd ? Color.White : JohanTheme.Text;
        }

        // protected chapters only exist in the advanced view, which needs the code to open; so a row may always act
        private bool Mag(Control vak)
        {
            Control c = vak;
            while (c != null && !(c is Panel p && kaarten.Contains(p))) c = c.Parent;
            if (c == null || !(c.Tag is bool code) || !code || Geavanceerd) return true;
            return mf.JohanCodeVragen(this, laatsteVeld);
        }

        private void Ververs() { foreach (var v in verversers) { try { v(); } catch { } } }

        // Number with minus/plus and a tap on the value for the keypad
        protected void RijGetal(Panel kaart, string label, string eenheid, Func<double> lees, Action<double> schrijf, double min, double max, double stap, int decimalen = 2, string hint = null)
        {
            var vak = Rij(kaart, label, hint);
            var minKnop = Knop(vak, 0, S(52), "−", () => schrijf(Math.Max(min, Math.Round(lees() - stap, decimalen))));
            var waarde = Knop(vak, S(60), S(150), "", () => schrijf(FormGetal.Vraag(this, label, eenheid, min, max, lees(), decimalen, laatsteVeld)), true);
            var plusKnop = Knop(vak, S(218), S(52), "+", () => schrijf(Math.Min(max, Math.Round(lees() + stap, decimalen))));
            vak.Controls.Add(new Label { Text = eenheid, Font = JohanTheme.Font(12F), ForeColor = JohanTheme.Muted, AutoSize = false, Bounds = new Rectangle(S(280), 0, S(220), S(62)), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent });
            verversers.Add(() => waarde.Text = Komma(lees(), decimalen));
        }

        protected void RijAanUit(Panel kaart, string label, Func<bool> lees, Action<bool> schrijf, string hint = null)
        {
            var vak = Rij(kaart, label, hint);
            var b = Knop(vak, 0, S(110), "", () => schrijf(!lees()));
            verversers.Add(() => { bool aan = lees(); b.Text = aan ? "Aan" : "Uit"; b.BackColor = aan ? JohanTheme.Green : JohanTheme.PanelLight; b.ForeColor = aan ? Color.White : JohanTheme.Text; });
        }

        protected void RijKeuze(Panel kaart, string label, string[] opties, Func<int> lees, Action<int> schrijf, string hint = null)
        {
            var vak = Rij(kaart, label, hint);
            int x = 0;
            var knoppen = new List<JohanRoundButton>();
            for (int i = 0; i < opties.Length; i++)
            {
                int k = i;
                int w = TextRenderer.MeasureText(opties[i], JohanTheme.Font(13F, FontStyle.Bold)).Width + S(28);
                knoppen.Add(Knop(vak, x, w, opties[i], () => schrijf(k)));
                x += w + S(8);
            }
            verversers.Add(() => { int cur = lees(); for (int i = 0; i < knoppen.Count; i++) { bool aan = i == cur; knoppen[i].BackColor = aan ? JohanTheme.Blue : JohanTheme.PanelLight; knoppen[i].ForeColor = aan ? Color.White : JohanTheme.Text; } });
        }

        // One or more buttons; a button text starting with "!" is red (destructive)
        protected void RijKnoppen(Panel kaart, string label, string hint, params (string tekst, Action actie)[] knoppen)
        {
            var vak = Rij(kaart, label, hint);
            int x = 0;
            foreach (var (tekst, actie) in knoppen)
            {
                bool rood = tekst.StartsWith("!");
                string t = rood ? tekst.Substring(1) : tekst;
                int w = TextRenderer.MeasureText(t, JohanTheme.Font(13F, FontStyle.Bold)).Width + S(32);
                var b = Knop(vak, x, w, t, actie);
                if (rood) { b.BackColor = JohanTheme.Red; b.ForeColor = Color.White; }
                x += w + S(8);
            }
        }

        // Status line: coloured dot and text (refreshed), optional buttons behind it
        protected void RijStatus(Panel kaart, string label, Func<Color> kleur, Func<string> tekst, string hint = null, params (string tekst, Action actie)[] knoppen)
        {
            var vak = Rij(kaart, label, hint);
            var stip = new Panel { Bounds = new Rectangle(0, S(24), S(14), S(14)), BackColor = JohanTheme.Grey };
            stip.Paint += (s, e) => { e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; e.Graphics.Clear(JohanTheme.Bg); using (var b = new SolidBrush(stip.BackColor)) e.Graphics.FillEllipse(b, 0, 0, S(13), S(13)); };
            vak.Controls.Add(stip);
            var lbl = new Label { Font = JohanTheme.Font(13F, FontStyle.Bold), ForeColor = JohanTheme.Text, AutoSize = false, Bounds = new Rectangle(S(24), 0, S(300), S(62)), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            vak.Controls.Add(lbl);
            int x = S(330);
            foreach (var (t, actie) in knoppen)
            {
                int w = TextRenderer.MeasureText(t, JohanTheme.Font(13F, FontStyle.Bold)).Width + S(32);
                Knop(vak, x, w, t, actie);
                x += w + S(8);
            }
            verversers.Add(() => { stip.BackColor = kleur(); stip.Invalidate(); lbl.Text = tekst(); });
        }

        // Text value: a wide button showing the value, a tap opens the keyboard (FormTekst).
        // maskeren = true shows dots (passwords). Lower case start: addresses and names are case sensitive.
        protected void RijTekstInvoer(Panel kaart, string label, Func<string> lees, Action<string> schrijf, string hint = null, bool maskeren = false)
        {
            var vak = Rij(kaart, label, hint);
            var b = Knop(vak, 0, S(420), "", () =>
            {
                string nieuw = FormTekst.Vraag(this, label, lees(), 80, false);
                if (nieuw != null) schrijf(nieuw);
            });
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = new Padding(S(12), 0, 0, 0);
            b.Font = JohanTheme.Font(13F);
            verversers.Add(() =>
            {
                string v = lees() ?? "";
                b.Text = v.Length == 0 ? "leeg" : (maskeren ? new string('•', v.Length) : v);
                b.ForeColor = v.Length == 0 ? JohanTheme.Muted : JohanTheme.Text;
            });
        }

        // Plain text on the right (refreshed), for information
        protected void RijTekst(Panel kaart, string label, Func<string> tekst, string hint = null)
        {
            var vak = Rij(kaart, label, hint);
            var lbl = new Label { Font = JohanTheme.Font(13F), ForeColor = JohanTheme.Muted, AutoSize = false, Bounds = new Rectangle(0, 0, S(520), S(62)), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            vak.Controls.Add(lbl);
            verversers.Add(() => lbl.Text = tekst());
        }

        // ---- applying -------------------------------------------------------------------------

        // Save everything and let AgOpenGPS pick it up, the way FormConfig does on closing.
        // werktuig = true also rebuilds the tool (section layout, textures).
        protected void Toepassen(bool werktuig = false)
        {
            try
            {
                Settings.Default.Save();
                VehicleSettings.Default.Save();
                ToolSettings.Default.Save();
                if (werktuig) mf.tool = new CTool(mf);
                mf.LoadSettings();
                if (werktuig) mf.SetVehicleTextures();
                mf.SendSettings();
            }
            catch (Exception ex)
            {
                Log.EventWriter("Instellingen: toepassen mislukt: " + ex.Message);
                mf.TimedMessageBox(3000, "Instellingen", "Opslaan mislukt: " + ex.Message);
            }
        }
    }
}
