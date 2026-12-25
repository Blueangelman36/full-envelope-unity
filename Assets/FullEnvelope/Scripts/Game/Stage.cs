using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;
using Terrain = FullEnvelope.Sim.Terrain;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Draws the flight. The camera stands at the origin and never moves; everything else is put
    /// where it is from the eye, every frame, so that a flight a thousand kilometres out is as steady
    /// as one at the runway.
    /// </summary>
    public sealed class Stage
    {
        private const double PassingReach = 40000.0;

        public readonly Camera camera;
        private readonly RenderKit kit;
        private readonly Transform root;
        private readonly Light sun;
        private readonly SkyLight sky;
        private readonly CloudField clouds;
        private readonly Ground ground;
        private readonly Woods woods;
        private readonly Scenery scenery;
        private readonly Mesh ball, nextRing, ring;
        private readonly Volume volume;
        private readonly ColorAdjustments exposure;
        private readonly Ribbons lit, bright, bolt;
        private readonly Dictionary<string, AircraftView> crafts = new Dictionary<string, AircraftView>();
        private readonly List<AircraftView> passing = new List<AircraftView>();
        private readonly List<string> passingKind = new List<string>();
        private Trails trails = new Trails(), mateTrails = new Trails();
        private readonly Trails foeTrails = new Trails();
        private int foeRound = -1;
        private float shown = -1f;
        private GraphicsLevel? level;

        public Shot shot { get; private set; }
        public Overhead overhead { get; private set; }
        /// <summary>For taking still pictures: everything there at once, no easing in.</summary>
        public bool still;

        public Stage(RenderKit kit, Transform root)
        {
            this.kit = kit;
            this.root = root;
            var go = new GameObject("Camera") { tag = "MainCamera" };
            go.transform.SetParent(root, false);
            camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            camera.useOcclusionCulling = false;
            var extra = go.AddComponent<UniversalAdditionalCameraData>();
            extra.renderPostProcessing = true;
            extra.requiresDepthTexture = true;
            extra.dithering = true;

            var lamp = new GameObject("Sun");
            lamp.transform.SetParent(root, false);
            sun = lamp.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.02f;
            sun.shadowNormalBias = 0.35f;
            RenderSettings.sun = sun;
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;

            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.profile = UnityEngine.Object.Instantiate(kit.look);
            if (!volume.profile.TryGet(out exposure)) exposure = volume.profile.Add<ColorAdjustments>();
            exposure.postExposure.overrideState = true;

            Shader.SetGlobalTexture("_FE_Noise", Tables.NoiseTexture());
            Shader.SetGlobalTexture("_FE_Trees", Tables.Treetops());
            sky = new SkyLight(kit);
            clouds = new CloudField(kit);
            ground = new Ground(kit);
            woods = new Woods(kit);
            scenery = new Scenery(kit, root);
            ball = Ball();
            nextRing = Scenery.Ring(MountainRun.RadiusM, new Color32(255, 184, 41, 0));
            ring = Scenery.Ring(MountainRun.RadiusM, new Color32(150, 180, 210, 0));
            lit = new Ribbons(kit.ribbonLit, "FE trails");
            bright = new Ribbons(kit.ribbonLight, "FE tracers");
            bolt = new Ribbons(kit.ribbonLight, "FE lightning");
        }

        /// <summary>Unit directions all round, for the sky to be worked out on.</summary>
        private static Mesh Ball()
        {
            const int round = 24, up = 16;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int j = 0; j <= up; j++) for (int i = 0; i <= round; i++)
            {
                double a = 2 * Math.PI * i / round, e = Math.PI * ((double)j / up - 0.5);
                v.Add(new Vector3((float)(Math.Cos(e) * Math.Cos(a)), (float)Math.Sin(e), (float)(Math.Cos(e) * Math.Sin(a))));
            }
            for (int j = 0; j < up; j++) for (int i = 0; i < round; i++)
            {
                int p = j * (round + 1) + i, q = p + round + 1;
                t.AddRange(new[] { p, q, q + 1, p, q + 1, p + 1 });
            }
            var m = new Mesh { name = "FE sky" };
            m.SetVertices(v); m.SetTriangles(t, 0, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            m.UploadMeshData(true);
            return m;
        }

        public void Quality(GraphicsLevel g)
        {
            if (level == g) return;
            level = g;
            var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            bool high = g == GraphicsLevel.High, low = g == GraphicsLevel.Low;
            urp.renderScale = high ? 1f : low ? 0.6f : 0.8f;
            urp.msaaSampleCount = low ? 2 : 4;
            urp.shadowCascadeCount = high ? 4 : 2;
            urp.mainLightShadowmapResolution = high ? 2048 : 1024;
            ground.Detail(high ? 64 : low ? 32 : 48, high ? 4 : low ? 8 : 6);
            woods.Reach = high ? 1800 : low ? 700 : 1200;
            woods.NearReach = high ? 450 : low ? 0 : 250;
            AircraftView.FineWithin = high ? 7f : low ? 0f : 3.5f;
            CloudsFeature.Shrink = high ? 2 : low ? 4 : 3;
            CloudsFeature.Steps = high ? 72 : low ? 28 : 44;
            CloudsFeature.LightSteps = high ? 5 : low ? 3 : 4;
        }

        public void Restart()
        {
            trails.Clear(); mateTrails.Clear(); foeTrails.Clear();
        }

        /// <summary>The trails behind the bomber stay with the bomber.</summary>
        public void ChangeSeats()
        {
            (trails, mateTrails) = (mateTrails, trails);
            trails.Clear();
        }

        private AircraftView Craft(string slot, AircraftSpec spec)
        {
            if (crafts.TryGetValue(slot, out var v) && v.spec == spec) { v.root.SetActive(true); return v; }
            v?.Destroy();
            return crafts[slot] = new AircraftView(spec, kit, root, true);
        }

        private void Hide(string slot) { if (crafts.TryGetValue(slot, out var v) && v.root.activeSelf) v.root.SetActive(false); }

        /// <summary>Puts everything where it is for this frame.</summary>
        public void Draw(Session s, CameraRig rig, double dt)
        {
            Quality(s.settings.graphics);
            var t = s.now;
            var spec = s.sim.spec;
            shot = rig.Take(t, spec, dt, s.paused);
            var eye = shot.eye;
            double altitude = -eye.z;
            var weather = s.weather;
            var drift = s.sim.air.Drift;

            clouds.Update(weather, drift, overhead?.cirrus ?? 0, overhead?.dark ?? 0);
            overhead = new Overhead(weather, drift, eye, t.timeS, clouds.Depth);
            clouds.Update(weather, drift, overhead.cirrus, overhead.dark);
            CloudsFeature.On = weather.cover > 0.01;
            Shader.SetGlobalVector("_FE_Cam", new Vector4(0, 0, 0, (float)(t.timeS % 3600.0)));
            sky.Update(s.challenge == null ? s.settings.hour : SkyLight.Midday, eye, weather, overhead.shut, overhead.dark, overhead.rain, overhead.strike?.flash ?? 0);

            // The light, and how far the lens opens for it: that takes a moment, like an eye.
            sun.transform.rotation = Quaternion.LookRotation(-sky.Sun);
            sun.color = Color.white;
            sun.intensity = 1f;
            var c = sky.SunColour;
            float top = Mathf.Max(c.r, Mathf.Max(c.g, c.b), 1e-4f);
            sun.color = new Color(c.r / top, c.g / top, c.b / top);
            sun.intensity = top;
            shown = shown < 0 || still ? sky.Exposure : Mathf.Lerp(shown, sky.Exposure, 1f - Mathf.Exp((float)-dt / 0.6f));
            exposure.postExposure.value = Mathf.Log(shown, 2f);

            double reach = Math.Max(500000.0, 1.15 * Math.Sqrt(12742000.0 * Math.Max(altitude, 0)));
            camera.transform.rotation = Quaternion.LookRotation(shot.forward.ToUnity(), shot.up.ToUnity());
            camera.fieldOfView = (float)shot.fovDeg;
            camera.nearClipPlane = (float)shot.near;
            camera.farClipPlane = (float)(reach * 1.2);
            bool inside = rig.view == CameraView.Cockpit;
            CloudsFeature.From = inside ? 3f : 0f;
            var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            // Shadows reach only as far as they can be told apart, from the aircraft's distance outward.
            double toCraft = (t.position - eye).Length();
            double agl = altitude - Terrain.Height(eye.y, eye.x);
            urp.shadowDistance = (float)M.Clamp(Math.Max(toCraft * 1.5 + spec.lengthM, agl < 600 ? 700 : inside ? 25 : 150), inside ? 25 : 60, 1500);

            // Aircraft.
            bool launch = t.companion != null;
            if (inside)
            {
                Instruments.Around.Clear();
                foreach (var o in s.others) if (!o.falling) Instruments.Around.Add((o.position, Math.Atan2(o.velocity.y, o.velocity.x), !o.traffic));
                var run = s.challenge;
                Instruments.Next = run != null && run.next < run.gates.Length ? run.gates[run.next].position : (Vec3?)null;
            }
            Craft("own", spec).Pose(t, t.position - eye, inside ? camera : null, launch, altitude);
            trails.Update(t, spec);
            if (s.mate != null && (s.mate.position - eye).Length() < PassingReach)
                Craft("mate", t.companion.spec).Pose(s.mate, s.mate.position - eye, null, true, altitude);
            else Hide("mate");
            if (s.mate != null) mateTrails.Update(s.mate, t.companion.spec);
            Others(s, t, eye, altitude);

            // The world.
            scenery.Update(eye, weather, t.timeS);
            ground.Draw(eye, agl, camera);
            woods.Draw(eye, agl, camera, still);
            var skyDraw = new RenderParams(kit.sky) { worldBounds = ball.bounds, camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(skyDraw, ball, 0, Matrix4x4.identity);
            Gates(s.challenge, eye);

            // Thin things.
            lit.Clear(); bright.Clear(); bolt.Clear();
            trails.Build(lit, eye, t.timeS);
            if (s.mate != null) mateTrails.Build(lit, eye, t.timeS);
            if (s.challenge != null)
            {
                foeTrails.Build(lit, eye, t.timeS);
                Trails.Tracers(bright, s.challenge.tracers, eye);
            }
            if (overhead.rain > 0.02)
            {
                // The fly-by and tower cameras stand still; the others go with the aircraft.
                var moving = rig.view == CameraView.FlyBy || rig.view == CameraView.Tower ? Vec3.Zero : t.velocity;
                Rain.Build(lit, overhead.rain, eye, eye + shot.forward * 15.0, moving, t.wind, t.timeS);
            }
            if (overhead.strike != null) Lightning.Build(bolt, overhead.strike, eye);
            lit.Draw(camera); bright.Draw(camera); bolt.Draw(camera);
        }

        private void Others(Session s, Telemetry t, Vec3 eye, double altitude)
        {
            int used = 0;
            bool foe = false;
            foreach (var o in s.others)
            {
                bool near = (o.position - eye).Length() < PassingReach;
                double burner = o.falling ? 1.0 : o.afterburner;
                var snap = AircraftView.Snapshot(t.timeS, o.position, o.attitude, o.velocity, o.load, burner, o.gearDown);
                if (!o.traffic)
                {
                    int round = s.challenge?.round ?? -1;
                    if (round != foeRound) { foeTrails.Clear(); foeRound = round; }
                    foeTrails.Update(snap, o.spec, o.falling);
                    if (near) { Craft("foe", o.spec).Pose(snap, o.position - eye, null, false, altitude, o.falling); foe = true; }
                    continue;
                }
                if (!near) continue;
                while (used < passing.Count && passingKind[used] != o.spec.id)
                {
                    // Traffic keeps its order, so this happens only when who is flying changes.
                    passing[used].Destroy();
                    passing.RemoveAt(used); passingKind.RemoveAt(used);
                }
                if (used == passing.Count) { passing.Add(new AircraftView(o.spec, kit, root)); passingKind.Add(o.spec.id); }
                passing[used].root.SetActive(true);
                passing[used++].Pose(snap, o.position - eye, null, false, altitude);
            }
            for (int i = used; i < passing.Count; i++) passing[i].root.SetActive(false);
            if (!foe) Hide("foe");
        }

        private void Gates(ChallengeState c, Vec3 eye)
        {
            if (c == null) return;
            // The next one, and the two after it.
            for (int i = c.next; i < Math.Min(c.next + 3, c.gates.Length); i++)
            {
                var g = c.gates[i];
                var at = Matrix4x4.TRS((g.position - eye).ToUnity(), Quaternion.LookRotation(g.way.ToUnity()), Vector3.one);
                var p = new RenderParams(kit.solid) { camera = camera, shadowCastingMode = ShadowCastingMode.Off };
                p.worldBounds = new Bounds(at.GetColumn(3), Vector3.one * 260f);
                Graphics.RenderMesh(p, i == c.next ? nextRing : ring, 0, at);
            }
        }

        /// <summary>Keeps the trails going while the picture isn't drawn.</summary>
        public void Follow(Session s)
        {
            trails.Update(s.now, s.sim.spec);
            if (s.mate != null) mateTrails.Update(s.mate, s.now.companion.spec);
        }

        /// <summary>How much of the sun a place gets past the clouds, for anything that wants to know.</summary>
        public double SunOn(Vec3 p, Vec3 drift) => clouds.SunAt(p, drift, sky.Sun);
    }
}
