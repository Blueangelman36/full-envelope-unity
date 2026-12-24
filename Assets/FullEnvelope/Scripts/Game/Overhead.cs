using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>
    /// What the weather does to the picture from where the camera is: how much of the sky is shut off,
    /// how hard it rains there, and lightning. Worked out once a frame.
    /// </summary>
    public sealed class Overhead
    {
        public readonly double shut, rain, dark, cirrus;
        public readonly Lightning.Strike strike;

        public Overhead(Weather w, Vec3 drift, Vec3 eye, double timeS, double cloudDepth)
        {
            double height = -eye.z;
            double near = w.thunder ? Storms.Nearness(eye, drift) : 0.0;
            rain = w.rain * (w.thunder ? 0.45 + 0.55 * M.Clamp01(near) : 1.0) * (1 - M.Smooth(w.baseM, w.baseM + 400, height));
            double top = w.baseM + Math.Min(cloudDepth, 1800.0);
            shut = M.Smooth(0.0, 0.55, w.Layer) * (1 - M.Smooth(w.baseM + 100, top, height));
            dark = Math.Min(0.30 * w.rain + (w.thunder ? 0.35 : 0.0) + 0.10 * w.Layer, 0.7);
            cirrus = shut > 0.9 ? 0.0 : M.Smooth(0.0, 0.3, w.cover) * (1 - shut);
            strike = w.thunder ? Lightning.At(timeS, eye, drift, w.baseM) : null;
        }
    }

    /// <summary>Lightning, worked out from the time alone, so a paused flight stops it.</summary>
    public static class Lightning
    {
        private const double FlashS = 0.45, BoltS = 0.20, EveryS = 3.4;

        public sealed class Strike
        {
            /// <summary>How bright the sky is with it where the camera is, and how bright the bolt, 0 to 1.</summary>
            public double flash, glow;
            /// <summary>Its path down; empty inside a cloud.</summary>
            public List<(Vec3, Vec3)> bolt = new List<(Vec3, Vec3)>();
        }

        public static Strike At(double timeS, Vec3 eye, Vec3 drift, double baseM)
        {
            double slot = Math.Floor(timeS / EveryS);
            var rnd = new JavaRandom((long)slot * 7919 + 17);
            rnd.NextDouble();   // the first number of neighbouring seeds is nearly the same
            if (rnd.NextDouble() > 0.8) return null;
            double age = timeS - slot * EveryS - rnd.NextDouble() * (EveryS - FlashS);
            if (age < 0 || age > FlashS) return null;
            // Two or three strokes down the same path, each fading.
            double glow = Math.Max(Math.Exp(-age * 14), age > 0.11 ? 0.8 * Math.Exp(-(age - 0.11) * 11) : 0.0);
            var cell = Storms.All[(int)(rnd.NextDouble() * Storms.All.Length)];
            double a = rnd.NextDouble() * 2 * Math.PI, o = rnd.NextDouble() * 0.7 * cell.z;
            double Near(double at, double here) => at + Math.Round((here - at) / Storms.TileM) * Storms.TileM;
            var top = new Vec3(Near(cell.x + drift.x, eye.x) + o * Math.Cos(a), Near(cell.y + drift.y, eye.y) + o * Math.Sin(a), -(baseM + 250));
            var s = new Strike { glow = glow, flash = glow * Math.Exp(-(top - eye).Length() / 14000) };
            if (rnd.NextDouble() < 0.4 || age > BoltS) return s;
            void Down(Vec3 from, double to, int steps, double wild, bool forks)
            {
                var p = from;
                var lean = new Vec3((rnd.NextDouble() - 0.5) * wild, (rnd.NextDouble() - 0.5) * wild, 0);
                double step = (to - from.z) / steps;
                for (int k = 0; k < steps; k++)
                {
                    lean = lean * 0.6 + new Vec3((rnd.NextDouble() - 0.5) * wild, (rnd.NextDouble() - 0.5) * wild, 0);
                    var q = p + lean * step + new Vec3(0, 0, step);
                    s.bolt.Add((p, q));
                    if (forks && k % 5 == 3) Down(q, q.z + step * 3.5, 5, wild * 1.6, false);
                    p = q;
                }
            }
            Down(top, 0.0, 18, 1.1, true);
            return s;
        }

        public static void Build(Ribbons into, Strike s, Vec3 eye)
        {
            foreach (var (a, b) in s.bolt) into.Streak(a - eye, b - eye, 0.9, 0.0016, Math.Min(s.glow, 1.0), new Color32(222, 216, 255, 255));
        }
    }

    /// <summary>Rain close by, as streaks the way each drop crosses the view while the shutter is open.</summary>
    public static class Rain
    {
        private const int Drops = 2200;
        private const double Box = 36.0, Fall = 8.0, Shutter = 0.018, Near = 3.2;
        private static readonly double[] At = Make();
        private static double[] Make() { var r = new System.Random(612); var a = new double[Drops * 3]; for (int i = 0; i < a.Length; i++) a[i] = r.NextDouble() * Box; return a; }

        public static void Build(Ribbons into, double amount, Vec3 eye, Vec3 middle, Vec3 moving, Vec3 wind, double timeS)
        {
            var fall = new Vec3(wind.x, wind.y, Fall);
            var streak = (fall - moving) * Shutter;
            // At speed each drop is a long faint line; much longer than this they look like scratches.
            if (streak.Length() > 1.3) streak = streak * (1.3 / streak.Length());
            double Wrap(double v) => v - Math.Floor(v / Box + 0.5) * Box;
            int n = (int)(Drops * Math.Min(1.0, 0.25 + 0.75 * amount));
            for (int i = 0; i < n; i++)
            {
                var q = new Vec3(Wrap(At[3 * i] + fall.x * timeS - middle.x), Wrap(At[3 * i + 1] + fall.y * timeS - middle.y), Wrap(At[3 * i + 2] + fall.z * timeS - middle.z));
                double d = q.Length();
                var p = q + middle - eye;
                if (d > Box / 2 || p.Length() < Near + streak.Length() / 2) continue;
                into.Streak(p - streak * 0.5, p + streak * 0.5, 0.004, 0.0011, 0.38 * (0.5 + 0.5 * amount) * (1 - M.Smooth(Box * 0.3, Box * 0.5, d)), new Color32(225, 230, 238, 255));
            }
        }
    }
}
