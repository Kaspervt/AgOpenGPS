using System;
using System.Drawing;
using System.Windows.Forms;
using AgLibrary.Johan;
using AgLibrary.Logging;

namespace AgOpenGPS
{
    // Johan fork: a window that builds many controls painted itself piece by piece on the tablet
    // ("vakjes die geladen worden", Kasper 11-12). Keep it fully transparent until it has been
    // shown and painted once, then make it opaque in one step. Meanwhile a small "Laden..." card
    // shows that something is happening. At opacity 1.0 WinForms drops the layered style again,
    // so nothing changes afterwards (also not for the OpenGL map).
    internal static class JohanInEenKeer
    {
        public static void Koppel(Form f)
        {
            if (f == null) return;
            Form laden = Laadteken();
            f.Opacity = 0;
            f.Shown += (s, e) =>
            {
                try
                {
                    f.Refresh();
                    // let pending child paints and layout run before the reveal
                    f.BeginInvoke((MethodInvoker)(() =>
                    {
                        if (!f.IsDisposed)
                        {
                            f.Update();
                            f.Opacity = 1;
                            f.Invalidate(true);
                        }
                        Sluit(laden);
                    }));
                }
                catch (Exception ex)
                {
                    f.Opacity = 1;
                    Sluit(laden);
                    Log.EventWriter("Johan in een keer: " + ex.Message);
                }
            };
            f.FormClosed += (s, e) => Sluit(laden);
        }

        private static Form Laadteken()
        {
            try
            {
                var k = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.CenterScreen,
                    ShowInTaskbar = false,
                    TopMost = true,
                    BackColor = JohanTheme.Panel,
                    Size = new Size(JohanTheme.S(360), JohanTheme.S(120))
                };
                k.Controls.Add(new Label
                {
                    Dock = DockStyle.Fill,
                    Text = "Laden…",
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = JohanTheme.Text,
                    Font = JohanTheme.Font(20F, FontStyle.Bold)
                });
                k.Show();
                k.Refresh();   // paint now: the UI thread is busy until the window is ready
                return k;
            }
            catch (Exception ex)
            {
                Log.EventWriter("Johan laadteken: " + ex.Message);
                return null;
            }
        }

        private static void Sluit(Form k)
        {
            if (k != null && !k.IsDisposed) k.Close();
        }
    }
}
