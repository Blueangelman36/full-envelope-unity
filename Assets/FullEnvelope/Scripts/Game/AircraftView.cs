using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>One aircraft in the scene: its parts, moved to where the flight has them.</summary>
    public sealed class AircraftView
    {
        private static readonly Dictionary<string, ModelFile> Files = new Dictionary<string, ModelFile>();
        private static Mesh flameMesh;

        public readonly AircraftSpec spec;
        public readonly ModelFile file;
        public readonly GameObject root;
        /// <summary>The same parts with a fraction of the triangles.</summary>
        private readonly Mesh[] plain;
        private bool usesPlain;
        /// <summary>How many of its lengths away an aircraft is drawn from its plain copy; 0: always, but for the pilot's.</summary>
        public static float FineWithin = 7f;
        private readonly Transform[] parts;
        private readonly MeshRenderer[] renderers;
        private readonly MeshFilter[] filters;
        private readonly Transform[] flames;
        private readonly MeshRenderer[] flameRenderers;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly double sweepRange;
        private readonly Material inside;
        private Instruments instruments;

        public static ModelFile FileOf(string id)
        {
            if (!Files.TryGetValue(id, out var f)) Files[id] = f = ModelFile.Load(id);
            return f;
        }

        /// <summary>The far copy's meshes, one for each part of the near one.</summary>
        private static Mesh[] Plain(string id, ModelFile near)
        {
            var far = FileOf(id + "-far").parts;
            if (far.Length != near.parts.Length) throw new InvalidOperationException(id + "'s far copy has other parts: export the models again");
            var m = new Mesh[far.Length];
            for (int i = 0; i < m.Length; i++)
            {
                if (far[i].kind != near.parts[i].kind) throw new InvalidOperationException(id + "'s far copy has its parts in another order: export the models again");
                // Only the pilot sees the cockpit, and from half a metre.
                m[i] = far[i].kind == PartKind.COCKPIT || far[i].kind == PartKind.PROW ? near.parts[i].mesh : far[i].mesh;
            }
            return m;
        }

        /// <summary>late: drawn after the clouds, which keeps its edges clean against them. For the few that are near.</summary>
        public AircraftView(AircraftSpec spec, RenderKit kit, Transform parent, bool late = false)
        {
            this.spec = spec;
            file = FileOf(spec.id);
            root = new GameObject("Aircraft " + spec.id);
            root.transform.SetParent(parent, false);
            sweepRange = spec.sweep == null ? 0 : M.Rad(spec.sweep.aftDeg - spec.sweep.forwardDeg);
            var skin = new Material(kit.solid) { name = spec.id + " skin" };
            skin.SetFloat("_Detail", 1);
            skin.SetVector("_Skin", file.skin);
            skin.SetFloat("_TwoGreys", file.twoGreys ? 1 : 0);
            if (late) { skin.renderQueue = 2600; skin.SetFloat("_Late", 1); }
            inside = new Material(kit.solid) { name = spec.id + " inside" };
            inside.SetFloat("_Lamps", 1.1f);
            // The fighter sits under a glass bubble, and its model already has the shade of its corners in it.
            inside.SetFloat("_Indoors", spec.id == "asf" ? 3.2f : 1);
            parts = new Transform[file.parts.Length];
            renderers = new MeshRenderer[parts.Length];
            filters = new MeshFilter[parts.Length];
            plain = Plain(spec.id, file);
            for (int i = 0; i < parts.Length; i++)
            {
                var p = file.parts[i];
                var go = new GameObject(p.kind.ToString());
                go.transform.SetParent(root.transform, false);
                filters[i] = go.AddComponent<MeshFilter>();
                filters[i].sharedMesh = p.mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = p.kind == PartKind.CANOPY ? kit.glass : p.kind == PartKind.COCKPIT ? inside : skin;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (p.kind == PartKind.CANOPY || p.kind == PartKind.STROBES || p.kind == PartKind.NOZZLE_GLOW) r.shadowCastingMode = ShadowCastingMode.Off;
                parts[i] = go.transform;
                renderers[i] = r;
            }
            if (flameMesh == null) flameMesh = Flame();
            flames = new Transform[spec.nozzles.Length];
            flameRenderers = new MeshRenderer[flames.Length];
            for (int i = 0; i < flames.Length; i++)
            {
                var go = new GameObject("Flame");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = spec.nozzles[i].ToUnity();
                go.AddComponent<MeshFilter>().sharedMesh = flameMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kit.flame;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                flames[i] = go.transform;
                flameRenderers[i] = r;
            }
        }

        public void Destroy()
        {
            var seen = new HashSet<Material>();
            foreach (var r in renderers) if (r.sharedMaterial != inside && r.sharedMaterial.name.StartsWith(spec.id) && seen.Add(r.sharedMaterial)) UnityEngine.Object.Destroy(r.sharedMaterial);
            instruments?.Destroy();
            UnityEngine.Object.Destroy(inside);
            UnityEngine.Object.Destroy(root);
        }

        /// <summary>Two tubes, sheath and core, along -z from the nozzle, one long and one in radius. uv: how far along, 0 sheath or 1 core.</summary>
        private static Mesh Flame()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int sides = 20, rings = 24;
            for (int layer = 0; layer < 2; layer++)
            {
                int at = v.Count;
                for (int k = 0; k <= rings; k++)
                {
                    float x = (float)k / rings;
                    float wide = layer == 0 ? Mathf.Lerp(1.0f, 0.55f, x) * (1f + 0.25f * Mathf.Sin(x * Mathf.PI)) : Mathf.Lerp(0.72f, 0.12f, x);
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = 2 * Mathf.PI * i / sides;
                        var o = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                        v.Add(o * wide - Vector3.forward * x); n.Add(o); uv.Add(new Vector2(x, layer));
                    }
                }
                for (int k = 0; k < rings; k++) for (int i = 0; i < sides; i++)
                {
                    int p = at + k * (sides + 1) + i, q = p + sides + 1;
                    t.Add(p); t.Add(q); t.Add(q + 1); t.Add(p); t.Add(q + 1); t.Add(p + 1);
                }
            }
            var m = new Mesh { name = "FE flame" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>
        /// Moves everything to the flight as it is in t. at: from the camera, the simulation's axes. inside:
        /// seen from the pilot's seat, with its camera. launch: one of the pair of a wing drop.
        /// </summary>
        public void Pose(Telemetry t, Vec3 at, Camera pilots, bool launch, double altitudeM, bool falling = false)
        {
            bool inside = pilots != null;
            root.transform.localPosition = at.ToUnity();
            root.transform.localRotation = t.attitude.ToUnity();
            if (inside)
            {
                if (instruments == null) instruments = new Instruments(spec, root.transform, this.inside);
                instruments.Draw(t, p =>
                {
                    var v = pilots.WorldToViewportPoint(t.attitude.Rotate(p).ToUnity());
                    return v.z > 0 && v.x > -0.15f && v.x < 1.15f && v.y > -0.25f && v.y < 1.25f;
                });
            }
            if (instruments != null && instruments.body.activeSelf != inside) instruments.body.SetActive(inside);
            // A little further out than in, so that it doesn't flicker between the two.
            bool wantPlain = at.Length() > spec.lengthM * FineWithin * (usesPlain ? 0.9 : 1.0);
            if (wantPlain != usesPlain)
            {
                usesPlain = wantPlain;
                for (int i = 0; i < parts.Length; i++) filters[i].sharedMesh = usesPlain ? plain[i] : file.parts[i].mesh;
            }
            double sweep = sweepRange * t.wingSweep;
            bool strobe = StrobeOn(t.timeS) && !t.crashed;
            for (int i = 0; i < parts.Length; i++)
            {
                var p = file.parts[i];
                bool show;
                switch (p.kind)
                {
                    case PartKind.CANOPY: case PartKind.PILOT: case PartKind.NOSE: show = !inside; break;
                    case PartKind.COCKPIT: case PartKind.PROW: show = inside; break;
                    case PartKind.STROBES: show = strobe; break;
                    case PartKind.NOZZLE_GLOW: show = t.afterburner > 0.05 && !t.crashed; break;
                    case PartKind.PYLON: show = launch; break;
                    case PartKind.FLAP_PLUG: show = !launch; break;
                    case PartKind.NOSE_GEAR: case PartKind.MAIN_GEAR: show = t.gearPosition >= 0.01; break;
                    default: show = true; break;
                }
                if (renderers[i].enabled != show) renderers[i].enabled = show;
                if (!show) continue;
                double angle = Angle(p, t, sweep);
                double squash = p.leg >= 0 && t.strutCompressionM != null && p.leg < t.strutCompressionM.Length ? t.strutCompressionM[p.leg] : 0.0;
                var turn = angle == 0 ? Quaternion.identity : Axes.Turn(angle, p.axis);
                // About its hinge: up by the strut's squash first, then turned.
                var place = p.pivot + turn * (new Vector3(0, (float)squash, 0) - p.pivot);
                if (p.swing is Vector3 s && sweep != 0)
                {
                    // A swing wing turns back about its pivot, the tip moving aft on each side: about "down".
                    var w = Axes.Turn(p.side * sweep, Vector3.down);
                    place = s + w * (place - s);
                    turn = w * turn;
                }
                parts[i].localPosition = place;
                parts[i].localRotation = turn;
            }

            bool lit = t.afterburner > 0.05 && !t.crashed && !inside;
            bool rocket = spec.engineKind == EngineKind.Rocket;
            double burning = falling ? 2.5 : 1.0;
            // A rocket's plume balloons out as the air thins.
            double spread = rocket ? 1.0 + 3.0 * M.Smooth(15000.0, 60000.0, altitudeM) : 1.0;
            for (int i = 0; i < flames.Length; i++)
            {
                if (flameRenderers[i].enabled != lit) flameRenderers[i].enabled = lit;
                if (!lit) continue;
                double flicker = 1.0 + 0.05 * Math.Sin(t.timeS * 47.0 + i) + 0.03 * Math.Sin(t.timeS * 113.0 + 2 * i);
                float length = (float)((2.2 + 5.5 * t.afterburner) * flicker * burning * file.flameLength * (0.6 + 0.4 * spread));
                float width = (float)(0.46 * file.flameWidth * spread * burning);
                flames[i].localScale = new Vector3(width, width, length);
                block.SetVector("_Burn", new Vector4((float)((0.25 + 0.75 * t.afterburner) / Math.Sqrt(spread)), rocket ? 1 : 0, (float)Math.Sin(t.timeS * 61.0 + i), length));
                flameRenderers[i].SetPropertyBlock(block);
            }
        }

        public static bool StrobeOn(double timeS)
        {
            double k = timeS % 1.3;
            return k < 0.06 || (k > 0.16 && k < 0.22);
        }

        /// <summary>
        /// How far a part is turned about its hinge, in radians. Signs: a positive turn about a hinge
        /// pointing right moves a trailing edge down.
        /// </summary>
        private double Angle(ModelPart p, Telemetry t, double sweep)
        {
            double side = p.side;
            switch (p.kind)
            {
                case PartKind.STAB: return t.elevatorRad - side * 0.5 * t.aileronRad;
                case PartKind.FLAPERON: return M.Rad(30.0) * t.flapPosition - side * 0.6 * t.aileronRad;
                case PartKind.AILERON: return -side * t.aileronRad;
                case PartKind.LEADING_EDGE_FLAP: return -M.Rad(M.Clamp(t.alphaDeg - 3.0, 0.0, 20.0) + 12.0 * t.flapPosition);
                case PartKind.FLAP: case PartKind.FLAP_PLUG: return M.Rad(30.0) * t.flapPosition;
                case PartKind.ELEVON: return t.elevatorRad - side * t.aileronRad;
                case PartKind.ELEVATOR: return t.elevatorRad;
                case PartKind.WINGTIP: return side * sweep;
                case PartKind.SPOILER: return -Math.Min(M.Rad(45.0 * M.Clamp01(side * t.aileronRad / spec.aileronMax) + 40.0 * t.speedBrakePosition), M.Rad(60.0));
                case PartKind.DRAG_RUDDER_UPPER: return -Beak(side, t);
                case PartKind.DRAG_RUDDER_LOWER: return Beak(side, t);
                case PartKind.RUDDER: return -t.rudderRad;
                case PartKind.SPEED_BRAKE: return -M.Rad(55.0) * t.speedBrakePosition;
                case PartKind.NOSE_GEAR: case PartKind.MAIN_GEAR: return p.travel * (1 - M.Smooth(0.2, 1.0, t.gearPosition));
                case PartKind.NOSE_DOOR: case PartKind.MAIN_DOOR: return p.travel * M.Clamp01(t.gearPosition * 5);
                default: return 0.0;
            }
        }

        private double Beak(double side, Telemetry t) => M.Rad(35.0) * Math.Max(t.speedBrakePosition, M.Clamp01(side * t.rudderRad / spec.rudderMax));

        /// <summary>An aircraft that isn't simulated, as a snapshot to draw: flaps up, controls centred.</summary>
        public static Telemetry Snapshot(double timeS, Vec3 position, Quat attitude, Vec3 velocity, double load, double burner, bool gear) => new Telemetry
        {
            timeS = timeS, position = position, attitude = attitude, velocity = velocity, altitudeFt = -position.z / 0.3048,
            gearDown = gear, gearPosition = gear ? 1.0 : 0.0, strutCompressionM = Array.Empty<double>(), alphaDeg = 3.0 * (load - 1), loadFactor = load,
            afterburner = burner, thrustN = 1.0, trueKt = velocity.Length() * 1.943844, crashReason = "", wind = Vec3.Zero,
        };
    }
}
