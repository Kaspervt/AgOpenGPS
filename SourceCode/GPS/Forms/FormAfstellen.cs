using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using AgLibrary.Johan;
using AgLibrary.Logging;
using AgOpenGPS.Properties;

namespace AgOpenGPS
{
    // Johan fork: "Afstellen". Two values the program learns while driving instead of Johan setting
    // them by hand: the wheel angle zero (Smart WAS from the core, learns on autosteer along a line)
    // and the roll zero (JohanRolLeren, learns from driving the same track there and back).
    // Learning runs in the background, so the page can be closed while driving and opened again.
    public class FormAfstellen : Form
    {
        private readonly FormGPS mf;
        private readonly Timer verversen = new Timer { Interval = 500 };

        private Label lblWasStatus, lblRolStatus;
        private Panel kaartWas, kaartRol;
        private JohanRoundButton btnWasStart, btnWasOvernemen, btnRolStart, btnRolOvernemen;

        private static int S(int px) => JohanTheme.S(px);

        public FormAfstellen(FormGPS formGPS)
        {
            mf = formGPS;
            Name = "FormAfstellen";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = JohanTheme.Bg;
            ForeColor = JohanTheme.Text;
            Font = JohanTheme.Font(12F);
            ShowInTaskbar = false;
            Bounds = Screen.FromControl(mf).Bounds;

            BuildLayout();
            Ververs();
            verversen.Tick += (s, e) => Ververs();
            verversen.Start();
            FormClosed += (s, e) => verversen.Stop();
        }

        // ---------------------------------------------------------------- layout

        private JohanRoundButton Knop(Control ouder, Rectangle r, string tekst, Action actie, Color? kleur = null)
        {
            var b = new JohanRoundButton
            {
                Bounds = r,
                Text = tekst,
                BackColor = kleur ?? JohanTheme.Bg,
                ForeColor = kleur.HasValue ? Color.White : JohanTheme.Text,
                FlatStyle = FlatStyle.Flat,
                Font = JohanTheme.Font(13F, FontStyle.Bold)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (s, e) => actie();
            ouder.Controls.Add(b);
            return b;
        }

        private static Label Tekst(Control ouder, Rectangle r, string t, float grootte, FontStyle stijl = FontStyle.Regular, Color? kleur = null)
        {
            var l = new Label { Bounds = r, Text = t, Font = JohanTheme.Font(grootte, stijl), ForeColor = kleur ?? JohanTheme.Text, AutoSize = false, BackColor = Color.Transparent };
            ouder.Controls.Add(l);
            return l;
        }

        private Panel Kaart(Rectangle r, string titel, string stappen, out Label status, out JohanRoundButton start, Action startActie, out JohanRoundButton overnemen, Action overnemenActie)
        {
            var p = new Panel { Bounds = r, BackColor = JohanTheme.Panel };
            Controls.Add(p);
            int pad = S(24), w = r.Width - 2 * pad;
            Tekst(p, new Rectangle(pad, S(20), w, S(40)), titel, 17F, FontStyle.Bold);
            Tekst(p, new Rectangle(pad, S(70), w, S(170)), stappen, 12F, FontStyle.Regular, JohanTheme.Muted);
            status = Tekst(p, new Rectangle(pad, S(250), w, r.Height - S(250) - S(120)), "", 15F, FontStyle.Bold);
            int bh = S(70), bw = (w - S(14)) / 2, by = r.Height - pad - bh;
            start = Knop(p, new Rectangle(pad, by, bw, bh), "Start", startActie);
            overnemen = Knop(p, new Rectangle(pad + bw + S(14), by, bw, bh), "Overnemen", overnemenActie, JohanTheme.Green);
            return p;
        }

        private void BuildLayout()
        {
            int pad = S(28), gap = S(20);
            Tekst(this, new Rectangle(pad, S(20), Width - 2 * pad, S(44)), "Afstellen", 22F, FontStyle.Bold);
            Tekst(this, new Rectangle(pad, S(64), Width - 2 * pad, S(28)), "Het programma leert deze twee waarden tijdens het rijden. Je kunt deze pagina sluiten en later terugkomen om over te nemen.", 11F, FontStyle.Regular, JohanTheme.Muted);

            int top = S(110), onder = Height - S(120), kw = (Width - 2 * pad - gap) / 2;
            kaartWas = Kaart(new Rectangle(pad, top, kw, onder - top), "Wielhoek recht vooruit",
                "1. Tik op Start.\n2. Rij een paar minuten met autosturen aan op een lijn, zo veel mogelijk rechtuit.\n3. Kom terug en tik op Overnemen.\n\nZo hoeft niemand de wielen met het oog recht te zetten.",
                out lblWasStatus, out btnWasStart, WasStartStop, out btnWasOvernemen, WasOvernemen);
            kaartRol = Kaart(new Rectangle(pad + kw + gap, top, kw, onder - top), "Hellingsensor (rol) op nul",
                "1. Tik op Start.\n2. Rij minstens 50 meter rechtuit, keer, en rij over hetzelfde spoor terug. Autosturen op een lijn helpt.\n3. Tik op Overnemen.\n\nEen helling telt heen en terug tegen elkaar weg; wat overblijft is de scheefstand van de sensor. Een vlakke plek zoeken hoeft niet.",
                out lblRolStatus, out btnRolStart, RolStartStop, out btnRolOvernemen, RolOvernemen);

            Knop(this, new Rectangle(Width - pad - S(220), Height - S(96), S(220), S(70)), "Klaar", Close, JohanTheme.Panel);
        }

        private static string Komma(double v, int d) => Math.Round(v, d).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture).Replace('.', ',');

        // ---------------------------------------------------------------- wheel angle (Smart WAS)

        private void WasStartStop()
        {
            if (mf.smartWAS.IsCollecting) mf.smartWAS.Stop();
            else { mf.smartWAS.Reset(); mf.smartWAS.Start(); }
            Ververs();
        }

        private void WasOvernemen()
        {
            if (!mf.smartWAS.HasValidCalibration) return;
            double graden = mf.smartWAS.RecommendedOffset;
            int counts = (int)Math.Round(graden * VehicleSettings.Default.setAS_countsPerDegree);
            // same safety limit as FormSteer: a large jump means something else is wrong
            if (Math.Abs(counts) > 50)
            {
                mf.TimedMessageBox(3500, "Wielhoek", "De correctie is te groot om zomaar over te nemen. Zet de wielen recht en gebruik Wielhoek nulstellen bij Sturen.");
                Log.EventWriter("Johan Afstellen: Smart WAS offset " + counts + " counts rejected");
                return;
            }
            VehicleSettings.Default.setAS_wasOffset += counts;
            mf.smartWAS.ApplyOffsetCorrection(graden);
            Opslaan();
            Log.EventWriter("Johan Afstellen: Smart WAS applied " + graden.ToString("F2", CultureInfo.InvariantCulture) + " deg (" + counts + " counts)");
            mf.TimedMessageBox(2500, "Wielhoek", "Overgenomen: " + Komma(graden, 1) + "°");
            Ververs();
        }

        // ---------------------------------------------------------------- roll

        private void RolStartStop()
        {
            var rl = mf.RolLeren;
            if (rl.Bezig) rl.Stop(); else rl.Start();
            Ververs();
        }

        private void RolOvernemen()
        {
            var u = mf.RolLeren.Laatste;
            if (!u.Klaar) return;
            double nieuw = mf.ahrs.rollZero + u.Afwijking;
            mf.ahrs.rollZero = nieuw;
            VehicleSettings.Default.setIMU_rollZero = nieuw;
            Opslaan();
            Log.EventWriter("Johan Afstellen: roll zero " + nieuw.ToString("F2", CultureInfo.InvariantCulture) + " (" + u.Paren + " pairs)");
            mf.TimedMessageBox(2500, "Hellingsensor", "Overgenomen: " + Komma(u.Afwijking, 1) + "°");
            mf.RolLeren.Start();   // the old samples hold the old zero
            Ververs();
        }

        private void Opslaan()
        {
            try
            {
                VehicleSettings.Default.Save();
                mf.LoadSettings();
                mf.SendSettings();
            }
            catch (Exception ex)
            {
                Log.EventWriter("Johan Afstellen: save failed: " + ex.Message);
                mf.TimedMessageBox(3000, "Afstellen", "Opslaan mislukt: " + ex.Message);
            }
        }

        // ---------------------------------------------------------------- status

        private void Ververs()
        {
            var w = mf.smartWAS;
            if (w.IsCollecting && w.HasValidCalibration)
            {
                int counts = (int)Math.Round(w.RecommendedOffset * VehicleSettings.Default.setAS_countsPerDegree);
                lblWasStatus.Text = "Voorstel: " + Komma(w.RecommendedOffset, 1) + "° (" + counts + " counts)\nZekerheid " + Math.Round(w.Confidence) + "%, " + w.SampleCount + " metingen";
                lblWasStatus.ForeColor = JohanTheme.Green;
            }
            else if (w.IsCollecting)
            {
                lblWasStatus.Text = "Leert mee: " + w.SampleCount + " metingen" + (w.SampleCount < 200 ? " (minstens 200)" : ", zekerheid nog " + Math.Round(w.Confidence) + "%") + "\nTelt alleen met autosturen aan, boven 2 km/u, dicht bij de lijn.";
                lblWasStatus.ForeColor = JohanTheme.Text;
            }
            else
            {
                lblWasStatus.Text = "Niet bezig. Nu: " + VehicleSettings.Default.setAS_wasOffset + " counts.";
                lblWasStatus.ForeColor = JohanTheme.Muted;
            }
            btnWasStart.Text = w.IsCollecting ? "Stoppen" : "Start";
            btnWasOvernemen.Enabled = w.IsCollecting && w.HasValidCalibration;

            var rl = mf.RolLeren;
            bool geenSensor = mf.ahrs.imuRoll == 88888;
            if (geenSensor && !rl.Bezig)
            {
                lblRolStatus.Text = "Er komt geen rol van de hellingsensor.";
                lblRolStatus.ForeColor = JohanTheme.Muted;
            }
            else if (rl.Bezig)
            {
                var u = rl.Laatste;
                if (u.Klaar)
                {
                    lblRolStatus.Text = "Voorstel: " + Komma(u.Afwijking, 1) + "° bij het nulpunt\nOp " + Math.Round(u.Onzeker, 2).ToString(CultureInfo.InvariantCulture).Replace('.', ',') + "° nauwkeurig, " + u.Paren + " plekken heen en terug";
                    lblRolStatus.ForeColor = JohanTheme.Green;
                }
                else if (u.Paren == 0)
                {
                    lblRolStatus.Text = "Leert mee: " + rl.Aantal + " metingen heen.\nNu keren en over hetzelfde spoor terugrijden.";
                    lblRolStatus.ForeColor = JohanTheme.Text;
                }
                else
                {
                    lblRolStatus.Text = "Leert mee: " + u.Paren + " plekken heen en terug" + (u.Paren < JohanRolLeren.MinParen ? " (minstens " + JohanRolLeren.MinParen + ")" : "") + "\nNu " + Komma(u.Afwijking, 1) + "°, nog niet zeker genoeg.";
                    lblRolStatus.ForeColor = JohanTheme.Text;
                }
            }
            else
            {
                lblRolStatus.Text = "Niet bezig. Nulpunt nu " + Komma(VehicleSettings.Default.setIMU_rollZero, 1) + "°.";
                lblRolStatus.ForeColor = JohanTheme.Muted;
            }
            btnRolStart.Text = rl.Bezig ? "Stoppen" : "Start";
            btnRolStart.Enabled = rl.Bezig || !geenSensor;
            btnRolOvernemen.Enabled = rl.Bezig && rl.Laatste.Klaar;

            // a disabled green button still reads as "go": only green when there is something to take over
            foreach (var b in new[] { btnWasOvernemen, btnRolOvernemen })
            {
                b.BackColor = b.Enabled ? JohanTheme.Green : JohanTheme.Bg;
                b.ForeColor = b.Enabled ? Color.White : JohanTheme.Muted;
            }
        }
    }
}
