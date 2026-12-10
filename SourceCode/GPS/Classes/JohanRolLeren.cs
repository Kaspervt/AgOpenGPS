using System;
using System.Collections.Generic;
using System.Windows.Forms;
using AgLibrary.Logging;

namespace AgOpenGPS
{
    // Johan fork: learn the roll zero by driving the same track there and back.
    // On a side slope s with a sensor bias b the roll reads s + b one way and -s + b the other way,
    // so the mean of two readings taken at the same spot in opposite directions is the bias.
    // Samples are collected in the background (a 10 Hz timer on the UI thread) while Johan drives,
    // so the settings page can be closed in between.
    public class JohanRolLeren
    {
        public struct Punt
        {
            public double E, N, H, Rol;
            public Punt(double e, double n, double h, double rol) { E = e; N = n; H = h; Rol = rol; }
        }

        public class Uitkomst
        {
            public int Paren;          // sample pairs at the same spot in opposite directions
            public double Afwijking;   // degrees to add to the roll zero
            public double Onzeker;     // rough standard error, degrees
            public bool Klaar => Paren >= MinParen && Onzeker <= 0.3;
        }

        public const int MinParen = 100;
        private const int MaxPunten = 6000;          // about ten minutes of driving
        private const double MinSnelheid = 1.5;      // km/h
        private const double MinStap = 0.2;          // m between samples, so standing still does not count
        private const double ParAfstand = 1.0;       // m, same spot
        private const double ParHoek = 20.0;         // degrees off exactly opposite

        private readonly FormGPS mf;
        private readonly Timer timer = new Timer { Interval = 100 };
        private readonly List<Punt> punten = new List<Punt>();
        private Uitkomst laatste = new Uitkomst();
        private int sindsReken;

        public bool Bezig { get; private set; }
        public int Aantal => punten.Count;
        public Uitkomst Laatste => laatste;

        public JohanRolLeren(FormGPS formGPS)
        {
            mf = formGPS;
            timer.Tick += (s, e) => Meet();
        }

        public void Start()
        {
            punten.Clear();
            laatste = new Uitkomst();
            Bezig = true;
            timer.Start();
            Log.EventWriter("Johan: roll zero learning started");
        }

        public void Stop()
        {
            Bezig = false;
            timer.Stop();
        }

        private void Meet()
        {
            double rol = mf.ahrs.imuRoll;
            if (rol == 88888 || Math.Abs(rol) > 20 || mf.avgSpeed < MinSnelheid || mf.isReverse) return;
            var p = mf.pivotAxlePos;
            if (punten.Count > 0)
            {
                var v = punten[punten.Count - 1];
                double dx = p.easting - v.E, dy = p.northing - v.N;
                if (dx * dx + dy * dy < MinStap * MinStap) return;
            }
            punten.Add(new Punt(p.easting, p.northing, p.heading, rol));
            if (punten.Count > MaxPunten) punten.RemoveAt(0);
            if (++sindsReken >= 10)
            {
                sindsReken = 0;
                laatste = Reken(punten);
            }
        }

        // Pair every sample with the samples from the other direction within ParAfstand; each pair gives
        // one estimate (r1 + r2) / 2. Samples are bucketed on a grid so this stays fast.
        public static Uitkomst Reken(IList<Punt> pt)
        {
            var uit = new Uitkomst();
            var raster = new Dictionary<long, List<int>>();
            Func<double, double, long> sleutel = (oost, noord) => ((long)Math.Floor(oost / ParAfstand) << 32) ^ (long)(uint)(int)Math.Floor(noord / ParAfstand);
            for (int i = 0; i < pt.Count; i++)
            {
                long k = sleutel(pt[i].E, pt[i].N);
                if (!raster.TryGetValue(k, out var l)) raster[k] = l = new List<int>();
                l.Add(i);
            }

            double grens = Math.PI - ParHoek * Math.PI / 180.0;
            double som = 0, som2 = 0;
            int n = 0;
            for (int j = 0; j < pt.Count; j++)
            {
                int cx = (int)Math.Floor(pt[j].E / ParAfstand), cy = (int)Math.Floor(pt[j].N / ParAfstand);
                for (int ox = -1; ox <= 1; ox++)
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        long k = ((long)(cx + ox) << 32) ^ (long)(uint)(cy + oy);
                        if (!raster.TryGetValue(k, out var l)) continue;
                        foreach (int i in l)
                        {
                            if (i >= j) continue;
                            double dx = pt[i].E - pt[j].E, dy = pt[i].N - pt[j].N;
                            if (dx * dx + dy * dy > ParAfstand * ParAfstand) continue;
                            double dh = Math.Abs(pt[i].H - pt[j].H) % (2 * Math.PI);
                            if (dh > Math.PI) dh = 2 * Math.PI - dh;
                            if (dh < grens) continue;
                            double b = (pt[i].Rol + pt[j].Rol) * 0.5;
                            som += b; som2 += b * b; n++;
                        }
                    }
            }

            uit.Paren = n;
            if (n == 0) { uit.Onzeker = 99; return uit; }
            uit.Afwijking = som / n;
            double sd = n > 1 ? Math.Sqrt(Math.Max(0, (som2 - som * som / n) / (n - 1))) : 1;
            // neighbouring pairs share samples, so count roughly one independent pair in ten
            uit.Onzeker = sd / Math.Sqrt(Math.Max(1, n / 10.0));
            return uit;
        }

        // test aid: a field with a 3 degree side slope, a sensor bias of +1.2 degrees and noise,
        // driven 100 m there and 100 m back on the same track; the result must be close to 1.2
        public static Uitkomst Proef()
        {
            var r = new Random(1);
            var pt = new List<Punt>();
            for (double x = 0; x <= 100; x += 0.3) pt.Add(new Punt(x, 0.05 * Math.Sin(x), Math.PI / 2, 3 + 1.2 + (r.NextDouble() - 0.5)));
            for (double x = 100; x >= 0; x -= 0.3) pt.Add(new Punt(x, 0.3, -Math.PI / 2, -3 + 1.2 + (r.NextDouble() - 0.5)));
            return Reken(pt);
        }
    }
}
