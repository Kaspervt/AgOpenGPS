using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using AgLibrary.Logging;

namespace AgOpenGPS
{
    // Johan fork: the map is drawn again on every GPS fix, on the same thread that draws the
    // settings pages. On the trekkertablet (i5-7300U, HD 620, 150 %) scrolling a full-screen page
    // hitched while the hidden map kept drawing underneath (11-12). While a page covers the map
    // completely it is drawn at most twice a second; the paint still runs, so the RTK alarm in it
    // keeps working. Every 30 s the time spent per fix is written to the log, to measure on the tablet.
    public partial class FormGPS
    {
        private readonly Stopwatch johanKlok = Stopwatch.StartNew();
        private long johanLaatsteKaartMs = -10000, johanMeetVanafMs;
        private int johanFixen, johanKaarten, johanBedektFixen;
        private double johanKaartMs, johanBackMs, johanMaxKaartMs;

        // true when another visible form of this program lies over the whole map
        internal bool JohanKaartBedekt()
        {
            if (!oglMain.IsHandleCreated) return false;
            Rectangle kaart = oglMain.RectangleToScreen(oglMain.ClientRectangle);
            foreach (Form f in Application.OpenForms)
            {
                if (f == this || !f.Visible || f.WindowState == FormWindowState.Minimized) continue;
                if (f.Bounds.Contains(kaart)) return true;
            }
            return false;
        }

        // draw the map now? Always when it is visible, twice a second when covered
        private bool JohanKaartNu()
        {
            long nu = johanKlok.ElapsedMilliseconds;
            if (JohanKaartBedekt())
            {
                johanBedektFixen++;
                if (nu - johanLaatsteKaartMs < 500) return false;
            }
            johanLaatsteKaartMs = nu;
            return true;
        }

        private void JohanMeetFix(double backMs, double kaartMs, bool getekend)
        {
            johanFixen++;
            johanBackMs += backMs;
            if (getekend)
            {
                johanKaarten++;
                johanKaartMs += kaartMs;
                if (kaartMs > johanMaxKaartMs) johanMaxKaartMs = kaartMs;
            }
            long nu = johanKlok.ElapsedMilliseconds;
            if (nu - johanMeetVanafMs < 30000) return;
            double sec = (nu - johanMeetVanafMs) / 1000.0;
            Log.EventWriter(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Johan meting: {0:0.0} fixen/s, kaart {1} keer, gem {2:0.0} ms, max {3:0.0} ms, achtergrond gem {4:0.0} ms, bedekt {5} fixen",
                johanFixen / sec, johanKaarten, johanKaarten == 0 ? 0 : johanKaartMs / johanKaarten, johanMaxKaartMs,
                johanFixen == 0 ? 0 : johanBackMs / johanFixen, johanBedektFixen));
            johanMeetVanafMs = nu;
            johanFixen = johanKaarten = johanBedektFixen = 0;
            johanKaartMs = johanBackMs = johanMaxKaartMs = 0;
        }
    }
}
