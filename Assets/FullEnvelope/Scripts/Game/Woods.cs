using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FullEnvelope.Sim;
using UnityEngine;
using Terrain = FullEnvelope.Sim.Terrain;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Stands real trees where the ground shader paints woods and hedges, near the camera. The country
    /// is cut in squares; each square's trees are one mesh, made on another thread when it comes near.
    /// Follows GroundColour.hlsl: change both.
    /// </summary>
    public sealed class Woods
    {
        private const double Square = 200.0;
        private const double Every = 8.5;       // one chance of a tree in each square this size

        private sealed class Patch
        {
            public Mesh mesh;
            public bool near;
            public Task<Built> making;
            public bool makingNear;
        }

        private sealed class Built { public Vector3[] v, n; public Color32[] c; public int[] t; public Bounds bounds; }

        private readonly Material material;
        private readonly Dictionary<(int, int), Patch> patches = new Dictionary<(int, int), Patch>();
        private readonly List<(int, int)> gone = new List<(int, int)>();
        private int making;

        public Woods(RenderKit kit) { material = kit.tree; }

        /// <summary>How far off trees stand, metres; 0 for none.</summary>
        public double Reach = 1500.0;
        public double NearReach = 450.0;

        public void Draw(Vec3 eye, double heightAboveGround, Camera camera, bool wait = false)
        {
            bool any = Reach > 0 && heightAboveGround < Reach * 1.2;
            if (any)
            {
                Shader.SetGlobalVector("_Reach", new Vector4((float)(Reach * 0.8), (float)Reach, 0, 0));
                int r = (int)Math.Ceiling(Reach / Square) + 1;
                int ci = (int)Math.Floor(eye.y / Square), cj = (int)Math.Floor(eye.x / Square);
                for (int ring = 0; ring <= r; ring++)
                for (int j = -ring; j <= ring; j++)
                for (int i = -ring; i <= ring; i++)
                {
                    if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                    var key = (ci + i, cj + j);
                    double de = (key.Item1 + 0.5) * Square - eye.y, dn = (key.Item2 + 0.5) * Square - eye.x;
                    double d = M.Hypot(de, dn);
                    if (d > Reach + Square * 0.71) continue;
                    if (!patches.TryGetValue(key, out var p)) patches[key] = p = new Patch();
                    bool near = d < (p.near ? NearReach * 1.2 : NearReach);
                    if (p.making == null && (p.mesh == null || p.near != near) && (making < 6 || wait))
                    {
                        making++;
                        p.makingNear = near;
                        p.making = Task.Run(() => Build(key.Item1, key.Item2, near));
                        if (wait) p.making.Wait();
                    }
                }
            }
            int uploads = wait ? int.MaxValue : 3;
            var fresh = new RenderParams(material) { camera = camera, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            foreach (var kv in patches)
            {
                var p = kv.Value;
                if (p.making != null && p.making.IsCompleted && uploads > 0)
                {
                    uploads--;
                    making--;
                    Take(p, p.making.Result);
                    p.near = p.makingNear;
                    p.making = null;
                }
                double e = kv.Key.Item1 * Square - eye.y, n = kv.Key.Item2 * Square - eye.x;
                double d = M.Hypot(e + Square / 2, n + Square / 2);
                if (d > Reach + Square * 2.5 || !any) { if (p.making == null) gone.Add(kv.Key); continue; }
                if (p.mesh == null || p.mesh.vertexCount == 0) continue;
                var at = new Vector3((float)e, (float)eye.z, (float)n);
                fresh.worldBounds = new Bounds(p.mesh.bounds.center + at, p.mesh.bounds.size);
                Graphics.RenderMesh(fresh, p.mesh, 0, Matrix4x4.Translate(at));
            }
            foreach (var key in gone)
            {
                if (patches[key].mesh != null) UnityEngine.Object.Destroy(patches[key].mesh);
                patches.Remove(key);
            }
            gone.Clear();
        }

        private static void Take(Patch p, Built b)
        {
            if (p.mesh == null) p.mesh = new Mesh { name = "FE trees" };
            p.mesh.Clear();
            if (b.v.Length == 0) return;
            p.mesh.indexFormat = b.v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            p.mesh.vertices = b.v;
            p.mesh.normals = b.n;
            p.mesh.colors32 = b.c;
            p.mesh.SetTriangles(b.t, 0, false);
            p.mesh.bounds = b.bounds;
        }

        // ---- Where trees stand -------------------------------------------------------------

        private static double Smooth(double a, double b, double x) => M.Smooth(a, b, x);
        private static float Frac(float v) => v - Mathf.Floor(v);
        // The shader's fhash(), in the same 32-bit steps.
        private static float Hash(float x, float y)
        {
            float a = Frac(x * 0.1031f), b = Frac(y * 0.1031f), c = Frac(x * 0.1031f);
            float d = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
            a += d; b += d; c += d;
            return Frac((a + b) * c);
        }

        /// <summary>How sure a tree is to stand at a place, 0 to 1. slope: 0 level.</summary>
        public static double Chance(double east, double north, double slope)
        {
            double dRun = Terrain.DistanceToRunway(east, north);
            double away = Smooth(550.0, 1000.0, dRun);
            if (away <= 0) return 0;
            double mreg = Terrain.MountainRegion(east, north, dRun);
            double lake = Terrain.LakeMask(east, north) * (1 - mreg) * Smooth(5000.0, 6500.0, dRun);
            if (lake > 0.2) return 0;
            double px = M.FloorMod(east, 48000.0), py = M.FloorMod(-north, 48000.0);
            double bx = (Terrain.Noise(east / 2400.0 + 311.0, -north / 2400.0 + 311.0) - 0.5) * 460.0;
            double by = (Terrain.Noise(east / 2400.0 + 157.0, -north / 2400.0 + 157.0) - 0.5) * 460.0;
            double wx = px + bx, wy = py + by;

            double strip = M.FloorMod(Math.Floor(wy / 400.0), 120.0);
            double cx = wx / 400.0 + Hash((float)strip, 3f), cy = wy / 400.0;
            double fx = cx - Math.Floor(cx), fy = cy - Math.Floor(cy);
            float kx = (float)M.FloorMod(Math.Floor(cx), 120.0), ky = (float)M.FloorMod(Math.Floor(cy), 120.0);
            bool alongX = Hash(kx + 17f, ky + 17f) > 0.5f;
            double split = 0.3 + 0.4 * Hash(kx + 31f, ky + 31f);
            double a = alongX ? fx : fy, b = alongX ? fy : fx;
            split += (Hash(kx + 23f, ky + 23f) - 0.5) * 0.36 * (b - 0.5);
            float side = a >= split ? 1f : 0f;
            float h = Hash(kx + 43f + side * 7f, ky + 43f + side * 7f);
            double split2 = 0.32 + 0.5 * h + (Hash(kx + 57f + side * 3f, ky + 57f + side * 3f) - 0.5) * 0.36 * (a - 0.5);
            double e = Math.Min(Math.Min(Math.Min(fx, 1 - fx), Math.Min(fy, 1 - fy)), Math.Abs(a - split)) * 400.0;
            if (h < 0.72f) e = Math.Min(e, Math.Abs(b - split2) * 400.0);
            double k = 0;
            if (e < 13)
            {
                double crown = Tables.Smooth(px / 20.0, py / 20.0, 0) + 0.5 * Tables.Smooth(east / 60.0, north / 60.0, 1);
                k = Smooth(0.82, 0.90, crown - 0.03 * Math.Max(e - 3.0, 0.0)) * (e < 5 ? 1 : 0.4);
            }
            if (Hash(kx + 7.7f, ky + 7.7f) >= 0.965f) k = 1;
            double wn = 0.5 * Tables.Smooth(east / 1600.0, north / 1600.0, 0) + 0.25 * Tables.Smooth(east / 800.0, north / 800.0, 1)
                + 0.125 * Tables.Smooth(east / 400.0, north / 400.0, 2) + slope * 0.8;
            k = Math.Max(k, Smooth(0.563, 0.577, wn));

            double rx = Math.Abs(M.FloorMod((wx + 1200.0) / 2400.0, 1.0) - 0.5) * 2400.0, ry = Math.Abs(M.FloorMod((wy + 1200.0) / 2400.0, 1.0) - 0.5) * 2400.0;
            if (Math.Min(rx, ry) < 7.0 && mreg < 0.5) return 0;
            if (mreg < 0.15 && dRun > 1500.0)
            {
                double ox = Math.Floor(wx / 2400.0 + 0.5), oy = Math.Floor(wy / 2400.0 + 0.5);
                float pick = Hash((float)M.FloorMod(ox, 20.0) + 61f, (float)M.FloorMod(oy, 20.0) + 61f);
                double out2 = M.Hypot(wx - ox * 2400.0, wy - oy * 2400.0);
                if (pick < 0.4f && out2 < 440.0)
                {
                    double size = 150.0 + 170.0 * Frac(pick * 25f);
                    if (out2 + 200.0 * (Tables.Smooth(east / 150.0, north / 150.0, 0) - 0.5) < size + 6) k *= 0.0;
                }
            }
            if (mreg > 0.15)
            {
                double height = Terrain.Height(east, north, 8.0);
                double wild = 1 - Smooth(1400.0, 1900.0, height + 250.0 * Tables.Smooth(east / 600.0, north / 600.0, 3));
                k = M.Mix(k, wild, Smooth(0.15, 0.45, mreg));
            }
            k *= 1 - Smooth(0.24, 0.34, slope);
            return k * away;
        }

        // ---- What they look like -----------------------------------------------------------

        private sealed class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Color32> c = new List<Color32>();
            public readonly List<int> t = new List<int>();

            public int Ring(Vector3 foot, float y, float r, int sides, float turn, float upness, Color32 col, float ragged, System.Random rnd)
            {
                int at = v.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = turn + i * Mathf.PI * 2f / sides;
                    float rr = r * (1f + ragged * ((float)rnd.NextDouble() - 0.5f));
                    float yy = y + ragged * r * 0.5f * ((float)rnd.NextDouble() - 0.5f);
                    var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Add(foot + o * rr + Vector3.up * yy, (o + Vector3.up * upness).normalized, col, yy);
                }
                return at;
            }

            public int Add(Vector3 p, Vector3 normal, Color32 col, float up)
            {
                v.Add(p); n.Add(normal);
                col.a = (byte)Mathf.Clamp(up * 4f, 0f, 255f);
                c.Add(col);
                return v.Count - 1;
            }

            public void Band(int a, int b, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    t.Add(a + i); t.Add(b + i); t.Add(b + j); t.Add(a + i); t.Add(b + j); t.Add(a + j);
                }
            }

            public void Cap(int a, int top, int sides)
            {
                for (int i = 0; i < sides; i++) { t.Add(a + i); t.Add(top); t.Add(a + (i + 1) % sides); }
            }
        }

        private static Color32 Tint(float r, float g, float b, float k) => new Color32((byte)Mathf.Clamp(r * k * 255f, 0, 255), (byte)Mathf.Clamp(g * k * 255f, 0, 255), (byte)Mathf.Clamp(b * k * 255f, 0, 255), 0);

        private static Built Build(int si, int sj, bool near)
        {
            var rnd = new System.Random(si * 73856093 ^ sj * 19349663);
            var m = new Builder();
            int count = (int)(Square / Every);
            double e0 = si * Square, n0 = sj * Square;
            for (int j = 0; j < count; j++)
            for (int i = 0; i < count; i++)
            {
                double x = (i + rnd.NextDouble()) * Square / count, z = (j + rnd.NextDouble()) * Square / count;
                float size = (float)rnd.NextDouble(), luck = (float)rnd.NextDouble(), tone = (float)rnd.NextDouble(), turn = (float)rnd.NextDouble() * 6.28f, kind = (float)rnd.NextDouble();
                double e = e0 + x, n = n0 + z;
                double h = Terrain.Height(e, n, 8.0);
                double slope;
                {
                    double gx = (Terrain.Height(e + 8, n, 8.0) - h) / 8, gz = (Terrain.Height(e, n + 8, 8.0) - h) / 8;
                    slope = 1 - 1 / Math.Sqrt(1 + gx * gx + gz * gz);
                }
                if (Chance(e, n, slope) < 0.15 + 0.8 * luck) continue;
                var foot = new Vector3((float)x, (float)h - 0.4f, (float)z);
                bool conifer = kind < M.Clamp01(0.22 + (h - 250) / 900.0);
                float k = 0.78f + 0.5f * tone;
                var bark = Tint(0.24f, 0.20f, 0.16f, 1f);
                if (conifer)
                {
                    float tall = 11f + 12f * size, wide = tall * (0.17f + 0.05f * tone);
                    var col = Tint(0.105f, 0.175f, 0.095f, k);
                    int sides = near ? 7 : 5, tiers = near ? 3 : 1;
                    if (near) { int a = m.Ring(foot, 0, 0.22f, 4, turn, 0, bark, 0, rnd), b = m.Ring(foot, tall * 0.2f, 0.18f, 4, turn, 0, bark, 0, rnd); m.Band(a, b, 4); }
                    for (int q = 0; q < tiers; q++)
                    {
                        float y0 = tall * (tiers == 1 ? 0.10f : 0.12f + 0.27f * q), y1 = tiers == 1 ? tall : Mathf.Min(tall, y0 + tall * 0.48f);
                        float r = wide * (tiers == 1 ? 1f : 1f - 0.29f * q);
                        int a = m.Ring(foot, y0, r, sides, turn + q, 0.45f, col, near ? 0.30f : 0.1f, rnd);
                        int top = m.Add(foot + Vector3.up * y1, Vector3.up, col, y1);
                        m.Cap(a, top, sides);
                    }
                }
                else
                {
                    float tall = 8f + 11f * size, wide = tall * (0.30f + 0.12f * tone);
                    var col = tone > 0.85f ? Tint(0.24f, 0.26f, 0.11f, k) : Tint(0.150f, 0.225f, 0.100f, k);
                    int sides = near ? 8 : 5;
                    float low = tall * 0.22f;
                    if (near) { int a = m.Ring(foot, 0, 0.28f, 4, turn, 0, bark, 0, rnd), b = m.Ring(foot, low * 1.5f, 0.2f, 4, turn, 0, bark, 0, rnd); m.Band(a, b, 4); }
                    float rag = near ? 0.34f : 0.12f;
                    int r0 = m.Ring(foot, low, wide * 0.55f, sides, turn, -0.7f, col, rag, rnd);
                    int r1 = m.Ring(foot, tall * 0.48f, wide, sides, turn + 0.4f, 0.05f, col, rag, rnd);
                    m.Band(r0, r1, sides);
                    int last = r1;
                    if (near) { last = m.Ring(foot, tall * 0.78f, wide * 0.74f, sides, turn + 0.8f, 0.9f, col, rag, rnd); m.Band(r1, last, sides); }
                    int top = m.Add(foot + Vector3.up * tall, Vector3.up, col, tall);
                    m.Cap(last, top, sides);
                }
            }
            var o = new Built { v = m.v.ToArray(), n = m.n.ToArray(), c = m.c.ToArray(), t = m.t.ToArray() };
            if (o.v.Length > 0)
            {
                Vector3 lo = o.v[0], hi = o.v[0];
                foreach (var p in o.v) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                o.bounds = new Bounds((lo + hi) / 2, hi - lo + Vector3.one * 2);
            }
            return o;
        }
    }
}
