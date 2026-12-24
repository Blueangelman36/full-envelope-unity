using System;
using FullEnvelope.Sim;
using UnityEngine;
using Terrain = FullEnvelope.Sim.Terrain;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Where the clouds are: a map of one 32 km square, repeated, drifting on the wind. Red is how much
    /// cloud stands there, green how high it reaches in the layer, blue how near the middle of a storm it is, alpha
    /// how much sun it stops. Clouds.shader gives it depth; the ground and the aircraft read their shade from it.
    /// </summary>
    public sealed class CloudField
    {
        public const int N = 512;
        private const double Tile = Storms.TileM;

        private readonly Texture2D map;
        private readonly float[] rank;          // each place's order among all, 0 to 1: a cover of 30% fills the top 30%
        private readonly float[] lump;
        private readonly float[] shade = new float[N * N];
        private readonly ushort[] dots = new ushort[N * N * 4];
        private Weather madeFor;
        private Weather weather = Weather.Still;

        /// <summary>Metres from the clouds' base to the top of the tallest.</summary>
        public double Depth { get; private set; } = 2000.0;

        public CloudField(RenderKit kit)
        {
            map = new Texture2D(N, N, TextureFormat.RGBAHalf, true, true) { name = "FE clouds", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            (rank, lump) = Field();
            Shader.SetGlobalTexture("_FE_CloudNoise", kit.cloudNoise);
        }

        // Smooth noise that repeats every period cells.
        private static double Noise(double x, double y, int period, int seed)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y), u = x - fx, v = y - fy;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            int i = M.FloorMod((int)fx, period), j = M.FloorMod((int)fy, period), i1 = (i + 1) % period, j1 = (j + 1) % period;
            double At(int a, int b) => Terrain.Lattice(a + seed * 131, b + seed * 57);
            double ab = At(i, j) + (At(i1, j) - At(i, j)) * u, cd = At(i, j1) + (At(i1, j1) - At(i, j1)) * u;
            return ab + (cd - ab) * v;
        }

        /// <summary>1 at the middle of a cell falling to 0 at its edge as a dome does, cells scattered unevenly.</summary>
        private static double Cells(double x, double y, int period, int seed)
        {
            int fx = (int)Math.Floor(x), fy = (int)Math.Floor(y);
            double best = 9;
            for (int b = -1; b <= 1; b++)
            for (int a = -1; a <= 1; a++)
            {
                int i = M.FloorMod(fx + a, period), j = M.FloorMod(fy + b, period);
                double dx = fx + a + Terrain.Lattice(i + seed * 977, j) - x, dy = fy + b + Terrain.Lattice(i, j + seed * 613) - y;
                best = Math.Min(best, dx * dx + dy * dy);
            }
            return Math.Max(0, 1 - best);
        }

        private static (float[], float[]) Field()
        {
            var v = new float[N * N];
            var small = new float[N * N];
            System.Threading.Tasks.Parallel.For(0, N, j =>
            {
                for (int i = 0; i < N; i++)
                {
                    double x = (double)i / N, y = (double)j / N;
                    double broad = Noise(x * 5, y * 5, 5, 1) * 0.6 + Noise(x * 11, y * 11, 11, 2) * 0.4;
                    double heaps = Cells(x * 14, y * 14, 14, 3) * 0.6 + Cells(x * 29, y * 29, 29, 4) * 0.4;
                    double bits = Noise(x * 64, y * 64, 64, 5);
                    v[j * N + i] = (float)(broad * 0.50 + heaps * 0.42 + bits * 0.08);
                    small[j * N + i] = (float)(Cells(x * 40, y * 40, 40, 6) * 0.6 + bits * 0.4);
                }
            });
            var order = new int[v.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort((float[])v.Clone(), order);
            for (int i = 0; i < order.Length; i++) v[order[i]] = (float)i / order.Length;
            return (v, small);
        }

        /// <summary>Makes the map again if the weather has changed, and tells the shaders where the clouds are.</summary>
        public void Update(Weather w, Vec3 drift, double cirrus, double dark)
        {
            weather = w;
            if (madeFor == null || !madeFor.Same(w)) Make(w);
            double driftE = M.FloorMod(drift.y, Tile), driftN = M.FloorMod(drift.x, Tile);
            Shader.SetGlobalTexture("_FE_CloudMap", map);
            Shader.SetGlobalVector("_FE_CloudLayer", new Vector4((float)w.baseM, (float)Depth, (float)driftE, (float)driftN));
            Shader.SetGlobalVector("_FE_CloudLook", new Vector4((float)w.cover, (float)dark, 0.88f, (float)cirrus));
        }

        private void Make(Weather w)
        {
            madeFor = w;
            double fair = 700 + 1300 * M.Smooth(0.05, 0.6, w.cover);
            Depth = w.thunder ? Storms.HeightM : fair;
            double cut = 1 - w.cover - 0.08 * M.Smooth(0, 0.1, w.cover), soft = 0.16 + 0.34 * w.cover, layer = w.Layer;
            System.Threading.Tasks.Parallel.For(0, N, j =>
            {
                for (int i = 0; i < N; i++)
                {
                    int k = j * N + i;
                    // The middle of a cloud is deep inside its edge; a closed layer has no edges.
                    double c = w.cover <= 0.001 ? 0 : M.Clamp01((rank[k] - cut) / soft);
                    c = Math.Max(c, layer * layer * (0.72 + 0.28 * lump[k]));
                    if (w.cover >= 0.999) c = Math.Max(c, 0.85);
                    // Round-shouldered: rising steeply at the edge and level in the middle.
                    double top = (0.15 + 0.85 * Math.Sqrt(M.Clamp01(1 - (1 - c) * (1 - c)))) * (0.45 + 0.35 * c + 0.20 * lump[k]);
                    double storm = 0;
                    if (w.thunder)
                    {
                        top *= fair / Depth;
                        double e = (double)i / N * Tile, n = (double)j / N * Tile;
                        foreach (var s in Storms.All)
                        {
                            double dn = n - s.x, de = e - s.y;
                            dn -= Math.Round(dn / Tile) * Tile; de -= Math.Round(de / Tile) * Tile;
                            double d = M.Hypot(dn, de) / s.z;
                            double here = M.Clamp01(1.25 - d);
                            if (here <= 0) continue;
                            storm = Math.Max(storm, here / 1.25);
                        }
                    }
                    double stops = Math.Max(M.Smooth(0.12, 0.55, c), M.Smooth(0.10, 0.40, storm));
                    shade[k] = (float)stops;
                    // Halves, not bytes: 255 steps of height would show as terraces.
                    dots[k * 4] = Mathf.FloatToHalf((float)M.Clamp01(c));
                    dots[k * 4 + 1] = Mathf.FloatToHalf((float)M.Clamp(top, 0.02, 1));
                    dots[k * 4 + 2] = Mathf.FloatToHalf((float)storm);
                    dots[k * 4 + 3] = Mathf.FloatToHalf((float)stops);
                }
            });
            map.SetPixelData(dots, 0);
            map.Apply(true, false);
        }

        /// <summary>How much sun gets past the clouds to a place, 1 all of it. As SunThroughClouds() in Core.hlsl.</summary>
        public double SunAt(Vec3 p, Vec3 drift, Vector3 sun)
        {
            double mid = weather.baseM + 150, h = -p.z;
            double up = Math.Max(mid - h, 0) / Math.Max(sun.y, 0.12);
            double e = (p.y - drift.y + sun.x * up) / Tile * N - 0.5, n = (p.x - drift.x + sun.z * up) / Tile * N - 0.5;
            int i = (int)Math.Floor(e), j = (int)Math.Floor(n);
            double u = e - i, v = n - j;
            double At(int a, int b) => shade[M.FloorMod(j + b, N) * N + M.FloorMod(i + a, N)];
            double s = (At(0, 0) * (1 - u) + At(1, 0) * u) * (1 - v) + (At(0, 1) * (1 - u) + At(1, 1) * u) * v;
            return 1 - 0.88 * s * (1 - M.Smooth(mid - 300, mid + 400, h));
        }
    }
}
