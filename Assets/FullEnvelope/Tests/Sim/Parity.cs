using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FullEnvelope.Sim;
using static System.Math;

namespace FullEnvelope.Tests
{
    /// <summary>
    /// Flies the flights that the original app's flight model flew (tools/export wrote them down)
    /// and compares: every aircraft, from every start, in still air and in a thunderstorm, with a
    /// stick that never rests. If one of these fails after a change to the flight model, the
    /// aircraft no longer fly as they do in the original app. If that is what you meant, change it
    /// there too and export again.
    /// </summary>
    public static class Parity
    {
        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        public static void Add(List<SimChecks.Case> l)
        {
            foreach (var spec in Aircraft.All)
                foreach (var start in spec.starts)
                    foreach (bool storm in new[] { false, true })
                    {
                        var (a, b, c) = (spec, start, storm);
                        l.Add(new SimChecks.Case($"parity: {a.id} {b} {(c ? "storm" : "still")}", () => Flight(a, b, c)));
                    }
            l.Add(new SimChecks.Case("parity: terrain heights", Heights));
            l.Add(new SimChecks.Case("parity: random numbers", RandomNumbers));
            l.Add(new SimChecks.Case("parity: traffic", TrafficMoves));
            l.Add(new SimChecks.Case("parity: challenges", Challenges));
        }

        /// <summary>A stick that never rests, so every part of the flight model is used. The same formula is in tools/export/Export.kt.</summary>
        private static PilotInput Script(double t, StartPoint start, double throttle)
        {
            if (start == StartPoint.Runway)
                return new PilotInput { throttle = t < 2 ? 0.0 : 1.0, brakes = t < 3, pitch = t > 22 ? 0.35 : 0.0, roll = 0.05 * Sin(t), flaps = 0.5 };
            return new PilotInput
            {
                pitch = 0.25 * Sin(0.7 * t), roll = 0.3 * Sin(0.45 * t + 1.0), yaw = 0.2 * Sin(0.9 * t),
                throttle = t > 12 && t < 24 ? 1.0 : throttle, speedBrake = t > 26 && t < 32, flaps = start == StartPoint.Approach ? 1.0 : 0.0,
            };
        }

        private static Dictionary<string, List<double[]>> flights;

        private static string Key(string id, string start, bool storm) => $"{id} {start.Replace("_", "").ToLowerInvariant()} {storm}";

        private static List<double[]> Recorded(string key)
        {
            if (flights == null)
            {
                var all = new Dictionary<string, List<double[]>>();
                List<double[]> now = null;
                foreach (var line in File.ReadLines(Path.Combine(SimChecks.goldenFolder, "flights.txt")))
                {
                    var w = line.Split(' ');
                    if (w[0] == "flight") all[Key(w[1], w[2], w[3] == "STORM")] = now = new List<double[]>();
                    else if (w.Length > 1) now.Add(w.Select(D).ToArray());
                }
                flights = all;
            }
            return flights[key];
        }

        private static string Flight(AircraftSpec spec, StartPoint start, bool storm)
        {
            var want = Recorded(Key(spec.id, start.ToString(), storm));
            var s = new FlightSim(spec);
            s.air.Weather = storm ? WeatherKinds.Storm : Weather.Still;
            s.Reset(start);
            double throttle = s.Input.throttle;
            double worst = 0, worstTurn = 0;
            for (int i = 0; i <= 36 * 240; i++)
            {
                double t = i / 240.0;
                if (i % 480 == 0)
                {
                    var g = want[i / 480];
                    var m = s.Telemetry();
                    string at = $"at {t:0} s";
                    double off = (m.position - new Vec3(g[1], g[2], g[3])).Length();
                    var q = m.attitude;
                    double turn = 2 * Acos(Min(1, Abs(q.w * g[7] + q.x * g[8] + q.y * g[9] + q.z * g[10])));
                    worst = Max(worst, off);
                    worstTurn = Max(worstTurn, turn);
                    SimChecks.That(m.crashed == (g[25] == 1), $"{at}: crashed is {m.crashed} {m.crashReason}");
                    // Thirty-six seconds is over eight thousand steps, and the last digit of a sine can differ
                    // between Java and .NET, so not exact: but closer than anybody could see or feel.
                    SimChecks.Near(off, 0, 0.05, $"{at}: metres from the original's place");
                    SimChecks.Near((m.velocity - new Vec3(g[4], g[5], g[6])).Length(), 0, 0.02, $"{at}: speed difference, m/s");
                    SimChecks.Near(turn, 0, 5e-4, $"{at}: attitude difference, radians");
                    SimChecks.Near((s.Omega - new Vec3(g[11], g[12], g[13])).Length(), 0, 2e-3, $"{at}: rate of turn difference");
                    SimChecks.Near(m.fuelKg, g[14], 0.01, $"{at}: fuel");
                    SimChecks.Near(m.mach, g[15], 1e-4, $"{at}: Mach");
                    SimChecks.Near(m.calibratedKt, g[16], 0.05, $"{at}: airspeed");
                    SimChecks.Near(m.loadFactor, g[17], 0.02, $"{at}: g");
                    SimChecks.Near(m.thrustN, g[18], 50, $"{at}: thrust");
                    SimChecks.Near(m.gearPosition, g[19], 1e-6, $"{at}: gear");
                    SimChecks.Near(m.flapPosition, g[20], 1e-4, $"{at}: flaps");
                    SimChecks.Near(m.wingSweep, g[21], 1e-4, $"{at}: sweep");
                    SimChecks.Near(m.elevatorRad, g[22], 2e-3, $"{at}: elevator");
                    SimChecks.Near(m.aileronRad, g[23], 2e-3, $"{at}: aileron");
                    SimChecks.Near(m.rudderRad, g[24], 2e-3, $"{at}: rudder");
                }
                if (i == 5 * 240 && start != StartPoint.Runway && start != StartPoint.Mated) s.ToggleGear();
                if (i == 8 * 240 && start == StartPoint.Mated && spec.engineKind == EngineKind.Rocket) s.Drop();
                s.SetInput(Script(t, start, throttle));
                s.Step();
            }
            return $"never more than {worst * 1000:0.0000} mm and {worstTurn:0.0e+0} rad apart";
        }

        private static IEnumerable<string[]> World(string kind) =>
            File.ReadLines(Path.Combine(SimChecks.goldenFolder, "world.txt")).Where(x => x.StartsWith(kind + " ")).Select(x => x.Split(' '));

        private static string Heights()
        {
            int n = 0;
            double worst = 0;
            foreach (var w in World("height"))
            {
                double got = Terrain.Height(D(w[1]), D(w[2]), D(w[3]));
                worst = Max(worst, Abs(got - D(w[4])));
                SimChecks.Near(got, D(w[4]), 1e-6, $"height at {w[1]} east, {w[2]} north");
                n++;
            }
            SimChecks.That(n == 800, $"expected 800 heights, found {n}");
            return $"{n} heights, worst {worst:0.0e+0} m";
        }

        private static string RandomNumbers()
        {
            var j = new JavaRandom(8785);
            foreach (var w in World("gauss")) SimChecks.Near(j.NextGaussian(), D(w[1]), 1e-12, "Java's gaussian");
            var k = new KotlinRandom(7);
            foreach (var w in World("kotlin"))
            {
                SimChecks.Near(k.NextDouble(), D(w[1]), 1e-15, "Kotlin's double");
                SimChecks.That(k.NextBoolean() == (w[2] == "1"), "Kotlin's boolean");
                SimChecks.That(k.NextInt(9, 15) == int.Parse(w[3]), "Kotlin's int");
                SimChecks.Near(k.NextDouble(-0.8, 0.8), D(w[4]), 1e-15, "Kotlin's double in a range");
            }
            return "both generators agree";
        }

        private static string TrafficMoves()
        {
            var lines = World("traffic").ToList();
            int next = 0;
            foreach (var mode in new[] { TrafficMode.Airport, TrafficMode.Around })
            {
                var t = new Traffic(mode);
                var you = new Vec3(0, 0, -2000);
                var v = new Vec3(180, 40, 0);
                var others = new List<OtherAircraft>();
                for (int i = 0; i <= 3600; i++)
                {
                    t.Step(1 / 60.0, you, v);
                    you += v * (1 / 60.0);
                    if (i % 600 != 0) continue;
                    others.Clear();
                    t.Snapshot(others);
                    foreach (var o in others)
                    {
                        var w = lines[next++];
                        SimChecks.That(w[4] == o.spec.id, $"{mode} step {i}: expected {w[4]}, got {o.spec.id}");
                        SimChecks.Near((o.position - new Vec3(D(w[5]), D(w[6]), D(w[7]))).Length(), 0, 0.05, $"{mode} step {i} {w[4]}: metres from the original's place");
                    }
                }
            }
            SimChecks.That(next == lines.Count, $"expected {lines.Count} aircraft, compared {next}");
            return $"{next} places agree";
        }

        private static string Challenges()
        {
            var lines = World("challenge").ToList();
            int next = 0;
            foreach (var kind in new[] { ChallengeKind.MountainRun, ChallengeKind.Dogfight })
            {
                var s = new FlightSim(Aircraft.StealthFighter);
                var w = new World();
                w.Start(kind, s);
                for (int i = 0; i <= 2400; i++)
                {
                    double t = i / 60.0;
                    s.SetInput(new PilotInput { throttle = 0.84, roll = 0.2 * Sin(0.3 * t), pitch = 0.1 * Cos(0.4 * t), fire = t > 5 });
                    s.Advance(1 / 60.0);
                    w.Step(s, TrafficMode.Off);
                    if (i % 240 != 0) continue;
                    var c = w.Challenge.State();
                    var g = lines[next++];
                    string at = $"{kind} at {t:0} s";
                    SimChecks.Near(c.clockS, D(g[3]), 1e-6, at + ": clock");
                    SimChecks.That(c.next == int.Parse(g[4]) && c.missed == int.Parse(g[5]), $"{at}: rings {c.next} missed {c.missed}, expected {g[4]} {g[5]}");
                    SimChecks.That(c.tracers.Length == int.Parse(g[6]), $"{at}: {c.tracers.Length} rounds in the air, expected {g[6]}");
                    SimChecks.Near(c.theirs, D(g[7]), 1e-9, at + ": theirs");
                    SimChecks.Near(c.yours, D(g[8]), 1e-9, at + ": yours");
                    SimChecks.Near(((c.opponent?.position ?? Vec3.Zero) - new Vec3(D(g[9]), D(g[10]), D(g[11]))).Length(), 0, 0.05, at + ": opponent's place");
                    SimChecks.Near((s.Position - new Vec3(D(g[12]), D(g[13]), D(g[14]))).Length(), 0, 0.05, at + ": your place");
                }
            }
            SimChecks.That(next == lines.Count, $"expected {lines.Count} moments, compared {next}");
            return $"{next} moments agree";
        }
    }
}
