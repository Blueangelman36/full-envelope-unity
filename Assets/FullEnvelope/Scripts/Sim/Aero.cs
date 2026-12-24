using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>
    /// Control surface deflections in radians. Positive: elevator trailing edge down (nose down),
    /// aileron roll right, rudder yaw right.
    /// </summary>
    public struct Surfaces
    {
        public double elevator, aileron, rudder;
        public Surfaces(double e, double a, double r) { elevator = e; aileron = a; rudder = r; }
    }

    public struct AeroResult
    {
        public Vec3 force, moment;
        public double alpha, beta, mach, qbar, cl, cd;
        /// <summary>0 in attached flow, 1 fully stalled.</summary>
        public double stall;
    }

    /// <summary>
    /// Coefficient-build-up aerodynamics with compressibility. Lift slope rises a little towards
    /// Mach 1 and falls beyond it, so the same stick input does far less at Mach 2.5 than at 0.8.
    /// Wave drag rises from the critical Mach number to a peak just past Mach 1 and then falls away
    /// slowly. Past the stall angle, lift and drag blend into flat-plate values, which keeps the
    /// numbers finite in a spin or a tail slide.
    /// </summary>
    public static class Aero
    {
        /// <summary>
        /// Lift-slope multiplier for compressibility; 1 at low speed. Below Mach 0.9 it is the rise
        /// for a wing of this aspect ratio (Helmbold's formula). Above Mach 1 the slope is
        /// 4 / sqrt(M^2 - 1) less what the tips lose, however good the wing was at low speed.
        /// </summary>
        public static double LiftSlopeFactor(AircraftSpec spec, double mach)
        {
            double ar = spec.spanM * spec.spanM / spec.wingAreaM2;
            double m = Abs(mach);
            double sub = Min(m, 0.9);
            double rise = (2 + Sqrt(4 + ar * ar)) / (2 + Sqrt(4 + ar * ar * (1 - sub * sub)));
            if (m <= 1.0) return rise;
            double beta = Max(Sqrt(m * m - 1), 1 / ar);
            return Min(rise, 4 / beta * (1 - 1 / (2 * ar * beta)) / spec.clAlpha);
        }

        /// <summary>How well the control surfaces work: they lose authority supersonic, like the lift slope.</summary>
        public static double ControlEffectiveness(AircraftSpec spec, double mach) => Min(1.0, LiftSlopeFactor(spec, mach));

        /// <summary>Pitch stability: the aerodynamic centre moves aft supersonic, so more nose-down for the same alpha.</summary>
        public static double CmAlpha(AircraftSpec spec, double mach) => spec.cmAlpha * (1 + 1.0 * M.Clamp((mach - 0.9) / 0.5, 0.0, 1.0));

        /// <summary>
        /// Extra drag coefficient from shock waves. Past its peak it falls slowly: a real fighter
        /// still has about three quarters of its Mach 1.2 wave drag at Mach 2.
        /// </summary>
        public static double WaveDrag(AircraftSpec spec, double mach)
        {
            double m = Abs(mach);
            const double peakAt = 1.05;
            if (m <= spec.machCritical) return 0.0;
            if (m < peakAt)
            {
                double t = (m - spec.machCritical) / (peakAt - spec.machCritical);
                return spec.waveDragPeak * t * t;
            }
            return spec.waveDragPeak * Pow(peakAt / m, 0.6);
        }

        /// <summary>The angle of attack where the wing stalls; it comes down as Mach rises.</summary>
        public static double StallAngle(AircraftSpec spec, double mach) => spec.alphaStallRad * (1 - 0.3 * M.Clamp((mach - 0.3) / 0.6, 0.0, 1.0));

        /// <summary>Lift coefficient and how stalled the wing is (0..1). Flaps add lift but stall a little earlier.</summary>
        public static double LiftCoefficient(AircraftSpec spec, double alpha, double mach, double flaps, out double stall)
        {
            double stallAlpha = StallAngle(spec, mach) - M.Rad(2.0) * flaps;
            double s = M.Smooth(stallAlpha, stallAlpha + 0.15, Abs(alpha));
            double linear = spec.cl0 + spec.flapCl * flaps + spec.clAlpha * LiftSlopeFactor(spec, mach) * alpha;
            double flatPlate = spec.flatPlateCl * Sin(2 * alpha);
            stall = s;
            return (1 - s) * linear + s * flatPlate;
        }

        /// <summary>
        /// How much of the induced drag is left with the wing this high above the ground
        /// (McCormick's formula): under half at a big wing's touchdown height, all of it from about
        /// a span up. It is why aircraft float in the flare.
        /// </summary>
        public static double GroundEffect(AircraftSpec spec, double heightM)
        {
            double r = 16 * Max(heightM, 0.0) / spec.spanM;
            return r * r / (1 + r * r);
        }

        /// <param name="gear">Landing gear, 0 up .. 1 down; speed brake and flaps, 0 in .. 1 fully out.</param>
        /// <param name="groundEffect">From <see cref="GroundEffect"/>; 1 away from the ground.</param>
        public static AeroResult Compute(AircraftSpec spec, Vec3 airVelocityBody, Vec3 omegaBody, in Atmosphere.State atm, in Surfaces surfaces,
            double gear, double speedBrake, double flaps = 0.0, double groundEffect = 1.0)
        {
            double v = airVelocityBody.Length();
            if (v < 0.5) return default;
            double alpha = Atan2(airVelocityBody.z, airVelocityBody.x);
            double beta = Asin(M.Clamp(airVelocityBody.y / v, -1.0, 1.0));
            double mach = v / atm.speedOfSound;
            double qbar = 0.5 * atm.density * v * v;

            double cl = LiftCoefficient(spec, alpha, mach, flaps, out double stall);

            double inducedK = spec.inducedK * (1 + 0.5 * Max(0.0, mach - 0.9));
            double cd = spec.cd0 +
                WaveDrag(spec, mach) +
                (1 - stall) * inducedK * groundEffect * cl * cl +
                stall * 1.8 * Sin(alpha) * Sin(alpha) +
                0.5 * Sin(beta) * Sin(beta) +
                spec.gearDragCd * gear +
                spec.brakeDragCd * speedBrake +
                spec.flapCd * flaps;

            // Controls lose authority supersonic (same factor as lift slope, capped at its
            // low-speed value) and in a stall.
            double effectiveness = ControlEffectiveness(spec, mach) * (1 - 0.5 * stall);
            double de = surfaces.elevator * effectiveness;
            double da = surfaces.aileron * effectiveness;
            double dr = surfaces.rudder * effectiveness;

            // Rate terms are normalised by speed; below 10 m/s the dynamic pressure is
            // negligible anyway, and the floor keeps the ratios finite.
            double vRate = Max(v, 10.0);
            double pHat = omegaBody.x * spec.spanM / (2 * vRate);
            double qHat = omegaBody.y * spec.chordM / (2 * vRate);
            double rHat = omegaBody.z * spec.spanM / (2 * vRate);

            double cmAlpha = CmAlpha(spec, mach);

            double cy = spec.cyBeta * beta + -0.15 * dr;
            double cRoll = spec.clBeta * beta + spec.clP * pHat + spec.clR * rHat + spec.clDa * da + spec.clDr * dr;
            double cPitch = spec.cm0 + spec.flapCm * flaps + cmAlpha * Sin(alpha) + spec.cmQ * qHat + spec.cmDe * de;
            double cYaw = spec.cnBeta * Sin(beta) + spec.cnR * rHat + spec.cnP * pHat + spec.cnDa * da + spec.cnDr * dr;

            double qs = qbar * spec.wingAreaM2;
            var velocityDir = airVelocityBody / v;
            var liftDir = new Vec3(Sin(alpha), 0.0, -Cos(alpha));
            return new AeroResult
            {
                force = (velocityDir * -cd + liftDir * cl + Vec3.Y * cy) * qs,
                moment = new Vec3(qs * spec.spanM * cRoll, qs * spec.chordM * cPitch, qs * spec.spanM * cYaw),
                alpha = alpha, beta = beta, mach = mach, qbar = qbar, cl = cl, cd = cd, stall = stall,
            };
        }
    }
}
