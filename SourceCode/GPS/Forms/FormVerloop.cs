using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using AgLibrary.Johan;
using AgLibrary.Logging;

namespace AgOpenGPS
{
    // Johan fork: "Verloop maken". Lines that turn gradually from one line to another line or to the
    // far edge of the field (a wedge), so every pass gets a little overlap instead of one pass a lot.
    // Rule (from the trial-field design): the first pass is the chosen line itself, the last pass lies
    // half a working width inside the far edge (or is the other line); in between equal steps, with
    // n = ceil(largest distance / working width), so nothing is left between the passes.
    // The new lines are ordinary tracks named "Verloop 1, 2, 3", stored in TrackLines.txt.
    public class FormVerloop : Form
    {
        // above this much overlap per pass the page advises straight passes with the wedge as headland
        public const double OverlapGrens = 1.0;

        private readonly FormGPS mf;
        private readonly List<int> lijnen = new List<int>();   // visible track indexes
        private int van, naar = -1;                             // naar -1 = the edge of the field
        private double breedte;
        private Uitkomst uit;

        private Panel kaart;
        private JohanRoundButton btnVan, btnNaar, btnBreedte, btnMaak;
        private Label lblUitkomst, lblUitleg;
        private Panel blok;

        private static int S(int px) => JohanTheme.S(px);

        public FormVerloop(FormGPS formGPS)
        {
            mf = formGPS;
            Name = "FormVerloop";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = JohanTheme.Bg;
            ForeColor = JohanTheme.Text;
            Font = JohanTheme.Font(12F);
            ShowInTaskbar = false;
            Bounds = Screen.FromControl(mf).Bounds;

            for (int i = 0; i < mf.trk.gArr.Count; i++)
            {
                var t = mf.trk.gArr[i];
                if (t.isVisible && (t.mode == TrackMode.AB || t.mode == TrackMode.Curve)) lijnen.Add(i);
            }
            van = lijnen.Contains(mf.trk.idx) ? mf.trk.idx : (lijnen.Count > 0 ? lijnen[0] : -1);
            breedte = Math.Round(Math.Max(0.5, mf.tool.width - mf.tool.overlap), 2);

            BuildLayout();
            Herreken();
        }

        // ---------------------------------------------------------------- layout

        private JohanRoundButton Knop(Rectangle r, string tekst, Action actie, Color? kleur = null)
        {
            var b = new JohanRoundButton
            {
                Bounds = r,
                Text = tekst,
                BackColor = kleur ?? JohanTheme.Panel,
                ForeColor = kleur.HasValue ? Color.White : JohanTheme.Text,
                FlatStyle = FlatStyle.Flat,
                Font = JohanTheme.Font(13F, FontStyle.Bold)
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (s, e) => actie();
            Controls.Add(b);
            return b;
        }

        private Label Tekst(Rectangle r, string t, float grootte, FontStyle stijl = FontStyle.Regular, Color? kleur = null)
        {
            var l = new Label { Bounds = r, Text = t, Font = JohanTheme.Font(grootte, stijl), ForeColor = kleur ?? JohanTheme.Text, AutoSize = false, BackColor = Color.Transparent };
            Controls.Add(l);
            return l;
        }

        private void BuildLayout()
        {
            int pad = S(28), rechtsB = S(440), gap = S(14);
            Tekst(new Rectangle(pad, S(20), Width - 2 * pad, S(44)), "Verloop maken", 22F, FontStyle.Bold);
            Tekst(new Rectangle(pad, S(64), Width - 2 * pad, S(28)), "De lijnen draaien geleidelijk mee van de ene kant naar de andere. Elke gang een beetje overlap, in plaats van één gang veel.", 11F, FontStyle.Regular, JohanTheme.Muted);

            int top = S(104), onder = Height - S(110);
            kaart = new Panel { Bounds = new Rectangle(pad, top, Width - 2 * pad - rechtsB - gap, onder - top), BackColor = JohanTheme.FieldGround };
            typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(kaart, true, null);
            kaart.Paint += TekenKaart;
            Controls.Add(kaart);

            int x = Width - pad - rechtsB, y = top, bw = rechtsB, bh = S(64);
            Tekst(new Rectangle(x, y, bw, S(28)), "Van lijn", 11F, FontStyle.Regular, JohanTheme.Muted); y += S(30);
            btnVan = Knop(new Rectangle(x, y, bw, bh), "", () => { van = Volgende(van, false); Herreken(); }); y += bh + gap;
            Tekst(new Rectangle(x, y, bw, S(28)), "Naar lijn of rand", 11F, FontStyle.Regular, JohanTheme.Muted); y += S(30);
            btnNaar = Knop(new Rectangle(x, y, bw, bh), "", () => { naar = Volgende(naar, true); Herreken(); }); y += bh + gap;
            Tekst(new Rectangle(x, y, bw, S(28)), "Werkbreedte (van het werktuig: " + Getal(Math.Max(0.5, mf.tool.width - mf.tool.overlap)) + " m)", 11F, FontStyle.Regular, JohanTheme.Muted); y += S(30);
            btnBreedte = Knop(new Rectangle(x, y, bw, bh), "", () =>
            {
                breedte = FormGetal.Vraag(this, "Werkbreedte", "m", 0.5, 60, breedte, 2, btnBreedte);
                Herreken();
            });
            y += bh + S(22);

            blok = new Panel { Bounds = new Rectangle(x, y, bw, onder - y), BackColor = JohanTheme.Panel };
            Controls.Add(blok);
            lblUitkomst = new Label { Bounds = new Rectangle(S(16), S(12), bw - S(32), S(70)), Font = JohanTheme.Font(14F, FontStyle.Bold), ForeColor = JohanTheme.Text, BackColor = Color.Transparent };
            lblUitleg = new Label { Bounds = new Rectangle(S(16), S(84), bw - S(32), blok.Height - S(96)), Font = JohanTheme.Font(11F), ForeColor = JohanTheme.Text, BackColor = Color.Transparent };
            blok.Controls.Add(lblUitkomst);
            blok.Controls.Add(lblUitleg);

            Tekst(new Rectangle(pad, Height - S(84), Width - 2 * pad - S(560), S(60)), "De lijnen heten Verloop 1, 2, 3 en staan daarna gewoon in de lijnenlijst. De eerste is meteen gekozen.", 10.5F, FontStyle.Regular, JohanTheme.Muted);
            Knop(new Rectangle(Width - pad - S(540), Height - S(90), S(170), S(70)), "Terug", Close);
            btnMaak = Knop(new Rectangle(Width - pad - S(356), Height - S(90), S(356), S(70)), "Maak lijnen", Maak, JohanTheme.Green);
        }

        // test aid (FormGPS "--verloop-test"): choose the target by name ("rand" = the edge), then make
        public void Proef(string naarNaam)
        {
            naar = -1;
            foreach (int i in lijnen) if (i != van && mf.trk.gArr[i].name == naarNaam) naar = i;
            Herreken();
        }

        public void ProefMaak() => Maak();

        // cycle through the lines; for "naar" -1 (the edge) is part of the cycle and "van" is skipped
        private int Volgende(int huidig, bool metRand)
        {
            var keuzes = new List<int>();
            if (metRand) keuzes.Add(-1);
            foreach (int i in lijnen) if (!metRand || i != van) keuzes.Add(i);
            if (keuzes.Count == 0) return huidig;
            int k = keuzes.IndexOf(huidig);
            return keuzes[(k + 1) % keuzes.Count];
        }

        private static string Getal(double v) => v.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

        // ---------------------------------------------------------------- compute and show

        private void Herreken()
        {
            if (naar == van) naar = -1;
            btnVan.Text = van >= 0 ? mf.trk.gArr[van].name + "   ›" : "Geen lijn";
            btnNaar.Text = (naar >= 0 ? mf.trk.gArr[naar].name : "Rand van het perceel") + "   ›";
            btnBreedte.Text = Getal(breedte) + " m";

            uit = null;
            string fout = null;
            if (mf.bnd.bndList.Count == 0) fout = "Dit perceel heeft nog geen grens. Verloop rekent tot de rand, zet eerst de grens.";
            else if (van < 0) fout = "Er is nog geen lijn. Maak eerst de lijn langs de rechte kant.";
            else uit = Reken(mf, mf.trk.gArr[van], naar >= 0 ? mf.trk.gArr[naar] : null, breedte, out fout);

            if (uit == null)
            {
                blok.BackColor = JohanTheme.Panel;
                lblUitkomst.Text = "Geen verloop mogelijk";
                lblUitleg.Text = fout ?? "";
                btnMaak.Enabled = false;
                btnMaak.Text = "Maak lijnen";
            }
            else
            {
                bool teVeel = uit.MaxOverlap > OverlapGrens;
                string bereik = "van " + Cm(uit.MinOverlap) + " tot " + Cm(uit.MaxOverlap);
                blok.BackColor = teVeel ? Color.FromArgb(69, 42, 10) : Color.FromArgb(20, 60, 40);
                if (teVeel)
                {
                    lblUitkomst.Text = "Te veel overlap";
                    lblUitleg.Text = "Tot " + Cm(uit.MaxOverlap) + " per gang aan de smalle kant. Dat is meer dan " + Getal(OverlapGrens) + " m.\n\nBeter: rechte gangen langs " + mf.trk.gArr[van].name + " en de schuine kant als kopakker. Toch maken kan.";
                    btnMaak.Text = "Toch " + uit.Aantal + " lijnen maken";
                }
                else
                {
                    lblUitkomst.Text = uit.Aantal + (uit.Aantal == 1 ? " lijn" : " lijnen");
                    lblUitleg.Text = "Overlap per gang " + bereik + ".\nEr blijft niets liggen tussen de gangen." + (naar < 0 ? "\nDe laatste gang ligt een halve werkbreedte binnen de rand." : "");
                    btnMaak.Text = "Maak " + uit.Aantal + (uit.Aantal == 1 ? " lijn" : " lijnen");
                }
                btnMaak.Enabled = uit.Aantal > 0;
            }
            kaart.Invalidate();
        }

        private static string Cm(double m) => m < 1 ? Math.Round(Math.Max(0, m) * 100) + " cm" : Getal(Math.Round(m, 1)) + " m";

        // ---------------------------------------------------------------- the calculation

        public class Uitkomst
        {
            public List<vec2> Start = new List<vec2>();     // centre of the first pass, inside the field
            public List<vec2> Richting = new List<vec2>();  // unit vector per station towards the other side
            public List<double> Afstand = new List<double>(); // distance per station to the last pass
            public int Stappen;                              // n: steps between first and last pass
            public int Aantal;                               // new lines to make
            public double MinOverlap, MaxOverlap;

            public List<vec2> Lijn(int i)
            {
                var l = new List<vec2>(Start.Count);
                for (int k = 0; k < Start.Count; k++)
                {
                    double f = Afstand[k] * i / Stappen;
                    l.Add(new vec2(Start[k].easting + Richting[k].easting * f, Start[k].northing + Richting[k].northing * f));
                }
                return l;
            }
        }

        // the centre of the pass a track stands for: the reference line moved half a pass to the right
        // (AgOpenGPS keeps the reference on the edge between passes), plus any nudge
        private static List<vec2> Midden(CTrk t, double half)
        {
            var pts = new List<vec2>();
            double d = half + t.nudgeDistance;
            if (t.mode == TrackMode.AB)
            {
                double h = t.heading, re = Math.Sin(h + glm.PIBy2), rn = Math.Cos(h + glm.PIBy2);
                for (double s = -2000; s <= 2000; s += 1.0)
                    pts.Add(new vec2(t.ptA.easting + Math.Sin(h) * s + re * d, t.ptA.northing + Math.Cos(h) * s + rn * d));
            }
            else
            {
                foreach (var p in t.curvePts)
                    pts.Add(new vec2(p.easting + Math.Sin(p.heading + glm.PIBy2) * d, p.northing + Math.Cos(p.heading + glm.PIBy2) * d));
            }
            return pts;
        }

        // ray o + t*(dx,dy) against segment a-b; t > 0, sinA = sine of the angle between ray and segment
        private static bool Snij(vec2 o, double dx, double dy, double ae, double an, double be, double bn, out double t, out double sinA)
        {
            t = 0; sinA = 0;
            double ex = be - ae, ey = bn - an;
            double den = dx * ey - dy * ex;
            if (Math.Abs(den) < 1e-9) return false;
            double ax = ae - o.easting, ay = an - o.northing;
            t = (ax * ey - ay * ex) / den;
            double u = (ax * dy - ay * dx) / den;
            if (u < 0 || u > 1 || t <= 0.05) return false;
            sinA = Math.Abs(den) / Math.Sqrt(ex * ex + ey * ey);
            return true;
        }

        public static Uitkomst Reken(FormGPS mf, CTrk vanLijn, CTrk naarLijn, double w, out string fout)
        {
            fout = null;
            double half = 0.5 * (mf.tool.width - mf.tool.overlap);
            var fence = mf.bnd.bndList[0];

            // 1. the first pass, clipped to the longest stretch inside the field
            var alle = Midden(vanLijn, half);
            List<vec2> start = new List<vec2>(), run = new List<vec2>();
            foreach (var p in alle)
            {
                if (fence.fenceLineEar.IsPointInPolygon(p)) run.Add(p);
                else { if (run.Count > start.Count) start = run; run = new List<vec2>(); }
            }
            if (run.Count > start.Count) start = run;
            if (start.Count < 10) { fout = "De lijn " + vanLijn.name + " ligt niet (lang genoeg) binnen de grens."; return null; }

            // direction per station: perpendicular to the line, to the right
            var rechts = new List<vec2>();
            for (int k = 0; k < start.Count; k++)
            {
                var a = start[Math.Max(0, k - 1)]; var b = start[Math.Min(start.Count - 1, k + 1)];
                double h = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
                rechts.Add(new vec2(Math.Sin(h + glm.PIBy2), Math.Cos(h + glm.PIBy2)));
            }

            List<vec2> doel = naarLijn != null ? Midden(naarLijn, half) : null;
            var fl = fence.fenceLine;

            // distance per station along the perpendicular, to the other line or to the edge minus half a width
            Func<int, List<double>> afstanden = kant =>
            {
                var res = new List<double>();
                for (int k = 0; k < start.Count; k++)
                {
                    double dx = rechts[k].easting * kant, dy = rechts[k].northing * kant;
                    double best = double.MaxValue, bestSin = 1;
                    if (doel != null)
                    {
                        for (int j = 0; j < doel.Count - 1; j++)
                            if (Snij(start[k], dx, dy, doel[j].easting, doel[j].northing, doel[j + 1].easting, doel[j + 1].northing, out double t, out double sa) && t < best) best = t;
                    }
                    else
                    {
                        for (int j = 0; j < fl.Count; j++)
                        {
                            var a = fl[j]; var b = fl[(j + 1) % fl.Count];
                            if (Snij(start[k], dx, dy, a.easting, a.northing, b.easting, b.northing, out double t, out double sa) && t < best) { best = t; bestSin = sa; }
                        }
                        if (best < double.MaxValue) best -= 0.5 * w / Math.Max(bestSin, 0.25);
                    }
                    res.Add(best < double.MaxValue ? best : double.NaN);
                }
                return res;
            };

            // pick the side: the one that reaches the other line, or towards the wider part of the field
            var rechtsAf = afstanden(1); var linksAf = afstanden(-1);
            Func<List<double>, double> score = l => { int n = 0; double s = 0; foreach (var v in l) if (!double.IsNaN(v) && v > 0.05) { n++; s += v; } return n == 0 ? 0 : n * 1e6 + s; };
            int zijde = score(rechtsAf) >= score(linksAf) ? 1 : -1;
            var afst = zijde == 1 ? rechtsAf : linksAf;

            // keep the longest stretch where there is something to fill
            int bestBegin = 0, bestLen = 0, begin = -1;
            for (int k = 0; k <= afst.Count; k++)
            {
                bool ok = k < afst.Count && !double.IsNaN(afst[k]) && afst[k] > 0.05;
                if (ok && begin < 0) begin = k;
                if (!ok && begin >= 0) { if (k - begin > bestLen) { bestLen = k - begin; bestBegin = begin; } begin = -1; }
            }
            if (bestLen < 10)
            {
                fout = naarLijn != null ? "De lijnen " + vanLijn.name + " en " + naarLijn.name + " liggen niet naast elkaar binnen de grens." : "Vanaf " + vanLijn.name + " is er geen ruimte tot de rand.";
                return null;
            }

            var u = new Uitkomst();
            double max = 0;
            for (int k = bestBegin; k < bestBegin + bestLen; k++)
            {
                u.Start.Add(start[k]);
                u.Richting.Add(new vec2(rechts[k].easting * zijde, rechts[k].northing * zijde));
                u.Afstand.Add(afst[k]);
                max = Math.Max(max, afst[k]);
            }
            u.Stappen = Math.Max(1, (int)Math.Ceiling(max / w - 1e-6));
            u.Aantal = naarLijn != null ? u.Stappen - 1 : u.Stappen;   // the other line already exists
            if (u.Aantal < 1) { fout = "De lijnen liggen al binnen een werkbreedte van elkaar, er hoeft niets tussen."; return null; }

            u.MinOverlap = double.MaxValue; u.MaxOverlap = 0;
            foreach (var d in u.Afstand)
            {
                double o = w - d / u.Stappen;
                u.MinOverlap = Math.Min(u.MinOverlap, o);
                u.MaxOverlap = Math.Max(u.MaxOverlap, o);
            }
            u.MinOverlap = Math.Max(0, u.MinOverlap);
            return u;
        }

        // ---------------------------------------------------------------- make the tracks

        private void Maak()
        {
            if (uit == null || uit.Aantal < 1) return;
            double half = 0.5 * (mf.tool.width - mf.tool.overlap);

            // continue the numbering when there are Verloop lines already
            int nr = 1;
            foreach (var t in mf.trk.gArr)
                if (t.name != null && t.name.StartsWith("Verloop ") && int.TryParse(t.name.Substring(8), out int k) && k >= nr) nr = k + 1;

            int eerste = mf.trk.gArr.Count;
            for (int i = 1; i <= uit.Aantal; i++)
            {
                var c = uit.Lijn(i);
                var trk = MaakTrack(mf, c, half);
                if (trk == null) continue;
                trk.name = "Verloop " + (nr++);
                mf.trk.gArr.Add(trk);
            }
            if (mf.trk.gArr.Count == eerste) { lblUitleg.Text = "Het maken is mislukt."; return; }

            mf.FileSaveTracks();
            Log.EventWriter("Johan flow: Verloop made: " + (mf.trk.gArr.Count - eerste) + " lines from " + mf.trk.gArr[van].name + " to " + (naar >= 0 ? mf.trk.gArr[naar].name : "edge") + ", width " + breedte.ToString(CultureInfo.InvariantCulture));
            mf.JohanKiesLijn(eerste);
            mf.TimedMessageBox(2500, "Verloop", (mf.trk.gArr.Count - eerste) + " lijnen gemaakt, Verloop " + (nr - (mf.trk.gArr.Count - eerste)) + " is gekozen");
            Close();
        }

        // centre line c becomes a track whose first pass (AgOpenGPS: reference + half a pass to the right)
        // lies exactly on c. Straight lines become AB lines, the rest curves.
        internal static CTrk MaakTrack(FormGPS mf, List<vec2> c, double half)
        {
            if (c.Count < 2) return null;
            vec2 a = c[0], b = c[c.Count - 1];
            double len = glm.Distance(a, b);
            if (len < 5) return null;
            double h = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
            if (h < 0) h += glm.twoPI;

            double maxAfw = 0;
            foreach (var p in c)
            {
                double afw = Math.Abs((p.easting - a.easting) * Math.Cos(h) - (p.northing - a.northing) * Math.Sin(h));
                maxAfw = Math.Max(maxAfw, afw);
            }

            double le = Math.Sin(h - glm.PIBy2) * half, ln = Math.Cos(h - glm.PIBy2) * half;
            if (maxAfw < 0.05)
            {
                return new CTrk
                {
                    mode = TrackMode.AB,
                    heading = h,
                    ptA = new vec2(a.easting + le, a.northing + ln),
                    ptB = new vec2(b.easting + le, b.northing + ln),
                    isVisible = true
                };
            }

            var pts = new List<vec3>();
            foreach (var p in c) pts.Add(new vec3(p.easting, p.northing, 0));
            CABCurve.CalculateHeadings(ref pts);
            var refPts = new List<vec3>();
            foreach (var p in pts)
                refPts.Add(new vec3(p.easting + Math.Sin(p.heading - glm.PIBy2) * half, p.northing + Math.Cos(p.heading - glm.PIBy2) * half, p.heading));
            CABCurve.MakePointMinimumSpacing(ref refPts, 1.6);
            CABCurve.CalculateHeadings(ref refPts);

            double x = 0, y = 0;
            foreach (var p in refPts) { x += Math.Cos(p.heading); y += Math.Sin(p.heading); }
            double gem = Math.Atan2(y, x);
            if (gem < 0) gem += glm.twoPI;

            var t = new CTrk
            {
                mode = TrackMode.Curve,
                heading = gem,
                ptA = new vec2(refPts[0].easting, refPts[0].northing),
                ptB = new vec2(refPts[refPts.Count - 1].easting, refPts[refPts.Count - 1].northing),
                isVisible = true
            };
            mf.curve.AddFirstLastPoints(ref refPts);
            CABCurve.CalculateHeadings(ref refPts);
            foreach (var p in refPts) t.curvePts.Add(p);
            return t;
        }

        // ---------------------------------------------------------------- the map

        private void TekenKaart(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (mf.bnd.bndList.Count == 0) return;
            var fl = mf.bnd.bndList[0].fenceLine;
            if (fl.Count < 3) return;

            double minE = double.MaxValue, maxE = double.MinValue, minN = double.MaxValue, maxN = double.MinValue;
            foreach (var p in fl) { minE = Math.Min(minE, p.easting); maxE = Math.Max(maxE, p.easting); minN = Math.Min(minN, p.northing); maxN = Math.Max(maxN, p.northing); }
            int m = S(30);
            double sc = Math.Min((kaart.Width - 2 * m) / Math.Max(1, maxE - minE), (kaart.Height - 2 * m) / Math.Max(1, maxN - minN));
            double ox = (kaart.Width - (maxE - minE) * sc) / 2, oy = (kaart.Height - (maxN - minN) * sc) / 2;
            Func<double, double, PointF> P = (east, north) => new PointF((float)(ox + (east - minE) * sc), (float)(kaart.Height - oy - (north - minN) * sc));

            var rand = new PointF[fl.Count];
            for (int i = 0; i < fl.Count; i++) rand[i] = P(fl[i].easting, fl[i].northing);
            using (var pen = new Pen(Color.White, S(2))) g.DrawPolygon(pen, rand);

            Color cyaan = Color.FromArgb(34, 211, 238);
            if (uit != null)
            {
                // overlap: each pass drawn as a translucent band the width of the implement
                float band = (float)Math.Max(1, breedte * sc);
                using (var bandPen = new Pen(Color.FromArgb(70, 245, 158, 11), band) { LineJoin = LineJoin.Round })
                    for (int i = 0; i <= uit.Stappen; i++) Teken(g, bandPen, uit.Lijn(i), P);
                using (var dun = new Pen(Color.FromArgb(230, 255, 255, 255), Math.Max(1, S(1))))
                    for (int i = 1; i < uit.Stappen; i++) Teken(g, dun, uit.Lijn(i), P);
                using (var dik = new Pen(cyaan, S(4)))
                {
                    Teken(g, dik, uit.Lijn(0), P);
                    Teken(g, dik, uit.Lijn(uit.Stappen), P);
                }
            }
            else if (van >= 0)
            {
                // no result: still show the chosen line
                var alle = Midden(mf.trk.gArr[van], 0.5 * (mf.tool.width - mf.tool.overlap));
                var binnen = new List<vec2>();
                foreach (var p in alle) if (mf.bnd.bndList[0].fenceLineEar.IsPointInPolygon(p)) binnen.Add(p);
                using (var dik = new Pen(cyaan, S(4))) Teken(g, dik, binnen, P);
            }

            using (var f = JohanTheme.Font(10F))
            using (var br = new SolidBrush(JohanTheme.Text))
                g.DrawString("cyaan: begin en eind    wit: verlooplijn    oranje: werkbreedte, donkerder = overlap", f, br, S(12), kaart.Height - S(30));
        }

        private static void Teken(Graphics g, Pen pen, List<vec2> l, Func<double, double, PointF> P)
        {
            if (l.Count < 2) return;
            var pts = new PointF[l.Count];
            for (int i = 0; i < l.Count; i++) pts[i] = P(l[i].easting, l[i].northing);
            g.DrawLines(pen, pts);
        }
    }
}
