using System;
using System.Collections.Generic;
using FullEnvelope.Sim;

namespace FullEnvelope.Game
{
    /// <summary>The one flight in progress: the simulation, everyone else in the sky, and what the menu can ask of them.</summary>
    public sealed class Session
    {
        public FlightSim sim { get; private set; }
        public readonly World world = new World();
        public Settings settings;
        public PilotInput input = new PilotInput { brakes = true };
        public bool paused;

        /// <summary>The flight as it is drawn: the last step carried on by the time since.</summary>
        public Telemetry now { get; private set; }
        /// <summary>The other aircraft of a wing drop, as it is drawn; null when there is none.</summary>
        public Telemetry mate { get; private set; }
        public ChallengeState challenge => world.State;
        public IReadOnlyList<OtherAircraft> others => world.Others;

        /// <summary>A new flight, or the same one in another place: whoever follows it starts again.</summary>
        public event Action Restarted;
        /// <summary>From the bomber's cockpit into the rocket plane's.</summary>
        public event Action ChangedSeats;

        public Session(Settings settings)
        {
            this.settings = settings;
            sim = new FlightSim(Aircraft.ById(settings.aircraft));
            sim.air.Weather = settings.weather;
            sim.Reset(sim.spec.starts[0]);
            world.Clear(sim);
            Look();
        }

        public Weather weather => world.Challenge != null ? Weather.Still : settings.weather;

        public void Reset(StartPoint start)
        {
            sim.air.Weather = settings.weather;
            sim.Reset(start);
            world.Clear(sim);
            Begin();
        }

        public void Select(string id, StartPoint? start = null)
        {
            var spec = Aircraft.ById(id);
            var next = new FlightSim(spec);
            next.air.Follow(sim.air);
            next.air.Weather = settings.weather;
            sim = next;
            sim.Reset(start ?? spec.starts[0]);
            world.Clear(sim);
            Begin();
        }

        /// <summary>Begins a challenge, in the fighter. Reset and Select end it.</summary>
        public void Start(ChallengeKind kind)
        {
            if (sim.spec.id != Aircraft.StealthFighter.id)
            {
                var next = new FlightSim(Aircraft.StealthFighter);
                next.air.Follow(sim.air);
                sim = next;
            }
            sim.air.Weather = Weather.Still;
            world.Start(kind, sim);
            Begin();
        }

        private void Begin()
        {
            Look();
            Restarted?.Invoke();
        }

        public void ToggleGear() => sim.ToggleGear();

        /// <summary>Lets the rocket plane go; whoever was flying is then in the rocket plane.</summary>
        public void Drop()
        {
            sim.Drop();
            var rocket = sim.DropRocket();
            if (rocket == null) return;
            sim = rocket;
            Look();
            ChangedSeats?.Invoke();
        }

        public void Step(double dt)
        {
            sim.air.Weather = weather;
            sim.SetInput(input);
            if (!paused) sim.Advance(dt);
            world.Step(sim, settings.traffic);
            Look();
        }

        private void Look()
        {
            var t = sim.Telemetry();
            // Steps are 1/240 s and frames are not a whole number of them: without this the picture shudders.
            double on = paused || t.crashed ? 0 : sim.Leftover;
            t.position += t.velocity * on;
            now = t;
            var c = t.companion;
            mate = c == null ? null : AircraftView.Snapshot(t.timeS, c.position + c.velocity * on, c.attitude, c.velocity, 1.0, 0.0, false);
        }
    }
}
