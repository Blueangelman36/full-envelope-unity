using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>An aircraft the computer flies, as it is now, for drawing and for the HUD.</summary>
    public sealed class OtherAircraft
    {
        public AircraftSpec spec;
        public Vec3 position, velocity;
        public Quat attitude;
        /// <summary>How hard it is pulling, g.</summary>
        public double load = 1.0;
        public bool gearDown;
        public double afterburner;
        /// <summary>Shot down, and on its way to the ground trailing smoke.</summary>
        public bool falling;
        /// <summary>One of the traffic, as opposed to the opponent in a dogfight.</summary>
        public bool traffic = true;
    }

    /// <summary>
    /// An aircraft flown by the computer: a point that turns the way an aircraft must, by rolling
    /// until its lift points where it wants to go and then pulling. No forces on surfaces and no
    /// landing gear, so half a dozen cost nothing, but it banks, bleeds speed in a hard turn and
    /// can't turn on the spot. Way is where it is going (a unit vector), Up is out through its roof.
    /// </summary>
    public sealed class Flyer
    {
        private const double StepS = 1.0 / 60.0;
        private const double TurnGain = 1.3;
        public const double MinSpeed = 85.0;
        /// <summary>Seconds ahead at which it looks at the ground.</summary>
        private static readonly double[] LookAhead = { 0.0, 1.5, 3.0, 4.5, 6.0, 8.0, 10.0, 12.5, 15.0, 18.0, 22.0, 26.0 };

        public readonly AircraftSpec spec;
        public Vec3 Position { get; private set; }
        public Vec3 Way { get; private set; }
        public Vec3 Up { get; private set; }
        public double Speed { get; private set; }
        public double Load { get; private set; } = 1.0;
        public bool Falling { get; private set; }
        /// <summary>Its acceleration, m/s^2, for whoever is aiming at it.</summary>
        public Vec3 Acceleration { get; private set; }
        /// <summary>ClearOfGround found it climbing less steeply than the ground ahead needs.</summary>
        public bool MustClimb { get; private set; }
        public Vec3 Velocity => Way * Speed;
        public double Altitude => -Position.z;

        /// <summary>Where it last looked at the ground ahead, and how steeply it had to climb from there.</summary>
        private Vec3 lookedAt = new Vec3(0.0, 0.0, 1e9);
        private double climb = -1.0;

        public Flyer(AircraftSpec spec, Vec3 position, Vec3 way, double speed)
        {
            this.spec = spec; Position = position; Way = way.Normalized(); Up = Level(Way); Speed = speed;
        }

        /// <summary>Flies for dt seconds towards aim (a direction), pulling at most maxLoad g and rolling at most rollRate rad/s.</summary>
        public void Steer(double dt, Vec3 aim, double wantSpeed, double maxLoad, double rollRate)
        {
            int n = Max(1, (int)Ceiling(dt / StepS));
            for (int i = 0; i < n; i++) Step(dt / n, aim, wantSpeed, maxLoad, rollRate);
        }

        private void Step(double dt, Vec3 aim, double wantSpeed, double maxLoad, double rollRate)
        {
            // The wing gives less the slower it goes: 1 g at four fifths of its approach speed.
            double slow = Speed / (0.8 * spec.approachSpeedMs);
            double most = Max(Min(maxLoad, slow * slow), 1.2);
            var square = aim - Way * aim.Dot(Way);
            var across = square.Length() < 1e-6 ? Up : square.Normalized();
            double off = Atan2(square.Length(), aim.Dot(Way));
            var weight = new Vec3(0.0, 0.0, Atmosphere.G0);
            var weightAcross = weight - Way * weight.Dot(Way);
            // The lift that turns it towards the aim and holds its weight up as well.
            double turning = Sqrt(most * most - 1) * Atmosphere.G0;
            var lift = across * Min(off * TurnGain * Speed, turning) - weightAcross;
            if (maxLoad < 3.0)
            {
                // Bombers, and fighters with nobody to fight, don't roll over to go down: they push.
                var roof = Level(Way);
                lift += roof * Max(0.45 * Atmosphere.G0 - lift.Dot(roof), 0.0);
            }
            double wanted = Min(lift.Length(), most * Atmosphere.G0);
            var toUp = wanted > 0.15 * Atmosphere.G0 ? lift.Normalized() : Up;
            double roll = Atan2(Up.Cross(toUp).Dot(Way), Up.Dot(toUp));
            Up = Turned(Up, Way, M.Clamp(roll, -rollRate * dt, rollRate * dt));
            double pull = wanted * Max(0.0, Up.Dot(toUp)) / Atmosphere.G0;
            Load += (pull - Load) * (1 - Exp(-dt / 0.25));
            Acceleration = Up * (Load * Atmosphere.G0) + weightAcross;
            double push = M.Clamp(wantSpeed - Speed, -6.0, 7.0) - 0.2 * Max(Load * Load - 1, 0.0) + 0.3 * weight.Dot(Way);
            Speed = Max(Speed + push * dt, MinSpeed);
            Move(dt);
        }

        /// <summary>Shot down: rolling over and falling, no longer flying.</summary>
        public void Fall(double dt)
        {
            Falling = true;
            Up = Turned(Up, Way, 2.6 * dt);
            Load = 0.3;
            Acceleration = new Vec3(0.0, 0.0, 0.7 * Atmosphere.G0);
            Move(dt);
        }

        private void Move(double dt)
        {
            Way = (Way + Acceleration * (dt / Speed)).Normalized();
            Up = (Up - Way * Up.Dot(Way)).Normalized();
            Position += Way * (Speed * dt);
        }

        /// <summary>An aim, lifted where the ground ahead would come within clearance metres, for one that can pull maxLoad g.</summary>
        public Vec3 ClearOfGround(Vec3 aim, double clearance, double maxLoad)
        {
            // Going down, it needs the height that pulling out will take as well.
            double pullOut = Way.z <= 0 ? 0.0 : Speed * Speed * (1 - Sqrt(1 - Way.z * Way.z)) / (0.6 * (maxLoad - 1) * Atmosphere.G0);
            double floor = clearance + pullOut;
            MustClimb = false;
            if (Altitude > Terrain.MaxHeightM + floor) return aim;
            if ((Position - lookedAt).Length() > 0.15 * Speed)
            {
                // Five times a second is often enough, and it is most of the work.
                lookedAt = Position;
                climb = -1.0;
                Look(Way, floor);
                Look(aim, floor);
            }
            double flat = Sqrt(aim.x * aim.x + aim.y * aim.y);
            double now = flat < 1e-3 ? double.NegativeInfinity : -aim.z / flat;
            if (now >= climb) return aim;
            // Not climbing steeply enough yet: that comes before any turn, which would use up the lift.
            var going = new Vec3(Way.x, Way.y, 0.0);
            MustClimb = -Way.z < climb * going.Length() - 0.03;
            var level = flat < 1e-3 || MustClimb ? going.Normalized() : new Vec3(aim.x / flat, aim.y / flat, 0.0);
            return new Vec3(level.x, level.y, -Min(climb, 1.2)).Normalized();
        }

        private void Look(Vec3 path, double floor)
        {
            double flat = Sqrt(path.x * path.x + path.y * path.y);
            if (flat < 1e-3) return;
            foreach (double s in LookAhead)
            {
                double ahead = Max(Speed * s, 1.0);
                double ground = Terrain.Height(Position.y + path.y / flat * ahead, Position.x + path.x / flat * ahead);
                climb = Max(climb, (ground + floor - Altitude) / Max(ahead, 300.0));
            }
        }

        /// <summary>
        /// What to add to an aim (a direction) to miss something at p going at v, if it would pass
        /// within room metres of it in the next seconds; zero when it won't.
        /// </summary>
        public Vec3 KeepAway(Vec3 p, Vec3 v, double room, double seconds)
        {
            var r = Position - p;
            var dv = Velocity - v;
            double t = M.Clamp(-r.Dot(dv) / Max(dv.Dot(dv), 1.0), 0.0, seconds);
            var near = r + dv * t;
            double d = near.Length();
            if (d > room) return Vec3.Zero;
            return (d > 1 ? near / d : Level(Way)) * (2.5 * (1 - d / room) + 0.5);
        }

        public OtherAircraft Snapshot(bool gearDown = false, double afterburner = 0.0, bool traffic = true) => new OtherAircraft
        {
            spec = spec, position = Position, attitude = Attitude(), velocity = Velocity, load = Load,
            gearDown = gearDown, afterburner = afterburner, falling = Falling, traffic = traffic,
        };

        /// <summary>Nose above the path by the angle of attack that this much lift takes.</summary>
        public Quat Attitude()
        {
            double alpha = M.Rad(M.Clamp(3.0 * Load * (200.0 / Speed) * (200.0 / Speed), -5.0, 16.0));
            var nose = Way * Cos(alpha) + Up * Sin(alpha);
            var down = Way * Sin(alpha) - Up * Cos(alpha);
            return Quat.FromAxes(nose, down.Cross(nose), down);
        }

        /// <summary>Straight up, seen from something going along way.</summary>
        public static Vec3 Level(Vec3 way)
        {
            var v = new Vec3(0.0, 0.0, -1.0) - way * -way.z;
            return v.Length() < 1e-3 ? Vec3.X : v.Normalized();
        }

        /// <summary>v, which is square to the unit vector axis, turned about it.</summary>
        private static Vec3 Turned(Vec3 v, Vec3 axis, double angle) =>
            Abs(angle) < 1e-12 ? v : (v * Cos(angle) + axis.Cross(v) * Sin(angle)).Normalized();
    }
}
