using System;
using System.Collections.Generic;
using System.Linq;
using FullEnvelope.Sim;
using static System.Math;

namespace FullEnvelope.Tests
{
    /// <summary>
    /// The original app's handling checks, flown with scripted inputs: whether each aircraft takes
    /// off, lands, rolls, pulls and reaches the speeds it should. Parity says "the same as the
    /// original"; these say "right", and still hold after the flight model is changed on purpose.
    /// </summary>
    public static class Handling
    {
        public static void Add(List<SimChecks.Case> l)
        {
            foreach (var spec in Aircraft.All)
            {
                var s = spec;
                void Case(string what, Func<AircraftSpec, string> f) => l.Add(new SimChecks.Case($"{s.id}: {what}", () => f(s)));
                Case("wheels share the weight", WheelsShareTheWeight);
                Case("rolls right and stops", RollsRight);
                Case("pulls to its g limit and no further", Pulls);
                Case("lands from the approach", Lands);
                if (s.CanTakeOff) { Case("sits still on the runway", SitsStill); Case("takes off", TakesOff); }
                if (TopMach.ContainsKey(s.id)) Case("top speed", TopSpeed);
                if (LowMach.ContainsKey(s.id)) Case("top speed low down", TopSpeedLowDown);
                if (s.engineKind == EngineKind.Jet) Case("flies hands off", HandsOff);
                else { Case("speed run", SpeedRun); Case("altitude run", AltitudeRun); Case("survives re-entry", ReEntry); Case("thrusters turn it in space", Thrusters); }
                if (s.sweep != null) Case("wings sweep with speed", Sweeps);
            }
            l.Add(new SimChecks.Case("asf: supercruises", Supercruises));
            l.Add(new SimChecks.Case("asf: afterburner empties the tanks", AfterburnerBurns));
            l.Add(new SimChecks.Case("asf: diving into the ground crashes", Dives));
            l.Add(new SimChecks.Case("asf: tail slide stays finite", TailSlide));
            l.Add(new SimChecks.Case("asf: gear takes seconds, flaps blow back", GearAndFlaps));
            l.Add(new SimChecks.Case("asf: hills are solid", HillsAreSolid));
            l.Add(new SimChecks.Case("drop from the bomber's cockpit", DropFromTheBomber));
            l.Add(new SimChecks.Case("mountain run can be flown clean", MountainRunIsFlyable));
            l.Add(new SimChecks.Case("achievements: speed and height, passed on the way up", EarnsBySpeedAndHeight));
            l.Add(new SimChecks.Case("achievements: only a real landing", EarnsByLanding));
            l.Add(new SimChecks.Case("achievements: the drop", EarnsByDropping));
            l.Add(new SimChecks.Case("achievements: the challenges", EarnsByChallenges));
            l.Add(new SimChecks.Case("weather settings", WeatherSettings));
            l.Add(new SimChecks.Case("runway and approach are flat", RunwayIsFlat));
        }

        private static readonly Dictionary<string, (double, double)> TopMach = new Dictionary<string, (double, double)>
        {
            ["asf"] = (1.7, 2.6), ["swb"] = (1.05, 1.6), ["fwb"] = (0.84, 1.0), ["m3r"] = (2.95, 3.6), ["m3b"] = (2.85, 3.3), ["hb"] = (0.80, 0.96),
        };
        private static readonly Dictionary<string, (double, double)> LowMach = new Dictionary<string, (double, double)>
        {
            ["asf"] = (1.12, 1.30), ["fwb"] = (0.75, 0.90), ["hb"] = (0.75, 0.87),
        };

        private static FlightSim At(AircraftSpec spec, StartPoint start) { var s = new FlightSim(spec); s.Reset(start); return s; }

        private static void Fly(FlightSim s, double seconds, Func<Telemetry, PilotInput> pilot)
        {
            int steps = (int)(seconds / FlightSim.StepS);
            for (int i = 0; i < steps && !s.Crashed; i++)
            {
                if (i % 12 == 0) s.SetInput(pilot(s.Telemetry()));
                s.Step();
            }
        }

        private static string Sum(Telemetry t) =>
            $"t={t.timeS:0.0}s alt={t.altitudeFt:0}ft {t.calibratedKt:0}kt M{t.mach:0.00} vs={t.verticalSpeedFpm:0} pitch={t.pitchDeg:0.0} roll={t.rollDeg:0.0} x={t.position.x:0} {t.crashReason}";

        private static void Whole(Telemetry t) => SimChecks.That(!t.crashed, "crashed: " + Sum(t));

        private static double Clamp(double v, double lo, double hi) => M.Clamp(v, lo, hi);
        private static double Slow(AircraftSpec s) => Sqrt(0.6 / s.maxPitchRate);
        private static double HoldPitch(AircraftSpec s, Telemetry t, double target) => Clamp((target - t.pitchDeg) / 8.0 * Slow(s), -1, 1);
        private static double HoldWings(Telemetry t) => Clamp(-t.rollDeg / 20.0, -0.4, 0.4);
        private static double HoldHeight(AircraftSpec s, Telemetry t, double feet) =>
            Clamp((-t.verticalSpeedFpm / 2000.0 - (t.altitudeFt - feet) / 20000.0) * Slow(s), -0.5, 0.5);
        private static double WheelsBelow(AircraftSpec s) => s.gear.Max(g => g.position.z);

        private static string SitsStill(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.Runway);
            Fly(s, 20, _ => new PilotInput { brakes = true });
            var t = s.Telemetry();
            Whole(t);
            SimChecks.That(t.onGround, "should be on its wheels");
            SimChecks.That(t.groundKt < 0.5, $"rolls with the brakes on, {t.groundKt} kt");
            SimChecks.That(Abs(t.pitchDeg) < 2.5 && Abs(t.rollDeg) < 0.5, "should sit level: " + Sum(t));
            return Sum(t);
        }

        /// <summary>The centre of gravity against the wheels: a tricycle jet carries about a tenth of its weight on the nose wheel.</summary>
        private static string WheelsShareTheWeight(AircraftSpec spec)
        {
            double front = spec.gear[0].position.x, rear = spec.gear.First(g => !g.steerable).position.x;
            double share = -rear / (front - rear);
            double tail = spec.structurePoints.Where(p => p.x < rear - 1).Min(p => M.Deg(Atan2(WheelsBelow(spec) - p.z, rear - p.x)));
            var (lo, hi) = spec.id == "hb" ? (0.45, 0.62) : spec.id == "rp" ? (0.30, 0.45) : (0.08, 0.16);
            SimChecks.Within(share, lo, hi, "share of the weight on the front wheels");
            if (spec.CanTakeOff) SimChecks.That(tail > spec.climbPitchDeg, $"the tail would strike at {tail:0.0} degrees");
            return $"{share:P0} on the front, tail strikes at {tail:0.0} degrees";
        }

        private static string TakesOff(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.Runway);
            double at = -1, ran = 0;
            Fly(s, 75, t =>
            {
                if (at < 0 && !t.onGround && t.heightAboveGroundM > 5) { at = t.timeS; ran = t.position.x - 150; }
                bool up = at > 0;
                double pitch = up || t.calibratedKt * 0.5144 >= spec.rotateSpeedMs ? HoldPitch(spec, t, spec.climbPitchDeg) : 0;
                // Gear and flaps up once climbing away.
                if (up && t.gearDown && t.heightAboveGroundM > 60) s.ToggleGear();
                return new PilotInput { throttle = 1, pitch = pitch, roll = up ? HoldWings(t) : 0, flaps = t.heightAboveGroundM > 150 ? 0 : 0.5 };
            });
            var e = s.Telemetry();
            Whole(e);
            SimChecks.That(at > 0, "never left the ground");
            SimChecks.That(ran < 2800, $"used {ran:0} m of a 3,000 m runway");
            SimChecks.That(e.altitudeFt > 400 && e.verticalSpeedFpm > 500, "should be climbing away: " + Sum(e));
            SimChecks.That(e.headingDeg < 5 || e.headingDeg > 355, $"wandered off to {e.headingDeg:0} degrees");
            return $"off at {at:0.0} s after {ran:0} m; {Sum(e)}";
        }

        private static string HandsOff(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.AirLow);
            var a = s.Telemetry();
            double throttle = s.Input.throttle;
            Fly(s, 60, _ => new PilotInput { throttle = throttle });
            var t = s.Telemetry();
            Whole(t);
            SimChecks.That(Abs(t.rollDeg) < 10 && Abs(t.pitchDeg - a.pitchDeg) < 10, "attitude should hold: " + Sum(t));
            SimChecks.That(Abs(t.altitudeFt - a.altitudeFt) < 5000, "height ran away: " + Sum(t));
            SimChecks.That(Abs(t.calibratedKt - a.calibratedKt) < 0.25 * a.calibratedKt, "speed ran away: " + Sum(t));
            return Sum(t);
        }

        private static string RollsRight(AircraftSpec spec)
        {
            var s = At(spec, spec.engineKind == EngineKind.Rocket ? StartPoint.Drop : StartPoint.AirLow);
            double throttle = s.Input.throttle, rolled = 0, last = s.Telemetry().rollDeg;
            // Added up in small steps, so a roll past 180 degrees still counts.
            void Count(Telemetry t) { rolled += M.Deg(M.WrapPi(M.Rad(t.rollDeg - last))); last = t.rollDeg; }
            Fly(s, 2, t => { Count(t); return new PilotInput { throttle = throttle, roll = 1 }; });
            Count(s.Telemetry());
            double enough = M.Deg(spec.maxRollRate) * 2 * 0.4;
            SimChecks.That(rolled > enough, $"rolled {rolled:0} degrees in two seconds, expected over {enough:0}");
            double before = last;
            Fly(s, 3, _ => new PilotInput { throttle = throttle });
            double drift = Abs(M.Deg(M.WrapPi(M.Rad(s.Telemetry().rollDeg - before))));
            SimChecks.That(drift < 45, $"went on rolling {drift:0} degrees with the stick centred");
            return $"{rolled:0} degrees in 2 s, {drift:0} more after letting go";
        }

        private static string Pulls(AircraftSpec spec)
        {
            bool rocket = spec.engineKind == EngineKind.Rocket;
            var s = At(spec, StartPoint.AirLow);
            // Gliding just after the drop it can't pull much: try it at Mach 2, 30,000 ft.
            if (rocket) s.Place(new Vec3(0, 0, -9144), new Vec3(600, 0, 0), Quat.FromEuler(0, M.Rad(2), 0), 0);
            double throttle = s.Input.throttle, pitch = s.Telemetry().pitchDeg, most = 0;
            Fly(s, rocket ? 6 : 4, x => { most = Max(most, x.loadFactor); return new PilotInput { throttle = throttle, pitch = 1 }; });
            var t = s.Telemetry();
            SimChecks.That(t.pitchDeg > pitch + 5, $"the nose should come up, {pitch:0.0} to {t.pitchDeg:0.0}");
            SimChecks.Within(most, 1 + 0.44 * (spec.maxLoadFactor - 1), 1.17 * spec.maxLoadFactor, "most g");
            return $"{most:0.00} g of {spec.maxLoadFactor}";
        }

        private static string TopSpeed(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.HighFast);
            double feet = spec.cruiseAltM * 3.28084;
            Fly(s, 240, x => new PilotInput { throttle = 1, pitch = HoldHeight(spec, x, feet), roll = HoldWings(x) });
            var t = s.Telemetry();
            Whole(t);
            SimChecks.Within(t.mach, TopMach[spec.id].Item1, TopMach[spec.id].Item2, "top Mach");
            SimChecks.Near(t.altitudeFt, feet, 3000, "height held");
            return Sum(t);
        }

        /// <summary>Near the ground the air is thick, and hot by the time it reaches the engine.</summary>
        private static string TopSpeedLowDown(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.AirLow);
            s.Place(new Vec3(-60000, 0, -457), new Vec3(240, 0, 0), Quat.FromEuler(0, 0.03, 0), 1);
            Fly(s, 120, x => new PilotInput { throttle = 1, pitch = HoldHeight(spec, x, 1500), roll = HoldWings(x) });
            var t = s.Telemetry();
            Whole(t);
            SimChecks.Within(t.mach, LowMach[spec.id].Item1, LowMach[spec.id].Item2, "top Mach at 1,500 ft");
            return Sum(t);
        }

        private static string Lands(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.Approach);
            var earned = new List<Achievement>();
            var watch = new Achievements();
            bool glider = spec.engineKind == EngineKind.Rocket;
            double glide = spec.approachGlideDeg;
            // The same aim point the start uses; a powered jet aims 300 m past the threshold.
            double aim = glide > 6 ? -1800 : 300, wheels = WheelsBelow(spec), flareAt = glider ? 200 : 12;
            var c = FlightSim.StartConditions(spec, StartPoint.Approach);
            double power = FlightSim.TrimThrottle(spec, c.altM, spec.approachSpeedMs, s.MassKg, FlightSim.StartFlaps(spec, StartPoint.Approach), 1, -glide);
            double gain = 0.08 * Slow(spec), sink = 0;
            bool touched = false;
            Fly(s, 260, t =>
            {
                earned.AddRange(watch.Watch(t, spec, null));
                if (!touched && t.onGround) { touched = true; sink = t.verticalSpeedFpm; }
                if (touched)
                    // Lower the nose gently (a push is a negative stick), then brake once the nose wheel is down.
                    return new PilotInput { brakes = t.pitchDeg < 1.5 && t.groundKt < spec.approachSpeedMs * 1.94, pitch = -Clamp((t.pitchDeg - 1) / 8, 0, 0.6), flaps = 1 };
                // Follow the glide path to the aim point, then flare. Height above the runway, not above the hills under the approach.
                double target = Max(0, (aim - t.position.x) * Tan(M.Rad(glide))) + wheels;
                double low = target - t.altitudeFt * 0.3048;
                bool flare = t.heightAboveGroundM < flareAt + wheels;
                double path = spec.approachSpeedMs * M.Rad(glide);
                double slow = Max(0, spec.approachSpeedMs - 12 - t.calibratedKt * 0.5144);
                // A glider can't add power: when slow it trades height for speed.
                double want = !flare ? low * 0.15 - path - (glider ? slow * 1.5 : 0) : glider ? -Max(1, (t.heightAboveGroundM - wheels) * path / flareAt) : -1;
                double pitch;
                if (glider)
                {
                    // Steep and fast: fly the flight-path angle that gives the wanted sink.
                    double gamma = M.Deg(Asin(Clamp(want / Max(t.trueKt * 0.5144, 30), -0.9, 0.3)));
                    pitch = Clamp(HoldPitch(spec, t, gamma + t.alphaDeg), -0.8, 0.8);
                }
                else pitch = Clamp((want - t.verticalSpeedFpm / 196.85) * gain, -0.8, 0.8);
                double fast = spec.approachSpeedMs - t.calibratedKt * 0.5144;
                double throttle = glider ? 0 : flare ? 0.2 * power / 0.4 : Clamp(power + fast * 0.05, 0.05, 0.84);
                return new PilotInput { throttle = throttle, pitch = pitch, roll = HoldWings(t), flaps = 1, speedBrake = glider && !flare && fast < -5 };
            });
            var e = s.Telemetry();
            SimChecks.That(touched, "never touched down: " + Sum(e));
            Whole(e);
            SimChecks.That(e.groundKt < 5, $"should stop, {e.groundKt:0} kt");
            SimChecks.Within(e.position.x, glider ? -3000 : 0, FlightSim.RunwayLengthM, "stopped at");
            SimChecks.Near(e.position.y, 0, 60, "off the centreline");
            SimChecks.That(sink > -700, $"hit the runway at {sink:0} ft/min");
            SimChecks.That(earned.Contains(glider ? Achievement.Glider : Achievement.Landed), "the landing should earn its achievement");
            SimChecks.That(earned.Distinct().Count() == earned.Count, "each achievement once");
            return $"down at {sink:0} ft/min, stopped at {e.position.x:0} m";
        }

        private static string SpeedRun(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.Drop);
            double fastest = 0, burnout = -1;
            Fly(s, 160, t =>
            {
                fastest = Max(fastest, t.mach);
                if (burnout < 0 && t.fuelKg <= 0) burnout = t.timeS;
                // Climb at 10 degrees to about 100,000 ft, then level off.
                return new PilotInput { throttle = 1, pitch = t.altitudeFt < 95000 ? HoldPitch(spec, t, 10) : HoldHeight(spec, t, 100000), roll = HoldWings(t) };
            });
            Whole(s.Telemetry());
            SimChecks.Within(burnout, 60, 100, "seconds the rocket burned");
            SimChecks.Within(fastest, 4.5, 8, "fastest Mach");
            return $"Mach {fastest:0.00}, burnout at {burnout:0} s";
        }

        private static string AltitudeRun(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.Drop);
            double highest = 0;
            bool thrusters = false;
            Fly(s, 300, t =>
            {
                highest = Max(highest, t.altitudeFt);
                thrusters |= t.reactionControl;
                return new PilotInput { throttle = 1, pitch = t.fuelKg > 0 ? HoldPitch(spec, t, 45) : 0, roll = HoldWings(t) };
            });
            SimChecks.Within(highest, 250000, 600000, "highest, ft");
            SimChecks.That(thrusters, "the reaction controls should take over up there");
            return $"{highest:0} ft";
        }

        private static string Thrusters(AircraftSpec spec)
        {
            var s = new FlightSim(spec);
            s.Place(new Vec3(0, 0, -90000), new Vec3(1200, 0, 0), Quat.Identity, 0);
            double Pitch() => s.Telemetry().pitchDeg;
            double a = Pitch();
            Fly(s, 3, _ => new PilotInput { pitch = 1 });
            double b = Pitch();
            Fly(s, 4, _ => default);
            double c = Pitch();
            Fly(s, 2, _ => default);
            SimChecks.That(b > a + 8, $"the nose should come up in a vacuum, {a:0.0} to {b:0.0}");
            SimChecks.Near(Pitch(), c, 3, "pitch with the stick centred");
            return $"{a:0.0} to {b:0.0} degrees";
        }

        private static string ReEntry(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.HighFast);
            double most = 0;
            Fly(s, 240, x =>
            {
                most = Max(most, x.loadFactor);
                // Nose high (about 20 degrees angle of attack) coming down, until level, then hold level.
                return new PilotInput { pitch = x.verticalSpeedFpm < -2000 ? Clamp((20 - x.alphaDeg) / 10, -1, 1) : HoldHeight(spec, x, x.altitudeFt), roll = HoldWings(x) };
            });
            var t = s.Telemetry();
            Whole(t);
            SimChecks.That(t.altitudeFt > 20000, "should pull out well above the ground: " + Sum(t));
            return $"most {most:0.0} g; {Sum(t)}";
        }

        private static string Sweeps(AircraftSpec spec)
        {
            var s = At(spec, StartPoint.AirLow);
            Fly(s, 90, x => new PilotInput { throttle = 1, pitch = HoldHeight(spec, x, 10000), roll = HoldWings(x) });
            var t = s.Telemetry();
            SimChecks.Near(At(spec, StartPoint.Approach).WingSweep, 0, 0, "sweep on the approach");
            SimChecks.Near(At(spec, StartPoint.Runway).WingSweep, 0, 0, "sweep on the runway");
            if (spec.sweep.foldingTips)
            {
                SimChecks.Near(t.wingSweep * 65, 25, 3, "tips near Mach 1.1");
                SimChecks.Near(At(spec, StartPoint.HighFast).WingSweep * 65, 65, 0.5, "tips at Mach 3");
            }
            else SimChecks.That(t.mach < 0.9 || t.wingSweep > 0.8, $"wings only {t.wingSweep:0.00} back at Mach {t.mach:0.00}");
            return $"{t.wingSweep:0.00} at Mach {t.mach:0.00}";
        }

        private static string Supercruises()
        {
            var spec = Aircraft.StealthFighter;
            var s = At(spec, StartPoint.HighFast);
            Fly(s, 120, x => new PilotInput { throttle = PilotInput.AfterburnerStart, pitch = HoldHeight(spec, x, 45000) });
            SimChecks.Within(s.Telemetry().mach, 1.3, 1.95, "Mach at 45,000 ft without afterburner");
            return Sum(s.Telemetry());
        }

        private static string AfterburnerBurns()
        {
            (double flow, double thrust) Burn(double throttle)
            {
                var s = At(Aircraft.StealthFighter, StartPoint.AirLow);
                Fly(s, 10, _ => new PilotInput { throttle = throttle });
                double before = s.FuelKg;
                Fly(s, 5, _ => new PilotInput { throttle = throttle });
                return ((before - s.FuelKg) / 5, s.Telemetry().thrustN);
            }
            var dry = Burn(PilotInput.AfterburnerStart);
            var wet = Burn(1);
            SimChecks.Within(wet.thrust / dry.thrust, 1.3, 1.7, "thrust with afterburner over without");
            SimChecks.Within(wet.flow / dry.flow, 3, 5, "fuel flow with afterburner over without");
            return $"{dry.flow:0.0} kg/s dry, {wet.flow:0.0} with afterburner";
        }

        private static string Dives()
        {
            var s = At(Aircraft.StealthFighter, StartPoint.AirLow);
            Fly(s, 120, t => new PilotInput { throttle = 0.45, pitch = Clamp((-30 - t.pitchDeg) / 10, -1, 1) });
            SimChecks.That(s.Crashed, "should have crashed");
            return s.CrashReason;
        }

        private static string TailSlide()
        {
            var s = At(Aircraft.StealthFighter, StartPoint.AirLow);
            Fly(s, 40, t => new PilotInput { pitch = t.pitchDeg < 80 ? 1 : 0 });
            SimChecks.That(s.Position.IsFinite() && s.CrashReason != "Simulation fault", "numerical blow-up");
            return Sum(s.Telemetry());
        }

        private static string GearAndFlaps()
        {
            var s = At(Aircraft.StealthFighter, StartPoint.AirLow);
            SimChecks.Near(s.GearPosition, 0, 0, "gear at an air start");
            s.ToggleGear();
            Fly(s, 2, _ => new PilotInput { throttle = 0.45, flaps = 1 });
            SimChecks.Within(s.GearPosition, 0.3, 0.6, "gear after 2 s");
            Fly(s, 3, _ => new PilotInput { throttle = 0.45, flaps = 1 });
            SimChecks.Near(s.GearPosition, 1, 0, "gear after 5 s");
            SimChecks.That(s.FlapPosition < 0.01, $"flaps should stay up at 430 kt, at {s.FlapPosition:0.00}");
            var slow = At(Aircraft.StealthFighter, StartPoint.Approach);
            Fly(slow, 5, _ => new PilotInput { throttle = 0.45, flaps = 1 });
            SimChecks.That(slow.FlapPosition > 0.99, $"flaps should be down at 165 kt, at {slow.FlapPosition:0.00}");
            return "gear 4.5 s, flaps up at 430 kt and down at 165";
        }

        private static string HillsAreSolid()
        {
            double best = 0, east = 0, north = 0;
            for (int e = -20; e <= 20; e++)
                for (int n = -20; n <= 20; n++)
                {
                    if (Terrain.DistanceToRunway(e * 1000, n * 1000) < 15000) continue;
                    double h = Terrain.Height(e * 1000, n * 1000);
                    if (h > best) { best = h; east = e * 1000; north = n * 1000; }
                }
            var s = new FlightSim(Aircraft.StealthFighter);
            s.Place(new Vec3(north - 3000, east, -(best - 40)), new Vec3(150, 0, 0), Quat.FromEuler(0, M.Rad(2), 0), 0.45);
            Fly(s, 40, t => new PilotInput { throttle = 0.45, pitch = Clamp(-t.verticalSpeedFpm / 1000, -0.3, 0.3) });
            SimChecks.That(s.Crashed && s.AltitudeM > best * 0.3, $"should hit a {best:0} m hill: {Sum(s.Telemetry())}");
            return $"hit a {best:0} m hill at {s.AltitudeM:0} m";
        }

        private static string DropFromTheBomber()
        {
            var b = At(Aircraft.HeavyBomber, StartPoint.Mated);
            Fly(b, 5, _ => new PilotInput { throttle = b.Input.throttle });
            SimChecks.That(b.CanDrop, "there should be a rocket plane to drop");
            var hung = b.Telemetry().companion;
            var r = b.DropRocket();
            SimChecks.That(r != null && r.spec == Aircraft.RocketPlane, "you should be in the rocket plane now");
            SimChecks.Near((r.Position - hung.position).Length(), 0, 1e-6, "it should start where it hung");
            SimChecks.Near(r.Time, b.Time, 1e-9, "the clock should go on");
            Fly(r, 10, _ => new PilotInput { throttle = 1 });
            var t = r.Telemetry();
            Whole(t);
            SimChecks.That(t.afterburner > 0.9, "the rocket should be lit");
            double apart = (t.companion.position - t.position).Length();
            SimChecks.That(apart > 40 && !t.companion.attached, $"should be clear of the bomber, {apart:0} m");
            return $"{apart:0} m clear after 10 s";
        }

        /// <summary>Flies the real flight model towards a direction with the stick alone, the way a player would.</summary>
        private static PilotInput Towards(FlightSim s, Vec3 aim, double throttle)
        {
            const double mostG = 7.5, gain = 2;
            double v = s.Velocity.Length();
            var way = s.Velocity / Max(v, 1);
            var off = aim - way * aim.Dot(way);
            var g = new Vec3(0, 0, Atmosphere.G0);
            var lift = off.Normalized() * Min(Atan2(off.Length(), aim.Dot(way)) * gain * v, mostG * Atmosphere.G0) - (g - way * g.Dot(way));
            var b = s.Attitude.InverseRotate(lift);
            double roll = lift.Length() < 0.2 * Atmosphere.G0 ? 0 : Atan2(b.y, -b.z);
            double rate = (Max(0, -b.z) - s.Attitude.InverseRotate(g).z) / Max(v, 1);
            double most = Min(s.spec.maxPitchRate, (s.spec.maxLoadFactor - 1) * Atmosphere.G0 / Max(v, 1));
            return new PilotInput { pitch = Abs(roll) > 1.2 ? 0 : Clamp(rate / most, -1, 1), roll = Clamp(roll * 1.4, -1, 1), throttle = throttle };
        }

        private static string MountainRunIsFlyable()
        {
            var s = new FlightSim(Aircraft.StealthFighter);
            var w = new World();
            w.Start(ChallengeKind.MountainRun, s);
            // It looks and decides 20 times a second.
            while (s.Time < 400 && !w.State.finished && !s.Crashed)
            {
                var g = MountainRun.Gates[w.State.next];
                // Head for a point short of the ring while far off, so as to arrive facing through it, and mind the ground.
                double d = (g.position - s.Position).Length();
                var aim = (g.position - g.way * Min(d * 0.35, 700) - s.Position).Normalized();
                foreach (double ahead in new[] { 1.5, 3.0, 5.0 })
                {
                    double far = s.Velocity.Length() * ahead;
                    var p = s.Position + aim * Min(far, d);
                    aim = new Vec3(aim.x, aim.y, Min(aim.z, -(Terrain.Height(p.y, p.x) + 60 + s.Position.z) / far)).Normalized();
                }
                s.SetInput(Towards(s, aim, s.Velocity.Length() > 225 ? 0.2 : 0.84));
                for (int i = 0; i < 12; i++) s.Step();
                w.Step(s, TrafficMode.Off);
            }
            SimChecks.That(!s.Crashed, $"crashed on the way to ring {w.State.next + 1}: {s.CrashReason}");
            SimChecks.That(w.State.finished && w.State.missed == 0, $"reached ring {w.State.next}, missed {w.State.missed}");
            return $"clean in {w.State.clockS:0.0} s";
        }

        private static string EarnsBySpeedAndHeight()
        {
            var a = new Achievements();
            string Now(double mach, double feet, bool crashed = false) =>
                string.Join(" ", a.Watch(new Telemetry { mach = mach, altitudeFt = feet, heightAboveGroundM = 5000, crashed = crashed }, Aircraft.RocketPlane, null));
            void Is(string got, string want, string what) => SimChecks.That(got == want, $"{what}: got \"{got}\", expected \"{want}\"");
            Is(Now(5.2, 200000), "", "beginning fast and high");
            Is(Now(5.5, 270000), "Astronaut", "from 200,000 ft past 50 miles");
            Is(Now(5.5, 270000), "", "a second time");
            Is(Now(4.9, 270000), "", "slowing down");
            Is(Now(5.1, 270000), "Hypersonic", "past Mach 5 again, from below");
            a.Restart();
            Is(Now(0.9, 69000), "", "below both");
            Is(Now(1.1, 71000, true), "", "after a crash");
            Is(Now(1.1, 71000), "Supersonic Above70000", "past both");
            // And flown: a steep climb on the rocket.
            var s = At(Aircraft.RocketPlane, StartPoint.Drop);
            var got = new List<Achievement>();
            var watch = new Achievements();
            Fly(s, 200, t => { got.AddRange(watch.Watch(t, s.spec, null)); return new PilotInput { throttle = 1, pitch = HoldPitch(s.spec, t, 45), roll = HoldWings(t) }; });
            foreach (var want in new[] { Achievement.Supersonic, Achievement.Mach3, Achievement.Above70000, Achievement.Astronaut }) SimChecks.That(got.Contains(want), "the rocket plane should earn " + want);
            return "flown: " + string.Join(", ", got);
        }

        private static string EarnsByLanding()
        {
            var a = new Achievements();
            string got = "";
            void At(double height, double fpm, double kt, bool ground, double north = 500, double east = 0) =>
                got += string.Join(" ", a.Watch(new Telemetry { heightAboveGroundM = height, verticalSpeedFpm = fpm, groundKt = kt, onGround = ground, position = new Vec3(north, east, 0) }, Aircraft.StealthFighter, null));
            void Is(string want, string what) { SimChecks.That(got == want, $"{what}: got \"{got}\", expected \"{want}\""); got = ""; a.Restart(); }
            At(2, 0, 0, true); At(2, 0, 60, true); At(2, 0, 0, true);
            Is("", "taxiing");
            At(2, 0, 100, true); At(5, -50, 100, false); At(2, 0, 0, true);
            Is("", "a hop");
            At(100, -700, 150, false); At(3, -100, 140, false); At(2, -20, 135, true);
            Is("", "still rolling");
            At(100, -700, 150, false); At(3, -100, 140, false); At(2, -20, 135, true); At(2, 0, 2, true); At(2, 0, 0, true);
            Is("Landed SoftLanding", "a soft one");
            At(100, -700, 150, false); At(3, -100, 140, false); At(2, -20, 135, true); At(4, -300, 130, false); At(2, 0, 2, true);
            Is("Landed", "a bounce, harder the second time");
            At(100, -700, 150, false); At(3, -100, 140, false); At(2, -20, 135, true, 500, 60); At(2, 0, 2, true);
            Is("", "beside the runway");
            At(100, -700, 150, false); At(3, -400, 140, false); At(2, -20, 135, true); At(100, 900, 160, false); At(3, -90, 140, false); At(2, 0, 135, true); At(2, 0, 2, true);
            Is("Landed SoftLanding", "a hard one, round again, and a soft one");
            return "ok";
        }

        private static string EarnsByDropping()
        {
            var a = new Achievements();
            var b = At(Aircraft.HeavyBomber, StartPoint.Mated);
            Fly(b, 1, t => { SimChecks.That(a.Watch(t, b.spec, null).Count == 0, "nothing while it hangs there"); return new PilotInput { throttle = b.Input.throttle }; });
            var r = b.DropRocket();
            r.Step();
            SimChecks.That(a.Watch(r.Telemetry(), r.spec, null).Contains(Achievement.Dropped), "from the bomber's cockpit");
            a.Restart();
            var s = At(Aircraft.RocketPlane, StartPoint.Mated);
            a.Watch(s.Telemetry(), s.spec, null);
            s.Drop(); s.Step();
            SimChecks.That(a.Watch(s.Telemetry(), s.spec, null).Contains(Achievement.Dropped), "from the rocket plane's");
            a.Restart();
            var alone = At(Aircraft.RocketPlane, StartPoint.Drop);
            Fly(alone, 2, t => { SimChecks.That(!a.Watch(t, alone.spec, null).Contains(Achievement.Dropped), "a flight that begins after the drop"); return new PilotInput(); });
            return "ok";
        }

        private static string EarnsByChallenges()
        {
            string Of(ChallengeKind kind, bool finished, int missed) =>
                string.Join(" ", new Achievements().Watch(new Telemetry(), Aircraft.StealthFighter, new ChallengeState { kind = kind, finished = finished, missed = missed }));
            SimChecks.That(Of(ChallengeKind.MountainRun, false, 0) == "", "not before the end");
            SimChecks.That(Of(ChallengeKind.MountainRun, true, 2) == "Race", "with two missed");
            SimChecks.That(Of(ChallengeKind.MountainRun, true, 0) == "Race CleanRace", "clean");
            SimChecks.That(Of(ChallengeKind.Dogfight, true, 0) == "Dogfight", "the dogfight");
            foreach (var x in Achievements.All) SimChecks.That(Achievements.All.Count(y => Achievements.Label(y) == Achievements.Label(x) || Achievements.How(y) == Achievements.How(x)) == 1, "words of its own: " + x);
            return "ok";
        }

        private static string WeatherSettings()
        {
            var clear = new Weather(cover: 0);
            SimChecks.Near(clear.Raining(0.5).cover, Weather.RainCover, 0, "rain should bring cloud");
            SimChecks.That(!clear.Thundering(true).Covered(0.2).thunder, "a clear sky should end the thunder");
            SimChecks.That(WeatherKinds.Of(WeatherKinds.Storm) == 4 && WeatherKinds.Of(clear) == -1, "names for the weather");
            var (ahead, right) = new Weather(windKt: 20, windFromDeg: 90).OnRunway();
            SimChecks.Near(ahead, 0, 1e-9, "headwind");
            SimChecks.Near(right, 20, 1e-9, "crosswind");
            return "ok";
        }

        private static string RunwayIsFlat()
        {
            for (double n = -4500; n <= 7500; n += 250) SimChecks.Near(Terrain.Height(0, n), 0, 0, $"height {n:0} m along the runway");
            double top = 0;
            for (double n = 35000; n < 75000; n += 500) for (double e = 5000; e < 45000; e += 500) top = Max(top, Terrain.Height(e, n));
            SimChecks.Within(top, 1800, Terrain.MaxHeightM, "highest of the mountains to the north-east");
            return $"mountains to {top:0} m";
        }
    }
}
