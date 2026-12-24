using System;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>The random numbers and the wood seen from above that the ground is painted with.</summary>
    public static class Tables
    {
        /// <summary>Entries along a side of the noise table. The ground's fine pattern sizes are 200 m / n because of it.</summary>
        public const int NoiseN = 240;
        private const int TreesN = 512;
        private const double TreesM = 240.0;

        /// <summary>Four random numbers to an entry, as bytes: Woods.cs reads the same ones the shader does.</summary>
        public static readonly byte[] Noise = MakeNoise();

        private static byte[] MakeNoise()
        {
            var rnd = new KotlinRandom(1066);
            var b = new byte[NoiseN * NoiseN * 4];
            for (int i = 0; i < b.Length; i++) b[i] = (byte)Math.Min(255, (int)(rnd.NextFloat() * 256f));
            return b;
        }

        /// <summary>The shader's tnoise(): one channel of smooth noise in patches one unit across.</summary>
        public static double Smooth(double x, double y, int channel)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y);
            double u = x - fx, v = y - fy;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            int i = (int)M.FloorMod(fx, NoiseN), j = (int)M.FloorMod(fy, NoiseN);
            int i1 = i + 1 == NoiseN ? 0 : i + 1, j1 = j + 1 == NoiseN ? 0 : j + 1;
            double a = Noise[(j * NoiseN + i) * 4 + channel], b = Noise[(j * NoiseN + i1) * 4 + channel];
            double c = Noise[(j1 * NoiseN + i) * 4 + channel], d = Noise[(j1 * NoiseN + i1) * 4 + channel];
            double ab = a + (b - a) * u, cd = c + (d - c) * u;
            return (ab + (cd - ab) * v) / 255.0;
        }

        public static Texture2D NoiseTexture()
        {
            var t = new Texture2D(NoiseN, NoiseN, TextureFormat.RGBA32, false, true) { name = "FE noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            t.SetPixelData(Noise, 0);
            t.Apply(false, true);
            return t;
        }

        /// <summary>
        /// A wood seen from above, four values a dot, 0 to 1: how far the crown there leans east and
        /// south (0.5 is straight up), its height, and the tone of its tree. Repeats both ways. The
        /// height averages 0.5, so a wood is as bright from afar as up close.
        /// </summary>
        public static Texture2D Treetops()
        {
            var rnd = new KotlinRandom(1215);
            const int n = TreesN;
            const double m = TreesM / n;
            var high = new float[n * n];
            var o = new Color32[n * n];
            for (int i = 0; i < o.Length; i++) o[i] = new Color32(128, 128, 0, 128);
            for (int k = 0; k < 2600; k++)
            {
                double x = rnd.NextDouble(0.0, n), y = rnd.NextDouble(0.0, n), r = rnd.NextDouble(2.2, 5.2) / m, top = rnd.NextDouble(0.55, 1.0);
                float tone = rnd.NextFloat();
                for (int j = (int)Math.Floor(y - r); j <= (int)Math.Ceiling(y + r); j++)
                for (int i = (int)Math.Floor(x - r); i <= (int)Math.Ceiling(x + r); i++)
                {
                    double u = (i - x) / r, v = (j - y) / r;
                    // Leaves in clumps, so that a crown isn't a ball.
                    double d2 = (u * u + v * v) * (1 + 0.35 * Math.Sin(5 * Math.Atan2(v, u) + tone * 40));
                    if (d2 >= 1) continue;
                    float h = (float)(top * Math.Sqrt(1 - d2 * 0.85));
                    int at = M.FloorMod(j, n) * n + M.FloorMod(i, n);
                    if (h <= high[at]) continue;
                    high[at] = h;
                    o[at].r = (byte)(M.Clamp01(0.5 + 0.45 * u) * 255);
                    o[at].g = (byte)(M.Clamp01(0.5 + 0.45 * v) * 255);
                    o[at].a = (byte)(tone * 255);
                }
            }
            double sum = 0;
            foreach (float h in high) sum += h;
            double scale = 0.5 / (sum / high.Length);
            for (int i = 0; i < o.Length; i++) o[i].b = (byte)(M.Clamp01(high[i] * scale) * 255);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "FE treetops", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels32(o);
            t.Apply(true, true);
            return t;
        }
    }
}
