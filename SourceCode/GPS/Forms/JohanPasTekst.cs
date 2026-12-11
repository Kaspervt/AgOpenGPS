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

        public static void Pas(Control root)
        {
            try
            {
                foreach (Control c in Alle(root))
                {
                    if (!c.Visible || string.IsNullOrEmpty(c.Text) || c.Width <= 0) continue;
                    if (c is Label || c is ButtonBase) PasEen(c);
                    else if (c is ListView lv) Kolommen(lv);
                }
            }
            catch (Exception ex) { Log.EventWriter("Johan pas tekst: " + ex.Message); }
        }

        // list columns are set in pixels for 100 %: at 150 % "Afstand" and "Areaal" showed only "5.7…".
        // Keep the designer's proportions but fill the list width, and never narrower than the header text.
        private static void Kolommen(ListView lv)
        {
            if (lv.View != View.Details || lv.Columns.Count == 0) return;
            int totaal = 0;
            foreach (ColumnHeader k in lv.Columns) totaal += Math.Max(1, k.Width);
            int ruimte = lv.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
            if (ruimte <= 0) return;
            int over = ruimte;
            for (int i = lv.Columns.Count - 1; i >= 1; i--)
            {
                var k = lv.Columns[i];
                int kop = TextRenderer.MeasureText(k.Text + "  ", lv.Font).Width + 24;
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
            float min = origineel.Size * 0.7f;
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
                binnen -= bb.Image.Width;
            return binnen;
        }

        private static int Breedte(Control c, Font f, int beschikbaar)
        {
            // a box with room for more lines may wrap; then only the longest word has to fit
            bool meerRegels = !c.AutoSize && c.Height >= f.Height * 2;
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
