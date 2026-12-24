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
    /// a pilot would expect: FullEnvelope.exe -try. It covers what the simulation's checks can't: that keys, buttons, menus
    /// and settings reach the aircraft. Exit code 1 if anything failed.
    /// </summary>
    public sealed class Tryout : MonoBehaviour
    {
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
        /// Through every ring of the mountain run but the last (finishing would put a time in the records):
        /// after each, the marker must be on the next one, not on the one just flown through.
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
            int right = 0;
            for (int i = 0; i < gates.Length - 1; i++)
            {
                var g = gates[i];
                s.sim.Place(g.position - g.way * 150.0, g.way * 220.0, Quat.FromEuler(0, Math.Asin(-g.way.z), Math.Atan2(g.way.y, g.way.x)), 0.8);
                app.rig.Restart(s.sim);
                float limit = Time.unscaledTime + 3f;
                while (s.challenge != null && s.challenge.next == i && Time.unscaledTime < limit) yield return null;
                yield return Frames(2);
                if (s.challenge != null && s.challenge.next == i + 1 && s.challenge.missed == 0 && Marked(i + 1)) right++;
            }
            Check(right == gates.Length - 1, $"after each ring the next one is marked: {right} of {gates.Length - 1}");
            yield return Tap(Key.Escape);
            yield return Choose("Leave the challenge");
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
            Application.logMessageReceived += (text, _, kind) => { if (kind == LogType.Exception || kind == LogType.Error) failed++; };
            yield return Frames(20);

            // Take off with the keyboard, as the README says to.
            Check(s.now.onGround && s.now.brakes, "it starts on the runway with the brakes on");
            yield return Tap(Key.B);
            Hold(Key.W);
            yield return new WaitForSecondsRealtime(2.5f);
            Hold();
            Check(app.controls.throttle > 0.99, "holding W opens the throttle");
            float limit = Time.unscaledTime + 35f;
            while (s.now.calibratedKt < 160 && Time.unscaledTime < limit) yield return null;
            Check(s.now.calibratedKt >= 160 && !s.now.brakes, $"it gathers speed: {s.now.calibratedKt:0} kt after {s.now.timeS:0} s");
            // A light touch, as a pilot has: pulling until the nose is 10 degrees up, then easing off.
            limit = Time.unscaledTime + 14f;
            while (s.now.heightAboveGroundM < 60 && Time.unscaledTime < limit) { if (s.now.pitchDeg < 10) Hold(Key.DownArrow); else Hold(); yield return null; }
            Hold();
            Check(s.now.heightAboveGroundM >= 60 && !s.now.crashed, $"pulling with the down arrow takes off: {s.now.heightAboveGroundM:0} m up");
            yield return Tap(Key.G);
            Check(!s.now.gearDown, "G raises the gear");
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
            yield return Tap(Key.Escape);
            yield return Choose("Leave the challenge");
            Check(s.challenge == null && s.sim.spec.id == s.settings.aircraft, "leaving it brings back your own aircraft");
            yield return Race();
            kept.Save();
            Debug.Log(failed == 0 ? "TRY everything worked" : "TRY " + failed + " failed");
            Application.Quit(failed == 0 ? 0 : 1);
        }
    }
}
