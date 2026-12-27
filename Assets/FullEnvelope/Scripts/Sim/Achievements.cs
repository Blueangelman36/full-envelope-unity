using System;
using System.Collections.Generic;
using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>Everything there is to earn. The names are the keys saved on people's phones: never rename one.</summary>
    public enum Achievement { Supersonic, Mach3, Hypersonic, Above70000, Astronaut, Landed, SoftLanding, Glider, Dropped, Race, CleanRace, Dogfight }

    /// <summary>
    /// Watches one flight and says what it has earned. Only watches: it changes nothing about how anything flies.
    /// A speed or height counts when it is passed on the way up. A flight may begin at Mach 3 or
    /// at 200,000 ft, and that earns nothing by itself.
    /// </summary>
    public sealed class Achievements
    {
        public const double SoftFpm = 150.0, AstronautFt = 264000.0;
        /// <summary>A flight must have been this far above the ground for coming down to be a landing, metres.</summary>
        private const double FlownM = 30.0;
        private const double StoppedKt = 5.0;

        public static readonly Achievement[] All = (Achievement[])Enum.GetValues(typeof(Achievement));

        public static string Label(Achievement a)
        {
            switch (a)
            {
                case Achievement.Supersonic: return "Sound barrier";
                case Achievement.Mach3: return "Three times sound";
                case Achievement.Hypersonic: return "Hypersonic";
                case Achievement.Above70000: return "Dark sky";
                case Achievement.Astronaut: return "Astronaut wings";
                case Achievement.Landed: return "Back on the ground";
                case Achievement.SoftLanding: return "Soft touch";
                case Achievement.Glider: return "No engine, no problem";
                case Achievement.Dropped: return "Let go";
                case Achievement.Race: return "Through the mountains";
                case Achievement.CleanRace: return "Every ring";
                default: return "Three down";
            }
        }

        /// <summary>How to earn it.</summary>
        public static string How(Achievement a, bool metric = false)
        {
            switch (a)
            {
                case Achievement.Supersonic: return "pass Mach 1";
                case Achievement.Mach3: return "pass Mach 3";
                case Achievement.Hypersonic: return "pass Mach 5";
                case Achievement.Above70000: return metric ? "climb past 21,300 m" : "climb past 70,000 ft";
                case Achievement.Astronaut: return metric ? "climb past 80 km" : "climb past 50 miles (264,000 ft)";
                case Achievement.Landed: return "land on the runway and stop";
                case Achievement.SoftLanding: return metric ? "land on the runway at under 0.8 m/s" : "land on the runway at under 150 ft/min";
                case Achievement.Glider: return "land the X-15 and stop";
                case Achievement.Dropped: return "drop the X-15 from the B-52";
                case Achievement.Race: return "finish the mountain run";
                case Achievement.CleanRace: return "finish it without missing one";
                default: return "win the dogfight";
            }
        }

        private readonly HashSet<Achievement> given = new HashSet<Achievement>();
        private readonly HashSet<Achievement> below = new HashSet<Achievement>();
        private readonly List<Achievement> fresh = new List<Achievement>();
        private bool flown, down, onRunway, carried;
        private double falling, hardest;

        /// <summary>A new flight.</summary>
        public void Restart()
        {
            given.Clear(); below.Clear();
            flown = down = onRunway = carried = false;
            falling = hardest = 0;
        }

        /// <summary>To be told of every frame flown; returns what was earned just now, each once a flight.</summary>
        public IReadOnlyList<Achievement> Watch(Telemetry t, AircraftSpec spec, ChallengeState challenge)
        {
            fresh.Clear();
            if (t.crashed) return fresh;
            Pass(Achievement.Supersonic, t.mach, 1.0);
            Pass(Achievement.Mach3, t.mach, 3.0);
            Pass(Achievement.Hypersonic, t.mach, 5.0);
            Pass(Achievement.Above70000, t.altitudeFt, 70000.0);
            Pass(Achievement.Astronaut, t.altitudeFt, AstronautFt);
            Land(t, spec);

            bool hanging = t.companion != null && t.companion.attached;
            if (carried && !hanging && t.companion != null) Give(Achievement.Dropped);
            carried = hanging;

            if (challenge != null && challenge.finished)
            {
                if (challenge.kind == ChallengeKind.Dogfight) Give(Achievement.Dogfight);
                else
                {
                    Give(Achievement.Race);
                    if (challenge.missed == 0) Give(Achievement.CleanRace);
                }
            }
            return fresh;
        }

        private void Pass(Achievement a, double value, double mark)
        {
            if (value < mark) below.Add(a);
            else if (below.Contains(a)) Give(a);
        }

        private void Land(Telemetry t, AircraftSpec spec)
        {
            if (!t.onGround)
            {
                // Up again, and not just bouncing: whatever comes next is another landing.
                if (t.heightAboveGroundM > FlownM) { flown = true; down = false; hardest = 0; }
                falling = Max(0.0, -t.verticalSpeedFpm);
                return;
            }
            if (!flown) return;
            // The rate just before the wheels touched; after a bounce, the harder of the two.
            hardest = Max(hardest, falling);
            falling = 0;
            if (!down)
            {
                down = true;
                onRunway = Abs(t.position.y) <= FlightSim.RunwayWidthM / 2 && t.position.x >= 0 && t.position.x <= FlightSim.RunwayLengthM;
            }
            if (t.groundKt >= StoppedKt) return;
            if (spec.engineKind == EngineKind.Rocket) Give(Achievement.Glider);
            if (!onRunway) return;
            Give(Achievement.Landed);
            if (hardest < SoftFpm) Give(Achievement.SoftLanding);
        }

        private void Give(Achievement a) { if (given.Add(a)) fresh.Add(a); }
    }
}
