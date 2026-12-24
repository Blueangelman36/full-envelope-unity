using System.Collections.Generic;
using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>Where the user wants other aircraft. Saved in settings by number: never reorder.</summary>
    public enum TrafficMode { Off, Airport, Around }

    /// <summary>
    /// Other aircraft to share the sky with. Near the airport, five fly circuits west and east of
    /// the runway, never over it, so none is ever in the way of a take-off or a landing. Around you,
    /// four wander within a few kilometres of wherever you are, at about your height and speed; one
    /// left behind comes back ahead of you, too far off to be seen arriving.
    /// </summary>
    public sealed class Traffic
    {
        private sealed class Member
        {
            public Flyer flyer;
            public Circuit circuit;
            public int leg;
            /// <summary>Where it is making for, from where you are.</summary>
            public Vec3 goal;
            public double goalTime = -1.0;
        }

        /// <summary>A loop of points (metres), flown at a speed; the wheels are down on it if gear.</summary>
        public sealed class Circuit
        {
            public readonly double speed;
            public readonly bool gear;
            public readonly Vec3[] points;
            public Circuit(double speed, bool gear, params Vec3[] points) { this.speed = speed; this.gear = gear; this.points = points; }
        }

        /// <summary>Beside the runway at 130 m with the wheels down, then round to the west at 450 m.</summary>
        public static readonly Circuit Low = new Circuit(105.0, true,
            new Vec3(-4600.0, -280.0, -240.0), new Vec3(-200.0, -280.0, -130.0), new Vec3(3000.0, -280.0, -130.0), new Vec3(5200.0, -600.0, -260.0),
            new Vec3(6600.0, -2600.0, -420.0), new Vec3(4500.0, -4600.0, -450.0), new Vec3(-2500.0, -4600.0, -450.0), new Vec3(-7000.0, -4000.0, -420.0), new Vec3(-7800.0, -2000.0, -380.0));
        /// <summary>A faster, higher one to the east.</summary>
        public static readonly Circuit High = new Circuit(175.0, false,
            new Vec3(-4000.0, 1100.0, -700.0), new Vec3(5500.0, 1100.0, -700.0), new Vec3(8500.0, 4000.0, -900.0),
            new Vec3(5500.0, 6900.0, -1000.0), new Vec3(-4000.0, 6900.0, -1000.0), new Vec3(-7000.0, 4000.0, -800.0));
        /// <summary>Round the whole field, well above the other two.</summary>
        public static readonly Circuit Overhead = new Circuit(190.0, false, Octagon());

        private static Vec3[] Octagon()
        {
            var p = new Vec3[8];
            for (int i = 0; i < 8; i++) { double a = i * PI / 4; p[i] = new Vec3(1500.0 + 7000.0 * Cos(a), 7000.0 * Sin(a), -2300.0); }
            return p;
        }

        /// <summary>This far short of a corner, the next leg begins (metres).</summary>
        private const double TurnInM = 900.0;
        /// <summary>Where a wingman flies: behind and to the right of its leader, a little low.</summary>
        private static readonly Vec3 Wingman = new Vec3(-21.0, 19.0, 2.5);
        private const double HardestG = 2.4;
        /// <summary>Further off than this over the ground, one of those around you is put back ahead.</summary>
        public const double LeftBehindM = 13000.0;
        private static readonly string[] Wanderers = { "asf", "hb", "swb", "fwb" };

        public readonly TrafficMode mode;
        private readonly KotlinRandom random;
        private readonly List<Member> members = new List<Member>();
        private double time;

        public Traffic(TrafficMode mode, int seed = 7)
        {
            this.mode = mode;
            random = new KotlinRandom(seed);
            if (mode != TrafficMode.Airport) return;
            Join("asf", High, 0);
            Join("hb", Low, 0);
            Join("swb", Low, 4);
            Join("fwb", Overhead, 2);
        }

        private void Join(string id, Circuit c, int leg)
        {
            Vec3 from = c.points[leg], to = c.points[(leg + 1) % c.points.Length];
            members.Add(new Member { flyer = new Flyer(Aircraft.ById(id), from, to - from, c.speed), circuit = c, leg = (leg + 1) % c.points.Length });
        }

        /// <summary>Moves everyone on by dt, for an aircraft at you going at velocity.</summary>
        public void Step(double dt, Vec3 you, Vec3 velocity)
        {
            time += dt;
            if (mode == TrafficMode.Around && members.Count == 0)
                for (int i = 0; i < Wanderers.Length; i++) members.Add(Arrive(Aircraft.ById(Wanderers[i]), you, velocity, 1300.0 + 700.0 * i));
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                if (m.circuit != null) FlyCircuit(dt, m, m.circuit); else members[i] = Wander(dt, m, you, velocity);
            }
        }

        private static void FlyCircuit(double dt, Member m, Circuit c)
        {
            var f = m.flyer;
            var d = c.points[m.leg] - f.Position;
            if (d.x * d.x + d.y * d.y < TurnInM * TurnInM) m.leg = (m.leg + 1) % c.points.Length;
            // Join the line between the points, not only the next one, so that a straight leg is straight.
            Vec3 to = c.points[m.leg], from = c.points[(m.leg + c.points.Length - 1) % c.points.Length];
            var along = (to - from).Normalized();
            double done = (f.Position - from).Dot(along);
            var target = from + along * Min(done + 900.0, (to - from).Length());
            Turn(dt, f, (target - f.Position).Normalized(), 90.0, c.speed);
        }

        /// <summary>One somewhere ahead of you, far metres off, going more or less your way or across it.</summary>
        private Member Arrive(AircraftSpec spec, Vec3 you, Vec3 velocity, double far)
        {
            double heading = velocity.Length() > 30 ? Atan2(velocity.y, velocity.x) : random.NextDouble(-PI, PI);
            double bearing = heading + random.NextDouble(-0.8, 0.8);
            var at = Height(new Vec3(you.x + far * Cos(bearing), you.y + far * Sin(bearing), you.z + random.NextDouble(-500.0, 300.0)), spec);
            double going = heading + random.NextDouble(-1.6, 1.6);
            return new Member { flyer = new Flyer(spec, at, new Vec3(Cos(going), Sin(going), 0.0), SpeedFor(spec, at, velocity)) };
        }

        private Member Wander(double dt, Member was, Vec3 you, Vec3 velocity)
        {
            var m = M.Hypot(was.flyer.Position.x - you.x, was.flyer.Position.y - you.y) > LeftBehindM ? Arrive(was.flyer.spec, you, velocity, random.NextDouble(9000.0, 11000.0)) : was;
            var f = m.flyer;
            bool moving = velocity.Length() > 30;
            if (time > m.goalTime || (you + m.goal - f.Position).Length() < 600.0)
            {
                // All round you when you are standing still; mostly ahead when you aren't, where you can see them.
                double a = moving ? Atan2(velocity.y, velocity.x) + random.NextDouble(-0.75, 0.75) : random.NextDouble(-PI, PI);
                double r = random.NextDouble(700.0, 2600.0);
                m.goal = new Vec3(r * Cos(a), r * Sin(a), random.NextDouble(-350.0, 300.0));
                m.goalTime = time + random.NextDouble(12.0, 24.0);
            }
            // It moves along with you, so aim ahead of it.
            var aim = (Height(you + m.goal + velocity * 6.0, f.spec) - f.Position).Normalized();
            // Keep out of your way, and each other's.
            aim = (aim + f.KeepAway(you, velocity, 450.0, 8.0)).Normalized();
            foreach (var o in members) if (o != was && o != m) aim = (aim + f.KeepAway(o.flyer.Position, o.flyer.Velocity, 350.0, 8.0)).Normalized();
            aim = new Vec3(aim.x, aim.y, M.Clamp(aim.z, -0.2, 0.2)).Normalized();
            // Faster when it is behind you, slower when ahead: they keep up with you, not with where you were.
            double ahead = moving ? (f.Position - you - m.goal).Dot(velocity.Normalized()) : 0.0;
            Turn(dt, f, aim, 250.0, SpeedFor(f.spec, f.Position, velocity * (1 - 0.25 * M.Clamp(ahead / 1500.0, -1.0, 1.0))));
            return m;
        }

        /// <summary>p at a height this aircraft can fly at, clear of the ground.</summary>
        private static Vec3 Height(Vec3 p, AircraftSpec spec)
        {
            double ground = Terrain.Height(p.y, p.x);
            return new Vec3(p.x, p.y, -M.Clamp(-p.z, ground + 400.0, Max(spec.cruiseAltM, ground + 500.0)));
        }

        /// <summary>Flies towards aim the way an aircraft with nobody to fight does, pulling harder only to clear a mountain.</summary>
        private static void Turn(double dt, Flyer f, Vec3 aim, double clearance, double speed)
        {
            bool nimble = f.spec.maxLoadFactor > 5;
            var path = f.ClearOfGround(aim, clearance, HardestG);
            f.Steer(dt, path, speed, f.MustClimb ? HardestG : nimble ? 2.0 : 1.35, nimble ? 1.4 : 0.45);
        }

        /// <summary>About your speed, within what the aircraft can do.</summary>
        private static double SpeedFor(AircraftSpec spec, Vec3 at, Vec3 velocity)
        {
            double most = Min(spec.cruiseMach, 1.5) * Atmosphere.At(Max(-at.z, 0.0)).speedOfSound;
            return M.Clamp(velocity.Length(), Min(1.7 * spec.approachSpeedMs, most), most);
        }

        public void Snapshot(List<OtherAircraft> into)
        {
            foreach (var m in members)
            {
                var s = m.flyer.Snapshot(gearDown: m.circuit != null && m.circuit.gear);
                into.Add(s);
                // Fighters go about in pairs.
                if (m.flyer.spec.id == "asf")
                    into.Add(new OtherAircraft { spec = s.spec, position = s.position + s.attitude.Rotate(Wingman), attitude = s.attitude, velocity = s.velocity, load = s.load });
            }
        }
    }
}
