using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>
    /// The other aircraft of a wing drop, for drawing: the bomber while you fly the rocket plane,
    /// the rocket plane while you fly the bomber. attached: the two are still joined.
    /// </summary>
    public sealed class LaunchMate
    {
        public readonly AircraftSpec spec;
        public readonly Vec3 position, velocity;
        public readonly Quat attitude;
        public readonly bool attached;
        public LaunchMate(AircraftSpec spec, Vec3 position, Quat attitude, Vec3 velocity, bool attached)
        {
            this.spec = spec; this.position = position; this.attitude = attitude; this.velocity = velocity; this.attached = attached;
        }
    }

    /// <summary>
    /// The rocket plane under the heavy bomber's right wing, between the fuselage and the inner
    /// engines, as the real research aircraft was carried: its cockpit ahead of the wing, its
    /// upper fin in a slot cut in the wing's flap.
    /// </summary>
    public static class AirLaunch
    {
        public static AircraftSpec Bomber => Aircraft.HeavyBomber;
        public static AircraftSpec Rocket => Aircraft.RocketPlane;

        /// <summary>Where the rocket plane's drawing sits on the bomber's: 5.2 m out, clear of the body and of the engines.</summary>
        public static readonly Vec3 OnBomberDrawing = new Vec3(7.6, 5.2, 0.1);

        /// <summary>From the bomber's centre of gravity to the rocket plane's, in body axes.</summary>
        public static readonly Vec3 HangAt = OnBomberDrawing + Rocket.cgOnDrawing - Bomber.cgOnDrawing;

        /// <summary>Drag area of the rocket plane and its pylon under the wing, m^2: its own, and a third more where they meet.</summary>
        public static readonly double DragAreaM2 = 1.33 * Rocket.cd0 * Rocket.wingAreaM2;

        /// <summary>The rocket plane full, as carried.</summary>
        public static double MassKg => Rocket.emptyMassKg + Rocket.fuelCapacityKg;

        /// <summary>The rocket can't be lit until this long after the drop, when it is clear of the bomber.</summary>
        public const double IgnitionDelayS = 1.0;
    }

    /// <summary>
    /// The bomber flying itself, once you are in the rocket plane: straight and level with it on
    /// the wing; after the drop, on for a few seconds and then round to the left, away from it, to
    /// go home. It follows a path rather than being simulated: nothing pushes it about.
    /// </summary>
    public sealed class Carrier
    {
        private const double TurnAfterS = 5.0;
        private static readonly double TurnBank = M.Rad(-25.0), RollRate = M.Rad(6.0), PitchRate = M.Rad(2.0), ClimbAway = M.Rad(6.0);

        public Vec3 Position { get; private set; }
        public Vec3 Velocity { get; private set; }
        public Quat Attitude { get; private set; }
        private double bank, heading, climb, turned;
        private readonly double speed;
        /// <summary>The nose's height above the flight path, and how far it points off the way over the ground, into the wind.</summary>
        private readonly double alpha, crab;

        public Carrier(Vec3 position, Vec3 velocity, Quat attitude)
        {
            Position = position; Velocity = velocity; Attitude = attitude;
            bank = attitude.Roll();
            heading = Atan2(velocity.y, velocity.x);
            speed = velocity.Length();
            climb = Asin(M.Clamp(-velocity.z / Max(speed, 1.0), -1.0, 1.0));
            alpha = attitude.Pitch() - climb;
            crab = M.WrapPi(attitude.Yaw() - heading);
        }

        /// <param name="sinceDrop">Seconds since the rocket plane left, or null while it hangs there.</param>
        public void Step(double dt, double? sinceDrop)
        {
            bool turning = sinceDrop > TurnAfterS && Abs(turned) < PI;
            bank = M.Approach(bank, turning ? TurnBank : 0.0, RollRate * dt);
            // Level, unless it was brought down among the hills to drop: then it climbs away over them.
            bool low = sinceDrop != null && -Position.z < Terrain.MaxHeightM + 500;
            climb = M.Approach(climb, low ? ClimbAway : 0.0, PitchRate * dt);
            double turn = Atmosphere.G0 * Tan(bank) / Max(speed, 1.0) * dt;
            heading += turn;
            if (sinceDrop != null) turned += turn;
            Velocity = new Vec3(speed * Cos(climb) * Cos(heading), speed * Cos(climb) * Sin(heading), -speed * Sin(climb));
            Position += Velocity * dt;
            Attitude = Quat.FromEuler(bank, climb + alpha, heading + crab);
        }
    }
}
