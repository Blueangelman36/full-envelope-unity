using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>The airfield, the villages near it, its lights and windsock, and the parked aircraft.</summary>
    public sealed class Scenery
    {
        private static readonly Vec3 SockAt = new Vec3(420.0, 62.0, -6.6);
        private static readonly (string id, double north, double east)[] ParkedAt = { ("asf", 760, 124), ("asf", 786, 124), ("asf", 812, 124), ("m3r", 950, 124.5) };

        private readonly Transform world;       // everything fixed to the ground, moved as one
        private readonly Transform sock;
        private readonly GameObject far;
        private readonly GameObject parked;

        public Scenery(RenderKit kit, Transform parent)
        {
            world = new GameObject("Airfield").transform;
            world.SetParent(parent, false);
            var built = new Material(kit.solid) { name = "buildings" };
            built.SetFloat("_Curved", 1);
            built.SetFloat("_Lamps", 9);
            foreach (string name in new[] { "airfield", "villages" }) Add(name, ModelFile.Load(name).parts[0].mesh, built, true);
            Add("lights", Lights(), built, false);
            Add("tarmac", Tarmac(), kit.tarmac, false);
            sock = Add("windsock", ModelFile.Load("windsock").parts[0].mesh, kit.solid, true).transform;
            sock.localPosition = SockAt.ToUnity();
            far = world.gameObject;

            parked = new GameObject("Parked");
            parked.transform.SetParent(world, false);
            foreach (var (id, north, east) in ParkedAt)
            {
                var spec = Aircraft.ById(id);
                var v = new AircraftView(spec, kit, parked.transform);
                var t = AircraftView.Snapshot(0.5, Vec3.Zero, Quat.FromEuler(0, v.file.stancePitch, 0), Vec3.Zero, 1, 0, true);
                v.Pose(t, new Vec3(north, east, -v.file.stanceHeight), null, false, 0);
            }
        }

        private GameObject Add(string name, Mesh mesh, Material material, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(world, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        public void Update(Vec3 eye, Weather w, double timeS)
        {
            world.localPosition = (-eye).ToUnity();
            double away = (new Vec3(1000, 0, 0) - eye).Length();
            far.SetActive(away < 90000);
            parked.SetActive((new Vec3(900, 120, 0) - eye).Length() < 7000);
            // The sock streams out level in 15 knots, and hangs down in none.
            double kt = w.windKt * (1 + 0.6 * w.turbulence * Math.Sin(timeS * 1.7) * Math.Sin(timeS * 0.61));
            double droop = M.Rad(80 * M.Clamp(1 - kt / 15, 0.03, 1.0));
            sock.localRotation = Quat.FromEuler(0, -droop, M.Rad(w.windFromDeg + 180 + 4 * w.turbulence * Math.Sin(timeS * 2.3))).ToUnity();
        }

        // ---- Meshes ------------------------------------------------------------------------

        private sealed class Boxes
        {
            private readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            private readonly List<Color32> c = new List<Color32>();
            private readonly List<int> t = new List<int>();

            /// <summary>Middle and half sizes: north, east, up.</summary>
            public void Box(double x, double y, double up, double hx, double hy, double hz, Color32 col)
            {
                var m = new Vector3((float)y, (float)up, (float)x);
                var h = new Vector3((float)hy, (float)hz, (float)hx);
                for (int a = 0; a < 3; a++)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 o = Vector3.zero, p = Vector3.zero, q = Vector3.zero;
                    o[a] = s; p[(a + 1) % 3] = 1; q[(a + 2) % 3] = s;
                    int at = v.Count;
                    foreach (var k in new[] { -p - q, -p + q, p + q, p - q }) { v.Add(m + Vector3.Scale(o + k, h)); n.Add(o); c.Add(col); }
                    t.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
                }
            }

            public Mesh Make(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateBounds();
                m.UploadMeshData(true);
                return m;
            }
        }

        private static Mesh Lights()
        {
            var m = new Boxes();
            var post = new Color32(148, 148, 140, 20);
            var white = new Color32(255, 245, 209, 0);
            var red = new Color32(255, 38, 26, 0);
            var green = new Color32(51, 255, 89, 0);
            var blue = new Color32(40, 90, 255, 0);
            double hw = FlightSim.RunwayWidthM / 2 + 1.0;
            for (double x = 0; x <= FlightSim.RunwayLengthM; x += 60)
                foreach (int s in new[] { -1, 1 }) { m.Box(x, s * hw, 0.2, 0.06, 0.06, 0.2, post); m.Box(x, s * hw, 0.47, 0.13, 0.13, 0.08, white); }
            for (int y = -20; y <= 20; y += 4)
            {
                m.Box(-2, y, 0.25, 0.15, 0.2, 0.15, green);
                m.Box(FlightSim.RunwayLengthM + 2, y, 0.25, 0.15, 0.2, 0.15, red);
            }
            for (double x = 0; x <= 3000; x += 60) foreach (double y in new[] { 78.0, 102.0 })
                if (Math.Abs(x - 40) > 14 && Math.Abs(x - 1500) > 14 && Math.Abs(x - 2960) > 14 && (y < 100 || x < 640 || x > 1160)) m.Box(x, y, 0.2, 0.08, 0.08, 0.16, blue);
            for (int k = 1; k <= 15; k++)
            {
                double x = -60.0 * k;
                m.Box(x, 0, 1.5, 0.12, 0.12, 1.5, post);
                m.Box(x, 0, 3.0, 0.08, k == 5 ? 15 : 2.5, 0.06, post);
                int n = k == 5 ? 15 : 2;
                for (int i = -n; i <= n; i++) m.Box(x, i * (k == 5 ? 1.0 : 1.2), 3.16, 0.14, 0.14, 0.1, white);
            }
            // Glide-slope lights left of the touchdown zone: two red, two white is on the path.
            for (int i = 0; i < 4; i++) m.Box(400, -32 - i * 9.0, 0.6, 0.6, 1.5, 0.35, post);
            return m.Make("lights");
        }

        private static Mesh Tarmac()
        {
            var v = new List<Vector3>(); var a = new List<Vector2>(); var k = new List<Vector2>(); var t = new List<int>();
            // Cut into pieces, so it can follow the ground's curve.
            void Rect(double x0, double x1, double y0, double y1, double up, int kind, Func<double, double, Vector2> local)
            {
                int nx = Math.Max(1, (int)Math.Ceiling((x1 - x0) / 60)), ny = Math.Max(1, (int)Math.Ceiling((y1 - y0) / 60));
                int at = v.Count;
                for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++)
                {
                    double x = x0 + (x1 - x0) * i / nx, y = y0 + (y1 - y0) * j / ny;
                    v.Add(new Vector3((float)y, (float)up, (float)x)); a.Add(local(x, y)); k.Add(new Vector2(kind, 0));
                }
                for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
                {
                    int p = at + j * (nx + 1) + i, q = p + nx + 1;
                    t.Add(p); t.Add(p + 1); t.Add(q + 1); t.Add(p); t.Add(q + 1); t.Add(q);
                }
            }
            double hw = FlightSim.RunwayWidthM / 2;
            Rect(650, 1150, 101, 140, 0.010, 2, (x, y) => new Vector2((float)x, (float)y));
            Rect(-20, 3020, 78.5, 101.5, 0.015, 1, (x, y) => new Vector2((float)x, (float)(y - 90)));
            foreach (double c in new[] { 40.0, 1500.0, 2960.0 }) Rect(c - 11.5, c + 11.5, 20, 80, 0.020, 1, (x, y) => new Vector2((float)y, (float)(x - c)));
            Rect(-60, FlightSim.RunwayLengthM + 60, -hw, hw, 0.025, 0, (x, y) => new Vector2((float)x, (float)y));
            var m = new Mesh { name = "tarmac" };
            m.SetVertices(v); m.SetUVs(0, a); m.SetUVs(1, k); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>A ring to fly through, round the way ahead (+z).</summary>
        public static Mesh Ring(double radius, Color32 colour)
        {
            const int round = 72, thick = 8;
            const double half = 2.2;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
            for (int s = 0; s <= round; s++)
            {
                double a = 2 * Math.PI * s / round;
                var o = new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0);
                for (int k = 0; k <= thick; k++)
                {
                    double b = 2 * Math.PI * k / thick;
                    var f = o * (float)Math.Cos(b) + Vector3.forward * (float)Math.Sin(b);
                    v.Add(o * (float)(radius + half) + f * (float)half); n.Add(f); c.Add(colour);
                }
            }
            for (int s = 0; s < round; s++) for (int k = 0; k < thick; k++)
            {
                int p = s * (thick + 1) + k, q = p + thick + 1;
                t.AddRange(new[] { p, q, q + 1, p, q + 1, p + 1 });
            }
            var m = new Mesh { name = "ring" };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
