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
    // Johan fork: "Nieuwe lijn". Make a line from the field boundary instead of driving A and B.
    // The boundary is split into sides (simplified with Douglas-Peucker, neighbouring pieces that turn
    // less than KnikGraden merged); sides shorter than MinLengte are left out. A straight side becomes an
    // AB line, a bent side a curve; either way the first pass lies half a working width inside the edge.
    // "Zelf rijden (A en B)" closes this page and opens the old A-B flow (FormLijn).
    public class FormLijnGrens : Form
    {
        public const double MinLengte = 30.0;   // m, shorter sides are not offered
        private const double Vereenvoudig = 0.75; // m, Douglas-Peucker tolerance
        private const double KnikGraden = 25.0;   // a turn sharper than this starts a new side
        private const double RechtGrens = 1.0;    // m off the chord: still a straight side

        public class Kant
        {
            public List<vec2> Punten = new List<vec2>();  // the boundary points of this side, in fence order
            public double Lengte;
            public bool Recht;
            public string Naam;
        }

        public bool ZelfRijden { get; private set; }

        private readonly FormGPS mf;
        private readonly List<Kant> kanten;
        private readonly double half;
        private int keuze = -1;

        private Panel kaart;
        private JohanRoundButton btnKant, btnMaak;
        private Label lblUitkomst, lblUitleg;
        private Func<double, double, PointF> naarScherm;
        private Func<PointF, vec2> naarVeld;

        private static int S(int px) => JohanTheme.S(px);

        public FormLijnGrens(FormGPS formGPS)
        {
            mf = formGPS;
            Name = "FormLijnGrens";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = JohanTheme.Bg;
            ForeColor = JohanTheme.Text;
            Font = JohanTheme.Font(12F);
            ShowInTaskbar = false;
            Bounds = Screen.FromControl(mf).Bounds;

            half = 0.5 * Math.Max(0.5, mf.tool.width - mf.tool.overlap);
            kanten = mf.bnd.bndList.Count > 0 ? Kanten(mf.bnd.bndList[0].fenceLine) : new List<Kant>();

            // start on the longest straight side, else the longest side
            for (int i = 0; i < kanten.Count; i++)
                if (keuze < 0 || (kanten[i].Recht && !kanten[keuze].Recht) || (kanten[i].Recht == kanten[keuze].Recht && kanten[i].Lengte > kanten[keuze].Lengte)) keuze = i;

            BuildLayout();
            Ververs();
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
            Tekst(new Rectangle(pad, S(20), Width - 2 * pad, S(44)), "Nieuwe lijn", 22F, FontStyle.Bold);
            Tekst(new Rectangle(pad, S(64), Width - 2 * pad, S(28)), "Kies een kant van het perceel. De eerste gang komt een halve werkbreedte binnen de grens. Tik op de kaart of op de knop rechts.", 11F, FontStyle.Regular, JohanTheme.Muted);

            int top = S(104), onder = Height - S(110);
            kaart = new Panel { Bounds = new Rectangle(pad, top, Width - 2 * pad - rechtsB - gap, onder - top), BackColor = JohanTheme.FieldGround };
            typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(kaart, true, null);
            kaart.Paint += TekenKaart;
            kaart.MouseUp += (s, e) => KiesOpKaart(e.Location);
            Controls.Add(kaart);

            int x = Width - pad - rechtsB, y = top, bw = rechtsB, bh = S(64);
            Tekst(new Rectangle(x, y, bw, S(28)), "Langs de kant", 11F, FontStyle.Regular, JohanTheme.Muted); y += S(30);
            btnKant = Knop(new Rectangle(x, y, bw, bh), "", () => { if (kanten.Count > 0) { keuze = (keuze + 1) % kanten.Count; Ververs(); } });
            y += bh + S(22);

            var blok = new Panel { Bounds = new Rectangle(x, y, bw, S(220)), BackColor = JohanTheme.Panel };
            Controls.Add(blok);
            lblUitkomst = new Label { Bounds = new Rectangle(S(16), S(12), bw - S(32), S(40)), Font = JohanTheme.Font(14F, FontStyle.Bold), ForeColor = JohanTheme.Text, BackColor = Color.Transparent };
            lblUitleg = new Label { Bounds = new Rectangle(S(16), S(56), bw - S(32), S(150)), Font = JohanTheme.Font(11F), ForeColor = JohanTheme.Text, BackColor = Color.Transparent };
            blok.Controls.Add(lblUitkomst);
            blok.Controls.Add(lblUitleg);
            y += S(220) + S(22);

            Tekst(new Rectangle(x, y, bw, S(28)), "Of zelf een lijn rijden", 11F, FontStyle.Regular, JohanTheme.Muted); y += S(30);
            Knop(new Rectangle(x, y, bw, bh), "Zelf rijden (A en B)", () => { ZelfRijden = true; Close(); });

            Knop(new Rectangle(Width - pad - S(540), Height - S(90), S(170), S(70)), "Terug", Close);
            btnMaak = Knop(new Rectangle(Width - pad - S(356), Height - S(90), S(356), S(70)), "Maak lijn", Maak, JohanTheme.Green);
        }

        private static string Getal(double v) => Math.Round(v).ToString(CultureInfo.InvariantCulture);

        private void Ververs()
        {
            if (keuze < 0)
            {
                btnKant.Text = "Geen kant";
                lblUitkomst.Text = mf.bnd.bndList.Count == 0 ? "Nog geen grens" : "Geen lange kant";
                lblUitleg.Text = mf.bnd.bndList.Count == 0
                    ? "Dit perceel heeft nog geen grens. Rij zelf een lijn met A en B."
                    : "Geen kant van minstens " + Getal(MinLengte) + " m gevonden. Rij zelf een lijn met A en B.";
                btnMaak.Enabled = false;
                btnMaak.BackColor = JohanTheme.Bg;
                btnMaak.ForeColor = JohanTheme.Muted;
            }
            else
            {
                var k = kanten[keuze];
                btnKant.Text = k.Naam + "   ›";
                lblUitkomst.Text = k.Recht ? "Rechte lijn" : "Bochtlijn";
                lblUitleg.Text = Getal(k.Lengte) + " m lang" + (k.Recht ? ", recht: wordt een AB-lijn." : ", gebogen: de lijn volgt de grens.")
                    + "\nDe eerste gang ligt " + (half * 2).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + " m breed langs de grens."
                    + "\nDe lijn heet " + Naam(k) + ".";
                btnMaak.Enabled = true;
                btnMaak.BackColor = JohanTheme.Green;
                btnMaak.ForeColor = Color.White;
            }
            kaart.Invalidate();
        }

        private void KiesOpKaart(Point p)
        {
            if (naarVeld == null || kanten.Count == 0) return;
            vec2 v = naarVeld(p);
            int beste = -1;
            double bd = double.MaxValue;
            for (int i = 0; i < kanten.Count; i++)
            {
                var pts = kanten[i].Punten;
                for (int j = 0; j + 1 < pts.Count; j++)
                {
                    double d = AfstandTotStuk(v, pts[j], pts[j + 1]);
                    if (d < bd) { bd = d; beste = i; }
                }
            }
            if (beste >= 0) { keuze = beste; Ververs(); }
        }

        private static double AfstandTotStuk(vec2 p, vec2 a, vec2 b)
        {
            double dx = b.easting - a.easting, dy = b.northing - a.northing;
            double l2 = dx * dx + dy * dy;
            double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p.easting - a.easting) * dx + (p.northing - a.northing) * dy) / l2));
            double ex = a.easting + t * dx - p.easting, ey = a.northing + t * dy - p.northing;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        // ---------------------------------------------------------------- sides of the boundary

        public static List<Kant> Kanten(List<vec3> fence)
        {
            var uit = new List<Kant>();
            int n = fence.Count;
            if (n < 4) return uit;
            var p = new List<vec2>(n);
            foreach (var f in fence) p.Add(new vec2(f.easting, f.northing));

            // interior side: counter-clockwise (positive area) means the inside is on the left
            double opp = 0;
            for (int i = 0; i < n; i++) { var a = p[i]; var b = p[(i + 1) % n]; opp += a.easting * b.northing - b.easting * a.northing; }
            bool linksBinnen = opp > 0;

            // simplify the closed ring: split at point 0 and the point farthest from it
            int ver = 0;
            double vd = -1;
            for (int i = 1; i < n; i++) { double d = glm.Distance(p[0], p[i]); if (d > vd) { vd = d; ver = i; } }
            var hoeken = new SortedSet<int> { 0, ver };
            DP(p, 0, ver, hoeken);
            DP(p, ver, n, hoeken);   // index n stands for point 0 again
            hoeken.Remove(n);
            var h = new List<int>(hoeken);
            int m = h.Count;
            if (m < 3) return uit;

            // turn angle at every simplified corner
            Func<int, double> knik = k =>
            {
                vec2 a = p[h[(k - 1 + m) % m]], b = p[h[k]], c = p[h[(k + 1) % m]];
                double h1 = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
                double h2 = Math.Atan2(c.easting - b.easting, c.northing - b.northing);
                double d = Math.Abs(h2 - h1) % (2 * Math.PI);
                return (d > Math.PI ? 2 * Math.PI - d : d) * 180.0 / Math.PI;
            };

            // start at the sharpest corner so no side starts in the middle of a bend
            int start = 0;
            for (int k = 1; k < m; k++) if (knik(k) > knik(start)) start = k;

            int begin = start;
            for (int s = 1; s <= m; s++)
            {
                int k = (start + s) % m;
                if (s < m && knik(k) < KnikGraden) continue;
                var kant = new Kant();
                int i0 = h[begin], i1 = h[k];
                for (int i = i0; ; i = (i + 1) % n)
                {
                    kant.Punten.Add(p[i]);
                    if (i == i1) break;
                }
                for (int j = 1; j < kant.Punten.Count; j++) kant.Lengte += glm.Distance(kant.Punten[j - 1], kant.Punten[j]);
                vec2 a = kant.Punten[0], b = kant.Punten[kant.Punten.Count - 1];
                double koorde = glm.Distance(a, b);
                double maxAfw = 0;
                if (koorde > 0.01)
                    foreach (var q in kant.Punten)
                        maxAfw = Math.Max(maxAfw, Math.Abs((q.easting - a.easting) * (b.northing - a.northing) - (q.northing - a.northing) * (b.easting - a.easting)) / koorde);
                kant.Recht = maxAfw <= RechtGrens;

                // name from the outward direction of the chord
                double dx = b.easting - a.easting, dy = b.northing - a.northing;
                double ux = linksBinnen ? dy : -dy, uy = linksBinnen ? -dx : dx;   // outward normal
                double kompas = Math.Atan2(ux, uy) * 180.0 / Math.PI;
                if (kompas < 0) kompas += 360;
                string[] namen = { "Noordkant", "Noordoostkant", "Oostkant", "Zuidoostkant", "Zuidkant", "Zuidwestkant", "Westkant", "Noordwestkant" };
                kant.Naam = namen[(int)Math.Round(kompas / 45.0) % 8];

                if (kant.Lengte >= MinLengte) uit.Add(kant);
                begin = k;
            }

            // the same compass name twice: number them
            var teller = new Dictionary<string, int>();
            foreach (var k in uit) teller[k.Naam] = teller.TryGetValue(k.Naam, out int c) ? c + 1 : 1;
            var nr = new Dictionary<string, int>();
            foreach (var k in uit)
                if (teller[k.Naam] > 1) { nr[k.Naam] = nr.TryGetValue(k.Naam, out int c) ? c + 1 : 1; k.Naam += " " + nr[k.Naam]; }
            // order the points so the inside of the field is always on the left (Midden relies on it)
            foreach (var k in uit) if (!linksBinnen) k.Punten.Reverse();
            return uit;
        }

        private static void DP(List<vec2> p, int a, int b, SortedSet<int> hoeken)
        {
            int n = p.Count;
            if (b - a < 2) return;
            vec2 pa = p[a % n], pb = p[b % n];
            double dx = pb.easting - pa.easting, dy = pb.northing - pa.northing, l = Math.Sqrt(dx * dx + dy * dy);
            int beste = -1;
            double bd = 0;
            for (int i = a + 1; i < b; i++)
            {
                var q = p[i % n];
                double d = l < 1e-6 ? glm.Distance(q, pa) : Math.Abs((q.easting - pa.easting) * dy - (q.northing - pa.northing) * dx) / l;
                if (d > bd) { bd = d; beste = i; }
            }
            if (beste < 0 || bd <= Vereenvoudig) return;
            hoeken.Add(beste);
            DP(p, a, beste, hoeken);
            DP(p, beste, b, hoeken);
        }

        // centre of the first pass: the side moved half a working width inwards (inside is on the left,
        // see the Reverse at the end of Kanten)
        public static List<vec2> Midden(Kant k, double half)
        {
            var uit = new List<vec2>();
            var pts = k.Punten;
            if (k.Recht)
            {
                vec2 a = pts[0], b = pts[pts.Count - 1];
                double h = Math.Atan2(b.easting - a.easting, b.northing - a.northing);
                double le = Math.Sin(h - glm.PIBy2) * half, ln = Math.Cos(h - glm.PIBy2) * half;
                uit.Add(new vec2(a.easting + le, a.northing + ln));
                uit.Add(new vec2(b.easting + le, b.northing + ln));
                return uit;
            }
            for (int i = 0; i < pts.Count; i++)
            {
                vec2 v = pts[Math.Max(0, i - 1)], w = pts[Math.Min(pts.Count - 1, i + 1)];
                double h = Math.Atan2(w.easting - v.easting, w.northing - v.northing);
                uit.Add(new vec2(pts[i].easting + Math.Sin(h - glm.PIBy2) * half, pts[i].northing + Math.Cos(h - glm.PIBy2) * half));
            }
            return uit;
        }

        private string Naam(Kant k)
        {
            string naam = k.Naam;
            int nr = 2;
            while (mf.trk.gArr.Exists(t => t.name == naam)) naam = k.Naam + " " + (nr++);
            return naam;
        }

        // ---------------------------------------------------------------- make

        private void Maak()
        {
            if (keuze < 0) return;
            var k = kanten[keuze];
            var c = Midden(k, half);
            if (!k.Recht)
            {
                // keep the part of the offset curve that is inside the field
                var binnen = new List<vec2>();
                foreach (var q in c) if (mf.bnd.bndList[0].fenceLineEar.IsPointInPolygon(q)) binnen.Add(q);
                if (binnen.Count >= 2) c = binnen;
            }
            var trk = FormVerloop.MaakTrack(mf, c, half);
            if (trk == null) { lblUitleg.Text = "Het maken is mislukt."; return; }
            trk.name = Naam(k);
            mf.trk.gArr.Add(trk);
            mf.FileSaveTracks();
            Log.EventWriter("Johan flow: line from boundary: " + trk.name + ", " + (k.Recht ? "AB" : "curve") + ", " + Math.Round(k.Lengte) + " m");
            mf.JohanKiesLijn(mf.trk.gArr.Count - 1);
            mf.TimedMessageBox(2000, "Nieuwe lijn", trk.name + " is gemaakt en gekozen");
            Close();
        }

        // test aid (FormGPS "--lijngrens-test <png>"): write the page, then make the line on the chosen side
        public void ProefMaak() => Maak();
        // "knop" presses "Langs de kant" once; any other text taps the map on the middle of the side with that name
        public void ProefKies(string wat)
        {
            if (wat == "knop") { btnKant.PerformClick(); return; }
            var k = kanten.Find(x => x.Naam == wat);
            if (k == null || naarScherm == null) return;
            var mid = k.Punten[k.Punten.Count / 2];
            var sp = naarScherm(mid.easting, mid.northing);
            KiesOpKaart(new Point((int)sp.X, (int)sp.Y));
        }
        public string ProefTekst()
        {
            var parts = new List<string>();
            foreach (var k in kanten) parts.Add(k.Naam + " " + Math.Round(k.Lengte) + " m " + (k.Recht ? "recht" : "bocht"));
            return string.Join("; ", parts) + " | gekozen: " + (keuze >= 0 ? kanten[keuze].Naam : "geen");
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
            int m = S(40);
            double sc = Math.Min((kaart.Width - 2 * m) / Math.Max(1, maxE - minE), (kaart.Height - 2 * m) / Math.Max(1, maxN - minN));
            double ox = (kaart.Width - (maxE - minE) * sc) / 2, oy = (kaart.Height - (maxN - minN) * sc) / 2;
            int hoogte = kaart.Height;
            naarScherm = (east, north) => new PointF((float)(ox + (east - minE) * sc), (float)(hoogte - oy - (north - minN) * sc));
            naarVeld = pt => new vec2(minE + (pt.X - ox) / sc, minN + (hoogte - oy - pt.Y) / sc);

            var rand = new PointF[fl.Count];
            for (int i = 0; i < fl.Count; i++) rand[i] = naarScherm(fl[i].easting, fl[i].northing);
            using (var pen = new Pen(Color.FromArgb(160, 255, 255, 255), S(2))) g.DrawPolygon(pen, rand);

            Color cyaan = Color.FromArgb(34, 211, 238);
            using (var f = JohanTheme.Font(10F, FontStyle.Bold))
            using (var br = new SolidBrush(JohanTheme.Text))
            using (var grijs = new Pen(Color.FromArgb(200, 148, 163, 184), S(5)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var dik = new Pen(cyaan, S(7)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                for (int i = 0; i < kanten.Count; i++)
                {
                    Teken(g, i == keuze ? dik : grijs, kanten[i].Punten);
                    var mid = kanten[i].Punten[kanten[i].Punten.Count / 2];
                    var sp = naarScherm(mid.easting, mid.northing);
                    var sz = g.MeasureString(kanten[i].Naam, f);
                    g.DrawString(kanten[i].Naam, f, br, sp.X - sz.Width / 2, sp.Y - sz.Height - S(8));
                }
            }

            if (keuze >= 0)
            {
                var c = Midden(kanten[keuze], half);
                using (var band = new Pen(Color.FromArgb(80, 245, 158, 11), (float)Math.Max(1, 2 * half * sc)) { LineJoin = LineJoin.Round })
                    Teken(g, band, c);
                using (var lijn = new Pen(Color.White, S(2)) { DashStyle = DashStyle.Dash })
                    Teken(g, lijn, c);
            }

            using (var f = JohanTheme.Font(10F))
            using (var br = new SolidBrush(JohanTheme.Text))
                g.DrawString("cyaan: gekozen kant    wit: de nieuwe lijn    oranje: eerste werkgang", f, br, S(12), kaart.Height - S(30));
        }

        private void Teken(Graphics g, Pen pen, List<vec2> l)
        {
            if (l.Count < 2) return;
            var pts = new PointF[l.Count];
            for (int i = 0; i < l.Count; i++) pts[i] = naarScherm(l[i].easting, l[i].northing);
            g.DrawLines(pen, pts);
        }
    }
}
