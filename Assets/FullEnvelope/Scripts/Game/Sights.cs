using System;
using System.Collections.Generic;
using FullEnvelope.Sim;

namespace FullEnvelope.Game
{
    /// <summary>A camera's picture of the world: where in it something shows, -1 to 1 from left to right and from bottom to top.</summary>
    public sealed class Picture
    {
        private readonly Vec3 eye, f, right, top;
        private readonly double slope, aspect;
        public readonly double fovDeg;

        public Picture(Shot s, double aspect)
        {
            eye = s.eye;
            f = s.forward.Normalized();
            right = f.Cross(s.up).Normalized();
            top = right.Cross(f);
            fovDeg = s.fovDeg;
            slope = Math.Tan(M.Rad(s.fovDeg / 2));
            this.aspect = aspect;
        }

        /// <summary>How far in front of the camera d (from the eye) is, metres; negative behind it.</summary>
        public double Along(Vec3 d) => d.Dot(f);
        public double X(Vec3 d) => d.Dot(right) / (Along(d) * slope * aspect);
        public double Y(Vec3 d) => d.Dot(top) / (Along(d) * slope);
        /// <summary>Where a direction shows; null when it is behind the camera or nearly.</summary>
        public (double x, double y)? Way(Vec3 d, double least = 0.15) => Along(d) < least ? ((double, double)?)null : (X(d), Y(d));

        /// <summary>A place in the world, seen past the Earth's curve; null when behind.</summary>
        public (double x, double y)? Place(Vec3 at)
        {
            var d = at - eye;
            d = new Vec3(d.x, d.y, d.z + (d.x * d.x + d.y * d.y) / 12742000.0);
            return Way(d, 1.0);
        }

        public Mark MarkOf(MarkKind kind, Vec3 at, Vec3 from, double radius)
        {
            var d = at - eye;
            double a = Along(d);
            bool ahead = a > 1.0;
            // Behind the camera there is no place in the picture, only a side to turn to.
            return new Mark { kind = kind, ahead = ahead, x = ahead ? X(d) : d.Dot(right), y = ahead ? Y(d) : d.Dot(top), distanceM = (at - from).Length(), size = ahead ? radius / (a * slope) : 0 };
        }
    }

    public enum MarkKind { Ring, Opponent, Traffic }

    /// <summary>One thing the HUD marks in the sky.</summary>
    public struct Mark
    {
        public MarkKind kind;
        /// <summary>Its place in the picture; when it isn't ahead they only say which way it is.</summary>
        public double x, y;
        public bool ahead;
        public double distanceM;
        /// <summary>Its radius as a share of half the picture's height.</summary>
        public double size;
    }

    /// <summary>What the HUD draws over the picture, worked out from the camera that took it, so it is right in every view.</summary>
    public sealed class Sights
    {
        /// <summary>The head-up display's glass, metres from the pilot's eye. Only the fighter has one.</summary>
        private const double GlassX = 0.84, GlassHalf = 0.19, GlassTop = -0.135, GlassBottom = 0.165;
        private const double TrafficM = 9000.0;

        public readonly Picture picture;
        public readonly Telemetry t;
        public readonly bool inside;
        /// <summary>The corners of the glass in the picture; null from outside, or when it is behind.</summary>
        public readonly (double x, double y)[] glass;
        public readonly bool readable;
        public readonly List<Mark> marks = new List<Mark>();
        /// <summary>In a dogfight, where the nose points, and where to point it to hit the opponent.</summary>
        public readonly (double x, double y)? nose, lead;
        public readonly double airportM, airportBearingDeg;
        /// <summary>The runway's corners, in order round it; null when any of it is behind the camera.</summary>
        public readonly (double x, double y)[] runway;
        private readonly double heading;

        public static bool HasGlass(AircraftSpec s) => s.id == "asf";

        public Sights(Shot shot, double aspect, Telemetry t, AircraftSpec spec, bool inside, Vec3 head, IReadOnlyList<OtherAircraft> others, ChallengeState challenge)
        {
            picture = new Picture(shot, aspect);
            this.t = t;
            this.inside = inside;
            heading = t.attitude.Yaw();
            if (inside && HasGlass(spec))
            {
                var c = new[] { new Vec3(GlassX, -GlassHalf, GlassTop), new Vec3(GlassX, GlassHalf, GlassTop), new Vec3(GlassX, GlassHalf, GlassBottom), new Vec3(GlassX, -GlassHalf, GlassBottom) };
                glass = new (double, double)[4];
                int shown = 0;
                for (int i = 0; i < 4; i++)
                {
                    var p = picture.Way(t.attitude.Rotate(c[i] - head), 0.1);
                    if (p == null) { glass = null; break; }
                    glass[i] = p.Value;
                    if (Math.Abs(p.Value.x) < 1.05 && Math.Abs(p.Value.y) < 1.05) shown++;
                }
                readable = glass != null && shown >= 3;
            }

            double half = FlightSim.RunwayWidthM / 2;
            var way = new Vec3(FlightSim.RunwayLengthM / 2, 0, 0) - t.position;
            airportM = M.Hypot(way.x, way.y);
            airportBearingDeg = M.FloorMod(M.Deg(Math.Atan2(way.y, way.x)), 360.0);
            var corners = new[] { new Vec3(0, -half, 0), new Vec3(FlightSim.RunwayLengthM, -half, 0), new Vec3(FlightSim.RunwayLengthM, half, 0), new Vec3(0, half, 0) };
            runway = new (double, double)[4];
            for (int i = 0; i < 4 && runway != null; i++)
            {
                var p = picture.Place(corners[i]);
                if (p == null) runway = null; else runway[i] = p.Value;
            }

            for (int i = 0; i < others.Count; i++)
            {
                var o = others[i];
                // A wingman comes straight after its leader, and one mark does for both.
                if (i > 0 && (o.position - others[i - 1].position).Length() < 60.0) continue;
                if (o.falling || (o.traffic && (o.position - t.position).Length() > TrafficM)) continue;
                marks.Add(picture.MarkOf(o.traffic ? MarkKind.Traffic : MarkKind.Opponent, o.position, t.position, o.spec.lengthM / 2));
            }
            if (challenge == null) return;
            if (challenge.next < challenge.gates.Length) marks.Add(picture.MarkOf(MarkKind.Ring, challenge.gates[challenge.next].position, t.position, MountainRun.RadiusM));
            // Directions, not places: rounds go by where the nose points, wherever the camera is.
            if (challenge.kind == ChallengeKind.Dogfight) nose = picture.Way(t.attitude.Rotate(Vec3.X), 0.2);
            if (challenge.lead != null) lead = picture.Way(challenge.lead.Value, 0.2);
        }

        /// <summary>The direction so many degrees above the horizon and right of where the nose heads.</summary>
        public Vec3 Level(double upDeg, double asideDeg)
        {
            double p = M.Rad(upDeg), s = Math.Tan(M.Rad(asideDeg));
            return new Vec3(Math.Cos(p) * Math.Cos(heading) - Math.Sin(heading) * s, Math.Cos(p) * Math.Sin(heading) + Math.Cos(heading) * s, -Math.Sin(p));
        }

        /// <summary>The direction so many degrees above and right of the nose, turning with the aircraft.</summary>
        public Vec3 OffNose(double upDeg, double asideDeg) => t.attitude.Rotate(new Vec3(1.0, Math.Tan(M.Rad(asideDeg)), -Math.Tan(M.Rad(upDeg))));
    }
}
