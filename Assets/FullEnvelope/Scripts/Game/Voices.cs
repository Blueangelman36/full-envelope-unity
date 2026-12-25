using System;
using System.Collections.Generic;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Every sound in the app, worked out from numbers: there is no recording in it. This file only makes
    /// the samples and uses no Unity, so it can run beside the game while it starts; Sound.cs plays them.
    ///
    /// Two kinds. Loops go round without a seam because everything in them repeats exactly over their length:
    /// noise is added up from waves that fit into it a whole number of times. Cues are played once.
    /// </summary>
    public static class Voices
    {
        public const int Rate = 32000;
        /// <summary>How loud every loop is made (root mean square, where 1 is as loud as goes). How loud it is played is up to Sound.</summary>
        public const double Level = 0.16;

        /// <summary>What to make, by name: seconds of a second each, so they are made one at a time.</summary>
        public static readonly Dictionary<string, Func<float[]>> Loops = new Dictionary<string, Func<float[]>>
        {
            ["rumble"] = Rumble, ["roar"] = Roar, ["whine"] = Whine, ["burner"] = () => Torn(131, 170, 0.75), ["rocket"] = () => Torn(137, 105, 0.95),
            ["wind"] = Wind, ["cabin"] = Cabin, ["buffet"] = Buffet, ["wheels"] = Wheels, ["rain"] = Rain, ["motor"] = Motor, ["hiss"] = Hiss,
            ["gun"] = Gun, ["shaker"] = Shaker, ["clacker"] = Clacker, ["whoop"] = Whoop, ["horn"] = Horn, ["chirps"] = Chirps,
        };

        public static readonly Dictionary<string, Func<float[]>> Cues = new Dictionary<string, Func<float[]>>
        {
            ["tyre"] = Tyre, ["thump"] = Thump, ["lock"] = Lock, ["click"] = () => Click(1.0), ["tap"] = () => Click(1.9), ["ring"] = () => Bells(784, 1175), ["miss"] = () => Bells(330, 247),
            ["done"] = () => Bells(587, 784, 1175), ["caution"] = Caution, ["hit"] = Hit, ["blast"] = () => Blast(3.2, 90, 11), ["crash"] = Crash, ["thunder"] = Thunder, ["boom"] = Boom,
        };

        // ---- Tools -----------------------------------------------------------------------------------

        /// <summary>Random, but the same every time.</summary>
        private sealed class Dice
        {
            private uint s;
            public Dice(int seed) { s = (uint)seed * 2654435761u + 12345u; if (s == 0) s = 1; for (int i = 0; i < 8; i++) Next(); }
            public double Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s / 4294967296.0; }
            public double Both() => Next() * 2 - 1;
        }

        /// <summary>
        /// Noise with a given spectrum, n samples (a power of two) that join end to start: level says how strong
        /// it is at a frequency, in any unit. The result has a root mean square of 1.
        /// </summary>
        private static double[] Noise(int n, int seed, Func<double, double> level)
        {
            var dice = new Dice(seed);
            var re = new double[n]; var im = new double[n];
            for (int k = 1; k < n / 2; k++)
            {
                double a = level((double)k * Rate / n) * Math.Sqrt(-Math.Log(1 - dice.Next())), p = 2 * Math.PI * dice.Next();
                re[k] = a * Math.Cos(p); im[k] = a * Math.Sin(p);
            }
            Transform(re, im);
            return Even(re, 1);
        }

        /// <summary>A fast Fourier transform in place; n a power of two.</summary>
        private static void Transform(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double w = 2 * Math.PI / len, wr = Math.Cos(w), wi = Math.Sin(w);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = i, h = i + len / 2; h < i + len; k++, h++)
                    {
                        double r = re[h] * cr - im[h] * ci, m = re[h] * ci + im[h] * cr;
                        re[h] = re[k] - r; im[h] = im[k] - m; re[k] += r; im[k] += m;
                        double c = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = c;
                    }
                }
            }
        }

        /// <summary>Centred on nothing, and with a root mean square of rms.</summary>
        private static double[] Even(double[] x, double rms)
        {
            double mean = 0, sum = 0;
            foreach (double v in x) mean += v;
            mean /= x.Length;
            foreach (double v in x) sum += (v - mean) * (v - mean);
            double k = rms / Math.Sqrt(Math.Max(sum / x.Length, 1e-30));
            for (int i = 0; i < x.Length; i++) x[i] = (x[i] - mean) * k;
            return x;
        }

        /// <summary>A finished loop: as loud as all of them, its rare peaks rounded off.</summary>
        private static float[] Loop(double[] x, double loud = 1)
        {
            Even(x, Level * loud);
            var y = new float[x.Length];
            for (int i = 0; i < x.Length; i++) y[i] = (float)(0.95 * Math.Tanh(x[i] / 0.95));
            return y;
        }

        /// <summary>A finished cue: its loudest moment at peak, faded in and out so that it doesn't click.</summary>
        private static float[] Cue(double[] x, double peak = 0.8)
        {
            double top = 1e-9;
            foreach (double v in x) top = Math.Max(top, Math.Abs(v));
            var y = new float[x.Length];
            int fade = Rate / 100;
            for (int i = 0; i < x.Length; i++) y[i] = (float)(x[i] * peak / top * Math.Min(1, Math.Min((i + 1) / 24.0, (x.Length - 1.0 - i) / fade)));
            return y;
        }

        private static double Hump(double f, double low, double up, double high, double down) =>
            Math.Pow(f / low, up) / (1 + Math.Pow(f / low, up)) / (1 + Math.Pow(f / high, down));
        /// <summary>A narrow band round f0, w wide.</summary>
        private static double Tone(double f, double f0, double w) => Math.Abs(f - f0) > 5 * w ? 0 : Math.Exp(-(f - f0) * (f - f0) / (w * w));
        /// <summary>How something swells and fades a few times a second, round 1.</summary>
        private static double[] Swell(int n, int seed, double from, double to, double depth)
        {
            var s = Noise(n, seed, f => f >= from && f <= to ? 1 : 0);
            for (int i = 0; i < n; i++) s[i] = Math.Max(0.05, 1 + depth * s[i]);
            return s;
        }

        /// <summary>A wave in a loop of n samples, moved to the nearest frequency that fits.</summary>
        private static double Wave(int i, int n, double f) => Math.Sin(2 * Math.PI * Math.Round(f * n / Rate) * i / n);

        private const int Long = 1 << 17, Short = 1 << 16;

        // ---- Engines -----------------------------------------------------------------------------------

        /// <summary>The low part of a jet: what is felt as much as heard. It reaches up far enough for a phone's speaker to give some of it.</summary>
        private static float[] Rumble()
        {
            var x = Noise(Long, 101, f => Hump(f, 55, 2, 210, 1.25));
            var s = Swell(Long, 102, 0.5, 7, 0.16);
            for (int i = 0; i < x.Length; i++) x[i] *= s[i];
            return Loop(x);
        }

        /// <summary>The tearing sound of the exhaust in the air behind.</summary>
        private static float[] Roar()
        {
            var x = Noise(Long, 111, f => Hump(f, 260, 1.4, 1300, 1.7));
            var s = Swell(Long, 112, 0.5, 11, 0.13);
            for (int i = 0; i < x.Length; i++) x[i] *= s[i];
            return Loop(x);
        }

        /// <summary>The compressor at full speed: rows of blades, each a note, no two engines quite together.</summary>
        private static float[] Whine()
        {
            double[] notes = { 742, 0.30, 1484, 1.0, 2226, 0.42, 2905, 0.75, 4390, 0.40, 5810, 0.30, 7295, 0.14 };
            return Loop(Noise(Long, 121, f =>
            {
                double a = 0.0035 * Hump(f, 900, 2, 5000, 2);
                for (int i = 0; i < notes.Length; i += 2) a += notes[i + 1] * (Tone(f, notes[i], 1.6) + 0.8 * Tone(f, notes[i] * 1.0041, 1.6) + 0.05 * Tone(f, notes[i], notes[i] * 0.02));
                return a;
            }));
        }

        /// <summary>Afterburner or rocket: flame that crackles, which is sharp pushes of pressure with slow falls between them.</summary>
        private static float[] Torn(int seed, double peak, double harsh)
        {
            var x = Noise(Long, seed, f => Hump(f, peak * 0.4, 2, peak * 2.2, 1.35));
            var hiss = Noise(Long, seed + 1, f => Hump(f, 500, 1.5, 2600, 1.6));
            var s = Swell(Long, seed + 2, 1, 14, 0.22);
            for (int i = 0; i < x.Length; i++)
            {
                double push = Math.Exp(harsh * x[i]);
                x[i] = (push + 0.22 * hiss[i] * Math.Sqrt(push)) * s[i];
            }
            return Loop(x);
        }

        // ---- Air and airframe ---------------------------------------------------------------------------

        private static float[] Wind()
        {
            var x = Noise(Long, 141, f => Hump(f, 170, 1.6, 720, 1.5) + 0.05 * Hump(f, 2500, 3, 5200, 3));
            var s = Swell(Long, 142, 0.25, 4, 0.14);
            for (int i = 0; i < x.Length; i++) x[i] *= s[i];
            return Loop(x);
        }

        /// <summary>Air from the outlets, and the hum of the instruments (400 waves a second, as aircraft have).</summary>
        private static float[] Cabin() => Loop(Noise(Long, 151, f => Hump(f, 120, 1, 900, 1.3) + 26 * Tone(f, 400, 0.7) + 10 * Tone(f, 1200, 0.7)));

        /// <summary>Air that has let go of the wing, beating on the tail.</summary>
        private static float[] Buffet()
        {
            var x = Noise(Long, 161, f => Hump(f, 60, 2, 260, 1.6));
            var s = Noise(Long, 162, f => f > 7 && f < 15 ? 1 : 0);
            for (int i = 0; i < x.Length; i++) x[i] *= 0.12 + s[i] * s[i];
            return Loop(x);
        }

        /// <summary>Tyres on concrete, and the joints between its slabs.</summary>
        private static float[] Wheels()
        {
            var x = Noise(Long, 171, f => Hump(f, 90, 2, 420, 1.5));
            var dice = new Dice(172);
            const int slabs = 13;
            for (int k = 0; k < slabs; k++)
            {
                int at = (int)((k + 0.10 * dice.Both()) * Long / slabs + Long) % Long;
                double hard = 2.2 + dice.Next();
                // The nose wheel, then the main wheels.
                for (int axle = 0; axle < 2; axle++) for (int i = 0; i < Rate / 9; i++)
                    x[(at + axle * Rate / 17 + i) % Long] += hard * (axle == 0 ? 0.6 : 1) * Math.Exp(-i / (Rate * 0.018)) * Math.Sin(2 * Math.PI * 105 * i / Rate) * Math.Min(1, i / 40.0);
            }
            return Loop(x);
        }

        private static float[] Rain()
        {
            var x = Noise(Long, 181, f => Hump(f, 1400, 2, 6500, 2));
            for (int i = 0; i < Long; i++) x[i] *= 0.45;
            var dice = new Dice(182);
            for (int k = 0; k < 900; k++)
            {
                int at = (int)(dice.Next() * Long);
                double f = 900 + 3800 * dice.Next(), loud = Math.Pow(dice.Next(), 3) * 7;
                for (int i = 0; i < Rate / 90; i++) x[(at + i) % Long] += loud * Math.Exp(-i / (Rate * 0.0016)) * Math.Sin(2 * Math.PI * f * i / Rate);
            }
            return Loop(x);
        }

        /// <summary>The pump and the oil that move the wheels.</summary>
        private static float[] Motor()
        {
            var x = Noise(Short, 191, f => 0.05 * Hump(f, 200, 2, 1500, 2) + Tone(f, 292, 3) + 0.7 * Tone(f, 584, 5) + 0.5 * Tone(f, 1168, 9) + 0.2 * Tone(f, 2336, 16));
            for (int i = 0; i < x.Length; i++) x[i] *= 1 + 0.25 * Wave(i, Short, 23);
            return Loop(x);
        }

        private static float[] Hiss() => Loop(Noise(Short, 201, f => Hump(f, 900, 2, 6000, 2)));

        /// <summary>Six barrels turning, a hundred rounds a second: not shots but one tearing note.</summary>
        private static float[] Gun()
        {
            const int shots = 205;
            var x = new double[Short];
            var body = Noise(Short, 211, f => Hump(f, 110, 2, 900, 1.3));
            var dice = new Dice(212);
            for (int k = 0; k < shots; k++)
            {
                int at = (int)((long)k * Short / shots);
                double hard = 0.85 + 0.3 * dice.Next();
                for (int i = 0; i < Rate / 60; i++)
                {
                    int j = (at + i) % Short;
                    x[j] += hard * Math.Exp(-i / (Rate * 0.0028)) * (body[j] + 1.4 * Math.Sin(2 * Math.PI * 170 * i / Rate));
                }
            }
            return Loop(x);
        }

        // ---- What the aircraft says ------------------------------------------------------------------------

        /// <summary>Near the stall: the stick shaken by a motor with a weight off its middle.</summary>
        private static float[] Shaker()
        {
            const int beats = 45;
            var x = new double[Short];
            var rattle = Noise(Short, 221, f => Hump(f, 350, 2, 1800, 2));
            for (int k = 0; k < beats; k++)
            {
                int at = (int)((long)k * Short / beats);
                for (int i = 0; i < Rate / 30; i++)
                {
                    int j = (at + i) % Short;
                    x[j] += Math.Min(1, i / 16.0) * Math.Exp(-i / (Rate * 0.007)) * (rattle[j] + 1.2 * Math.Sin(2 * Math.PI * 260 * i / Rate));
                }
            }
            return Loop(x);
        }

        /// <summary>Too fast: a wooden clacking.</summary>
        private static float[] Clacker()
        {
            const int beats = 15;
            var x = new double[Short];
            for (int k = 0; k < beats; k++)
            {
                int at = (int)((long)k * Short / beats);
                for (int two = 0; two < 2; two++) for (int i = 0; i < Rate / 25; i++)
                {
                    double t = (double)i / Rate;
                    x[(at + two * Rate / 38 + i) % Short] += Math.Min(1, i / 8.0) * Math.Exp(-t / 0.006) * (Math.Sin(2 * Math.PI * (two == 0 ? 1450 : 1180) * t) + 0.6 * Math.Sin(2 * Math.PI * 2630 * t));
                }
            }
            return Loop(x, 0.7);
        }

        /// <summary>The ground is coming up: a note that sweeps upward, again and again.</summary>
        private static float[] Whoop()
        {
            const int n = Short / 2 * 2, sweeps = 3;
            var x = new double[n];
            int each = n / sweeps;
            for (int k = 0; k < sweeps; k++)
            {
                double phase = 0;
                int on = (int)(each * 0.78);
                for (int i = 0; i < on; i++)
                {
                    double s = (double)i / on;
                    phase += 2 * Math.PI * 420 * Math.Pow(3.4, s) / Rate;
                    x[k * each + i] = Math.Min(1, Math.Min(i / 300.0, (on - i) / 300.0)) * (Math.Sin(phase) + 0.35 * Math.Sin(2 * phase) + 0.18 * Math.Sin(3 * phase));
                }
            }
            return Loop(x);
        }

        /// <summary>Low and slow with the wheels up: a horn that goes on and off.</summary>
        private static float[] Horn()
        {
            var x = new double[Short];
            const int beats = 5;
            for (int i = 0; i < Short; i++)
            {
                double at = (double)((long)i * beats % Short) / Short, on = Math.Min(1, Math.Min(at, 0.55 - at) * 60);
                if (on <= 0) continue;
                x[i] = on * (Wave(i, Short, 370) + 0.6 * Wave(i, Short, 740) + 0.45 * Wave(i, Short, 1110) + 0.3 * Wave(i, Short, 1850));
            }
            return Loop(x);
        }

        /// <summary>Somebody's radar on you: two high notes by turns.</summary>
        private static float[] Chirps()
        {
            var x = new double[Short];
            const int beats = 24;
            for (int i = 0; i < Short; i++)
            {
                long k = (long)i * beats / Short;
                double at = (double)((long)i * beats % Short) / Short, on = Math.Min(1, Math.Min(at, 0.7 - at) * 25);
                if (on > 0) x[i] = on * Wave(i, Short, k % 2 == 0 ? 1580 : 1980);
            }
            return Loop(x);
        }

        /// <summary>Look at the panel: two notes, twice.</summary>
        private static float[] Caution()
        {
            var x = new double[(int)(Rate * 0.9)];
            for (int k = 0; k < 4; k++)
            {
                double f = k % 2 == 0 ? 990 : 740;
                int at = (int)(Rate * (k * 0.17 + (k > 1 ? 0.12 : 0)));
                for (int i = 0; i < Rate * 0.15; i++) x[at + i] = Math.Min(1, Math.Min(i, Rate * 0.15 - i) / 150.0) * (Math.Sin(2 * Math.PI * f * i / Rate) + 0.25 * Math.Sin(4 * Math.PI * f * i / Rate));
            }
            return Cue(x, 0.5);
        }

        // ---- Things that happen -------------------------------------------------------------------------------

        private static int Two(double seconds) { int n = 1; while (n < seconds * Rate) n <<= 1; return n; }

        /// <summary>A few soft notes, one after another.</summary>
        private static float[] Bells(params double[] notes)
        {
            var x = new double[(int)(Rate * (0.75 + 0.12 * notes.Length))];
            for (int k = 0; k < notes.Length; k++)
                for (int i = 0, at = (int)(Rate * 0.12 * k); at + i < x.Length; i++)
                {
                    double t = (double)i / Rate;
                    x[at + i] += Math.Min(1, i / 60.0) * (Math.Exp(-t / 0.22) * Math.Sin(2 * Math.PI * notes[k] * t) + 0.3 * Math.Exp(-t / 0.07) * Math.Sin(2 * Math.PI * notes[k] * 2.76 * t));
                }
            return Cue(x, 0.5);
        }

        private static float[] Click(double high)
        {
            var x = new double[Rate / 12];
            foreach (var (at, loud) in new[] { (0.0, 0.5), (0.016, 1.0) })
                for (int i = 0, from = (int)(at * Rate); from + i < x.Length; i++)
                {
                    double t = (double)i / Rate;
                    x[from + i] += loud * Math.Exp(-t / 0.0035) * (Math.Sin(2 * Math.PI * 1650 * high * t) + 0.7 * Math.Sin(2 * Math.PI * 3900 * t) + 0.5 * Math.Sin(2 * Math.PI * 310 * high * t));
                }
            return Cue(x, 0.6);
        }

        /// <summary>A tyre that was standing still meets a runway that isn't.</summary>
        private static float[] Tyre()
        {
            int n = (int)(Rate * 0.55);
            var rub = Noise(Two(0.55), 301, f => Hump(f, 700, 3, 2400, 2.5));
            var x = new double[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate, loud = Math.Min(1, t / 0.012) * Math.Exp(-t / 0.10);
                phase += 2 * Math.PI * (1150 - 900 * Math.Min(t / 0.35, 0.6) + 60 * rub[(i * 3) % rub.Length]) / Rate;
                x[i] = loud * (0.8 * Math.Sin(phase) + 0.35 * Math.Sin(2 * phase) + 0.75 * rub[i]);
            }
            return Cue(x, 0.75);
        }

        /// <summary>The legs taking the weight.</summary>
        private static float[] Thump()
        {
            int n = (int)(Rate * 0.7);
            var body = Noise(Two(0.7), 311, f => Hump(f, 50, 2, 240, 1.8));
            var x = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate;
                x[i] = Math.Min(1, t / 0.004) * (1.5 * Math.Exp(-t / 0.07) * Math.Sin(2 * Math.PI * (62 + 60 * Math.Exp(-t / 0.03)) * t) + Math.Exp(-t / 0.12) * body[i]
                    + 0.35 * Math.Exp(-t / 0.05) * Math.Sin(2 * Math.PI * 415 * t));
            }
            return Cue(x, 0.9);
        }

        /// <summary>The wheels, or their doors, locking home.</summary>
        private static float[] Lock()
        {
            var x = new double[(int)(Rate * 0.5)];
            foreach (var (at, loud) in new[] { (0.0, 1.0), (0.085, 0.55) })
                for (int i = 0, from = (int)(at * Rate); from + i < x.Length; i++)
                {
                    double t = (double)i / Rate;
                    x[from + i] += loud * Math.Min(1, i / 20.0) * (Math.Exp(-t / 0.05) * Math.Sin(2 * Math.PI * 88 * t) + 0.55 * Math.Exp(-t / 0.035) * Math.Sin(2 * Math.PI * 342 * t) + 0.3 * Math.Exp(-t / 0.018) * Math.Sin(2 * Math.PI * 917 * t));
                }
            return Cue(x, 0.8);
        }

        /// <summary>A round through the skin.</summary>
        private static float[] Hit()
        {
            int n = (int)(Rate * 0.5);
            var tear = Noise(Two(0.5), 321, f => Hump(f, 500, 1, 3000, 1.5));
            var x = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate;
                x[i] = Math.Exp(-t / 0.018) * tear[i] * 1.6 + Math.Exp(-t / 0.09) * (0.6 * Math.Sin(2 * Math.PI * 523 * t) + 0.45 * Math.Sin(2 * Math.PI * 1291 * t) + 0.3 * Math.Sin(2 * Math.PI * 2177 * t)) + Math.Exp(-t / 0.05) * Math.Sin(2 * Math.PI * 95 * t);
            }
            return Cue(x, 0.85);
        }

        private static float[] Blast(double seconds, double low, int seed)
        {
            int n = (int)(Rate * seconds);
            var deep = Noise(Two(seconds), 331 + seed, f => Hump(f, low * 0.5, 2, low * 2.5, 1.7));
            var high = Noise(Two(seconds), 332 + seed, f => Hump(f, 300, 1.5, 1800, 1.6));
            var s = Swell(Two(seconds), 333 + seed, 1, 9, 0.35);
            var x = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate;
                x[i] = Math.Min(1, t / 0.006) * s[i] * (deep[i] * (Math.Exp(-t / 0.22) * 1.6 + 0.6 * Math.Exp(-t / (seconds * 0.24))) + high[i] * (Math.Exp(-t / 0.06) + 0.14 * Math.Exp(-t / (seconds * 0.16))));
            }
            for (int i = 0; i < n; i++) x[i] = Math.Tanh(x[i] * 0.7);
            return Cue(x, 0.95);
        }

        /// <summary>The ground: the blast, and pieces of metal coming down after it.</summary>
        private static float[] Crash()
        {
            var x = Array.ConvertAll(Blast(4.5, 75, 23), v => (double)v);
            var dice = new Dice(341);
            for (int k = 0; k < 46; k++)
            {
                double at = 0.05 + 2.6 * Math.Pow(dice.Next(), 1.7), f = 380 + 2600 * dice.Next(), loud = 0.30 * dice.Next() * Math.Exp(-at / 1.4), last = 0.02 + 0.07 * dice.Next();
                for (int i = 0, from = (int)(at * Rate); i < Rate * last * 5 && from + i < x.Length; i++)
                {
                    double t = (double)i / Rate;
                    x[from + i] += loud * Math.Exp(-t / last) * (Math.Sin(2 * Math.PI * f * t) + 0.6 * Math.Sin(2 * Math.PI * f * 1.53 * t) + 0.4 * Math.Sin(2 * Math.PI * f * 2.29 * t));
                }
            }
            return Cue(x, 0.95);
        }

        /// <summary>A crack, then the rest of the lightning's path heard from further and further away.</summary>
        private static float[] Thunder()
        {
            const double seconds = 7;
            int n = (int)(Rate * seconds);
            var deep = Noise(Two(seconds), 351, f => Hump(f, 35, 2, 150, 1.6));
            var tear = Noise(Two(seconds), 352, f => Hump(f, 300, 1.5, 1500, 1.8));
            var roll = new double[n];
            var dice = new Dice(353);
            for (int k = 0; k < 17; k++)
            {
                double at = k == 0 ? 0 : 5.2 * Math.Pow(dice.Next(), 1.4), loud = k == 0 ? 1.2 : (0.35 + 0.65 * dice.Next()) * Math.Exp(-at / 2.6), last = 0.16 + 0.5 * dice.Next();
                for (int i = (int)(at * Rate); i < n; i++) { double t = (double)i / Rate - at; roll[i] += loud * Math.Min(1, t / 0.03) * Math.Exp(-t / last); }
            }
            var x = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate;
                x[i] = Math.Tanh(0.8 * roll[i] * (deep[i] + 0.55 * tear[i] * Math.Exp(-t / 0.7))) * Math.Min(1, (seconds - t) / 1.5);
            }
            return Cue(x, 0.9);
        }

        /// <summary>A shock wave going over: pressure jumps at the nose's and again at the tail's.</summary>
        private static float[] Boom()
        {
            int n = (int)(Rate * 2.2);
            var x = new double[n];
            var after = Noise(Two(2.2), 361, f => Hump(f, 40, 2, 170, 1.7));
            for (int two = 0; two < 2; two++)
                for (int i = 0, at = (int)(Rate * 0.11 * two); at + i < n; i++)
                {
                    double t = (double)i / Rate;
                    x[at + i] += Math.Min(1, i / 10.0) * (Math.Exp(-t / 0.028) * (1 - t / 0.05) * 1.3 + 0.8 * Math.Exp(-t / 0.05) * Math.Sin(2 * Math.PI * 130 * t) + 0.30 * Math.Exp(-t / 0.4) * after[i]);
                }
            return Cue(x, 0.95);
        }
    }
}
