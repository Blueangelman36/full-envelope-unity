using System;
using System.Collections.Generic;
using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>
    /// The challenges in the menu. Both are flown in the fighter, the only aircraft here that can
    /// pull hard enough for either. The names are the keys of the best times saved on the phone:
    /// never rename one.
    /// </summary>
    public enum ChallengeKind { MountainRun, Dogfight }

    /// <summary>A ring to fly through: its middle, and the way through it (a unit vector).</summary>
    public readonly struct Gate
    {
        public readonly Vec3 position, way;
        public Gate(Vec3 position, Vec3 way) { this.position = position; this.way = way; }
    }

    /// <summary>One round fired, for drawing: where it is and which way it is going.</summary>
    public readonly struct Tracer
    {
        public readonly Vec3 position, velocity;
        public readonly bool yours;
        public Tracer(Vec3 position, Vec3 velocity, bool yours) { this.position = position; this.velocity = velocity; this.yours = yours; }
    }

    /// <summary>A challenge as it stands, for the HUD and the renderer.</summary>
    public sealed class ChallengeState
    {
        public ChallengeKind kind;
        /// <summary>The clock, seconds, with any penalties added.</summary>
        public double clockS;
        /// <summary>Won or flown to the end. A crash, or being shot down, ends the flight instead.</summary>
        public bool finished;
        /// <summary>What just happened, and whether it was good; empty when nothing has for a moment.</summary>
        public string message = "";
        public bool good;
        /// <summary>All the rings, and which is next (from 0).</summary>
        public Gate[] gates = Array.Empty<Gate>();
        public int next, missed;
        /// <summary>The opponent, or null between one and the next.</summary>
        public OtherAircraft opponent;
        /// <summary>Which opponent this is (from 0), and how much is left of each of you, 1 to 0.</summary>
        public int round;
        public double theirs = 1.0, yours = 1.0;
        public Tracer[] tracers = Array.Empty<Tracer>();
        /// <summary>Where to point the nose to hit the opponent (a unit vector), or null when it is out of reach.</summary>
        public Vec3? lead;
        /// <summary>The nose is near enough to it, and the opponent near enough to you, for firing to hit.</summary>
        public bool onTarget;
        /// <summary>You were hit within the last second.</summary>
        public bool underFire;
        /// <summary>The opponent is behind you, pointing at you.</summary>
        public bool onYourTail;
    }

    /// <summary>A challenge being flown. Steps with the simulation.</summary>
    public abstract class Challenge
    {
        /// <summary>The throttle both begin with: full, without afterburner.</summary>
        public const double StartThrottle = 0.84;
        /// <summary>Part of the fuel, so the fighter is light enough to turn: 7 minutes of dry thrust and more.</summary>
        public const double FuelShare = 0.7;

        public readonly ChallengeKind kind;
        protected double clock;
        public bool Finished { get; protected set; }
        private string message = "";
        private double messageLeft;
        protected bool IsGood { get; private set; } = true;
        protected string Saying => messageLeft > 0 ? message : "";

        protected Challenge(ChallengeKind kind) { this.kind = kind; }

        public static string Label(ChallengeKind k) => k == ChallengeKind.MountainRun ? "Mountain run" : "Dogfight";
        public static string How(ChallengeKind k) => k == ChallengeKind.MountainRun
            ? "Fly through the rings in order. The clock starts at the first; each one missed adds 10 seconds."
            : "Put the cross on the small circle and hold FIRE. Three opponents, each better than the last.";
        public static Challenge Of(ChallengeKind k) => k == ChallengeKind.MountainRun ? (Challenge)new MountainRun() : new Dogfight();

        /// <summary>Puts the aircraft where the challenge begins.</summary>
        public abstract void Place(FlightSim sim);

        public void Step(double dt, FlightSim sim)
        {
            messageLeft -= dt;
            if (!sim.Crashed && !Finished) Run(dt, sim);
        }

        protected abstract void Run(double dt, FlightSim sim);
        public abstract ChallengeState State();

        protected void Say(string s, bool isGood, double seconds = 2.0) { message = s; IsGood = isGood; messageLeft = seconds; }
    }

    /// <summary>
    /// Sixteen rings, 34 km of flying: up out of the farmland and over the first ridge, north along
    /// the valley behind it, then east over two more. They swing from side to side of the low ground.
    /// </summary>
    public sealed class MountainRun : Challenge
    {
        /// <summary>
        /// East, north and height above sea level, metres: placed by a search of the terrain for its
        /// low ground, then raised until each can be reached from the last in a straight line, 60 m
        /// or more above everything between them.
        /// </summary>
        private static readonly int[,] Course =
        {
            { 23500, 40000, 1010 }, { 22120, 41100, 1530 }, { 20720, 43320, 1730 }, { 19000, 44520, 1290 },
            { 19310, 45910, 1270 }, { 18900, 48040, 1220 }, { 19780, 50150, 960 }, { 18890, 51990, 1200 },
            { 20070, 53690, 870 }, { 20760, 55190, 810 }, { 22860, 55280, 1160 }, { 24640, 56110, 1480 },
            { 26420, 55930, 1340 }, { 28540, 56820, 1510 }, { 30900, 55810, 1460 }, { 32820, 56050, 1340 },
        };

        /// <summary>Each ring faces halfway between the way in and the way out.</summary>
        public static readonly Gate[] Gates = MakeGates();

        private static Gate[] MakeGates()
        {
            int n = Course.GetLength(0);
            var p = new Vec3[n];
            for (int i = 0; i < n; i++) p[i] = new Vec3(Course[i, 1], Course[i, 0], -Course[i, 2]);
            var g = new Gate[n];
            for (int i = 0; i < n; i++)
            {
                var before = i > 0 ? (p[i] - p[i - 1]).Normalized() : Vec3.Zero;
                var after = i < n - 1 ? (p[i + 1] - p[i]).Normalized() : Vec3.Zero;
                g[i] = new Gate(p[i], (before + after).Normalized());
            }
            return g;
        }

        /// <summary>Inside the ring, metres.</summary>
        public const double RadiusM = 120.0;
        public const double PenaltyS = 10.0;
        public const double StartSpeed = 220.0;
        /// <summary>Metres before the first ring that the flight starts: 14 seconds to find your bearings.</summary>
        private const double RunInM = 3200.0;
        /// <summary>Going past a ring further out than this doesn't count as missing it: you can still come back.</summary>
        private const double MissM = 4000.0;

        private int next, missed;
        private Vec3 last;

        public MountainRun() : base(ChallengeKind.MountainRun) { }

        public override void Place(FlightSim sim)
        {
            var g = Gates[0];
            var flat = new Vec3(g.way.x, g.way.y, 0.0).Normalized();
            sim.Place(g.position - flat * RunInM, flat * StartSpeed, Quat.FromEuler(0.0, M.Rad(2.5), Atan2(flat.y, flat.x)), StartThrottle, FuelShare);
            last = sim.Position;
            Say(How(kind), true, 9.0);
        }

        protected override void Run(double dt, FlightSim sim)
        {
            if (next > 0) clock += dt;
            var from = last;
            var to = sim.Position;
            last = to;
            var g = Gates[next];
            double before = (from - g.position).Dot(g.way), after = (to - g.position).Dot(g.way);
            if (before >= 0 || after < 0) return;
            // Where between the two it went through the ring's plane.
            var at = from + (to - from) * (before / (before - after));
            double off = (at - g.position).Length();
            if (off > MissM) return;
            bool through = off <= RadiusM;
            if (!through) { missed++; clock += PenaltyS; }
            next++;
            Finished = next == Gates.Length;
            if (!through) Say($"MISSED RING {next} · +{(int)PenaltyS} s", false);
            else if (Finished) Say("FINISHED", true, 5.0);
            else if (next == 1) Say("GO", true);
            else Say($"RING {next} of {Gates.Length}", true, 1.2);
        }

        public override ChallengeState State() => new ChallengeState
        {
            kind = kind, clockS = clock, finished = Finished, message = Saying, good = IsGood, gates = Gates, next = next, missed = missed,
        };
    }

    /// <summary>
    /// Three opponents, one after another, in fighters like yours. Each turns to get behind you and
    /// fires when it has you in its sights, and breaks away hard when you are behind it. None pulls
    /// as hard as you can: a good turn always gains on them.
    /// </summary>
    public sealed class Dogfight : Challenge
    {
        /// <summary>How one opponent flies: the most it pulls (g), its speed (m/s), and how far its rounds stray (degrees).</summary>
        public static readonly (double load, double speed, double strayDeg)[] Skills = { (2.8, 180.0, 1.0), (3.6, 195.0, 0.8), (4.4, 210.0, 0.6) };
        private const double MuzzleSpeed = 1000.0;
        /// <summary>Seconds a round lasts, and rounds a second.</summary>
        private const double RoundLife = 1.5, Rate = 16.0;
        /// <summary>The gun is worth firing inside this range, metres; the circle to aim at shows from a little further.</summary>
        public const double ReachM = 1300.0;
        private const double AimFromM = 2000.0;
        /// <summary>Your rounds go to the circle if the nose is within this of it: tilting a phone is not that exact.</summary>
        private const double HelpDeg = 1.6;
        /// <summary>A round this close is a hit, metres.</summary>
        private const double HitM = 8.0;
        /// <summary>Hits to bring an opponent down, and to bring you down.</summary>
        public const int TheirHits = 12, YourHits = 30;
        private const double LowestM = 450.0;
        /// <summary>Opponents come down from here, so the fight stays in air thick enough to turn in.</summary>
        private const double HighestM = 5000.0;
        /// <summary>Above the clouds, whose tops are at about 3,000 m: nobody should have to begin in one.</summary>
        private const double StartHeight = 3600.0;
        private const double StartSpeed = 230.0;
        /// <summary>Metres apart at the start of each round.</summary>
        private const double ApartM = 4500.0;
        /// <summary>The gun's muzzle on the fighter: in the right wing root, as on the real one.</summary>
        private static readonly Vec3 Muzzle = new Vec3(3.0, 1.3, -0.6);

        private sealed class Round
        {
            public Vec3 position, velocity;
            public bool yours;
            public double age;
        }

        private readonly KotlinRandom random;
        private int number, theirHits, yourHits;
        private Flyer foe;
        private readonly List<Round> rounds = new List<Round>();
        private double yourGun, theirGun, burst, sinceHit = 99.0, gapLeft, fallen;
        private Vec3? lead;
        private bool onTarget, onTail;
        /// <summary>Which way it breaks, and until when.</summary>
        private double breakSide = 1.0, breakUp, breakLeft;
        private Vec3? lastVelocity;
        private Vec3 yourAcceleration;

        public Dogfight(int seed = 11) : base(ChallengeKind.Dogfight) { random = new KotlinRandom(seed); }

        public override void Place(FlightSim sim)
        {
            sim.Place(new Vec3(4000.0, -14000.0, -StartHeight), new Vec3(StartSpeed, 0.0, 0.0), Quat.FromEuler(0.0, M.Rad(3.0), 0.0), StartThrottle, FuelShare);
            Arrive(sim);
            Say(How(kind), true, 9.0);
        }

        /// <summary>The next opponent: ahead of you, a little to one side, coming across.</summary>
        private void Arrive(FlightSim sim)
        {
            var v = new Vec3(sim.Velocity.x, sim.Velocity.y, 0.0);
            v = v.Length() > 1 ? v.Normalized() : Vec3.X;
            var side = v.Cross(Vec3.Z);
            double s = random.NextBoolean() ? 1.0 : -1.0;
            var at = sim.Position + v * ApartM + side * (900.0 * s);
            double ground = Terrain.Height(at.y, at.x);
            double height = M.Clamp(sim.AltitudeM, Max(ground + 800.0, 1500.0), HighestM);
            foe = new Flyer(Aircraft.StealthFighter, new Vec3(at.x, at.y, -height), v * -0.5 - side * s, Skills[number].speed);
            theirHits = 0;
            fallen = 0.0;
            breakLeft = 0.0;
        }

        protected override void Run(double dt, FlightSim sim)
        {
            clock += dt;
            sinceHit += dt;
            if (lastVelocity is Vec3 was && dt > 1e-6) yourAcceleration = yourAcceleration * 0.8 + (sim.Velocity - was) / dt * 0.2;
            lastVelocity = sim.Velocity;
            var nose = sim.Attitude.Rotate(Vec3.X);
            var f = foe;
            lead = null;
            onTarget = false;
            onTail = false;
            if (f == null)
            {
                gapLeft -= dt;
                if (gapLeft <= 0) Arrive(sim);
            }
            else if (f.Falling)
            {
                f.Fall(dt);
                fallen += dt;
                if (fallen > 9.0 || f.Altitude < Terrain.Height(f.Position.y, f.Position.x)) Next();
            }
            else
            {
                Fly(dt, f, sim, nose);
                double range = (f.Position - sim.Position).Length();
                if (range < AimFromM) lead = Aim(sim.Position, sim.Velocity, f.Position, f.Velocity, f.Acceleration);
                onTarget = range < ReachM && lead is Vec3 l && l.Dot(nose) > Cos(M.Rad(HelpDeg));
                ShootBack(dt, f, sim);
            }
            YourFire(dt, sim, nose);
            FlyRounds(dt, sim);
        }

        private void Next()
        {
            foe = null;
            gapLeft = 1.0;
            number++;
            if (number == Skills.Length)
            {
                Finished = true;
                number = Skills.Length - 1;
                Say("ALL THREE DOWN", true, 5.0);
            }
            else Say($"OPPONENT {number + 1} OF {Skills.Length}", true, 3.0);
        }

        private void Fly(double dt, Flyer f, FlightSim sim, Vec3 nose)
        {
            var skill = Skills[number];
            var toYou = sim.Position - f.Position;
            double range = toYou.Length();
            var way = toYou / Max(range, 1.0);
            double behind = way.Dot(f.Way);
            onTail = range < 2000 && behind > 0.9 && nose.Dot(way) > 0.3;
            breakLeft -= dt;
            bool threatened = range < 2200 && behind < 0.1 && -nose.Dot(way) > 0.85;
            double want = skill.speed;
            Vec3 aim;
            if (threatened || breakLeft > 0)
            {
                // You are behind it and pointing at it: turn hard across your nose, and now and then the other way.
                var right = Vec3.Z.Cross(f.Way);
                right = right.Length() < 0.05 ? Vec3.Y : right.Normalized();
                if (breakLeft <= 0)
                {
                    // Towards the side you are on, which makes the turn you must follow tightest; sometimes a bluff.
                    breakSide = (toYou.Dot(right) > 0 ? 1.0 : -1.0) * (random.NextDouble() < 0.25 ? -1.0 : 1.0);
                    breakUp = random.NextDouble(-0.25, 0.35);
                    breakLeft = random.NextDouble(3.0, 6.0);
                }
                aim = (new Vec3(f.Way.x, f.Way.y, 0.0) * 0.3 + right * breakSide + new Vec3(0.0, 0.0, -breakUp)).Normalized();
                want += 15.0;
            }
            else
            {
                aim = Aim(f.Position, f.Velocity, sim.Position, sim.Velocity, yourAcceleration);
                // Once it is pointing at you it can always catch you up: only turning shakes it off.
                if (range > 500 && behind > 0.85) want = M.Clamp(sim.Velocity.Length() + Min(range / 1200, 1.0) * 80.0, want, 450.0);
                // Behind you and close: hold back, not run into you.
                if (range < 350 && behind > 0.7) want = Min(want, sim.Velocity.Length() - 15.0);
            }
            var inHand = f.Altitude > HighestM && aim.z < 0
                ? new Vec3(aim.x, aim.y, 0.3).Normalized()
                : f.ClearOfGround((aim + f.KeepAway(sim.Position, sim.Velocity, 160.0, 5.0)).Normalized(), LowestM, skill.load);
            f.Steer(dt, inHand, want, skill.load, 2.4);
        }

        /// <summary>Which way to point from a place, going at v, for a round to meet something at at going at w and turning with a.</summary>
        private static Vec3 Aim(Vec3 from, Vec3 v, Vec3 at, Vec3 w, Vec3 a)
        {
            var r = at - from;
            double t = r.Length() / MuzzleSpeed;
            var d = r;
            for (int i = 0; i < 3; i++)
            {
                // The round falls as it goes, so aim that much above.
                d = r + (w - v) * t + (a - new Vec3(0.0, 0.0, Atmosphere.G0)) * (0.5 * t * t);
                t = d.Length() / MuzzleSpeed;
            }
            return d.Normalized();
        }

        private void YourFire(double dt, FlightSim sim, Vec3 nose)
        {
            yourGun = Max(yourGun - dt, -dt);
            if (!sim.Input.fire) return;
            while (yourGun <= 0)
            {
                yourGun += 1 / Rate;
                var to = lead is Vec3 l && l.Dot(nose) > Cos(M.Rad(HelpDeg)) ? l : nose;
                Fire(sim.Position + sim.Attitude.Rotate(Muzzle), sim.Velocity, to, 0.12, true);
            }
        }

        private void ShootBack(double dt, Flyer f, FlightSim sim)
        {
            var r = sim.Position - f.Position;
            burst -= dt;
            theirGun = Max(theirGun - dt, -dt);
            var to = Aim(f.Position, f.Velocity, sim.Position, sim.Velocity, yourAcceleration);
            if (r.Length() > ReachM * 0.8 || to.Dot(f.Way) < Cos(M.Rad(4.0))) return;
            // Bursts of a second, a second and a half apart.
            if (burst < -1.0) burst = 1.5;
            if (burst > 0) return;
            while (theirGun <= 0)
            {
                theirGun += 1 / Rate;
                Fire(f.Position + f.Attitude().Rotate(Muzzle), f.Velocity, to, Skills[number].strayDeg, false);
            }
        }

        private void Fire(Vec3 from, Vec3 v, Vec3 to, double strayDeg, bool yours)
        {
            var side = Flyer.Level(to);
            var other = to.Cross(side);
            double s = M.Rad(strayDeg);
            double a = s * (random.NextDouble() + random.NextDouble() - 1);
            double b = s * (random.NextDouble() + random.NextDouble() - 1);
            var way = (to + side * a + other * b).Normalized();
            rounds.Add(new Round { position = from, velocity = v + way * MuzzleSpeed, yours = yours });
        }

        private void FlyRounds(double dt, FlightSim sim)
        {
            var f = foe;
            var drop = new Vec3(0.0, 0.0, 0.5 * Atmosphere.G0);
            int kept = 0;
            for (int i = 0; i < rounds.Count; i++)
            {
                var r = rounds[i];
                // Its fall is worked out from its age, so its velocity needn't change.
                var fall = drop * ((r.age + dt) * (r.age + dt) - r.age * r.age);
                var move = r.velocity * dt + fall;
                var from = r.position;
                r.position += move;
                r.age += dt;
                bool hit = false;
                if (!r.yours || f != null)
                {
                    var target = r.yours ? f.Position : sim.Position;
                    var going = r.yours ? f.Velocity : sim.Velocity;
                    // The nearest it came to the target during this step; both have already moved.
                    var rel0 = from - (target - going * dt);
                    var rel = move - going * dt;
                    double k = M.Clamp(-rel0.Dot(rel) / Max(rel.Dot(rel), 1e-9), 0.0, 1.0);
                    hit = (rel0 + rel * k).Length() < HitM;
                }
                if (hit)
                {
                    if (r.yours)
                    {
                        if (!f.Falling && ++theirHits >= TheirHits)
                        {
                            f.Fall(0.0);
                            Say($"OPPONENT {number + 1} DOWN", true, 3.0);
                        }
                    }
                    else
                    {
                        sinceHit = 0.0;
                        if (++yourHits >= YourHits) sim.Wreck("Shot down");
                    }
                }
                else if (r.age <= RoundLife) rounds[kept++] = r;
            }
            rounds.RemoveRange(kept, rounds.Count - kept);
        }

        public override ChallengeState State()
        {
            var t = new Tracer[rounds.Count];
            for (int i = 0; i < t.Length; i++) t[i] = new Tracer(rounds[i].position, rounds[i].velocity, rounds[i].yours);
            return new ChallengeState
            {
                kind = kind, clockS = clock, finished = Finished, message = Saying, good = IsGood,
                opponent = foe?.Snapshot(afterburner: foe.Falling ? 0.0 : 0.6, traffic: false),
                round = number,
                theirs = foe == null ? 0.0 : 1.0 - (double)Min(theirHits, TheirHits) / TheirHits,
                yours = 1.0 - (double)Min(yourHits, YourHits) / YourHits,
                tracers = t, lead = lead, onTarget = onTarget, underFire = sinceHit < 1.0, onYourTail = onTail,
            };
        }
    }

    /// <summary>Everyone but you: the traffic, or the challenge being flown (which has the sky to itself).</summary>
    public sealed class World
    {
        /// <summary>Null when just flying.</summary>
        public Challenge Challenge { get; private set; }
        private Traffic traffic;
        private double clock;
        private readonly List<OtherAircraft> others = new List<OtherAircraft>();
        /// <summary>The challenge as it stood at the last step; null when just flying.</summary>
        public ChallengeState State { get; private set; }
        public IReadOnlyList<OtherAircraft> Others => others;

        public void Start(ChallengeKind kind, FlightSim sim)
        {
            Challenge = Challenge.Of(kind);
            Challenge.Place(sim);
            Restarted(sim);
        }

        /// <summary>The flight began again somewhere else, without a challenge.</summary>
        public void Clear(FlightSim sim)
        {
            Challenge = null;
            Restarted(sim);
        }

        private void Restarted(FlightSim sim)
        {
            traffic = null;
            clock = sim.Time;
            Look();
        }

        private void Look()
        {
            State = Challenge?.State();
            others.Clear();
            if (State != null) { if (State.opponent != null) others.Add(State.opponent); }
            else traffic?.Snapshot(others);
        }

        /// <summary>Brings everyone up to sim's time, with traffic as mode asks.</summary>
        public void Step(FlightSim sim, TrafficMode mode)
        {
            double dt = M.Clamp(sim.Time - clock, 0.0, 0.2);
            clock = sim.Time;
            var wanted = Challenge != null ? TrafficMode.Off : mode;
            if (wanted != (traffic?.mode ?? TrafficMode.Off)) traffic = wanted == TrafficMode.Off ? null : new Traffic(wanted);
            if (dt > 0)
            {
                Challenge?.Step(dt, sim);
                traffic?.Step(dt, sim.Position, sim.Velocity);
            }
            Look();
            if (dt <= 0 || sim.Crashed) return;
            foreach (var o in others)
            {
                // Touching: nearer than a third of the two lengths together.
                if ((o.position - sim.Position).Length() < (o.spec.lengthM + sim.spec.lengthM) * 0.33) sim.Wreck("Hit another aircraft");
            }
        }
    }
}
