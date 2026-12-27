using System;
using System.Collections;
using System.Globalization;
using System.IO;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Takes the pictures listed in a file and quits: NeverExceed.exe -shots list.txt -out folder. One
    /// picture a line, "name key=value ...": see Pose for the keys. For checking the graphics by eye, and for the README.
    /// </summary>
    public sealed class Shots : MonoBehaviour
    {
        /// <summary>Close-ups are taken without the instruments.</summary>
        public static bool Bare { get; private set; }
        /// <summary>While frames are timed, everything goes at the pace it has in flight.</summary>
        public static bool Timing { get; private set; }
        private App app;
        private string list, folder;

        private static string Argument(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        /// <summary>Starts taking pictures if the command line asks for it.</summary>
        public static bool Asked(App app)
        {
            string list = Argument("-shots");
            if (list == null) return false;
            var s = app.gameObject.AddComponent<Shots>();
            s.app = app; s.list = list; s.folder = Argument("-out") ?? ".";
            return true;
        }

        private IEnumerator Start()
        {
            App.Posed = true;
            // As fast as it can, or the times below would all be the screen's.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Directory.CreateDirectory(folder);
            foreach (string line in File.ReadAllLines(list))
            {
                var words = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0 || words[0].StartsWith("#")) continue;
                double frame;
                // A mistake in the list would otherwise leave the program waiting for ever.
                try { frame = Pose(words); }
                catch (Exception e) { Debug.LogError($"SHOT {words[0]}: {e.Message}"); Application.Quit(1); yield break; }
                app.stage.still = true;
                // The first frames after a change compile shaders and fill tables.
                for (int i = 0; i < 6; i++) { app.Frame(i < 4 ? 0 : 1.0 / 60); yield return new WaitForEndOfFrame(); }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                app.stage.still = false;
                Timing = true;
                Instruments.Spent = 0; Instruments.Draws = 0;
                if (frame > 0) { for (int i = 0; i < 60; i++) { app.Frame(1.0 / 60); yield return null; } Debug.Log($"SHOT {words[0]}: {clock.Elapsed.TotalMilliseconds / 60:0.0} ms a frame, instruments {Instruments.Spent / Math.Max(1, Instruments.Draws):0.00} ms each of {Instruments.Draws} times"); }
                Timing = false;
                app.stage.still = true;
                app.Frame(1.0 / 60);
                yield return new WaitForEndOfFrame();
                var picture = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(folder, words[0] + ".png"), picture.EncodeToPNG());
                Destroy(picture);
            }
            Application.Quit();
        }

        private double Pose(string[] words)
        {
            var s = app.session;
            var set = new Settings { aircraft = "asf", hour = 13.5, checkForUpdates = false };
            double run = 0, yaw = 0, pitch = 0, zoom = 1, throttle = 0.6, pull = 0, roll = 0, time = 0;
            double? north = null, east = null, height = null, heading = null, speed = null, climb = null, bank = null;
            StartPoint? start = null;
            ChallengeKind? challenge = null;
            var view = CameraView.Chase;
            bool gear = false, menu = false, drop = false;
            double flaps = 0;
            bool brake = false;
            var aim = Vec3.Zero;
            string page = null;
            var earned = new System.Collections.Generic.List<Achievement>();
            foreach (string w in words)
            {
                int eq = w.IndexOf('=');
                if (eq < 0) continue;
                string k = w.Substring(0, eq), v = w.Substring(eq + 1);
                double N() => double.Parse(v, CultureInfo.InvariantCulture);
                switch (k)
                {
                    case "craft": set.aircraft = v; break;
                    case "start": start = (StartPoint)Enum.Parse(typeof(StartPoint), v); break;
                    case "challenge": challenge = (ChallengeKind)Enum.Parse(typeof(ChallengeKind), v); break;
                    case "traffic": set.traffic = (TrafficMode)Enum.Parse(typeof(TrafficMode), v); break;
                    case "view": view = (CameraView)Enum.Parse(typeof(CameraView), v); break;
                    case "graphics": set.graphics = (GraphicsLevel)Enum.Parse(typeof(GraphicsLevel), v); break;
                    case "weather": set.weather = WeatherKinds.All[(int)N()].weather; break;
                    case "cover": set.weather = set.weather.With(cover: N()); break;
                    case "hour": set.hour = N(); break;
                    case "run": run = N(); break;
                    case "yaw": yaw = N(); break;
                    case "pitch": pitch = N(); break;
                    case "zoom": zoom = N(); break;
                    case "throttle": throttle = N(); break;
                    case "pull": pull = N(); break;
                    case "roll": roll = N(); break;
                    case "north": north = N(); break;
                    case "east": east = N(); break;
                    case "height": height = N(); break;
                    case "heading": heading = N(); break;
                    case "speed": speed = N(); break;
                    case "climb": climb = N(); break;
                    case "bank": bank = N(); break;
                    case "flaps": flaps = N(); break;
                    case "gear": gear = N() > 0; break;
                    case "menu": menu = true; page = v; break;
                    // Achievements to have, by name, with commas between them; the first is the one being told of.
                    case "earned": foreach (string a in v.Split(',')) earned.Add((Achievement)Enum.Parse(typeof(Achievement), a)); break;
                    case "drop": drop = N() > 0; break;
                    case "time": time = N(); break;
                    // Close up: a point of the aircraft to look at (metres forward, right, down of its middle), and no instruments.
                    case "aim": { var a = v.Split(','); aim = new Vec3(double.Parse(a[0], CultureInfo.InvariantCulture), double.Parse(a[1], CultureInfo.InvariantCulture), double.Parse(a[2], CultureInfo.InvariantCulture)); break; }
                    case "brake": brake = N() > 0; break;
                    case "symbols": set.outsideSymbols = N() > 0; break;
                }
            }
            s.settings = set;
            s.paused = false;
            if (challenge != null) s.Start(challenge.Value);
            else s.Select(set.aircraft, start);
            rigView(view, new CamAdjust(yaw, pitch, zoom));
            app.rig.aim = aim;
            Bare = aim.Length() > 0;
            if (height != null)
            {
                double psi = M.Rad(heading ?? 0), g = M.Rad(climb ?? 0), v = speed ?? 200;
                var way = new Vec3(Math.Cos(g) * Math.Cos(psi), Math.Cos(g) * Math.Sin(psi), -Math.Sin(g));
                s.sim.Place(new Vec3(north ?? 0, east ?? 0, -height.Value), way * v, Quat.FromEuler(M.Rad(bank ?? 0), g + M.Rad(3), psi), throttle);
                app.rig.Restart(s.sim);
                if (gear && !s.sim.GearDown) s.ToggleGear();
            }
            bool runway = start == StartPoint.Runway || (start == null && height == null && challenge == null);
            s.input = new PilotInput { throttle = throttle, flaps = flaps, brakes = runway && throttle < 0.1, pitch = pull, roll = roll, speedBrake = brake };
            // Long enough ago for trails, gear and the chase camera to have caught up.
            for (double t = 0; t < run; t += 1.0 / 60) { s.Step(1.0 / 60); app.rig.Take(s.now, s.sim.spec, 1.0 / 60, false); app.stage.Follow(s); }
            if (drop) s.Drop();
            app.won.Clear(); app.wonNow.Clear();
            foreach (var a in earned) app.Earn(a);
            app.controls.Show(s.input);
            app.controls.Arrange();
            app.Menu(menu ? page : null);
            return time;
            void rigView(CameraView v, CamAdjust a) { app.rig.view = v; app.rig.Adjust = a; }
        }
    }
}
