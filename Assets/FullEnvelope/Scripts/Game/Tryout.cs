using System;
using System.Collections;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Flies the real app with a keyboard and mouse that aren't there, and says in the log whether it did what
    /// a pilot would expect: NeverExceed.exe -try. It covers what the simulation's checks can't: that keys, buttons, menus
    /// and settings reach the aircraft. Exit code 1 if anything failed.
    /// </summary>
    public sealed class Tryout : MonoBehaviour
    {
        /// <summary>Hears what the player would, measures it, and lets none of it out: checks are run at night too.</summary>
        private sealed class Ear : MonoBehaviour
        {
            private readonly object gate = new object();
            private double sum, high, low, slow;
            private float peak;
            private long n;

            private void OnAudioFilterRead(float[] data, int channels)
            {
                lock (gate)
                {
                    double k = 1 - Math.Exp(-2 * Math.PI * 400 / AudioRate);
                    for (int i = 0; i < data.Length; i += channels)
                    {
                        float v = data[i];
                        slow += (v - slow) * k;
                        sum += v * (double)v; high += (v - slow) * (v - slow); n++;
                        peak = Math.Max(peak, Math.Abs(v));
                    }
                }
                Array.Clear(data, 0, data.Length);
            }
            public static int AudioRate = 48000;

            /// <summary>How loud it was since the last time it was asked, and its loudest moment. A phone's speaker gives little below 400 Hz, so that share matters.</summary>
            public (double rms, double peak) Take(string what)
            {
                lock (gate)
                {
                    var r = (Math.Sqrt(sum / Math.Max(n, 1)), (double)peak);
                    Debug.Log($"TRY heard   {what}: loudness {r.Item1:0.000}, peak {r.Item2:0.00}, above 400 Hz {Math.Sqrt(high / Math.Max(n, 1)):0.000}");
                    sum = high = 0; peak = 0; n = 0;
                    return r;
                }
            }
        }

        private Ear ear;
        private App app;
        private Keyboard keyboard;
        private Mouse mouse;
        private int failed;

        public static bool Asked(App app)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-try") < 0) return false;
            app.gameObject.AddComponent<Tryout>().app = app;
            return true;
        }

        private void Check(bool ok, string what)
        {
            if (!ok) failed++;
            Debug.Log((ok ? "TRY ok      " : "TRY FAILED  ") + what);
        }

        private void Hold(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        private void Point(Vector2 at, bool down) =>
            InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(at.x, Screen.height - at.y) }.WithButton(MouseButton.Left, down));

        private IEnumerator Tap(Key k) { Hold(k); yield return Frames(3); Hold(); yield return Frames(3); }
        private IEnumerator Click(Vector2 at) { Point(at, false); yield return Frames(2); Point(at, true); yield return Frames(3); Point(at, false); yield return Frames(3); }
        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        private IEnumerator Choose(string label)
        {
            var r = app.menu.Find(label);
            Check(r != null, "the menu has \"" + label + "\"");
            if (r != null) yield return Click(r.Value.center);
        }

        private Vector2 Button(Act a) => app.controls.buttons.Find(b => b.act == a).rect.center;

        /// <summary>
        /// Through every ring of the mountain run: after each, the marker must be on the next one, not on the
        /// one just flown through. Then its end: the menu, and what it earned.
        /// </summary>
        private IEnumerator Race()
        {
            var s = app.session;
            app.menu.Open(Page.Challenges);
            yield return Frames(3);
            yield return Choose(Challenge.Label(ChallengeKind.MountainRun));
            yield return Click(app.controls.FireButton().center);
            Check(s.challenge != null && s.challenge.kind == ChallengeKind.MountainRun && !s.paused, "the mountain run starts");
            if (s.challenge == null) yield break;
            var gates = s.challenge.gates;
            bool Marked(int ring) => app.sights.marks.Exists(m => m.kind == MarkKind.Ring && Math.Abs(m.distanceM - (gates[ring].position - s.now.position).Length()) < 30);
            Check(Marked(0), "ring 1 is marked first");
            int right = 0, rung = 0;
            for (int i = 0; i < gates.Length - 1; i++)
            {
                var g = gates[i];
                s.sim.Place(g.position - g.way * 150.0, g.way * 220.0, Quat.FromEuler(0, Math.Asin(-g.way.z), Math.Atan2(g.way.y, g.way.x)), 0.8);
                app.rig.Restart(s.sim);
                float limit = Time.unscaledTime + 3f;
                while (s.challenge != null && s.challenge.next == i && Time.unscaledTime < limit) yield return null;
                yield return Frames(2);
                if (s.challenge != null && s.challenge.next == i + 1 && s.challenge.missed == 0 && Marked(i + 1)) right++;
                if (app.sound.last == "ring") rung++;
            }
            Check(right == gates.Length - 1, $"after each ring the next one is marked: {right} of {gates.Length - 1}");
            Check(rung == gates.Length - 1, "and each is heard");
            var end = gates[gates.Length - 1];
            s.sim.Place(end.position - end.way * 150.0, end.way * 220.0, Quat.FromEuler(0, Math.Asin(-end.way.z), Math.Atan2(end.way.y, end.way.x)), 0.8);
            app.rig.Restart(s.sim);
            float until = Time.unscaledTime + 7f;
            while (!s.paused && Time.unscaledTime < until) yield return null;
            Check(s.paused && s.challenge != null && s.challenge.finished, "after the last ring the menu comes up");
            Check(app.won.Contains(Achievement.Race) && app.won.Contains(Achievement.CleanRace), "finishing it clean earns both of its achievements");
            yield return Frames(3);
            yield return Choose("Leave the challenge");
        }

        /// <summary>Drops the rocket plane with the button, then looks for the achievement on its page.</summary>
        private IEnumerator Earns()
        {
            var s = app.session;
            Check(!app.won.Contains(Achievement.Dropped), "nothing is dropped yet");
            s.Select("hb", StartPoint.Mated);
            app.controls.SetFor(s.sim.spec, StartPoint.Mated);
            s.paused = false;
            yield return For(1f);
            Check(s.now.canDrop && app.won.Count > 0 && !app.won.Contains(Achievement.Dropped), "carrying it earns nothing");
            yield return Click(Button(Act.Drop));
            yield return For(0.3f);
            Check(s.sim.spec.id == "rp" && app.won.Contains(Achievement.Dropped), "dropping it earns the achievement");
            yield return Tap(Key.Escape);
            yield return Choose("Achievements: " + app.won.Count + " of " + Achievements.All.Length);
            Check(app.menu.page == Page.Achievements, "the menu has a page of them");
            yield return Frames(3);
            foreach (var a in Achievements.All) Check(app.menu.Find(Achievements.Label(a) + " · ") != null, "it lists \"" + Achievements.Label(a) + "\"");
            yield return Choose(Achievements.Label(Achievement.Supersonic));
            Check(app.menu.page == Page.Achievements && s.paused, "tapping one does nothing");
            yield return Choose("Back");
            Check(app.menu.page == Page.Main, "Back leaves the page");
        }

        private static object For(float seconds) => new WaitForSecondsRealtime(seconds);

        /// <summary>Sounds that the rest of the flight doesn't come across.</summary>
        private IEnumerator Sounds()
        {
            var s = app.session;
            var sound = app.sound;
            Vec3 high = new Vec3(-9000, 3000, -2500), north = new Vec3(1, 0, 0);
            app.menu.Open(); yield return Frames(3); yield return Tap(Key.Escape);
            s.Select("asf", StartPoint.AirLow);
            app.controls.SetFor(s.sim.spec, StartPoint.AirLow);
            Hold(Key.W); yield return For(2f); Hold();

            app.rig.view = CameraView.Cockpit;
            s.sim.Place(high, north * 260.0, Quat.FromEuler(0, 0.02, 0), 1.0);
            app.rig.Restart(s.sim); sound.Restart();
            yield return For(1.5f); ear.Take("-"); yield return For(1.5f);
            var inside = ear.Take("cockpit, fast, afterburner");
            Check(sound.Gain("wind") > 0.2f && sound.Gain("burner") > 0.2f && inside.peak < 1, "in the cockpit there are wind and engines, and they don't distort");
            app.rig.view = CameraView.Chase;
            yield return For(0.5f); ear.Take("-"); yield return For(1.5f);
            var outside = ear.Take("behind it, afterburner");
            Check(outside.rms > inside.rms && outside.peak < 1.001, "it is louder outside");

            // Slow enough to stall.
            s.sim.Place(high, north * 62.0, Quat.FromEuler(0, 0.5, 0), 0.4);
            app.rig.view = CameraView.Cockpit; sound.Restart();
            float limit = Time.unscaledTime + 8f, shaken = 0;
            while (Time.unscaledTime < limit && shaken < 0.1f) { shaken = sound.Gain("shaker"); yield return null; }
            Check(shaken >= 0.1f, "the stick shakes at the stall");

            // Faster than sound past a camera: nothing, then the boom, then the engines.
            app.rig.view = CameraView.FlyBy;
            s.sim.Place(high, north * 480.0, Quat.FromEuler(0, 0.01, 0), 1.0);
            app.rig.Restart(s.sim); sound.Restart();
            yield return For(1.5f);
            float before = sound.Gain("rumble");
            ear.Take("before a supersonic pass");
            limit = Time.unscaledTime + 9f;
            while (Time.unscaledTime < limit && sound.last != "boom") yield return null;
            Check(sound.last == "boom" && before < 0.01f, $"a supersonic pass is silent, then booms (engines before it: {before:0.000})");
            yield return For(0.6f);
            Check(sound.Gain("rumble") > before + 0.005f, "and its engines are heard after it");
            ear.Take("after it");

            Check(app.won.Contains(Achievement.Supersonic) && !app.won.Contains(Achievement.Mach3), "passing Mach 1 earns its achievement, and not the one for Mach 3");

            // On to the runway, and into the ground.
            s.Select("asf", StartPoint.Approach);
            app.controls.SetFor(s.sim.spec, StartPoint.Approach);
            app.rig.view = CameraView.Cockpit;
            // An approach, flown and hurried through to its last few metres, then left to come down.
            for (int i = 0; i < 4000 && s.sim.Telemetry().heightAboveGroundM > 9; i++)
            {
                var fly = s.input;
                var at = s.sim.Telemetry();
                fly.pitch = M.Clamp(((at.heightAboveGroundM > 40 ? -900 : -480) - at.verticalSpeedFpm) / 1500, -0.5, 0.5);
                fly.roll = M.Clamp(-at.rollDeg / 40, -0.3, 0.3);
                s.sim.SetInput(fly); s.sim.Advance(0.05);
            }
            sound.Restart();
            limit = Time.unscaledTime + 12f;
            while (Time.unscaledTime < limit && !s.now.onGround && !s.now.crashed) yield return null;
            yield return Frames(4);
            Check(!s.now.crashed && sound.last == "thump", $"a landing is heard (down {s.now.timeS:0} s later, last heard: {sound.last})");
            s.Select("asf", StartPoint.AirLow);
            s.sim.Place(high + new Vec3(0, 0, 1500), new Vec3(120, 0, 200), Quat.FromEuler(0, -1.0, 0), 0.8);
            sound.Restart();
            bool whoop = false;
            limit = Time.unscaledTime + 12f;
            while (Time.unscaledTime < limit && !s.now.crashed) { whoop |= sound.Gain("whoop") > 0.1f; yield return null; }
            yield return Frames(5);
            Check(whoop && sound.last == "crash" && s.paused, "it warns of the ground, then crashes, and the menu comes up");
            s.Select("asf", StartPoint.Runway);
            app.controls.SetFor(s.sim.spec, StartPoint.Runway);
            app.menu.Open(Page.Settings);
            yield return Frames(3);
            float full = AudioListener.volume;
            yield return Choose("Sound");
            yield return Frames(2);
            Check(full == 1f && s.settings.sound == SoundLevel.Medium && AudioListener.volume < 0.6f, "Settings turns the sound down");
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>("Tryout keyboard");
            mouse = InputSystem.AddDevice<Mouse>("Tryout mouse");
            keyboard.MakeCurrent(); mouse.MakeCurrent();
            var s = app.session;
            var kept = s.settings;
            s.settings = new Settings { checkForUpdates = false };
            s.Select("asf", StartPoint.Runway);
            app.controls.SetFor(s.sim.spec, StartPoint.Runway);
            Ear.AudioRate = AudioSettings.outputSampleRate;
            ear = app.stage.camera.gameObject.AddComponent<Ear>();
            Application.logMessageReceived += (text, _, kind) => { if (kind == LogType.Exception || kind == LogType.Error) failed++; };
            yield return Frames(20);

            // Take off with the keyboard, as the README says to.
            Check(s.now.onGround && s.now.brakes, "it starts on the runway with the brakes on");
            var sound = app.sound;
            float limit = Time.unscaledTime + 10f;
            while (!sound.ready && Time.unscaledTime < limit) yield return null;
            Check(sound.ready, $"every sound is made within {Time.unscaledTime:0.0} s of starting");
            yield return For(1f); ear.Take("-"); yield return For(1f);
            var idle = ear.Take("standing, idling");
            yield return Tap(Key.B);
            Check(sound.last == "click", "the brake lever clicks");
            Hold(Key.W);
            yield return new WaitForSecondsRealtime(2.5f);
            Hold();
            Check(app.controls.throttle > 0.99, "holding W opens the throttle");
            limit = Time.unscaledTime + 35f;
            float wheels = 0;
            while (s.now.calibratedKt < 160 && Time.unscaledTime < limit) { wheels = Mathf.Max(wheels, sound.Gain("wheels")); yield return null; }
            var full = ear.Take("the take-off run");
            Check(full.rms > idle.rms * 2 && idle.rms > 0.002 && wheels > 0.05f, "the engines get louder with the throttle, and the wheels are heard");
            Check(s.now.calibratedKt >= 160 && !s.now.brakes, $"it gathers speed: {s.now.calibratedKt:0} kt after {s.now.timeS:0} s");
            // A light touch, as a pilot has: pulling until the nose is 10 degrees up, then easing off.
            limit = Time.unscaledTime + 14f;
            while (s.now.heightAboveGroundM < 60 && Time.unscaledTime < limit) { if (s.now.pitchDeg < 10) Hold(Key.DownArrow); else Hold(); yield return null; }
            Hold();
            Check(s.now.heightAboveGroundM >= 60 && !s.now.crashed, $"pulling with the down arrow takes off: {s.now.heightAboveGroundM:0} m up");
            yield return Tap(Key.G);
            Check(!s.now.gearDown, "G raises the gear");
            yield return Frames(20);
            Check(sound.Gain("motor") > 0.02f && sound.Gain("wheels") < 0.02f, "it is heard going up, and the runway no longer");
            double bank = s.now.rollDeg;
            Hold(Key.RightArrow);
            yield return new WaitForSecondsRealtime(0.6f);
            Hold();
            Check(s.now.rollDeg > bank + 10, $"the right arrow rolls right: {s.now.rollDeg - bank:0} degrees");

            // The mouse on the buttons and the menu.
            var view = app.rig.view;
            yield return Click(Button(Act.View));
            Check(app.rig.view != view, "the view button changes the view");
            app.rig.view = CameraView.Chase;
            yield return Click(new Vector2(app.controls.throttleBar.center.x, app.controls.throttleBar.center.y));
            Check(Math.Abs(app.controls.throttle - 0.5) < 0.03, $"the throttle goes where it is touched: {app.controls.throttle:0.00}");
            yield return Click(Button(Act.Menu));
            Check(s.paused, "MENU pauses");
            double stopped = s.now.timeS;
            yield return Frames(20);
            Check(s.now.timeS == stopped, "nothing moves while paused");
            yield return For(0.6f); ear.Take("-"); yield return For(0.3f);
            Check(ear.Take("paused").rms < 1e-4, "nothing is heard while paused");
            yield return Choose("Settings");
            yield return Choose("Units");
            Check(s.settings.units == Units.Metric, "Units changes to metres");
            yield return Choose("Environment");
            var bar = app.menu.Find("Cloud cover");
            Check(bar != null, "the menu has \"Cloud cover\"");
            if (bar != null)
            {
                Point(bar.Value.center, true); yield return Frames(3);
                Point(new Vector2(bar.Value.xMax - 2, bar.Value.center.y), true); yield return Frames(3);
                Point(new Vector2(bar.Value.xMax - 2, bar.Value.center.y), false); yield return Frames(3);
                Check(s.settings.weather.cover > 0.99, "dragging a bar sets it");
            }
            yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
            yield return Choose("Aircraft");
            foreach (var a in Aircraft.All)
            {
                if (a.id != s.sim.spec.id) yield return Choose(a.name); else yield return Choose("Back");
                yield return Frames(20);
                app.rig.view = CameraView.Cockpit;
                yield return Frames(20);
                app.rig.view = CameraView.Chase;
                Check(s.sim.spec.id == a.id && !s.now.crashed, "flying the " + a.name);
                app.menu.Open(Page.Aircraft);
                yield return Frames(3);
            }
            app.menu.Open(Page.Challenges);
            yield return Frames(3);
            yield return Choose(Challenge.Label(ChallengeKind.Dogfight));
            yield return Click(app.controls.FireButton().center);
            Check(s.challenge != null && s.sim.spec.id == "asf" && !s.paused, "the dogfight starts");
            Hold(Key.Space); yield return For(0.4f);
            Check(sound.Gain("gun") > 0.2f, "the gun is heard");
            Hold(); yield return For(0.5f);
            Check(sound.Gain("gun") < 0.01f, "and stops with the trigger");
            yield return Tap(Key.Escape);
            yield return Choose("Leave the challenge");
            Check(s.challenge == null && s.sim.spec.id == s.settings.aircraft, "leaving it brings back your own aircraft");
            yield return Race();
            yield return Sounds();
            yield return Earns();
            kept.Save();
            Debug.Log(failed == 0 ? "TRY everything worked" : "TRY " + failed + " failed");
            Application.Quit(failed == 0 ? 0 : 1);
        }
    }
}
