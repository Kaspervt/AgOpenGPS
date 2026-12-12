using System;
using System.Drawing;
using System.Windows.Forms;
using AgLibrary.Logging;

namespace AgOpenGPS
{
    // Johan fork: the original AgOpenGPS windows (Configuration, Start nieuw perceel, Laad bestand)
    // were laid out for short English texts at 100 %. On the tablet (150 %, Dutch) labels and button
    // texts were cut off or ran over their neighbours (11-12). After the window is shown, every text
    // that does not fit its box gets a smaller font, down to 70 % of the original, instead of being cut.
    internal static class JohanPasTekst
    {
        public static void Koppel(Form f)
        {
            if (f == null || !Properties.Settings.Default.setDisplay_isDriverMode) return;
            f.Shown += (s, e) => Pas(f);
            // pages of a tab control are laid out when they are first shown
            foreach (Control c in Alle(f))
                if (c is TabControl tc) tc.SelectedIndexChanged += (s, e) => { if (tc.SelectedTab != null) Pas(tc.SelectedTab); };
        }

        // every window that opens, also the Johan pages and dialogs that are not coupled by hand: fit the
        // texts once it is visible and write what still does not fit to Logs\Johan-tekst.txt, straight away.
        // Then walking through the screens is enough to get the full list (11-12: clicking through with
        // UI Automation and screenshots took half an hour).
        private static readonly System.Collections.Generic.HashSet<Form> gezien = new System.Collections.Generic.HashSet<Form>();
        private static readonly System.Collections.Generic.HashSet<string> gemeld = new System.Collections.Generic.HashSet<string>();
        private static Timer wacht;

        public static void Overal()
        {
            if (wacht != null || !Properties.Settings.Default.setDisplay_isDriverMode) return;
            wacht = new Timer { Interval = 400 };
            wacht.Tick += (s, e) =>
            {
                try
                {
                    gezien.RemoveWhere(f => f.IsDisposed);
                    foreach (Form f in Application.OpenForms)
                    {
                        if (!f.Visible || f.Opacity < 1 || gezien.Contains(f)) continue;
                        gezien.Add(f);
                        Pas(f);
                        Controleer(f);
                        foreach (Control c in Alle(f))
                            if (c is TabControl tc) tc.SelectedIndexChanged += (s2, e2) => { if (tc.SelectedTab != null) { Pas(tc.SelectedTab); Controleer(tc.SelectedTab); } };
                    }
                }
                catch (Exception ex) { Log.EventWriter("Johan pas tekst overal: " + ex.Message); }
            };
            wacht.Start();
        }

        // what still does not fit after fitting: text wider or higher than its box, or a box that lies
        // outside the visible part of its parent (and the parent does not scroll)
        public static void Controleer(Control root)
        {
            try
            {
                Form vorm = root as Form ?? root.FindForm();
                string venster = vorm == null ? "?" : (string.IsNullOrEmpty(vorm.Name) ? vorm.GetType().Name : vorm.Name);
                var regels = new System.Text.StringBuilder();
                foreach (Control c in Alle(root))
                {
                    if (!c.Visible || c.Width <= 0 || c.Height <= 0 || !Zichtbaar(c)) continue;
                    string reden = null;
                    if ((c is Label || c is ButtonBase) && !string.IsNullOrEmpty(c.Text))
                    {
                        int ruimte = Beschikbaar(c);
                        int breed = Breedte(c, c.Font, ruimte);
                        if (ruimte > 0 && breed > ruimte + 2) reden = "te breed " + breed + " > " + ruimte;
                        else if (!c.AutoSize && Hoogte(c, c.Font, Math.Max(1, ruimte)) > c.ClientSize.Height + 4) reden = "te hoog " + Hoogte(c, c.Font, Math.Max(1, ruimte)) + " > " + c.ClientSize.Height;
                    }
                    var p = c.Parent;
                    if (reden == null && p != null && !(p is ScrollableControl sc && sc.AutoScroll) && !(p is TabPage tp && tp.AutoScroll))
                    {
                        if (c.Right > p.ClientSize.Width + 2 || c.Bottom > p.ClientSize.Height + 2 || c.Left < -2 || c.Top < -2)
                            reden = "buiten kader " + c.Bounds + " in " + p.ClientSize;
                    }
                    if (reden == null) continue;
                    string sleutel = venster + "|" + c.Name + "|" + c.Text + "|" + reden.Split(' ')[0];
                    if (!gemeld.Add(sleutel)) continue;
                    regels.AppendLine(DateTime.Now.ToString("HH:mm:ss") + "\t" + venster + "\t" + (string.IsNullOrEmpty(c.Name) ? c.GetType().Name : c.Name)
                        + "\t\"" + c.Text.Replace("\r", " ").Replace("\n", " ") + "\"\t" + reden + "\t" + c.Font.Size.ToString("0.0") + " pt");
                }
                if (regels.Length == 0) return;
                string map = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AgOpenGPS", "Logs");
                System.IO.Directory.CreateDirectory(map);
                System.IO.File.AppendAllText(System.IO.Path.Combine(map, "Johan-tekst.txt"), regels.ToString());
            }
            catch (Exception ex) { Log.EventWriter("Johan controleer tekst: " + ex.Message); }
        }

        // only what is on the page that is shown: not the hidden tab pages
        private static bool Zichtbaar(Control c)
        {
            for (var p = c.Parent; p != null; p = p.Parent)
            {
                if (!p.Visible) return false;
                if (p is TabPage tp && tp.Parent is TabControl tc && tc.SelectedTab != tp) return false;
            }
            return true;
        }

        public static void Pas(Control root)
        {
            try
            {
                foreach (Control c in Alle(root))
                {
                    if (!c.Visible || c.Width <= 0) continue;
                    // a list has no text of its own: the check on Text skipped every list (tablet v27, Laad bestand)
                    if (c is ListView lv) { Kolommen(lv); continue; }
                    if (string.IsNullOrEmpty(c.Text)) continue;
                    if (c is Label || c is ButtonBase) PasEen(c);
                }
            }
            catch (Exception ex) { Log.EventWriter("Johan pas tekst: " + ex.Message); }
        }

        // list columns are set in pixels for 100 %: at 150 % "Afstand" and "Areaal" showed only "5.7…".
        // Keep the designer's proportions but fill the list width, and never narrower than the header text.
        public static void Kolommen(ListView lv)
        {
            if (lv.View != View.Details || lv.Columns.Count == 0 || !lv.IsHandleCreated) return;
            int totaal = 0;
            foreach (ColumnHeader k in lv.Columns) totaal += Math.Max(1, k.Width);
            int ruimte = lv.ClientSize.Width - 1;   // ClientSize already leaves out a visible scroll bar; a gap showed a white header end
            if (ruimte <= 0) return;
            int over = ruimte;
            for (int i = lv.Columns.Count - 1; i >= 1; i--)
            {
                var k = lv.Columns[i];
                int kop = TextRenderer.MeasureText(k.Text + "  ", lv.Font).Width + 24;
                foreach (ListViewItem it in lv.Items)
                    if (i < it.SubItems.Count) kop = Math.Max(kop, TextRenderer.MeasureText(it.SubItems[i].Text.Trim() + "  ", lv.Font).Width + 16);
                int w = Math.Max(kop, (int)((long)k.Width * ruimte / totaal));
                k.Width = w;
                over -= w;
            }
            lv.Columns[0].Width = Math.Max(lv.Columns[0].Width / 2, over);
        }

        private static System.Collections.Generic.IEnumerable<Control> Alle(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control k in Alle(c)) yield return k;
            }
        }

        private static void PasEen(Control c)
        {
            int beschikbaar = Beschikbaar(c);
            if (beschikbaar <= 0) return;
            Font origineel = c.Font;
            // a button with its icon beside the text has one line only: there a smaller word beats a lost word
            bool eenRegel = c is ButtonBase eb && eb.Image != null
                && (eb.TextImageRelation == TextImageRelation.ImageBeforeText || eb.TextImageRelation == TextImageRelation.TextBeforeImage);
            float min = origineel.Size * (eenRegel ? 0.5f : 0.65f);
            Font f = origineel;
            while (Breedte(c, f, beschikbaar) > beschikbaar || (!c.AutoSize && Hoogte(c, f, beschikbaar) > c.ClientSize.Height + 2))
            {
                float volgende = f.Size - 0.5f;
                if (volgende < min) break;
                Font nieuw = new Font(origineel.FontFamily, volgende, origineel.Style, origineel.Unit);
                if (!ReferenceEquals(f, origineel)) f.Dispose();
                f = nieuw;
            }
            if (!ReferenceEquals(f, origineel)) c.Font = f;
        }

        // width the text may use: the box itself, or for an AutoSize label the room up to the next
        // control on the same line (that is where "Vehicle: New Holland" ran over "Meter")
        private static int Beschikbaar(Control c)
        {
            int binnen;
            if (c.AutoSize && c.Parent != null)
            {
                int rechts = c.Parent.ClientSize.Width;
                foreach (Control b in c.Parent.Controls)
                {
                    if (b == c || !b.Visible) continue;
                    bool zelfdeRegel = b.Top < c.Bottom && b.Bottom > c.Top;
                    if (zelfdeRegel && b.Left > c.Left && b.Left < rechts) rechts = b.Left;
                }
                binnen = rechts - c.Left - 4;
            }
            else binnen = c.ClientSize.Width - c.Padding.Horizontal - 6;
            if (c is ButtonBase bb && bb.Image != null && bb.TextImageRelation != TextImageRelation.Overlay
                && bb.TextImageRelation != TextImageRelation.ImageAboveText && bb.TextImageRelation != TextImageRelation.TextAboveImage)
            {
                binnen -= bb.Image.Width;
                // the button keeps a border and a gap beside the icon: "Rij in perceel" measured as fitting
                // but was drawn as "Rij in" with its second line cut off (tablet v18)
                if (bb.TextImageRelation == TextImageRelation.ImageBeforeText || bb.TextImageRelation == TextImageRelation.TextBeforeImage)
                    binnen -= (int)(14 * c.DeviceDpi / 96f);
            }
            return binnen;
        }

        private static int Breedte(Control c, Font f, int beschikbaar)
        {
            // a box with room for more lines may wrap; then only the longest word has to fit
            // a button with its icon beside the text draws one line: "Vanuit bestaand" lost its second word (tablet v15)
            bool naastPlaatje = c is ButtonBase nb && nb.Image != null
                && (nb.TextImageRelation == TextImageRelation.ImageBeforeText || nb.TextImageRelation == TextImageRelation.TextBeforeImage);
            bool meerRegels = !c.AutoSize && !naastPlaatje && c.Height >= f.Height * 2;
            if (!meerRegels) return TextRenderer.MeasureText(c.Text, f).Width;
            int langste = 0;
            foreach (string w in c.Text.Split(' ', '\n')) langste = Math.Max(langste, TextRenderer.MeasureText(w, f).Width);
            return langste;
        }

        private static int Hoogte(Control c, Font f, int beschikbaar)
        {
            if (c.AutoSize) return 0;
            int h = TextRenderer.MeasureText(c.Text, f, new Size(beschikbaar, int.MaxValue), TextFormatFlags.WordBreak).Height;
            if (c is ButtonBase bb && bb.Image != null && (bb.TextImageRelation == TextImageRelation.ImageAboveText || bb.TextImageRelation == TextImageRelation.TextAboveImage))
                h += bb.Image.Height;
            return h;
        }
    }
}
