using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>
    /// What is heard. Every frame it looks at the flight and sets how loud and how high each loop of
    /// <see cref="Voices"/> is, and starts a cue when something has happened since the last frame.
    ///
    /// Unity's own placing of sounds is not used: the camera never leaves the origin, and it knows nothing of
    /// the speed of sound. Here a camera that stands still hears an aircraft where it was when the
    /// sound set out, and one that is faster than sound not at all until its shock wave has gone over.
    /// </summary>
    public sealed class Sound
    {
        private sealed class Voice
        {
            public AudioSource source;
            public float gain, want, pitch = 1, pan;
        }

        /// <summary>The aircraft as it was a moment ago, for cameras that hear it late.</summary>
        private struct Moment
        {
            public double at, spool, burner;
            public Vec3 position, velocity, nose;
        }

        /// <summary>Something heard from where the camera is: how loud (1 close by), how much higher, how far to the right, and whether from its front (1) or behind it (-1).</summary>
        private struct Heard
        {
            public double loud, clear, higher, right, front;
        }

        private const double RememberS = 20;

        private readonly App app;
        private readonly GameObject body;
        private readonly Dictionary<string, Voice> voices = new Dictionary<string, Voice>();
        private readonly Dictionary<string, AudioClip> cues = new Dictionary<string, AudioClip>();
        /// <summary>Cues of the flight, which stop with it, and those of the menu and the crash, which don't.</summary>
        private readonly AudioSource flight, always;
        private ConcurrentQueue<(string name, bool loop, float[] samples)> made;
        private readonly List<(double at, string cue, float loud, float pitch, float pan)> later = new List<(double, string, float, float, float)>();
        private readonly List<Moment> past = new List<Moment>();
        private readonly List<(string s, Color32 c, bool flash)> warnings = new List<(string, Color32, bool)>();
        private readonly HashSet<string> warned = new HashSet<string>();
        private readonly System.Random dice = new System.Random(5);

        private Telemetry was;
        private double spool, clock, lastCaution = -10, stoodFor, flapsMoved, brakeMoved;
        private double[] legUp = Array.Empty<double>();
        private Vec3 stood;
        private bool reached, struck, flightHeld;
        private int ringsPassed, ringsMissed, round;
        private double yours = 1;
        private bool finished, foeFalling, hadChallenge;

        /// <summary>Everything has been worked out and can be heard.</summary>
        public bool ready => made != null && voices.Count == Voices.Loops.Count + 2 && cues.Count == Voices.Cues.Count;
        /// <summary>How loud a loop is being played, 0 if it isn't; for the checks.</summary>
        public float Gain(string voice) => voices.TryGetValue(voice, out var v) && v.source.isPlaying ? v.source.volume : 0f;
        public float Pitch(string voice) => voices.TryGetValue(voice, out var v) ? v.source.pitch : 0f;
        /// <summary>The last cue played; for the checks.</summary>
        public string last { get; private set; } = "";

        public Sound(App app, GameObject camera, Transform parent)
        {
            this.app = app;
            if (camera.GetComponent<AudioListener>() == null) camera.AddComponent<AudioListener>();
            body = new GameObject("Sound");
            body.transform.SetParent(parent, false);
            flight = Source(null);
            always = Source(null);
            // Another pair of headphones, on a computer: Unity starts its sound again, and forgets what was made.
            AudioSettings.OnAudioConfigurationChanged += _ => { made = null; };
        }

        private AudioSource Source(AudioClip loop)
        {
            var s = body.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0; s.dopplerLevel = 0; s.bypassReverbZones = true;
            s.clip = loop; s.loop = loop != null;
            if (loop != null) s.volume = 0; else s.priority = 32;
            return s;
        }

        /// <summary>A new flight: nothing has happened yet, and the engines are already running as they are.</summary>
        public void Restart()
        {
            was = null;
            later.Clear(); past.Clear(); warned.Clear();
            flight.Stop();
            reached = true; stoodFor = 0;
        }

        /// <summary>The rocket plane has let go of the bomber, or the bomber of it.</summary>
        public void Dropped() { Restart(); Cue("lock", 0.9f); }

        public void Earned() => Cue("done", 0.35f);

        /// <summary>A button of the menu.</summary>
        public void Tap() { if (cues.TryGetValue("tap", out var c)) always.PlayOneShot(c, 0.35f); }

        private void Cue(string name, float loud, float pan = 0, bool evenPaused = false)
        {
            if (!cues.TryGetValue(name, out var c)) return;
            var s = evenPaused ? always : flight;
            s.panStereo = pan;
            s.PlayOneShot(c, loud);
            last = name;
        }

        private void Later(double seconds, string cue, double loud, double pan = 0) => later.Add((clock + seconds, cue, (float)loud, 1, (float)pan));

        /// <summary>Works the samples out beside the game, and turns each into a clip as it is finished.</summary>
        private void Make()
        {
            if (made == null)
            {
                foreach (var v in voices.Values) { UnityEngine.Object.Destroy(v.source.clip); UnityEngine.Object.Destroy(v.source); }
                foreach (var c in cues.Values) UnityEngine.Object.Destroy(c);
                voices.Clear(); cues.Clear();
                var to = made = new ConcurrentQueue<(string, bool, float[])>();
                Task.Run(() =>
                {
                    foreach (var v in Voices.Loops) to.Enqueue((v.Key, true, v.Value()));
                    foreach (var v in Voices.Cues) to.Enqueue((v.Key, false, v.Value()));
                });
            }
            if (!made.TryDequeue(out var m)) return;
            var clip = AudioClip.Create("FE " + m.name, m.samples.Length, 1, Voices.Rate, false);
            clip.SetData(m.samples, 0);
            if (!m.loop) { cues[m.name] = clip; return; }
            voices[m.name] = new Voice { source = Source(clip) };
            // The other aircraft that can be heard has its own two.
            if (m.name == "rumble" || m.name == "roar") voices[m.name + " of another"] = new Voice { source = Source(clip) };
        }

        private void Play(string name, double loud, double pitch = 1, double pan = 0)
        {
            if (!voices.TryGetValue(name, out var v)) return;
            v.want = Mathf.Clamp01((float)loud);
            v.pitch = Mathf.Clamp((float)pitch, 0.2f, 2.6f);
            v.pan = Mathf.Clamp((float)pan, -1f, 1f);
        }

        public void Update(double dt)
        {
            var level = app.session.settings.sound;
            AudioListener.volume = level == SoundLevel.Full ? 1f : level == SoundLevel.Medium ? 0.5f : level == SoundLevel.Quiet ? 0.2f : 0f;
            if (level != SoundLevel.Off || made != null) Make();
            foreach (var v in voices.Values) v.want = 0;
            bool quiet = app.session.paused || level == SoundLevel.Off;
            if (quiet != flightHeld) { flightHeld = quiet; if (quiet) flight.Pause(); else flight.UnPause(); }
            var t = app.session.now;
            // The crash itself, before the menu that comes up with it silences the rest.
            if (t.crashed && was != null && !was.crashed) Cue("crash", 0.9f, 0, true);
            if (!quiet)
            {
                clock += dt;
                Follow(t, dt);
            }
            if (!quiet || t.crashed) was = t;
            foreach (var v in voices.Values) Turn(v, dt);
        }

        /// <summary>Towards what is wanted, over a twentieth of a second: a jump would click.</summary>
        private void Turn(Voice v, double dt)
        {
            float on = 1f - Mathf.Exp((float)-dt / 0.05f);
            v.gain += (v.want - v.gain) * on;
            var s = v.source;
            if (v.want <= 0 && v.gain < 0.002f)
            {
                v.gain = 0;
                if (s.isPlaying) s.Stop();
                return;
            }
            s.volume = v.gain; s.pitch = v.pitch;
            s.panStereo += (v.pan - s.panStereo) * on;
            // Not all from their beginning, or two of the same would be one.
            if (!s.isPlaying) { s.timeSamples = dice.Next(s.clip.samples); s.Play(); }
        }

        // ---- Hearing things from where the camera is ------------------------------------------------------------

        private static double Fade(double metres, double near) => near / (near + metres);

        private static Heard From(Vec3 position, Vec3 velocity, Vec3 nose, Shot shot, Vec3 ears, double sound)
        {
            var d = position - shot.eye;
            double away = Math.Max(d.Length(), 0.1);
            var to = d / away;
            // Its speed away from here, and ours towards it: what stretches or squeezes the waves.
            double higher = (sound + M.Clamp(ears.Dot(to), -0.9 * sound, 0.9 * sound)) / Math.Max(sound + velocity.Dot(to), 0.35 * sound);
            return new Heard
            {
                loud = Fade(away, 90), clear = Math.Exp(-away / 1400), higher = M.Clamp(higher, 0.5, 2.0),
                right = 0.8 * to.Dot(shot.forward.Cross(shot.up)) * M.Clamp01(away / 30), front = -to.Dot(nose),
            };
        }

        /// <summary>
        /// What of the aircraft's past arrives here now: the latest moment whose sound has had time to
        /// come. None, when it flies faster than its sound and hasn't dragged its shock wave over us yet.
        /// </summary>
        private bool Arriving(double now, Vec3 eye, double sound, out Moment m)
        {
            for (int i = past.Count - 1; i >= 0; i--)
            {
                double early = now - past[i].at - (past[i].position - eye).Length() / sound;
                if (early < 0) continue;
                m = past[i];
                if (i + 1 < past.Count)
                {
                    // Between two frames, or the pitch would step.
                    var n = past[i + 1];
                    double late = -(now - n.at - (n.position - eye).Length() / sound), s = early / Math.Max(early + late, 1e-9);
                    m.position += (n.position - m.position) * s;
                    m.velocity += (n.velocity - m.velocity) * s;
                    m.spool += (n.spool - m.spool) * s; m.burner += (n.burner - m.burner) * s;
                }
                return true;
            }
            m = default;
            return false;
        }

        private void Remember(Telemetry t)
        {
            var m = new Moment { at = t.timeS, position = t.position, velocity = t.velocity, nose = t.attitude.Rotate(Vec3.X), spool = spool, burner = t.afterburner };
            if (past.Count == 0)
                // As if it had always flown as it does now.
                for (double back = RememberS; back > 0; back -= 0.05)
                {
                    var before = m;
                    before.at -= back; before.position -= t.velocity * back;
                    past.Add(before);
                }
            if (m.at > past[past.Count - 1].at) past.Add(m);
            int old = 0;
            while (old < past.Count && past[old].at < t.timeS - RememberS) old++;
            if (old > 200) past.RemoveRange(0, old);
        }

        // ---- The flight --------------------------------------------------------------------------------------------

        /// <summary>How an aircraft's engines sound beside the fighter's: higher or lower, and louder in the whole and in the whine.</summary>
        private static (double pitch, double loud, double whine) Engines(string id) =>
            id == "swb" ? (0.86, 1.05, 1.0) : id == "fwb" ? (0.76, 0.8, 0.8) : id == "m3r" ? (1.06, 1.05, 1.1)
            : id == "m3b" ? (0.94, 1.12, 1.1) : id == "hb" ? (1.12, 1.0, 1.7) : (1.0, 0.95, 1.0);

        private void Follow(Telemetry t, double dt)
        {
            var spec = app.session.sim.spec;
            var view = app.rig.view;
            var shot = app.stage.shot;
            bool inside = view == CameraView.Cockpit, standing = view == CameraView.FlyBy || view == CameraView.Tower;
            var air = Atmosphere.At(Math.Max(-t.position.z, 0));
            // Thin air carries little. In space there would be nothing at all; a trace of it stays, so it doesn't seem broken.
            double thin = Math.Max(0.12, Math.Pow(air.density / Atmosphere.SeaLevelDensity, 0.3));
            bool rocket = spec.engineKind == EngineKind.Rocket;

            double open = t.crashed || t.flameout ? 0 : rocket ? (t.thrustN > 1 ? 1 : 0) : 0.28 + 0.72 * Math.Min(1, t.throttle / PilotInput.AfterburnerStart);
            spool = was == null || rocket ? open : spool + (open - spool) * (1 - Math.Exp(-dt / (open > spool ? 1.3 : 1.8)));
            Remember(t);

            double fast = t.equivalentKt / 500;
            var (tone, loud, whine) = Engines(spec.id);
            if (inside)
            {
                stoodFor = 0; reached = true;
                double hush = 1 - 0.55 * M.Smooth(0.95, 1.10, t.mach);   // Its own noise can't catch it up.
                if (rocket) Play("rocket", 0.85 * spool);
                else
                {
                    Play("rumble", loud * (0.22 * Math.Min(1, spool * 3) + 0.42 * spool * spool) * hush, 0.75 + 0.25 * spool);
                    Play("roar", loud * 0.16 * spool * spool * hush);
                    Play("whine", whine * (0.06 + 0.05 * spool) * Math.Min(1, spool * 4), tone * (0.42 + 0.58 * spool));
                    Play("burner", 0.45 * t.afterburner * hush, 0.92);
                }
                Play("cabin", 0.11);
                Play("wind", 0.62 * Math.Pow(Math.Min(fast, 1.5), 1.4) + 0.22 * t.gearPosition * Math.Min(fast * 2, 1), 0.72 + 0.5 * Math.Min(fast, 1.4));
                double beaten = 0.9 * M.Clamp01(t.stall) + (t.stallWarning ? 0.3 : 0) + 0.55 * t.speedBrakePosition * Math.Min(fast * 1.6, 1) + 0.35 * M.Clamp01((t.loadFactor - 4) / 5);
                Play("buffet", t.onGround ? 0 : 0.7 * Math.Min(beaten, 1.1));
                Play("hiss", t.reactionControl && Steering() ? 0.30 : 0, 0.8);
            }
            else if (standing)
            {
                bool moved = (shot.eye - stood).Length() > 1;
                stood = shot.eye;
                stoodFor = moved ? 0 : stoodFor + dt;
                bool now = Arriving(t.timeS, shot.eye, air.speedOfSound, out var m);
                // Its shock wave goes over: the first that is heard of it, if it is faster than its sound.
                if (now && !reached && stoodFor > 0.3 && m.velocity.Length() > air.speedOfSound)
                    Cue("boom", (float)M.Clamp(1.15 - (m.position - shot.eye).Length() / 5000, 0.1, 1));
                reached = now;
                if (now) Outside(From(m.position, m.velocity, m.nose, shot, Vec3.Zero, air.speedOfSound), m.spool, m.burner, t.crashed, rocket, spec.id, thin);
                Play("wind", 0.04 + 0.28 * Math.Min(app.session.weather.windKt / 40, 1), 0.62);
            }
            else
            {
                stoodFor = 0; reached = true;
                var h = From(t.position, t.velocity, t.attitude.Rotate(Vec3.X), shot, t.velocity, air.speedOfSound);
                h.higher = 1;
                Outside(h, spool, t.afterburner, t.crashed, rocket, spec.id, thin);
                Play("wind", 0.34 * Math.Pow(Math.Min(fast, 1.4), 1.3) + 0.12 * t.gearPosition * Math.Min(fast * 2, 1), 0.8 + 0.4 * Math.Min(fast, 1.4));
                Play("buffet", t.onGround ? 0 : 0.22 * M.Clamp01(t.stall) + 0.18 * t.speedBrakePosition * Math.Min(fast * 1.6, 1));
            }
            double machine = inside ? 1 : standing ? 0 : 0.35;
            Play("wheels", t.onGround ? 0.75 * machine * Math.Pow(M.Clamp01(t.groundKt / 130), 0.75) : 0, 0.45 + 0.75 * Math.Min(t.groundKt / 150, 1.5));
            double rain = app.stage.overhead?.rain ?? 0;
            Play("rain", rain * (inside ? 0.16 + 0.45 * Math.Min(fast * 1.8, 1) : 0.22), inside ? 0.85 : 1);
            Others(t, shot, inside, standing, air.speedOfSound, thin);
            Moving(t, dt, machine);
            Happened(t, shot, inside, standing, machine);
            Warn(t, spec, inside ? 1 : 0.5);

            foreach (var c in later) if (c.at <= clock) Cue(c.cue, c.loud, c.pan);
            later.RemoveAll(c => c.at <= clock);
        }

        private bool Steering() { var i = app.session.input; return Math.Abs(i.pitch) + Math.Abs(i.roll) + Math.Abs(i.yaw) > 0.08; }

        /// <summary>The engines from outside: the whine goes ahead of an aircraft, the roar behind it.</summary>
        private void Outside(Heard h, double spool, double burner, bool crashed, bool rocket, string id, double thin)
        {
            if (crashed) return;
            var (tone, loud, whine) = Engines(id);
            double behind = 0.62 - 0.38 * h.front, ahead = 0.62 + 0.38 * h.front, g = 1.35 * h.loud * thin * loud;
            if (rocket) { Play("rocket", 1.15 * g * behind * spool, h.higher, h.right); return; }
            Play("rumble", g * behind * (0.18 * Math.Min(1, spool * 3) + 0.85 * spool * spool), (0.78 + 0.22 * spool) * h.higher, h.right);
            Play("roar", g * behind * h.clear * (0.05 + 0.80 * spool * spool), (0.85 + 0.15 * spool) * h.higher, h.right);
            Play("whine", g * ahead * h.clear * h.clear * whine * (0.16 + 0.22 * spool) * Math.Min(1, spool * 4), tone * (0.42 + 0.58 * spool) * h.higher, h.right);
            Play("burner", 0.95 * g * behind * burner, h.higher, h.right);
        }

        /// <summary>Whichever other aircraft is loudest from here.</summary>
        private void Others(Telemetry t, Shot shot, bool inside, bool standing, double sound, double thin)
        {
            Heard best = default;
            double burner = 0;
            var ears = standing ? Vec3.Zero : t.velocity;
            void One(Vec3 position, Vec3 velocity, Vec3 nose, double lit)
            {
                if ((position - shot.eye).Length() > 5000) return;
                var h = From(position, velocity, nose, shot, ears, sound);
                if (h.loud * (1 + lit) > best.loud * (1 + burner)) { best = h; burner = lit; }
            }
            foreach (var o in app.session.others) One(o.position, o.velocity, o.attitude.Rotate(Vec3.X), o.afterburner);
            var mate = app.session.mate;
            if (mate != null) One(mate.position, mate.velocity, mate.attitude.Rotate(Vec3.X), mate.afterburner);
            if (best.loud <= 0) return;
            double g = (inside ? 0.40 : 0.85) * best.loud * thin * (0.62 - 0.38 * best.front);
            Play("rumble of another", g * (0.6 + 0.6 * burner), best.higher, best.right);
            Play("roar of another", g * best.clear * (inside ? 0.25 : 0.55), 0.95 * best.higher, best.right);
        }

        /// <summary>Wheels, flaps and speed brake on their way out or in.</summary>
        private void Moving(Telemetry t, double dt, double machine)
        {
            if (was == null) { flapsMoved = brakeMoved = 9; return; }
            flapsMoved = Math.Abs(t.flapPosition - was.flapPosition) > 1e-5 ? 0 : flapsMoved + dt;
            brakeMoved = Math.Abs(t.speedBrakePosition - was.speedBrakePosition) > 1e-5 ? 0 : brakeMoved + dt;
            bool gear = t.gearPosition > 0 && t.gearPosition < 1;
            double loud = gear ? 0.30 : flapsMoved < 0.08 ? 0.17 : brakeMoved < 0.08 ? 0.15 : 0;
            Play("motor", t.crashed ? 0 : loud * machine, gear ? 0.9 + 0.12 * t.gearPosition : flapsMoved < 0.08 ? 1.35 : 1.1);
        }

        private void Happened(Telemetry t, Shot shot, bool inside, bool standing, double machine)
        {
            var c = app.session.challenge;
            if (legUp.Length != (t.strutCompressionM?.Length ?? 0)) legUp = new double[t.strutCompressionM?.Length ?? 0];
            if (was == null)
            {
                for (int i = 0; i < legUp.Length; i++) legUp[i] = t.onGround ? 0 : 1;
                hadChallenge = c != null;
                if (c != null) { ringsPassed = c.next; ringsMissed = c.missed; round = c.round; yours = c.yours; finished = c.finished; }
                foeFalling = false; struck = true;
                return;
            }
            double step = Math.Max(0, t.timeS - was.timeS);
            // A fly-by camera is too far off to hear a tyre at the moment it touches.
            double near = standing ? Fade((t.position - shot.eye).Length(), 60) : inside ? 1 : 0.7;
            double sink = Math.Max(0, -was.verticalSpeedFpm / 196.85);
            for (int i = 0; i < legUp.Length; i++)
            {
                bool down = t.strutCompressionM[i] > 0.004;
                if (down && legUp[i] > 0.25 && !t.crashed)
                {
                    if (t.groundKt > 40) Cue("tyre", (float)(near * M.Clamp(0.25 + t.groundKt / 400, 0, 0.7)));
                    Cue("thump", (float)(near * M.Clamp(0.22 + sink * 0.16, 0, 1)));
                }
                legUp[i] = down ? 0 : legUp[i] + step;
            }
            if (machine > 0)
            {
                float m = (float)machine;
                bool locked = (t.gearPosition >= 1 && was.gearPosition < 1) || (t.gearPosition <= 0 && was.gearPosition > 0);
                if (locked) Cue("lock", 0.6f * m);
                if (t.gearDown != was.gearDown || t.brakes != was.brakes || t.speedBrake != was.speedBrake || (flapsMoved == 0 && was.flapPosition == flapsWere)) Cue("click", 0.45f * m);
                if (was.canDrop && !t.canDrop && !t.crashed) Cue("lock", 0.9f * m);
            }
            flapsWere = was.flapPosition;

            var strike = app.stage.overhead?.strike;
            if (strike != null && !struck)
            {
                double wait = strike.bolt.Count > 0 ? 0.5 + 1.6 * dice.NextDouble() : 1.5 + 3 * dice.NextDouble();
                Later(wait, "thunder", (inside ? 0.6 : 0.85) * (1 - 0.17 * wait), dice.NextDouble() - 0.5);
            }
            struck = strike != null;

            if (c == null) { hadChallenge = false; return; }
            if (!hadChallenge) { hadChallenge = true; ringsPassed = c.next; ringsMissed = c.missed; round = c.round; yours = c.yours; finished = c.finished; return; }
            if (c.missed > ringsMissed) Cue("miss", 0.5f);
            else if (c.next > ringsPassed && !c.finished) Cue("ring", 0.5f);
            if (c.finished && !finished) Cue("done", 0.6f);
            if (c.yours < yours - 1e-9) Cue("hit", 0.8f, (float)(dice.NextDouble() - 0.5));
            bool falling = false;
            foreach (var o in app.session.others) if (!o.traffic && o.falling)
            {
                falling = true;
                double d = (o.position - shot.eye).Length();
                if (!foeFalling) Later(Math.Min(d / 340, 6), "blast", M.Clamp(1.5 * Fade(d, 500), 0.15, 0.9));
            }
            foeFalling = falling;
            ringsPassed = c.next; ringsMissed = c.missed; yours = c.yours; round = c.round; finished = c.finished;
            if (c.kind == ChallengeKind.Dogfight && app.session.input.fire && !c.finished && !t.crashed) Play("gun", inside ? 0.75 : 0.55);
        }
        private double flapsWere;

        /// <summary>The same warnings as are written on the screen, so the two never disagree.</summary>
        private void Warn(Telemetry t, AircraftSpec spec, double loud)
        {
            warnings.Clear();
            if (!t.crashed) Hud.WarningsNow(t, spec, app.session.challenge, warnings);
            bool On(string s) { foreach (var w in warnings) if (w.s == s) return true; return false; }
            if (On("STALL")) Play("shaker", 0.55 * loud);
            // One voice at a time, the most pressing.
            if (On("PULL UP")) Play("whoop", 0.50 * loud);
            else if (On("OVERSPEED")) Play("clacker", 0.75 * loud);
            // On the way down only: after take-off the wheels are meant to be up.
            else if (On("GEAR UP") && t.verticalSpeedFpm < -100) Play("horn", 0.30 * loud);
            else if (On("ON YOUR TAIL")) Play("chirps", 0.15 * loud);
            foreach (var s in new[] { "OVER-G", "FLAMEOUT", "FUEL LOW", "GLIDING" })
            {
                if (!On(s)) { warned.Remove(s); continue; }
                if (!warned.Add(s) || clock - lastCaution < 4) continue;
                lastCaution = clock;
                Cue("caution", (float)(0.45 * loud));
            }
        }
    }
}
