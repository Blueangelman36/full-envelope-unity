using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>
    /// The height of the ground anywhere in the world, in metres above sea level. Its inputs are
    /// metres east and north of the runway's south end.
    ///
    /// The world: flat within 5 km of the runway, rolling farmland hills (up to about 350 m)
    /// beyond, lakes at sea level, and mountain country (up to about 3,300 m) from 30 km out.
    /// There is always a mountain range 40-90 km north-east of the airfield.
    ///
    /// This function exists twice: here, for the flight model, and as HLSL in
    /// Shaders/TerrainHeight.hlsl, for drawing. The two must match number for number, or the
    /// aircraft would land on ground drawn somewhere else. The hash is integer-only so a
    /// phone's GPU computes exactly the same lattice values as the CPU.
    ///
    /// "spacing" is the drawing grid's spacing: octaves too fine for that grid are replaced by
    /// their average so distant terrain doesn't shimmer. The flight model passes 0 (all detail).
    /// </summary>
    public static class Terrain
    {
        /// <summary>No ground anywhere is higher than this; above it, contact checks are skipped.</summary>
        public const double MaxHeightM = 4000.0;
        private const double RunwayEndNorth = 3000.0;

        public static double Height(double east, double north, double spacing = 0.0)
        {
            double d = DistanceToRunway(east, north);
            double flat = M.Smooth(5000.0, 14000.0, d);
            if (flat <= 0.0) return 0.0;

            double b = Noise(east / 11000.0 + 3.7, north / 11000.0 + 9.1);
            double hill = 0.0, amp = 0.5, wl = 2400.0;
            for (int i = 0; i < 4; i++)
            {
                double n = Noise(east / wl + i * 7.31, north / wl + i * 3.17);
                hill += amp * (0.5 + (n - 0.5) * OctaveWeight(wl, spacing));
                amp *= 0.5;
                wl *= 0.5;
            }
            hill /= 0.9375;
            double land = 25.0 + 420.0 * b * hill * hill;

            double mreg = MountainRegion(east, north, d);
            double mtn = 0.0;
            if (mreg > 0.0)
            {
                double ridge = 0.0;
                amp = 0.5;
                wl = 9000.0;
                for (int i = 0; i < 5; i++)
                {
                    double n = Noise(east / wl + i * 5.13 + 11.0, north / wl + i * 9.71);
                    double r = 1.0 - Abs(2.0 * n - 1.0);
                    ridge += amp * (0.33 + (r * r - 0.33) * OctaveWeight(wl, spacing));
                    amp *= 0.5;
                    wl *= 0.5;
                }
                ridge /= 0.96875;
                mtn = mreg * mreg * (500.0 + 3000.0 * ridge * ridge);
            }
            double lake = LakeMask(east, north) * (1.0 - mreg);
            return flat * (land + mtn) * (1.0 - lake);
        }

        /// <summary>0 outside the mountains, 1 deep inside them.</summary>
        public static double MountainRegion(double east, double north) => MountainRegion(east, north, DistanceToRunway(east, north));
        public static double MountainRegion(double east, double north, double distanceToRunway)
        {
            double anchor = 1.0 - M.Smooth(15000.0, 45000.0, M.Hypot(east - 25000.0, north - 55000.0));
            double random = M.Smooth(0.52, 0.78, Noise(east / 38000.0 + 5.2, north / 38000.0 + 1.3));
            return Max(random, anchor) * M.Smooth(30000.0, 45000.0, distanceToRunway);
        }

        /// <summary>Above 0.5: a lake (the ground there is at sea level).</summary>
        public static double LakeMask(double east, double north) => M.Smooth(0.75, 0.79, Noise(east / 4800.0 + 41.3, north / 4800.0 + 17.9));

        public static double DistanceToRunway(double east, double north) => M.Hypot(east, north - M.Clamp(north, 0.0, RunwayEndNorth));

        private static double OctaveWeight(double wavelength, double spacing) => spacing <= 0.0 ? 1.0 : M.Smooth(3.0 * spacing, 6.0 * spacing, wavelength);

        /// <summary>Value noise, 0..1, on a unit lattice, with quintic smoothing.</summary>
        public static double Noise(double x, double y)
        {
            double fx0 = Floor(x), fy0 = Floor(y);
            int ix = (int)fx0, iy = (int)fy0;
            double fx = x - fx0, fy = y - fy0;
            double ux = fx * fx * fx * (fx * (fx * 6.0 - 15.0) + 10.0);
            double uy = fy * fy * fy * (fy * (fy * 6.0 - 15.0) + 10.0);
            double a = Lattice(ix, iy), b = Lattice(ix + 1, iy), c = Lattice(ix, iy + 1), e = Lattice(ix + 1, iy + 1);
            double ab = a + (b - a) * ux, ce = c + (e - c) * ux;
            return ab + (ce - ab) * uy;
        }

        /// <summary>A pseudo-random 0..1 per lattice point, from 32-bit integer arithmetic only.</summary>
        public static double Lattice(int x, int y)
        {
            unchecked
            {
                uint h = ((uint)(x + 65536) * 0x8da6b343u) ^ ((uint)(y + 65536) * 0xd8163841u);
                h = (h ^ (h >> 13)) * 0x85ebca6bu;
                h ^= h >> 16;
                return (h & 0xffffffu) / 16777215.0;
            }
        }
    }
}
