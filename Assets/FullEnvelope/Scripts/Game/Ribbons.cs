using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>Strips that turn to face the camera, gathered afresh every frame into one mesh.</summary>
    public sealed class Ribbons
    {
        private const int Most = 60000;
        private readonly Material material;
        private readonly Mesh mesh;
        private readonly List<Vector3> v = new List<Vector3>(4096);
        private readonly List<Color32> c = new List<Color32>(4096);
        private readonly List<Vector2> uv = new List<Vector2>(4096);
        private readonly List<int> t = new List<int>(8192);

        public Ribbons(Material material, string name)
        {
            this.material = material;
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
        }

        public void Clear() { v.Clear(); c.Clear(); uv.Clear(); t.Clear(); }

        /// <summary>From a to b, both from the camera, with half-widths and opacities at each end.</summary>
        public void Add(Vec3 a, Vec3 b, Vec3 sideA, Vec3 sideB, double alphaA, double alphaB, Color32 colour)
        {
            if (v.Count > Most) return;
            int at = v.Count;
            v.Add((a + sideA).ToUnity()); v.Add((a - sideA).ToUnity()); v.Add((b - sideB).ToUnity()); v.Add((b + sideB).ToUnity());
            Color32 ca = colour, cb = colour;
            ca.a = (byte)(M.Clamp01(alphaA) * 255); cb.a = (byte)(M.Clamp01(alphaB) * 255);
            c.Add(ca); c.Add(ca); c.Add(cb); c.Add(cb);
            uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(-1, 0)); uv.Add(new Vector2(-1, 0)); uv.Add(new Vector2(1, 0));
            t.Add(at); t.Add(at + 1); t.Add(at + 2); t.Add(at); t.Add(at + 2); t.Add(at + 3);
        }

        /// <summary>A plain streak, at least share of its distance wide, so it never thins to nothing.</summary>
        public void Streak(Vec3 a, Vec3 b, double halfM, double share, double alpha, Color32 colour)
        {
            var side = (b - a).Cross(a).Normalized();
            Add(a, b, side * Math.Max(halfM, a.Length() * share), side * Math.Max(halfM, b.Length() * share), alpha, alpha, colour);
        }

        public void Draw(Camera camera)
        {
            if (t.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            var p = new RenderParams(material) { worldBounds = mesh.bounds, camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(p, mesh, 0, Matrix4x4.identity);
        }
    }

    /// <summary>
    /// Contrails from the engines at high altitude, vapour from the wingtips when pulling hard, and
    /// smoke from an aircraft shot down. Points are dropped in the world every 50 ms and stay there.
    /// </summary>
    public sealed class Trails
    {
        private sealed class Point { public Vec3 pos; public double time, soft; public bool connected; }

        private sealed class Emitter
        {
            public readonly double life, startWidth, endWidth, alpha, fadeIn;
            public readonly Color32 colour;
            public readonly List<Point> points = new List<Point>();
            public bool wasOn;
            /// <summary>Where the trail comes out right now; joins the last point dropped to the aircraft.</summary>
            public Vec3 head;
            public Emitter(double life, double startWidth, double endWidth, double alpha, double fadeIn, Color32 colour)
            { this.life = life; this.startWidth = startWidth; this.endWidth = endWidth; this.alpha = alpha; this.fadeIn = fadeIn; this.colour = colour; }
        }

        private const int SoftPoints = 6;
        private static readonly Color32 White = new Color32(247, 250, 255, 255), Smoke = new Color32(41, 38, 38, 255);
        private readonly Emitter[] contrails = new Emitter[4], vortices = new Emitter[2], all = new Emitter[7];
        private readonly Emitter smoke = new Emitter(9.0, 1.2, 13.0, 0.85, 0.03, Smoke);
        private double lastEmit = -1.0, lastTime;

        public Trails()
        {
            for (int i = 0; i < 4; i++) all[i] = contrails[i] = new Emitter(30.0, 0.8, 24.0, 0.36, 0.12, White);
            for (int i = 0; i < 2; i++) all[4 + i] = vortices[i] = new Emitter(1.6, 0.35, 1.6, 0.5, 0.03, White);
            all[6] = smoke;
        }

        public void Clear()
        {
            foreach (var e in all) { e.points.Clear(); e.wasOn = false; }
            lastEmit = -1.0;
        }

        public void Update(Telemetry t, AircraftSpec spec, bool burning = false)
        {
            // The clock going backwards means the flight was restarted.
            if (t.timeS < lastTime) Clear();
            lastTime = t.timeS;
            foreach (var e in all) { int n = 0; while (n < e.points.Count && t.timeS - e.points[n].time > e.life) n++; if (n > 0) e.points.RemoveRange(0, n); }
            bool drop = t.timeS - lastEmit >= 0.05;
            if (drop) lastEmit = t.timeS;

            // Contrails form in the cold air of the upper troposphere and lower stratosphere.
            double alt = t.altitudeFt * 0.3048;
            bool on = !t.crashed && t.thrustN > 0 && alt >= 7500 && alt <= 16500 && spec.engineKind == EngineKind.Jet;
            // Up to four: neighbouring engines' trails merge, so a big jet's are spread across its nozzles.
            var picks = (Vec3[])spec.nozzles.Clone();
            if (picks.Length > 4)
            {
                Array.Sort(picks, (a, b) => a.y.CompareTo(b.y));
                int n = picks.Length;
                picks = new[] { picks[0], picks[n / 2 - 1], picks[n / 2], picks[n - 1] };
            }
            for (int i = 0; i < 4; i++)
            {
                bool has = i < picks.Length;
                Emit(contrails[i], has ? t.position + t.attitude.Rotate(picks[i] + new Vec3(-2, 0, 0)) : t.position, on && has, t.timeS, drop);
            }
            bool vapour = !t.crashed && !t.onGround && t.trueKt > 150 && (t.loadFactor > Math.Max(1.6, 0.5 * spec.maxLoadFactor) || Math.Abs(t.alphaDeg) > 14);
            for (int i = 0; i < 2; i++)
                Emit(vortices[i], t.position + t.attitude.Rotate(new Vec3(spec.wingtip.x, (i == 0 ? -1 : 1) * spec.wingtip.y, spec.wingtip.z)), vapour, t.timeS, drop);
            Emit(smoke, t.position, burning, t.timeS, drop);
        }

        private static void Emit(Emitter e, Vec3 pos, bool on, double time, bool drop)
        {
            e.head = pos;
            if (!drop) return;
            if (on)
            {
                double before = e.points.Count > 0 ? e.points[e.points.Count - 1].soft : 0.0;
                e.points.Add(new Point { pos = pos, time = time, connected = e.wasOn, soft = e.wasOn ? Math.Min(1.0, before + 1.0 / SoftPoints) : 0.0 });
            }
            else if (e.wasOn)
            {
                for (int k = 0; k < Math.Min(SoftPoints, e.points.Count); k++)
                {
                    var p = e.points[e.points.Count - 1 - k];
                    p.soft = Math.Min(p.soft, (double)k / SoftPoints);
                }
            }
            e.wasOn = on;
        }

        public void Build(Ribbons into, Vec3 eye, double now)
        {
            foreach (var e in all)
            {
                Point prev = null;
                // The last stretch runs to where the aircraft is now, or the trail would lag behind it.
                var live = e.wasOn ? new Point { pos = e.head, time = now, connected = true, soft = 1.0 } : null;
                for (int k = 0; k <= e.points.Count; k++)
                {
                    var p = k < e.points.Count ? e.points[k] : live;
                    if (p == null) break;
                    var a = prev;
                    prev = p;
                    if (a == null || !p.connected || (p.pos - a.pos).Length() < 0.01) continue;
                    Vec3 r0 = a.pos - eye, r1 = p.pos - eye;
                    var side = (r1 - r0).Cross(r0).Normalized();
                    double Width(Point q) => e.startWidth + (e.endWidth - e.startWidth) * Math.Pow(M.Clamp01((now - q.time) / e.life), 0.6);
                    double Alpha(Point q) => e.alpha * q.soft * M.Clamp01((now - q.time) / e.fadeIn) * Math.Pow(1 - M.Clamp01((now - q.time) / e.life), 1.5);
                    into.Add(r0, r1, side * Width(a), side * Width(p), Alpha(a), Alpha(p), e.colour);
                }
            }
        }

        /// <summary>Rounds in flight as short bright streaks.</summary>
        public static void Tracers(Ribbons into, Tracer[] rounds, Vec3 eye)
        {
            foreach (var r in rounds)
                into.Streak(r.position - r.velocity * 0.03 - eye, r.position - eye, 0.12, 0.0022, 1.0, r.yours ? new Color32(255, 219, 115, 255) : new Color32(255, 92, 56, 255));
        }
    }
}
