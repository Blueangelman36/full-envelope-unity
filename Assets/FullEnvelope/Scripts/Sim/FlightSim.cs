using System;
using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>What the pilot is asking for. Stick axes run -1..1; throttle 0..1, where the top (AfterburnerStart and up) is afterburner.</summary>
    public struct PilotInput
    {
        public const double AfterburnerStart = 0.85;
        /// <summary>+ pull (nose up), + right, + right.</summary>
        public double pitch, roll, yaw;
        public double throttle;
        public bool brakes, speedBrake;
        /// <summary>Flap lever: 0 up, 0.5 take-off, 1 landing.</summary>
        public double flaps;
        /// <summary>The gun, which only does anything in a dogfight.</summary>
        public bool fire;
    }

    /// <summary>Where a flight starts. Each aircraft lists the ones it can use (<see cref="AircraftSpec.starts"/>).</summary>
    public enum StartPoint
    {
        Runway,
        /// <summary>Released from under a carrier aircraft's wing, rocket not yet lit.</summary>
        Drop,
        /// <summary>Rocket plane and bomber joined, in either one's cockpit, until the drop.</summary>
        Mated,
        AirLow,
        /// <summary>At the aircraft's own cruise height and speed.</summary>
        HighFast,
        Approach,
    }

    /// <summary>A snapshot for the HUD and the renderer.</summary>
    public sealed class Telemetry
    {
        public Vec3 position, velocity;
        public Quat attitude;
        public double altitudeFt, heightAboveGroundM;
        /// <summary>Height of the ground under the aircraft, metres above sea level.</summary>
        public double groundHeightM;
        public double calibratedKt, trueKt;
        /// <summary>True airspeed scaled to sea-level density: what the airframe feels. Speed limits are set in it.</summary>
        public double equivalentKt;
        public double groundKt, mach, verticalSpeedFpm, headingDeg, pitchDeg, rollDeg, alphaDeg, betaDeg, loadFactor;
        public double throttle, afterburner, thrustN, fuelKg, fuelCapacityKg;
        /// <summary>Where the gear handle is.</summary>
        public bool gearDown;
        /// <summary>Where the gear actually is: 0 up and stowed, 1 down and locked.</summary>
        public double gearPosition;
        /// <summary>Flaps and speed brake, 0 in .. 1 fully out.</summary>
        public double flapPosition, speedBrakePosition;
        /// <summary>How far each gear leg's strut is pushed in, metres, in the spec's gear order.</summary>
        public double[] strutCompressionM;
        /// <summary>Wing sweep, 0 fully forward .. 1 fully back (0 for fixed wings).</summary>
        public double wingSweep;
        /// <summary>Reaction-control thrusters are doing the steering (the air is too thin for the controls).</summary>
        public bool reactionControl;
        /// <summary>Seconds of fuel left at the present rate; infinite when nothing is burning.</summary>
        public double enduranceS;
        public bool onGround, brakes, speedBrake;
        /// <summary>Control surface positions in radians, for drawing them moving.</summary>
        public double elevatorRad, aileronRad, rudderRad;
        public double stall;
        public bool stallWarning, crashed;
        public string crashReason;
        public bool flameout;
        public double timeS;
        /// <summary>The other aircraft of a wing drop; null in every other flight.</summary>
        public LaunchMate companion;
        /// <summary>The rocket plane is hanging from the bomber and can be dropped now.</summary>
        public bool canDrop;
        /// <summary>How the air here is moving, without the gusts: metres a second in world axes.</summary>
        public Vec3 wind;
    }

    /// <summary>Where and how fast an air start begins.</summary>
    public readonly struct AirStart
    {
        public readonly double altM, speedMs, gammaDeg, northM, fuelKg;
        public readonly bool gear;
        public AirStart(double altM, double speedMs, double gammaDeg, double northM, bool gear, double fuelKg)
        {
            this.altM = altM; this.speedMs = speedMs; this.gammaDeg = gammaDeg; this.northM = northM; this.gear = gear; this.fuelKg = fuelKg;
        }
    }

    /// <summary>
    /// Six-degree-of-freedom rigid-body flight model over the <see cref="Terrain"/>. Unity's own
    /// physics is not used: it is single precision, and its step follows other settings.
    ///
    /// Runs at a fixed Step (240 Hz) whatever the frame rate, so the landing-gear springs stay
    /// stable and a run is repeatable: the same inputs give the same flight, which is what lets
    /// the unit tests check handling, and compare this port with the original app's flights.
    /// </summary>
    public sealed class FlightSim
    {
        public const double StepS = 1.0 / 240.0;
        public const double RunwayLengthM = 3000.0, RunwayWidthM = 45.0;
        private const double G = Atmosphere.G0;
        /// <summary>How hot the air at the compressor may get at full power, over a standard day's 288 K.</summary>
        private const double ThetaBreak = 1.07;
        /// <summary>Seconds for the flaps to go fully out, speed brake fully open. Gear: the spec's gearTravelS.</summary>
        public const double FlapTravelS = 3.0, SpeedBrakeTravelS = 1.5;
        /// <summary>How hard the rudder takes out the crab near the ground, against 1 for sideslip in flight.</summary>
        private const double CrabGain = 2.5;
        /// <summary>Flaps blow back as calibrated airspeed rises through this range (m/s; 230-300 kt).</summary>
        private const double FlapLimitStart = 118.0, FlapLimitEnd = 155.0;

        // The fly-by-wire gains were tuned on the fighter. Other aircraft scale them by how hard
        // their controls can turn them (inertia over control power), relative to it, so a
        // 160-tonne bomber's loop behaves like the fighter's, only slower.
        private static double PitchNorm(AircraftSpec s) => s.iyy / (s.wingAreaM2 * s.chordM * Abs(s.cmDe)) / 1115.0;
        private static double RollNorm(AircraftSpec s) => s.ixx / (s.wingAreaM2 * s.spanM * Abs(s.clDa)) / 707.0;
        private static double YawNorm(AircraftSpec s) => s.izz / (s.wingAreaM2 * s.spanM * Max(Abs(s.cnDr), 0.01)) / 4006.0;

        /// <summary>
        /// Where the wings of a swing-wing aircraft go by themselves: forward slow or with flaps
        /// or gear out, back as Mach rises. Folding wingtips go down in two stages instead: 25
        /// degrees on the way to Mach 1, all the way past about Mach 1.4.
        /// </summary>
        public static double SweepSchedule(AircraftSpec spec, double mach, bool flapsOrGear)
        {
            var w = spec.sweep;
            if (w == null || flapsOrGear) return 0.0;
            if (!w.foldingTips) return M.Smooth(0.55, 0.92, mach);
            double half = 25.0 / w.aftDeg;
            return half * M.Smooth(0.60, 0.95, mach) + (1 - half) * M.Smooth(1.30, 1.50, mach);
        }

        /// <summary>
        /// Thrust of all engines together, given where the engine is spooled to (dry 0..1 of the
        /// dry range, wet 0..1 of the afterburner; for a rocket, wet is its thrust setting, 0 for
        /// off), the air and the Mach number.
        /// </summary>
        public static double Thrust(AircraftSpec spec, double dry, double wet, in Atmosphere.State atm, double mach)
        {
            if (spec.engineKind == EngineKind.Rocket)
            {
                // Exhaust pushes against the outside air: full thrust only in a vacuum.
                double p = atm.pressure / Atmosphere.SeaLevelPressure;
                return (spec.thrustWetN - (spec.thrustWetN - spec.thrustDryN) * p) * wet;
            }
            double lapse = Pow(atm.density / Atmosphere.SeaLevelDensity, 0.7);
            double ram = RamFactor(spec, mach) * HotFactor(spec, mach, atm);
            double thrustDry = spec.thrustIdleN + (spec.thrustDryN - spec.thrustIdleN) * dry;
            double thrustWet = (spec.thrustWetN - spec.thrustDryN) * wet;
            return (thrustDry + thrustWet) * lapse * ram;
        }

        /// <summary>
        /// What is left of the thrust once the air arriving at the compressor is too hot. A fighter's
        /// engine holds full power only up to a certain temperature there; past it, the fuel has to
        /// be cut back to save the turbine (Mattingly's "theta break"). Low down that comes near
        /// Mach 0.6, in the cold at 45,000 ft not until Mach 1.5, which is why such aircraft are so
        /// much slower at sea level.
        /// </summary>
        public static double HotFactor(AircraftSpec spec, double mach, in Atmosphere.State atm)
        {
            if (spec.hotLoss <= 0.0) return 1.0;
            double theta = atm.temperature / Atmosphere.SeaLevelTemperature * (1 + 0.2 * mach * mach);
            return M.Clamp(1 - spec.hotLoss * Max(0.0, theta - ThetaBreak) / theta, 0.1, 1.0);
        }

        public static double RamFactor(AircraftSpec spec, double mach)
        {
            var curve = spec.ramCurve;
            if (curve == null) return Max(0.0, 1 + spec.ramA * mach + spec.ramB * mach * mach);
            double x = Max(mach, 0.0) / 0.5;
            int i = (int)Min(x, 1e6);
            if (i >= curve.Length - 1) return curve[curve.Length - 1];
            return curve[i] + (curve[i + 1] - curve[i]) * (x - i);
        }

        /// <summary>
        /// The throttle setting that holds a speed on a gammaDeg path: what the menu's air starts
        /// set, so the aircraft neither speeds up nor slows down at first.
        /// </summary>
        public static double TrimThrottle(AircraftSpec spec, double altM, double speedMs, double massKg, double flaps, double gear, double gammaDeg = 0.0)
        {
            if (spec.engineKind == EngineKind.Rocket) return 0.0;
            var atm = Atmosphere.At(altM);
            double mach = speedMs / atm.speedOfSound;
            var s = spec.Swept(SweepSchedule(spec, mach, flaps > 0.0 || gear > 0.0));
            double q = 0.5 * atm.density * speedMs * speedMs;
            double gamma = M.Rad(gammaDeg);
            double g = Atmosphere.Gravity(altM, speedMs * Cos(gamma));
            double cl = massKg * g * Cos(gamma) / (q * s.wingAreaM2);
            double cd = s.cd0 + Aero.WaveDrag(s, mach) + s.inducedK * (1 + 0.5 * Max(0.0, mach - 0.9)) * cl * cl +
                s.gearDragCd * gear + s.flapCd * flaps;
            double needed = cd * q * s.wingAreaM2 + massKg * g * Sin(gamma);
            double f = Pow(atm.density / Atmosphere.SeaLevelDensity, 0.7) * RamFactor(s, mach) * HotFactor(s, mach, atm);
            double perUnit = needed / Max(f, 1e-6);
            double dry = (perUnit - s.thrustIdleN) / (s.thrustDryN - s.thrustIdleN);
            if (dry <= 1.0 || !s.HasAfterburner) return M.Clamp(dry, 0.0, 1.0) * PilotInput.AfterburnerStart;
            double wet = M.Clamp((perUnit - s.thrustDryN) / (s.thrustWetN - s.thrustDryN), 0.0, 1.0);
            return PilotInput.AfterburnerStart + (1 - PilotInput.AfterburnerStart) * wet;
        }

        /// <summary>Where the flap lever is at a start point (always up on an aircraft without flaps).</summary>
        public static double StartFlaps(AircraftSpec spec, StartPoint start) =>
            !spec.HasFlaps ? 0.0 : start == StartPoint.Runway ? 0.5 : start == StartPoint.Approach ? 1.0 : 0.0;

        /// <summary>The throttle a start point begins with.</summary>
        public static double StartThrottle(AircraftSpec spec, StartPoint start)
        {
            if (start == StartPoint.Runway || start == StartPoint.Drop) return 0.0;
            var c = StartConditions(spec, start);
            double load = start == StartPoint.Mated ? AirLaunch.MassKg : 0.0;
            return TrimThrottle(spec, c.altM, c.speedMs, spec.emptyMassKg + c.fuelKg + load, StartFlaps(spec, start), c.gear ? 1.0 : 0.0, c.gammaDeg);
        }

        public static AirStart StartConditions(AircraftSpec spec, StartPoint start)
        {
            bool rocket = spec.engineKind == EngineKind.Rocket;
            switch (start)
            {
                case StartPoint.Drop:
                    return new AirStart(13716.0, 0.8 * Atmosphere.At(13716.0).speedOfSound, 0.0, -20000.0, false, spec.fuelCapacityKg);
                // Heading for the airfield, a minute and a half short of it, so a drop on the way
                // leaves it in gliding range. The bomber has half its fuel, or it couldn't hold the height.
                case StartPoint.Mated:
                    return new AirStart(13716.0, 0.8 * Atmosphere.At(13716.0).speedOfSound, 0.0, -30000.0, false, spec.fuelCapacityKg * (rocket ? 1.0 : 0.5));
                case StartPoint.HighFast:
                    return new AirStart(spec.cruiseAltM, spec.cruiseMach * Atmosphere.At(spec.cruiseAltM).speedOfSound, 0.0, 0.0, false, rocket ? 0.0 : spec.fuelCapacityKg);
                case StartPoint.Approach:
                    // A straight path down to an aim point: the threshold for a jet's 3 degrees;
                    // well short of it for a steep glider, which floats a long way after its flare.
                    double glide = spec.approachGlideDeg;
                    double aim = glide > 6.0 ? -1800.0 : 0.0;
                    const double distance = 9000.0;
                    return new AirStart(distance * Tan(M.Rad(glide)), spec.approachSpeedMs * 1.13, -glide, aim - distance, true, spec.fuelCapacityKg * spec.approachFuelFraction);
                default:
                    return new AirStart(3048.0, spec.maxMach < 1.0 ? 180.0 : 220.0, 0.0, 0.0, false, spec.fuelCapacityKg);
            }
        }

        public readonly AircraftSpec spec;
        public Vec3 Position { get; private set; }
        public Vec3 Velocity { get; private set; }
        public Quat Attitude { get; private set; } = Quat.Identity;
        public Vec3 Omega { get; private set; }
        public double FuelKg { get; private set; }
        /// <summary>The gear handle; GearPosition follows it over the spec's gearTravelS.</summary>
        public bool GearDown { get; private set; } = true;
        public double GearPosition { get; private set; } = 1.0;
        public double FlapPosition { get; private set; }
        public double SpeedBrakePosition { get; private set; }
        public double WingSweep { get; private set; }
        /// <summary>The spec with the wings where they are now; the same object for fixed wings.</summary>
        private AircraftSpec aeroSpec;
        private bool rcsActive;
        private readonly double[] strut;
        public bool Crashed { get; private set; }
        public string CrashReason { get; private set; } = "";
        public double Time { get; private set; }

        /// <summary>Spooled engine output, 0..1 of the dry range plus 0..1 of the afterburner range.</summary>
        private double engineDry, engineWet;

        // Flight control system state
        private double pitchIntegrator;
        private bool wasAirborne;
        private Surfaces lastSurfaces;

        private AeroResult lastAero;
        private Vec3 lastSpecificForceBody = new Vec3(0.0, 0.0, -G);
        private double lastThrust, lastFlow;
        private bool wheelsLoaded;
        /// <summary>The wind and turbulence round the aircraft; set its weather before Reset.</summary>
        public readonly Air air = new Air();
        public PilotInput Input { get; private set; }
        private PilotInput pendingInput;

        /// <summary>Flying the bomber: the rocket plane is still on its wing.</summary>
        private bool carrying;
        /// <summary>Flying the rocket plane: the bomber it is on, or has left.</summary>
        private Carrier carrier;
        private bool hanging;
        private double dropTime;
        private double accumulator;

        /// <summary>Nothing on the airframe is further than this from the centre of gravity.</summary>
        private readonly double reach;
        /// <summary>From the front wheels back to the rearmost, and how far the lowest are below the centre of gravity, metres.</summary>
        private readonly double wheelbase, wheelsBelow;

        public FlightSim(AircraftSpec spec)
        {
            this.spec = spec;
            aeroSpec = spec;
            FuelKg = spec.fuelCapacityKg;
            strut = new double[spec.gear.Length];
            double front = double.MinValue, back = double.MaxValue, low = double.MinValue, far = 0;
            foreach (var g in spec.gear)
            {
                front = Max(front, g.position.x); back = Min(back, g.position.x); low = Max(low, g.position.z); far = Max(far, g.position.Length());
            }
            foreach (var p in spec.structurePoints) far = Max(far, p.Length());
            reach = far + 2.0; wheelbase = front - back; wheelsBelow = low;
            Reset(spec.starts[0]);
        }

        public double MassKg => spec.emptyMassKg + FuelKg + (carrying ? AirLaunch.MassKg : 0.0);
        public double AltitudeM => 0.0 - Position.z;
        public bool OnGround => wheelsLoaded;
        /// <summary>Ground height under a world point (NED).</summary>
        private static double GroundZ(Vec3 p) => 0.0 - Terrain.Height(p.y, p.x);
        private bool GearLocked => GearPosition > 0.98;

        public void SetInput(PilotInput i) => pendingInput = i;

        public void ToggleGear()
        {
            if (hanging) return;   // the gear is folded against the bomber's pylon
            // A real gear handle won't raise the gear with weight on the wheels.
            if (GearDown && wheelsLoaded) return;
            GearDown = !GearDown;
        }

        public void Reset(StartPoint start)
        {
            air.Reset();
            Crashed = false;
            CrashReason = "";
            Time = 0.0;
            Omega = Vec3.Zero;
            pitchIntegrator = 0.0;
            FuelKg = spec.fuelCapacityKg;
            lastSurfaces = default;
            double flaps = StartFlaps(spec, start);
            FlapPosition = flaps;
            SpeedBrakePosition = 0.0;
            WingSweep = 0.0;
            aeroSpec = spec;
            Array.Clear(strut, 0, strut.Length);
            carrying = start == StartPoint.Mated && spec.engineKind != EngineKind.Rocket;
            carrier = null;
            hanging = false;
            if (start == StartPoint.Runway)
            {
                // Wheels just touching; the struts settle in the first second.
                Position = new Vec3(150.0, 0.0, 0.0 - wheelsBelow + 0.12);
                Velocity = Vec3.Zero;
                Attitude = Quat.Identity;
                GearDown = true;
                engineDry = 0.0; engineWet = 0.0;
                wasAirborne = false;
                pendingInput = new PilotInput { brakes = true, flaps = flaps };
            }
            else
            {
                var c = StartConditions(spec, start);
                FuelKg = c.fuelKg;
                StartInAir(c, StartThrottle(spec, start), flaps);
            }
            if (start == StartPoint.Mated && !carrying)
            {
                // The bomber is trimmed for the pair of them, and the rocket plane takes its attitude.
                var b = new FlightSim(AirLaunch.Bomber);
                b.air.Follow(air);
                b.Reset(StartPoint.Mated);
                carrier = new Carrier(b.Position, b.Velocity, b.Attitude);
                hanging = true;
                Hang();
            }
            GearPosition = GearDown ? 1.0 : 0.0;
            if (spec.sweep != null)
            {
                WingSweep = SweepSchedule(spec, Velocity.Length() / Atmosphere.At(AltitudeM).speedOfSound, FlapPosition > 0.0 || GearDown);
                aeroSpec = spec.Swept(WingSweep);
            }
            Input = pendingInput;
            wheelsLoaded = false;
        }

        private void StartInAir(AirStart c, double throttle, double flaps)
        {
            Position = new Vec3(c.northM, 0.0, 0.0 - c.altM);
            double gamma = M.Rad(c.gammaDeg);
            Velocity = new Vec3(c.speedMs * Cos(gamma), 0.0, -c.speedMs * Sin(gamma));
            // Nose up by the angle of attack that carries the weight at this speed, so the
            // flight starts steady (as far as the wing can: some starts are beyond it).
            var atm = Atmosphere.At(c.altM);
            double mach = c.speedMs / atm.speedOfSound;
            double q = 0.5 * atm.density * c.speedMs * c.speedMs;
            var s = spec.Swept(SweepSchedule(spec, mach, flaps > 0.0 || c.gear));
            double cl = MassKg * Atmosphere.Gravity(c.altM, Velocity.x) * Cos(gamma) / (q * s.wingAreaM2);
            double alpha = M.Clamp((cl - s.cl0 - s.flapCl * flaps) / (s.clAlpha * Aero.LiftSlopeFactor(s, mach)), -0.05, M.Rad(15.0));
            Attitude = Quat.FromEuler(0.0, gamma + alpha, 0.0);
            var wind = air.Wind(Position, HeightAboveGround());
            if (wind != Vec3.Zero)
            {
                // Pointed far enough into the wind to go due north over the ground, on the same path down.
                double crab = Asin(M.Clamp(-wind.y / c.speedMs, -0.7, 0.7));
                double over = Velocity.x * Cos(crab) + wind.x;
                double down = over * Tan(-gamma);
                Velocity = new Vec3(over, 0.0, down);
                Attitude = Quat.FromEuler(0.0, Asin(M.Clamp(-(down - wind.z) / c.speedMs, -0.9, 0.9)) + alpha, crab);
            }
            GearDown = c.gear;
            if (spec.engineKind == EngineKind.Rocket)
            {
                engineDry = 0.0;
                engineWet = 0.0;
            }
            else
            {
                engineDry = Min(1.0, throttle / PilotInput.AfterburnerStart);
                engineWet = M.Clamp((throttle - PilotInput.AfterburnerStart) / (1 - PilotInput.AfterburnerStart), 0.0, 1.0);
            }
            wasAirborne = true;
            pendingInput = new PilotInput { throttle = throttle, flaps = flaps };
        }

        /// <summary>Whether the rocket plane can be let go: it is there, and it isn't being taxied about.</summary>
        public bool CanDrop => !Crashed && (hanging || (carrying && !wheelsLoaded));

        /// <summary>Flying the rocket plane: lets go of the bomber.</summary>
        public void Drop()
        {
            if (!hanging) return;
            hanging = false;
            dropTime = Time;
            // The controls were free to move under the wing; start flying from neutral.
            lastSurfaces = default;
            pitchIntegrator = 0.0;
            wasAirborne = true;
        }

        /// <summary>
        /// Flying the bomber: lets the rocket plane go, and returns the flight in its cockpit.
        /// This bomber's own flight ends here; a Carrier takes it home. Null if there is nothing to drop.
        /// </summary>
        public FlightSim DropRocket()
        {
            if (!carrying || !CanDrop) return null;
            var r = new FlightSim(AirLaunch.Rocket);
            r.air.Follow(air);
            r.Reset(StartPoint.Drop);
            r.carrier = new Carrier(Position, Velocity, Attitude);
            r.Time = Time;
            r.dropTime = Time;
            r.Hang();
            r.Velocity += Attitude.Rotate(Omega.Cross(AirLaunch.HangAt));
            r.Omega = Omega;
            r.Input = r.pendingInput;
            return r;
        }

        /// <summary>Puts the rocket plane on the bomber's pylon.</summary>
        private void Hang()
        {
            if (carrier == null) return;
            Attitude = carrier.Attitude;
            Position = carrier.Position + carrier.Attitude.Rotate(AirLaunch.HangAt);
            Velocity = carrier.Velocity;
            Omega = Vec3.Zero;
        }

        /// <summary>One step on the pylon: carried along, engine off, the controls free to try.</summary>
        private void StepHanging(double dt)
        {
            if (carrier == null) return;
            carrier.Step(dt, null);
            Hang();
            var atm = Atmosphere.At(AltitudeM);
            double height = HeightAboveGround();
            var past = Attitude.InverseRotate(Velocity - air.Wind(Position, height));
            air.Step(dt, Position, height, past.Length(), spec.spanM);
            Actuators(dt, past.Length() / atm.speedOfSound, atm);
            var s = new Surfaces(-Input.pitch * spec.elevatorMax, Input.roll * spec.aileronMax, Input.yaw * spec.rudderMax);
            lastAero = Aero.Compute(aeroSpec, past, Omega, atm, s, GearPosition, SpeedBrakePosition, FlapPosition);
            lastSurfaces = s;
            engineWet = 0.0;
            lastThrust = 0.0;
            lastFlow = 0.0;
            lastSpecificForceBody = Attitude.InverseRotate(new Vec3(0.0, 0.0, -G));
        }

        /// <summary>Puts the aircraft somewhere in flight, gear up, engines at a throttle, fuelShare of its fuel left.</summary>
        public void Place(Vec3 position, Vec3 velocity, Quat attitude, double throttle, double fuelShare = 1.0)
        {
            Reset(StartPoint.AirLow);
            FuelKg = spec.fuelCapacityKg * fuelShare;
            Position = position;
            Velocity = velocity;
            Attitude = attitude;
            pendingInput = new PilotInput { throttle = throttle };
            Input = pendingInput;
        }

        /// <summary>Advances the simulation by some seconds of real time in fixed steps.</summary>
        public void Advance(double seconds)
        {
            accumulator += M.Clamp(seconds, 0.0, 0.1);
            while (accumulator >= StepS)
            {
                Step();
                accumulator -= StepS;
            }
        }

        /// <summary>How far real time is past the last step, seconds: the renderer carries the picture on by this much.</summary>
        public double Leftover => accumulator;

        /// <summary>One fixed step. Public for tests.</summary>
        public void Step(double dt = StepS)
        {
            if (Crashed) return;
            Input = pendingInput;
            Time += dt;
            if (hanging) { StepHanging(dt); return; }
            carrier?.Step(dt, Time - dropTime);

            var atm = Atmosphere.At(AltitudeM);
            double height = HeightAboveGround();
            var wind = air.Wind(Position, height);
            var steadyBody = Attitude.InverseRotate(Velocity - wind);
            air.Step(dt, Position, height, steadyBody.Length(), spec.spanM);
            var airVelBody = steadyBody - air.Gust;
            Actuators(dt, airVelBody.Length() / atm.speedOfSound, atm);
            var surfaces = FlightControls(airVelBody, atm, height);
            lastSurfaces = surfaces;
            var aero = Aero.Compute(aeroSpec, airVelBody, Omega - air.GustTurn, atm, surfaces, GearPosition, SpeedBrakePosition, FlapPosition, Aero.GroundEffect(aeroSpec, height));
            lastAero = aero;

            double thrust = Engine(dt, atm, aero.mach);
            lastThrust = thrust;

            var forceBody = aero.force + new Vec3(thrust, 0.0, 0.0);
            if (carrying) forceBody += airVelBody * (-0.5 * atm.density * airVelBody.Length() * AirLaunch.DragAreaM2);
            var momentBody = aero.moment + ReactionControl(aero.qbar);

            GroundContact(out var gearForceWorld, out var gearMomentBody);
            forceBody += Attitude.InverseRotate(gearForceWorld);
            momentBody += gearMomentBody;

            double m = MassKg;
            lastSpecificForceBody = forceBody / m;

            // Translation, in the world frame, with gravity.
            double gravity = Atmosphere.Gravity(AltitudeM, M.Hypot(Velocity.x, Velocity.y));
            var accel = Attitude.Rotate(forceBody) / m + new Vec3(0.0, 0.0, gravity);
            Velocity += accel * dt;
            Position += Velocity * dt;

            // Rotation: Euler's equations with a diagonal inertia tensor.
            var inertia = new Vec3(aeroSpec.ixx, spec.iyy, spec.izz);
            var iw = new Vec3(inertia.x * Omega.x, inertia.y * Omega.y, inertia.z * Omega.z);
            var torque = momentBody - Omega.Cross(iw);
            Omega += new Vec3(torque.x / inertia.x, torque.y / inertia.y, torque.z / inertia.z) * dt;
            // Nothing real spins faster than this; the cap keeps a numerical blow-up from
            // turning into NaN if a test or a crash produces absurd forces.
            double spin = Omega.Length();
            if (spin > 10.0) Omega = Omega * (10.0 / spin);
            Attitude = Attitude.Integrate(Omega, dt);

            if (!Position.IsFinite() || !Velocity.IsFinite() || !Omega.IsFinite()) Crash("Simulation fault");
        }

        /// <summary>Above every hill the height of the ground makes no difference to anything, so it isn't worked out.</summary>
        private double HeightAboveGround() =>
            AltitudeM > Terrain.MaxHeightM + 1500 ? AltitudeM : AltitudeM - Terrain.Height(Position.y, Position.x);

        /// <summary>Gear, flaps and speed brake move at their own pace towards where the pilot put them.</summary>
        private void Actuators(double dt, double mach, in Atmosphere.State atm)
        {
            GearPosition = M.Approach(GearPosition, GearDown ? 1.0 : 0.0, dt / spec.gearTravelS);
            // Flaps blow back at high speed, as real flap systems do, instead of breaking.
            double cas = Atmosphere.CalibratedAirspeed(mach, atm.pressure);
            double flapTarget = M.Clamp(Input.flaps, 0.0, 1.0) * (1 - M.Smooth(FlapLimitStart, FlapLimitEnd, cas));
            FlapPosition = M.Approach(FlapPosition, flapTarget, dt / FlapTravelS);
            SpeedBrakePosition = M.Approach(SpeedBrakePosition, Input.speedBrake ? 1.0 : 0.0, dt / SpeedBrakeTravelS);
            var sw = spec.sweep;
            if (sw == null) return;
            double target = SweepSchedule(spec, mach, FlapPosition > 0.0 || Input.flaps > 0.0 || GearPosition > 0.0);
            double moved = M.Approach(WingSweep, target, dt / sw.travelS);
            if (Abs(moved - WingSweep) <= 1e-9) return;
            WingSweep = moved;
            // Rebuilding the blended numbers is cheap, but not needed every step.
            if (moved == target || Abs(aeroSpec.clAlpha - M.Mix(spec.clAlpha, sw.clAlpha, moved)) > 0.005) aeroSpec = spec.Swept(moved);
        }

        /// <summary>
        /// Small thrusters at the nose and wingtips: where the air is too thin for the control
        /// surfaces, they turn the aircraft at the rates the stick asks for (gentle ones; there is
        /// no g limit in a vacuum). They fade out as the air thickens.
        /// </summary>
        private Vec3 ReactionControl(double qbar)
        {
            double fade = spec.reactionControl == null || wheelsLoaded ? 0.0 : 1 - M.Smooth(1500.0, 6000.0, qbar);
            rcsActive = fade > 0.05;
            if (spec.reactionControl == null || fade <= 0.0) return Vec3.Zero;
            var torque = spec.reactionControl.Value;
            var err = new Vec3(Input.roll * 0.6, Input.pitch * 0.15, Input.yaw * 0.1) - Omega;
            double Axis(double e, double inertia, double max) => M.Clamp(e * inertia * 3.0, -max, max) * fade;
            return new Vec3(Axis(err.x, spec.ixx, torque.x), Axis(err.y, spec.iyy, torque.y), Axis(err.z, spec.izz, torque.z));
        }

        /// <summary>
        /// Fly-by-wire: the stick asks for a pitch rate and a roll rate, not a surface angle. With
        /// the stick centred the aircraft holds its attitude, which is what makes tilt control
        /// flyable. Pitch rate is limited so the load factor stays under the spec's; gains fall with
        /// dynamic pressure so the response feels the same at 150 kt and at Mach 2.
        /// </summary>
        private Surfaces FlightControls(Vec3 airVelBody, in Atmosphere.State atm, double height)
        {
            var spec = aeroSpec;
            double v = airVelBody.Length();
            double qbar = 0.5 * atm.density * v * v;
            double baseScale = M.Clamp(10000.0 / Max(qbar, 1.0), 0.05, 3.0);
            double gainScale = baseScale * PitchNorm(spec);
            bool airborne = !wheelsLoaded;

            // Pitch
            // In a pull, load factor is about 1 + pitch rate x speed / g, so the rate allows for the 1 g already there.
            double gLimitedRate = (spec.maxLoadFactor - 1.0) * G / Max(v, 1.0);
            double maxQ = Min(spec.maxPitchRate, gLimitedRate);
            // Angle-of-attack limit: past 85% of the stall angle the stick can't pull any
            // harder, and the nose comes down by itself if it is already beyond.
            double alpha = Atan2(airVelBody.z, Max(airVelBody.x, 1.0));
            double mach = v / atm.speedOfSound;
            double alphaRoom = 0.85 * Aero.StallAngle(spec, mach) - alpha;
            double qCmd = Min(Input.pitch * maxQ, 2.0 * alphaRoom);
            double kp = 0.45 * gainScale;
            double ki = 0.7 * gainScale;
            double qErr = Omega.y - qCmd;
            double elevator;
            if (airborne && qbar > 500.0)
            {
                // Feed-forward of most of the elevator that trims the current angle of attack, so
                // the integrator need not wind it up by itself (slow at high dynamic pressure,
                // where the commanded rates are small).
                double trim = TrimElevator(spec, M.Clamp(alpha, -0.5, 0.5), mach);
                // Bumpless transfer at lift-off: start the integrator where the elevator already
                // is, so the nose doesn't jump.
                if (!wasAirborne) pitchIntegrator = lastSurfaces.elevator - kp * qErr - trim;
                pitchIntegrator = M.Clamp(pitchIntegrator + ki * qErr * StepS, -spec.elevatorMax, spec.elevatorMax);
                elevator = M.Clamp(kp * qErr + pitchIntegrator + trim, -spec.elevatorMax, spec.elevatorMax);
                wasAirborne = true;
            }
            else
            {
                // On the ground (or nearly stopped) the stick moves the elevator directly.
                elevator = M.Clamp(-Input.pitch * spec.elevatorMax + 0.3 * Omega.y, -spec.elevatorMax, spec.elevatorMax);
                pitchIntegrator = 0.0;
                wasAirborne = false;
            }

            // Roll
            double pCmd = Input.roll * spec.maxRollRate * Min(1.0, Sqrt(Max(qbar, 0.0) / 4000.0));
            double kpRoll = 0.6 * baseScale * RollNorm(spec);
            double aileron = M.Clamp(kpRoll * (pCmd - Omega.x), -spec.aileronMax, spec.aileronMax);

            // Yaw: pedals plus automatic turn coordination (rudder against sideslip).
            double beta = v > 1.0 ? Asin(M.Clamp(airVelBody.y / v, -1.0, 1.0)) : 0.0;
            double yawScale = baseScale * YawNorm(spec);
            // In the last few metres of a landing, and on the wheels, it lines the nose up with the way
            // over the ground instead: after an approach pointing into a crosswind the tyres would be
            // dragged sideways, and there are no pedals on a phone to straighten it with.
            double align = wheelsLoaded ? 1.0 : !GearLocked ? 0.0 : 1 - M.Smooth(2.0, 10.0, height - wheelsBelow);
            double slip = beta;
            if (align != 0.0)
            {
                var over = Attitude.InverseRotate(Velocity);
                double drift = over.Length() > 5 ? Asin(M.Clamp(over.y / over.Length(), -1.0, 1.0)) : 0.0;
                slip = beta + (drift * CrabGain - beta) * align;
            }
            // On the wheels the stick works the rudder too, for when the nose wheel is off the ground.
            // Not all of it: full rudder at 120 kt tips the fighter over its outer wheel.
            double pedals = M.Clamp(Input.yaw + (wheelsLoaded ? 0.3 * Input.roll * M.Smooth(8.0, 40.0, M.Hypot(Velocity.x, Velocity.y)) : 0.0), -1.0, 1.0);
            // A crosswind on the fins turns the nose into it. On the wheels the rudder holds against that.
            double hold = wheelsLoaded ? M.Clamp(-spec.cnBeta / spec.cnDr * beta, -0.7 * spec.rudderMax, 0.7 * spec.rudderMax) : 0.0;
            double rudder = M.Clamp(pedals * spec.rudderMax + hold + 1.0 * slip * Min(1.0, baseScale) * YawNorm(spec) - 0.1 * Omega.z * yawScale, -spec.rudderMax, spec.rudderMax);

            return new Surfaces(elevator, aileron, rudder);
        }

        /// <summary>80% of the elevator that balances the pitching moment at an angle of attack.</summary>
        private double TrimElevator(AircraftSpec spec, double alpha, double mach)
        {
            double moment = spec.cm0 + spec.flapCm * FlapPosition + Aero.CmAlpha(spec, mach) * Sin(alpha);
            return M.Clamp(-0.8 * moment / (spec.cmDe * Aero.ControlEffectiveness(spec, mach)), -spec.elevatorMax, spec.elevatorMax);
        }

        private double Engine(double dt, in Atmosphere.State atm, double mach)
        {
            double t = M.Clamp(Input.throttle, 0.0, 1.0);
            if (spec.engineKind == EngineKind.Rocket)
            {
                // Off below 5%; lit, the throttle runs from the lowest stable setting to full.
                bool clear = carrier == null || Time - dropTime > AirLaunch.IgnitionDelayS;
                double cmd = t < 0.05 || FuelKg <= 0.0 || !clear ? 0.0 : spec.rocketMinThrottle + (1 - spec.rocketMinThrottle) * ((t - 0.05) / 0.95);
                engineWet += (cmd - engineWet) * Min(1.0, dt / spec.spoolSeconds);
                if (cmd == 0.0 && engineWet < 0.02) engineWet = 0.0;
                double thrust = Thrust(spec, 0.0, engineWet, atm, mach);
                FuelKg = Max(0.0, FuelKg - thrust * spec.tsfcWet * dt);
                lastFlow = thrust * spec.tsfcWet;
                return thrust;
            }
            double dryCmd = Min(1.0, t / PilotInput.AfterburnerStart);
            double wetCmd = spec.thrustWetN > spec.thrustDryN ? M.Clamp((t - PilotInput.AfterburnerStart) / (1 - PilotInput.AfterburnerStart), 0.0, 1.0) : 0.0;
            engineDry += (dryCmd - engineDry) * Min(1.0, dt / spec.spoolSeconds);
            engineWet += (wetCmd - engineWet) * Min(1.0, dt / 0.5);
            if (FuelKg <= 0.0)
            {
                engineDry = 0.0; engineWet = 0.0;
                lastFlow = 0.0;
                return 0.0;
            }
            double f = Pow(atm.density / Atmosphere.SeaLevelDensity, 0.7) * RamFactor(spec, mach) * HotFactor(spec, mach, atm);
            double dry = (spec.thrustIdleN + (spec.thrustDryN - spec.thrustIdleN) * engineDry) * f;
            double wet = (spec.thrustWetN - spec.thrustDryN) * engineWet * f;
            // The afterburner's own share of the fuel is what is left of the full figure for the
            // whole engine: about half as much thrust again for about four times the flow.
            double sfcDry = spec.tsfcDry * SfcFactor(mach, atm, 0.33);
            double sfcWet = spec.tsfcWet * SfcFactor(mach, atm, 0.15);
            double flow = dry * sfcDry + (spec.thrustWetN * sfcWet - spec.thrustDryN * sfcDry) * engineWet * f;
            lastFlow = flow;
            FuelKg = Max(0.0, FuelKg - flow * dt);
            return dry + wet;
        }

        /// <summary>Fuel per newton rises with Mach number and falls in cold air (Mattingly's engine model).</summary>
        private static double SfcFactor(double mach, in Atmosphere.State atm, double perMach) =>
            (1 + perMach * mach) * Sqrt(atm.temperature / Atmosphere.SeaLevelTemperature);

        /// <summary>Landing gear and airframe contact with the ground: world force and body moment.</summary>
        private void GroundContact(out Vec3 force, out Vec3 moment)
        {
            force = Vec3.Zero;
            moment = Vec3.Zero;
            bool loaded = false;
            double speed = new Vec3(Velocity.x, Velocity.y, 0.0).Length();
            Array.Clear(strut, 0, strut.Length);
            if (AltitudeM > Terrain.MaxHeightM + reach)
            {
                wheelsLoaded = false;
                return;
            }

            if (GearLocked)
            {
                for (int i = 0; i < spec.gear.Length; i++)
                {
                    var leg = spec.gear[i];
                    var p = Position + Attitude.Rotate(leg.position);
                    double depth = p.z - GroundZ(p);
                    if (depth <= 0) continue;
                    strut[i] = Min(depth, leg.strokeM);
                    if (depth > leg.strokeM * 1.6)
                    {
                        Crash("Landing gear collapsed");
                        force = moment = Vec3.Zero;
                        return;
                    }
                    var pointVel = Velocity + Attitude.Rotate(Omega.Cross(leg.position));
                    double normal = Max(0.0, leg.springNPerM * depth + leg.damperNsPerM * pointVel.z);
                    if (normal <= 0) continue;
                    loaded = true;

                    // Rolling direction: the aircraft's nose, turned by nose-wheel steering.
                    var heading = Attitude.Rotate(Vec3.X);
                    if (leg.steerable)
                    {
                        // At speed only as much as gives a sideways pull of a tenth of a g.
                        double steer = M.Clamp(Input.roll * 0.5 + Input.yaw * 0.5, -1.0, 1.0) *
                            Max(0.6 * (1 - M.Smooth(8.0, 40.0, speed)), Min(0.6, 0.1 * G * wheelbase / (speed * speed + 1)));
                        heading = Attitude.Rotate(new Vec3(Cos(steer), Sin(steer), 0.0));
                    }
                    var fwd = new Vec3(heading.x, heading.y, 0.0).Normalized();
                    var side = new Vec3(-fwd.y, fwd.x, 0.0);
                    double vf = pointVel.Dot(fwd), vs = pointVel.Dot(side);
                    double mu = leg.skid ? 0.35 : Input.brakes && leg.braked ? 0.55 - 0.2 * air.Weather.rain /* a wet runway */ : 0.02;
                    var f = fwd * (-mu * normal * Tanh(vf / 0.5)) + side * (-0.8 * normal * Tanh(vs / 0.2)) + new Vec3(0.0, 0.0, -normal);
                    force += f;
                    moment += leg.position.Cross(Attitude.InverseRotate(f));
                }
            }

            foreach (var point in spec.structurePoints)
            {
                var p = Position + Attitude.Rotate(point);
                double depth = p.z - GroundZ(p);
                if (depth <= 0) continue;
                var pointVel = Velocity + Attitude.Rotate(Omega.Cross(point));
                if (pointVel.z > 4.0 || depth > 0.4 || (speed > 30 && !GearLocked && pointVel.z > 2.5))
                {
                    Crash(GearLocked ? "Hit the ground" : GearPosition > 0.02 ? "Hit the ground, gear not locked down" : "Hit the ground, gear up");
                    force = moment = Vec3.Zero;
                    return;
                }
                // A gentle scrape (tail strike, belly slide) is survivable: stiff spring and friction.
                double normal = Max(0.0, 2.0e6 * depth + 2.0e5 * pointVel.z);
                var horiz = new Vec3(pointVel.x, pointVel.y, 0.0);
                var f = new Vec3(0.0, 0.0, -normal) + horiz.Normalized() * (-0.5 * normal * Tanh(horiz.Length() / 0.5));
                force += f;
                moment += point.Cross(Attitude.InverseRotate(f));
                loaded = true;
            }
            wheelsLoaded = loaded;
        }

        /// <summary>Ends the flight from outside it: shot down, or run into.</summary>
        public void Wreck(string reason) { if (!Crashed) Crash(reason); }

        private void Crash(string reason)
        {
            Crashed = true;
            CrashReason = reason;
            Velocity = Vec3.Zero;
            Omega = Vec3.Zero;
        }

        public Telemetry Telemetry()
        {
            var atm = Atmosphere.At(AltitudeM);
            double height = HeightAboveGround();
            var wind = air.Wind(Position, height);
            // What the instruments show: past the wind, and as much of the gusts as they can follow.
            double tas = Max(0.0, (Velocity - wind).Length() - (wheelsLoaded && Velocity.Length() < 5 ? 0.0 : air.GustShown));
            double mach = tas / atm.speedOfSound;
            double heading = M.Deg(Attitude.Yaw());
            if (heading < 0) heading += 360.0;
            double stallAngle = Aero.StallAngle(aeroSpec, mach) - M.Rad(2.0) * FlapPosition;
            double ground = Terrain.Height(Position.y, Position.x);
            LaunchMate mate = null;
            if (carrier != null) mate = new LaunchMate(AirLaunch.Bomber, carrier.Position, carrier.Attitude, carrier.Velocity, hanging);
            else if (carrying) mate = new LaunchMate(AirLaunch.Rocket, Position + Attitude.Rotate(AirLaunch.HangAt), Attitude, Velocity, true);
            return new Telemetry
            {
                position = Position,
                attitude = Attitude,
                velocity = Velocity,
                altitudeFt = AltitudeM * 3.28084,
                heightAboveGroundM = AltitudeM - ground,
                groundHeightM = ground,
                calibratedKt = Atmosphere.CalibratedAirspeed(mach, atm.pressure) * 1.943844,
                trueKt = tas * 1.943844,
                equivalentKt = tas * Sqrt(atm.density / Atmosphere.SeaLevelDensity) * 1.943844,
                groundKt = M.Hypot(Velocity.x, Velocity.y) * 1.943844,
                mach = mach,
                verticalSpeedFpm = -Velocity.z * 196.8504,
                headingDeg = heading,
                pitchDeg = M.Deg(Attitude.Pitch()),
                rollDeg = M.Deg(Attitude.Roll()),
                alphaDeg = M.Deg(lastAero.alpha),
                betaDeg = M.Deg(lastAero.beta),
                loadFactor = -lastSpecificForceBody.z / G,
                throttle = Input.throttle,
                // For a rocket, how hard it is burning; the renderer draws the flame from this.
                afterburner = engineWet,
                thrustN = lastThrust,
                fuelKg = FuelKg,
                fuelCapacityKg = spec.fuelCapacityKg,
                gearDown = GearDown,
                gearPosition = GearPosition,
                flapPosition = FlapPosition,
                speedBrakePosition = SpeedBrakePosition,
                strutCompressionM = (double[])strut.Clone(),
                wingSweep = WingSweep,
                reactionControl = rcsActive,
                enduranceS = lastFlow > 1e-9 ? FuelKg / lastFlow : double.PositiveInfinity,
                onGround = wheelsLoaded,
                brakes = Input.brakes,
                speedBrake = Input.speedBrake,
                elevatorRad = lastSurfaces.elevator,
                aileronRad = lastSurfaces.aileron,
                rudderRad = lastSurfaces.rudder,
                stall = lastAero.stall,
                stallWarning = !wheelsLoaded && !hanging && tas > 20 && (Abs(lastAero.alpha) > stallAngle - M.Rad(3.0) || lastAero.stall > 0.05),
                crashed = Crashed,
                crashReason = CrashReason,
                flameout = FuelKg <= 0.0,
                timeS = Time,
                companion = mate,
                canDrop = CanDrop,
                wind = wind,
            };
        }
    }
}
