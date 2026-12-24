using System;
using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>
    /// Double-precision vector. The simulation runs in a flat-earth NED frame (x north, y east,
    /// z down, metres) and a body frame (x forward, y right wing, z down). Double, not float:
    /// positions reach hundreds of kilometres, where a float's step is centimetres and the
    /// aircraft would visibly jitter. Unity's own vectors appear only in the Game assembly.
    /// </summary>
    public readonly struct Vec3 : IEquatable<Vec3>
    {
        public readonly double x, y, z;
        public Vec3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }

        public static readonly Vec3 Zero = new Vec3(0, 0, 0);
        public static readonly Vec3 X = new Vec3(1, 0, 0);
        public static readonly Vec3 Y = new Vec3(0, 1, 0);
        public static readonly Vec3 Z = new Vec3(0, 0, 1);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vec3 operator *(Vec3 a, double s) => new Vec3(a.x * s, a.y * s, a.z * s);
        public static Vec3 operator /(Vec3 a, double s) => new Vec3(a.x / s, a.y / s, a.z / s);
        public static Vec3 operator -(Vec3 a) => new Vec3(-a.x, -a.y, -a.z);
        public static bool operator ==(Vec3 a, Vec3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        public static bool operator !=(Vec3 a, Vec3 b) => !(a == b);

        public double Dot(Vec3 o) => x * o.x + y * o.y + z * o.z;
        public Vec3 Cross(Vec3 o) => new Vec3(y * o.z - z * o.y, z * o.x - x * o.z, x * o.y - y * o.x);
        public double Length() => Sqrt(x * x + y * y + z * z);
        public Vec3 Normalized() { double l = Length(); return l > 1e-12 ? this / l : Zero; }
        public bool IsFinite() => M.Finite(x) && M.Finite(y) && M.Finite(z);

        public bool Equals(Vec3 o) => this == o;
        public override bool Equals(object o) => o is Vec3 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() * 397) ^ (z.GetHashCode() * 7919);
        public override string ToString() => $"({x:0.###}, {y:0.###}, {z:0.###})";
    }

    /// <summary>Unit quaternion rotating body-frame vectors into the NED world frame.</summary>
    public readonly struct Quat
    {
        public readonly double w, x, y, z;
        public Quat(double w, double x, double y, double z) { this.w = w; this.x = x; this.y = y; this.z = z; }
        public static readonly Quat Identity = new Quat(1, 0, 0, 0);

        public static Quat operator *(Quat a, Quat o) => new Quat(
            a.w * o.w - a.x * o.x - a.y * o.y - a.z * o.z,
            a.w * o.x + a.x * o.w + a.y * o.z - a.z * o.y,
            a.w * o.y - a.x * o.z + a.y * o.w + a.z * o.x,
            a.w * o.z + a.x * o.y - a.y * o.x + a.z * o.w);

        public Quat Conj() => new Quat(w, -x, -y, -z);

        /// <summary>Body to world.</summary>
        public Vec3 Rotate(Vec3 v)
        {
            var u = new Vec3(x, y, z);
            return u * (2.0 * u.Dot(v)) + v * (w * w - u.Dot(u)) + u.Cross(v) * (2.0 * w);
        }

        /// <summary>World to body.</summary>
        public Vec3 InverseRotate(Vec3 v) => Conj().Rotate(v);

        public Quat Normalized()
        {
            double n = Sqrt(w * w + x * x + y * y + z * z);
            return n > 1e-12 ? new Quat(w / n, x / n, y / n, z / n) : Identity;
        }

        /// <summary>Integrates a body-frame angular rate (rad/s) over dt.</summary>
        public Quat Integrate(Vec3 omega, double dt)
        {
            var dq = this * new Quat(0.0, omega.x, omega.y, omega.z);
            return new Quat(w + 0.5 * dq.w * dt, x + 0.5 * dq.x * dt, y + 0.5 * dq.y * dt, z + 0.5 * dq.z * dt).Normalized();
        }

        /// <summary>Aerospace Euler angles in radians: roll (bank), pitch, yaw (heading).</summary>
        public double Roll() => Atan2(2.0 * (w * x + y * z), 1.0 - 2.0 * (x * x + y * y));
        public double Pitch() => Asin(M.Clamp(2.0 * (w * y - z * x), -1.0, 1.0));
        public double Yaw() => Atan2(2.0 * (w * z + x * y), 1.0 - 2.0 * (y * y + z * z));

        /// <summary>Normalised linear interpolation; enough for camera smoothing.</summary>
        public Quat Nlerp(Quat o, double t)
        {
            double s = w * o.w + x * o.x + y * o.y + z * o.z < 0 ? -1.0 : 1.0;
            return new Quat(w + (s * o.w - w) * t, x + (s * o.x - x) * t, y + (s * o.y - y) * t, z + (s * o.z - z) * t).Normalized();
        }

        /// <summary>The attitude whose body axes point along x, y and z (unit vectors, square to each other).</summary>
        public static Quat FromAxes(Vec3 x, Vec3 y, Vec3 z)
        {
            // Whichever part is largest is found first, so that nothing is divided by a small number.
            double w4 = 1 + x.x + y.y + z.z, x4 = 1 + x.x - y.y - z.z, y4 = 1 - x.x + y.y - z.z, z4 = 1 - x.x - y.y + z.z;
            double most = Max(Max(w4, x4), Max(y4, z4));
            Quat q;
            if (most == w4) q = new Quat(w4, y.z - z.y, z.x - x.z, x.y - y.x);
            else if (most == x4) q = new Quat(y.z - z.y, x4, x.y + y.x, z.x + x.z);
            else if (most == y4) q = new Quat(z.x - x.z, x.y + y.x, y4, y.z + z.y);
            else q = new Quat(x.y - y.x, z.x + x.z, y.z + z.y, z4);
            return q.Normalized();
        }

        public static Quat FromEuler(double roll, double pitch, double yaw)
        {
            double cr = Cos(roll / 2), sr = Sin(roll / 2), cp = Cos(pitch / 2), sp = Sin(pitch / 2), cy = Cos(yaw / 2), sy = Sin(yaw / 2);
            return new Quat(
                cr * cp * cy + sr * sp * sy,
                sr * cp * cy - cr * sp * sy,
                cr * sp * cy + sr * cp * sy,
                cr * cp * sy - sr * sp * cy);
        }
    }

    /// <summary>Small helpers the whole simulation shares.</summary>
    public static class M
    {
        public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        public static double Clamp01(double v) => Clamp(v, 0.0, 1.0);
        public static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        public static double Smooth(double edge0, double edge1, double x)
        {
            double t = Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
            return t * t * (3 - 2 * t);
        }
        public static double Mix(double a, double b, double t) => a + (b - a) * t;
        // The same arithmetic as Java's Math.toRadians and toDegrees, so that figures agree to the last digit.
        public static double Rad(double deg) => deg * 0.017453292519943295;
        public static double Deg(double rad) => rad * 57.29577951308232;
        public static double Hypot(double a, double b) => Sqrt(a * a + b * b);
        public static int FloorMod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }
        public static double FloorMod(double a, double m) => a - Floor(a / m) * m;
        /// <summary>From one value towards another, by no more than <paramref name="by"/>.</summary>
        public static double Approach(double from, double to, double by) => to > from ? Min(to, from + by) : Max(to, from - by);

        /// <summary>Wraps an angle to -PI..PI.</summary>
        public static double WrapPi(double a)
        {
            while (a > PI) a -= 2 * PI;
            while (a < -PI) a += 2 * PI;
            return a;
        }
    }

    /// <summary>java.util.Random, number for number: the original's gusts came from it, and the tests compare flights.</summary>
    public sealed class JavaRandom
    {
        private const long Mask = (1L << 48) - 1;
        private long seed;
        private bool have;
        private double kept;
        public JavaRandom(long s) { SetSeed(s); }
        public void SetSeed(long s) { seed = (s ^ 0x5DEECE66DL) & Mask; have = false; }
        private int Next(int bits)
        {
            seed = unchecked(seed * 0x5DEECE66DL + 0xBL) & Mask;
            return unchecked((int)(seed >> (48 - bits)));
        }
        public double NextDouble() => (((long)Next(26) << 27) + Next(27)) * (1.0 / (1L << 53));
        public double NextGaussian()
        {
            if (have) { have = false; return kept; }
            double v1, v2, s;
            do
            {
                v1 = 2 * NextDouble() - 1;
                v2 = 2 * NextDouble() - 1;
                s = v1 * v1 + v2 * v2;
            } while (s >= 1 || s == 0);
            double k = Sqrt(-2 * Log(s) / s);
            kept = v2 * k;
            have = true;
            return v1 * k;
        }
    }

    /// <summary>kotlin.random.Random(seed), number for number (an xorwow generator): traffic, opponents and scenery.</summary>
    public sealed class KotlinRandom
    {
        private int x, y, z, w, v, addend;
        public KotlinRandom(int seed)
        {
            unchecked
            {
                x = seed; y = seed >> 31; z = 0; w = 0; v = ~seed;
                addend = (seed << 10) ^ (int)((uint)y >> 4);
                for (int i = 0; i < 64; i++) NextInt();
            }
        }
        public int NextInt()
        {
            unchecked
            {
                int t = x;
                t ^= (int)((uint)t >> 2);
                x = y; y = z; z = w;
                int v0 = v;
                w = v0;
                t = t ^ (t << 1) ^ v0 ^ (v0 << 4);
                v = t;
                addend += 362437;
                return t + addend;
            }
        }
        private int Bits(int n) => unchecked((int)((uint)NextInt() >> (32 - n)));
        public bool NextBoolean() => Bits(1) != 0;
        public double NextDouble() { long hi = Bits(26); return ((hi << 27) + Bits(27)) / (double)(1L << 53); }
        public double NextDouble(double from, double until) => from + NextDouble() * (until - from);
        public float NextFloat() => Bits(24) / (float)(1 << 24);
        public int NextInt(int from, int until)
        {
            int n = until - from;
            if ((n & -n) == n) { int log = 0; while (1 << (log + 1) <= n) log++; return from + (log == 0 ? ZeroBits() : Bits(log)); }
            int bits, r;
            do { bits = unchecked((int)((uint)NextInt() >> 1)); r = bits % n; } while (unchecked(bits - r + (n - 1)) < 0);
            return from + r;
        }
        private int ZeroBits() { NextInt(); return 0; }
    }
}
