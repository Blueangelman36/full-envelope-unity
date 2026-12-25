using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Draws flat shapes on a panel, as triangles for Solid.shader. On says where the panel is; from there u
    /// runs right and v down, in metres, and everything faces the pilot. At moves and turns what follows,
    /// clockwise, like the hand of a clock. Ported from the original's Cockpit.kt.
    /// </summary>
    internal sealed class Pen
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Vertex { public Vector3 position; public short nx, ny, nz, nw; public Color32 colour; }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        };

        private Vertex[] data = new Vertex[8192];
        private int size;
        private Vec3 o, r = Vec3.Y, d = Vec3.Z, n = Vec3.X;
        private double atU, atV, c = 1, s;
        /// <summary>How far off the panel, metres: what is drawn over something else needs more.</summary>
        public double lift;
        private readonly double[] poly = new double[128];

        public void Clear() => size = 0;

        public void Fill(Mesh m)
        {
            if (m.vertexCount < size)
            {
                // Room to spare, so that it isn't made again for every digit more.
                int room = Math.Max(size * 5 / 4 / 3 * 3, 3000);
                m.Clear();
                m.SetVertexBufferParams(room, Layout);
                var order = new int[room];
                // Clockwise is the front in Unity and anticlockwise in what this is ported from.
                for (int i = 0; i < room; i += 3) { order[i] = i; order[i + 1] = i + 2; order[i + 2] = i + 1; }
                m.indexFormat = room > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetTriangles(order, 0, false);
            }
            m.SetVertexBufferData(data, 0, 0, size, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            m.SetSubMesh(0, new SubMeshDescriptor(0, size), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
        }

        public void On(Vec3 origin, Vec3 right, Vec3 down)
        {
            o = origin; r = right; d = down; n = down.Cross(right);
            At(0, 0);
        }

        public void At(double u, double v, double turn = 0) { atU = u; atV = v; c = Math.Cos(turn); s = Math.Sin(turn); }

        private void Put(double x, double y, double z, Vec3 way, Color32 col)
        {
            if (size == data.Length) Array.Resize(ref data, size * 2);
            data[size++] = new Vertex { position = new Vector3((float)y, (float)-z, (float)x), nx = (short)(way.y * 32767), ny = (short)(-way.z * 32767), nz = (short)(way.x * 32767), colour = col };
        }

        private void Corner(double u0, double v0, Color32 col)
        {
            double u = atU + u0 * c - v0 * s, v = atV + u0 * s + v0 * c;
            Put(o.x + r.x * u + d.x * v + n.x * lift, o.y + r.y * u + d.y * v + n.y * lift, o.z + r.z * u + d.z * v + n.z * lift, n, col);
        }

        /// <summary>Wound to face the pilot whichever way round its corners are given.</summary>
        public void Tri(double u0, double v0, double u1, double v1, double u2, double v2, Color32 col)
        {
            Corner(u0, v0, col);
            if ((u1 - u0) * (v2 - v0) - (v1 - v0) * (u2 - u0) < 0) { Corner(u1, v1, col); Corner(u2, v2, col); }
            else { Corner(u2, v2, col); Corner(u1, v1, col); }
        }

        public void Box(double u0, double v0, double u1, double v1, Color32 col)
        {
            Tri(u0, v0, u1, v0, u1, v1, col);
            Tri(u0, v0, u1, v1, u0, v1, col);
        }

        /// <summary>The outline of a rectangle, w wide, inside it.</summary>
        public void Frame(double u0, double v0, double u1, double v1, double w, Color32 col)
        {
            Box(u0, v0, u1, v0 + w, col); Box(u0, v1 - w, u1, v1, col);
            Box(u0, v0 + w, u0 + w, v1 - w, col); Box(u1 - w, v0 + w, u1, v1 - w, col);
        }

        /// <summary>A line w wide, tapering to w1 at its far end.</summary>
        public void Line(double u0, double v0, double u1, double v1, double w, Color32 col, double w1 = -1)
        {
            if (w1 < 0) w1 = w;
            double l = M.Hypot(u1 - u0, v1 - v0);
            if (l < 1e-9) return;
            double a = -(v1 - v0) / l / 2, b = (u1 - u0) / l / 2;
            Tri(u0 + a * w, v0 + b * w, u0 - a * w, v0 - b * w, u1 - a * w1, v1 - b * w1, col);
            Tri(u0 + a * w, v0 + b * w, u1 - a * w1, v1 - b * w1, u1 + a * w1, v1 + b * w1, col);
        }

        /// <summary>A round piece from a to b in the aircraft's own frame, ra thick at one end and rb at the other, closed at b.</summary>
        public void Tube(Vec3 a, Vec3 b, double ra, double rb, Color32 col, int sides = 10)
        {
            var along = (b - a).Normalized();
            var p = along.Cross(Math.Abs(along.y) < 0.9 ? Vec3.Y : Vec3.X).Normalized();
            var q = along.Cross(p);
            for (int i = 0; i < sides; i++)
            {
                double u = 2 * Math.PI * i / sides, v = 2 * Math.PI * (i + 1) / sides;
                Vec3 m = p * Math.Cos(u) + q * Math.Sin(u), n = p * Math.Cos(v) + q * Math.Sin(v);
                Vec3 a0 = a + m * ra, a1 = a + n * ra, b0 = b + m * rb, b1 = b + n * rb;
                Set(a0, m, col); Set(b1, n, col); Set(b0, m, col);
                Set(a0, m, col); Set(a1, n, col); Set(b1, n, col);
                Set(b, along, col); Set(b0, along, col); Set(b1, along, col);
            }
        }

        private void Set(Vec3 at, Vec3 way, Color32 col) => Put(at.x, at.y, at.z, way, col);

        /// <summary>From r0 to r1 out from the middle, between two angles clockwise from the top.</summary>
        public void Ring(double r0, double r1, Color32 col, double from = 0, double to = 2 * Math.PI, int segments = 28)
        {
            int steps = Math.Max((int)Math.Ceiling(segments * Math.Abs(to - from) / (2 * Math.PI)), 1);
            for (int i = 0; i < steps; i++)
            {
                double a = from + (to - from) * i / steps, b = from + (to - from) * (i + 1) / steps;
                double sa = Math.Sin(a), ca = Math.Cos(a), sb = Math.Sin(b), cb = Math.Cos(b);
                Tri(r1 * sa, -r1 * ca, r1 * sb, -r1 * cb, r0 * sb, -r0 * cb, col);
                if (r0 > 0) Tri(r1 * sa, -r1 * ca, r0 * sb, -r0 * cb, r0 * sa, -r0 * ca, col);
            }
        }

        /// <summary>A mark from r0 to r1 out from the middle, at an angle clockwise from the top.</summary>
        public void Ray(double angle, double r0, double r1, double w, Color32 col, double w1 = -1) =>
            Line(r0 * Math.Sin(angle), -r0 * Math.Cos(angle), r1 * Math.Sin(angle), -r1 * Math.Cos(angle), w, col, w1);

        /// <summary>
        /// The part of a shape (outline times size: u, v, u, v ...) below the line drop under its middle, that
        /// line turned by turn: the ground on an attitude indicator.
        /// </summary>
        public void Below(double[] outline, double size, double drop, double turn, Color32 col)
        {
            double nu = -Math.Sin(turn), nv = Math.Cos(turn);
            int count = outline.Length / 2, k = 0;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                double iu = outline[2 * i] * size, iv = outline[2 * i + 1] * size, ju = outline[2 * j] * size, jv = outline[2 * j + 1] * size;
                double a = iu * nu + iv * nv - drop, b = ju * nu + jv * nv - drop;
                if (a >= 0) { poly[k++] = iu; poly[k++] = iv; }
                if ((a >= 0) != (b >= 0))
                {
                    double f = a / (a - b);
                    poly[k++] = iu + (ju - iu) * f;
                    poly[k++] = iv + (jv - iv) * f;
                }
            }
            for (int i = 1; i < k / 2 - 1; i++) Tri(poly[0], poly[1], poly[2 * i], poly[2 * i + 1], poly[2 * i + 2], poly[2 * i + 3], col);
        }

        /// <summary>Capitals and figures h tall, their middle at (u, v); align -1 starts there, 1 ends there.</summary>
        public void Text(string words, double u, double v, double h, Color32 col, int align = 0)
        {
            double k = h / 6, x = u - (words.Length * 5.6 - 1.6) * k * (align + 1) / 2, y = v - h / 2;
            foreach (char ch in words)
            {
                string g = ch < glyphs.Length ? glyphs[ch] ?? "" : "";
                int i = 0;
                while (i + 3 < g.Length)
                {
                    if (g[i] == ' ') { i++; continue; }
                    if (g[i + 2] == ' ') { i += 3; continue; }
                    double x0 = g[i] - '0', y0 = g[i + 1] - '0', x1 = g[i + 2] - '0', y1 = g[i + 3] - '0';
                    // Each stroke reaches half its width past its ends, so that corners are square.
                    double l = M.Hypot(x1 - x0, y1 - y0) / 0.42, ex = (x1 - x0) / l, ey = (y1 - y0) / l;
                    Line(x + (x0 - ex) * k, y + (y0 - ey) * k, x + (x1 + ex) * k, y + (y1 + ey) * k, 0.84 * k, col);
                    i += 2;
                }
                x += 5.6 * k;
            }
        }

        /// <summary>A square bar from a to b in the aircraft's own frame, half of its width: a stick, a lever.</summary>
        public void Bar(Vec3 a, Vec3 b, double half, Color32 col)
        {
            var along = (b - a).Normalized();
            var p = along.Cross(Vec3.Y).Normalized() * half;
            var q = Vec3.Y * half;
            void Three(Vec3 u, Vec3 v, Vec3 w, Vec3 way) { Put(u.x, u.y, u.z, way, col); Put(v.x, v.y, v.z, way, col); Put(w.x, w.y, w.z, way, col); }
            void Four(Vec3 e, Vec3 f, Vec3 g, Vec3 h, Vec3 way)
            {
                if ((f - e).Cross(g - e).Dot(way) < 0) { Three(e, g, f, way); Three(e, h, g, way); } else { Three(e, f, g, way); Three(e, g, h, way); }
            }
            void Face(Vec3 m, Vec3 side) => Four(a + m - side, a + m + side, b + m + side, b + m - side, m.Normalized());
            Face(p, q); Face(p * -1.0, q); Face(q, p); Face(q * -1.0, p);
            Four(b - p - q, b + p - q, b + p + q, b - p + q, along);
        }

        /// <summary>
        /// Letters as lines on a grid 4 wide and 6 high, from the top left: each pair of figures is a corner,
        /// and a space lifts the pen.
        /// </summary>
        private static readonly string[] glyphs = new string[128];

        static Pen()
        {
            glyphs['0'] = "0040460600";
            glyphs['O'] = "0040460600";
            glyphs['1'] = "112026";
            glyphs['2'] = "004043030646";
            glyphs['3'] = "00404606 0343";
            glyphs['4'] = "000343 4046";
            glyphs['5'] = "400003434606";
            glyphs['S'] = "400003434606";
            glyphs['6'] = "400006464303";
            glyphs['7'] = "004026";
            glyphs['8'] = "0040460600 0343";
            glyphs['9'] = "430300404606";
            glyphs['A'] = "0602204246 0444";
            glyphs['B'] = "00063645443303 0030414233";
            glyphs['C'] = "40000646";
            glyphs['D'] = "00062644422000";
            glyphs['E'] = "40000646 0333";
            glyphs['F'] = "400006 0333";
            glyphs['G'] = "400006464323";
            glyphs['H'] = "0006 4046 0343";
            glyphs['I'] = "2026";
            glyphs['K'] = "0006 400346";
            glyphs['L'] = "000646";
            glyphs['M'] = "0600224046";
            glyphs['N'] = "06004640";
            glyphs['P'] = "0600404303";
            glyphs['R'] = "0600404303 2346";
            glyphs['T'] = "0040 2026";
            glyphs['U'] = "00064640";
            glyphs['V'] = "002640";
            glyphs['W'] = "0006244640";
            glyphs['X'] = "0046 4006";
            glyphs['Y'] = "002240 2226";
            glyphs['-'] = "1333";
            glyphs['+'] = "0343 2125";
            glyphs['.'] = "2526";
            glyphs['/'] = "4006";
            glyphs['%'] = "4006 0011 3546";
            glyphs[' '] = "";
        }
    }

    /// <summary>Round dials first, then from Gear on the square ones, the last five of which are screens.</summary>
    internal enum Dial
    {
        Airspeed, Mach, Altitude, Climb, Attitude, Compass, Load, Alpha, Thrust, Fuel, Rpm, Temp, Flow, Sweep, Pressure, Height, Velocity, Clock,
        Gear, Captions, SpeedTape, HeightTape, EngineTapes, Figures, Switches, Keys, Fire,
        FlightScreen, GreenScreen, MapScreen, EngineScreen, SystemsScreen,
    }

    /// <summary>An instrument with its middle u right of the pilot and v down the panel, r metres from there to its sides and h to its top.</summary>
    internal sealed class Gauge
    {
        public readonly Dial dial;
        public readonly double u, v, r, h;
        public Gauge(Dial dial, double u, double v, double r, double h = -1) { this.dial = dial; this.u = u; this.v = v; this.r = r; this.h = h < 0 ? r : h; }
    }

    internal enum Shell { Bubble, Framed, Deck }
    internal enum Grip { SideStick, Stick, Yoke }

    internal sealed class CockpitPlan
    {
        public readonly Shell shell;
        /// <summary>Half the cockpit's width, and how much lower than in the others the panel is.</summary>
        public readonly double half, low;
        public readonly List<Gauge> gauges;
        public readonly Grip grip;
        public readonly Color32 knobs;
        public readonly bool arch;
        public CockpitPlan(Shell shell, double half, List<Gauge> gauges, Grip grip, Color32 knobs, bool arch, double low)
        {
            this.shell = shell; this.half = half; this.gauges = gauges; this.grip = grip; this.knobs = knobs; this.arch = arch; this.low = low;
        }
    }

    /// <summary>
    /// What moves in a cockpit: hands, screens' contents, stick and throttle, drawn afresh thirty times a
    /// second into one mesh. The panel and the dials' faces are in the exported model, made from the
    /// same plans, so an instrument moved here must be moved there and exported again: the fighter's in
    /// tools/models/CockpitFighter.kt, the others' in the original.
    /// </summary>
    internal sealed class Instruments
    {
        private const double Hz = 30;
        /// <summary>For Shots: how long drawing has taken, in milliseconds, and how often it was done.</summary>
        public static double Spent;
        public static int Draws;
        private static readonly Vec3 PanelAt = new Vec3(0.83, 0, 0.212), PanelDown = new Vec3(-0.25, 0, 1).Normalized();

        // The fourth figure is the model files' gloss: 0 glows, whatever the light.
        private static Color32 Rgb(double r, double g, double b, double gloss = 0.1) => new Color32(B(r), B(g), B(b), (byte)(1 + Math.Round(gloss * 254)));
        private static Color32 rgb(double r, double g, double b) => Rgb(r, g, b);
        private static Color32 Lit(double r, double g, double b) => new Color32(B(r), B(g), B(b), 0);
        private static byte B(double v) => (byte)Math.Round(M.Clamp01(v) * 255);

        private static readonly Color32 black = Rgb(0.035, 0.035, 0.04, 0.12), dark = Rgb(0.075, 0.075, 0.08), bezel = Rgb(0.13, 0.135, 0.14, 0.2),
            white = Lit(0.80, 0.81, 0.78), faint = Lit(0.44, 0.46, 0.45), amber = Lit(0.95, 0.62, 0.16), red = Lit(0.86, 0.16, 0.10), green = Lit(0.30, 0.82, 0.42),
            cyan = Lit(0.36, 0.76, 0.88), screen = Lit(0.012, 0.018, 0.022), sky = Lit(0.17, 0.36, 0.55), earth = Lit(0.34, 0.23, 0.13), shut = Lit(0.10, 0.10, 0.10),
            ink = Lit(0.02, 0.02, 0.02), phosphor = Lit(0.42, 0.78, 0.45), phosphorDark = Lit(0.035, 0.085, 0.05), phosphorGround = Lit(0.065, 0.16, 0.085);

        private readonly Pen pen = new Pen();
        private readonly AircraftSpec spec;
        private readonly CockpitPlan plan;
        private readonly Scale[] scales = new Scale[Enum.GetValues(typeof(Dial)).Length];
        private readonly Mesh mesh;
        private double drawnAt = double.NaN;
        private readonly bool fighter;
        public readonly GameObject body;

        public Instruments(AircraftSpec spec, Transform parent, Material material)
        {
            this.spec = spec;
            plan = Plan(spec);
            fighter = spec.id == "asf";
            foreach (var g in plan.gauges) scales[(int)g.dial] = ScaleOf(spec, g.dial);
            foreach (var d in TapeDials) scales[(int)d] = ScaleOf(spec, d);
            mesh = new Mesh { name = spec.id + " instruments" };
            mesh.MarkDynamic();
            mesh.bounds = new Bounds(spec.cockpit.ToUnity(), Vector3.one * 6);
            body = new GameObject("Instruments");
            body.transform.SetParent(parent, false);
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = body.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void Destroy() => UnityEngine.Object.Destroy(mesh);

        /// <summary>What else the map shows: other aircraft, and the next ring. Set by Stage.</summary>
        public static readonly List<(Vec3 at, double heading, bool foe)> Around = new List<(Vec3, double, bool)>();
        public static Vec3? Next;

        /// <summary>
        /// Draws every hand and screen as t has them, and the stick and throttle. seen: whether a place, given
        /// from the pilot's eye, is in the picture; the other pilot's instruments mostly aren't.
        /// </summary>
        public void Draw(Telemetry t, Func<Vec3, bool> seen)
        {
            double now = Time.unscaledTimeAsDouble;
            if (now - drawnAt < 1 / Hz && (!App.Posed || Shots.Timing)) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            drawnAt = now;
            var e = spec.cockpit;
            pen.Clear();
            pen.On(e + PanelAt + new Vec3(0, 0, plan.low), Vec3.Y, PanelDown);
            foreach (var g in plan.gauges) if (seen(PanelAt + new Vec3(0, 0, plan.low) + Vec3.Y * g.u + PanelDown * g.v)) Show(t, g);
            Levers(t, e);
            pen.Fill(mesh);
            Spent += clock.Elapsed.TotalMilliseconds;
            Draws++;
        }

        private static int Whole(double v) => (int)Math.Floor(v + 0.5);
        private static string F(string format, params object[] a) => string.Format(CultureInfo.InvariantCulture, format, a);

        // ---- Plans ---------------------------------------------------------------------------------

        /// <summary>Rows of small engine dials, one column for each of n engines and one row for each of kinds, r in size.</summary>
        private static void Engines(List<Gauge> to, int n, double u, double v, double r, params Dial[] kinds)
        {
            for (int row = 0; row < kinds.Length; row++) for (int i = 0; i < n; i++) to.Add(new Gauge(kinds[row], u + (i - (n - 1) / 2.0) * r * 2.25, v + row * r * 2.3, r));
        }

        private static CockpitPlan Plan(AircraftSpec spec)
        {
            // On a flight deck the eye is left of the middle by this, and the other pilot as far right of it.
            double mid = -spec.cockpit.y;
            var g = new List<Gauge>();
            switch (spec.id)
            {
                // All glass: the map in the middle, flight and engines beside it, systems between the knees. Laid out by tools/models/CockpitFighter.kt.
                case "asf":
                    g.Add(new Gauge(Dial.Figures, -0.112, 0.050, 0.045, 0.030));
                    g.Add(new Gauge(Dial.Attitude, 0.105, 0.050, 0.031));
                    g.Add(new Gauge(Dial.MapScreen, 0.0, 0.193, 0.090));
                    g.Add(new Gauge(Dial.FlightScreen, -0.215, 0.187, 0.080));
                    g.Add(new Gauge(Dial.EngineScreen, 0.215, 0.187, 0.080));
                    g.Add(new Gauge(Dial.SystemsScreen, 0.0, 0.393, 0.068));
                    g.Add(new Gauge(Dial.Captions, 0.245, 0.060, 0.088, 0.022));
                    g.Add(new Gauge(Dial.Gear, -0.205, 0.060, 0.024));
                    return new CockpitPlan(Shell.Bubble, 0.43, g, Grip.SideStick, black, false, 0.03);
                // Pale blue-grey, two tall screens to a seat with standby dials between them, engine tapes in the middle.
                case "swb":
                    foreach (double u in new[] { 0.0, 2 * mid })
                    {
                        g.Add(new Gauge(Dial.FlightScreen, u - 0.122, 0.138, 0.071, 0.108));
                        g.Add(new Gauge(Dial.MapScreen, u + 0.122, 0.138, 0.071, 0.108));
                        g.Add(new Gauge(Dial.Attitude, u, 0.056, 0.034));
                        g.Add(new Gauge(Dial.Airspeed, u, 0.138, 0.036));
                        g.Add(new Gauge(Dial.Altitude, u, 0.222, 0.036));
                    }
                    g.Add(new Gauge(Dial.EngineTapes, mid - 0.090, 0.108, 0.098, 0.082));
                    g.Add(new Gauge(Dial.Switches, mid + 0.100, 0.108, 0.076, 0.082));
                    g.Add(new Gauge(Dial.Captions, mid, 0.262, 0.165, 0.040));
                    g.Add(new Gauge(Dial.Sweep, -0.262, 0.080, 0.044));
                    g.Add(new Gauge(Dial.Load, -0.262, 0.185, 0.044));
                    g.Add(new Gauge(Dial.Fuel, -0.368, 0.080, 0.044));
                    g.Add(new Gauge(Dial.Gear, -0.368, 0.185, 0.034));
                    return new CockpitPlan(Shell.Deck, 1.02, g, Grip.Stick, rgb(0.33, 0.34, 0.34), false, 0);
                // Dark grey, four square screens to a seat: engines, flight, systems, and the map under them, with a keypad and switches beside it.
                case "fwb":
                    foreach (double u in new[] { 0.0, 2 * mid })
                    {
                        g.Add(new Gauge(Dial.EngineScreen, u - 0.182, 0.106, 0.079));
                        g.Add(new Gauge(Dial.FlightScreen, u, 0.106, 0.079));
                        g.Add(new Gauge(Dial.SystemsScreen, u + 0.182, 0.106, 0.079));
                        g.Add(new Gauge(Dial.MapScreen, u, 0.290, 0.079));
                        g.Add(new Gauge(Dial.Keys, u + 0.170, 0.268, 0.060, 0.055));
                        g.Add(new Gauge(Dial.Switches, u - 0.170, 0.268, 0.060, 0.055));
                    }
                    g.Add(new Gauge(Dial.Attitude, mid - 0.055, 0.075, 0.044));
                    g.Add(new Gauge(Dial.Airspeed, mid + 0.055, 0.075, 0.044));
                    g.Add(new Gauge(Dial.Altitude, mid - 0.055, 0.180, 0.044));
                    g.Add(new Gauge(Dial.Fuel, mid + 0.055, 0.180, 0.044));
                    g.Add(new Gauge(Dial.Captions, mid, 0.268, 0.105, 0.030));
                    g.Add(new Gauge(Dial.Gear, -0.325, 0.090, 0.034));
                    return new CockpitPlan(Shell.Deck, 1.10, g, Grip.Stick, black, false, 0);
                // Black, crowded with dials, a column of them for each engine, and three red figures: speed, height, Mach.
                case "m3r":
                    g.Add(new Gauge(Dial.Attitude, 0.0, 0.088, 0.062));
                    g.Add(new Gauge(Dial.Compass, 0.0, 0.224, 0.060));
                    g.Add(new Gauge(Dial.Airspeed, -0.128, 0.080, 0.050));
                    g.Add(new Gauge(Dial.Mach, -0.128, 0.194, 0.050));
                    g.Add(new Gauge(Dial.Altitude, 0.128, 0.080, 0.050));
                    g.Add(new Gauge(Dial.Climb, 0.128, 0.194, 0.050));
                    g.Add(new Gauge(Dial.Load, -0.234, 0.083, 0.042));
                    g.Add(new Gauge(Dial.Alpha, -0.234, 0.183, 0.042));
                    g.Add(new Gauge(Dial.Gear, -0.338, 0.090, 0.032));
                    g.Add(new Gauge(Dial.Fuel, -0.335, 0.188, 0.042));
                    g.Add(new Gauge(Dial.Figures, 0.357, 0.086, 0.046, 0.045));
                    g.Add(new Gauge(Dial.Clock, 0.357, 0.186, 0.038));
                    g.Add(new Gauge(Dial.Captions, 0.0, 0.325, 0.150, 0.024));
                    g.Add(new Gauge(Dial.Switches, -0.255, 0.300, 0.075, 0.045));
                    g.Add(new Gauge(Dial.Switches, 0.255, 0.320, 0.075, 0.030));
                    Engines(g, 2, 0.248, 0.052, 0.0265, Dial.Rpm, Dial.Temp, Dial.Thrust, Dial.Flow);
                    return new CockpitPlan(Shell.Framed, 0.43, g, Grip.Stick, rgb(0.05, 0.05, 0.055), false, 0);
                // Pale grey, tapes either side of each pilot's attitude ball, eighteen engine dials under a row of warning lights.
                case "m3b":
                    foreach (double u in new[] { 0.0, 2 * mid })
                    {
                        g.Add(new Gauge(Dial.Attitude, u, 0.086, 0.062));
                        g.Add(new Gauge(Dial.Compass, u, 0.222, 0.060));
                        g.Add(new Gauge(Dial.SpeedTape, u - 0.118, 0.115, 0.036, 0.095));
                        g.Add(new Gauge(Dial.HeightTape, u + 0.118, 0.115, 0.036, 0.095));
                        g.Add(new Gauge(Dial.Mach, u - 0.212, 0.076, 0.043));
                        g.Add(new Gauge(Dial.Alpha, u - 0.212, 0.178, 0.043));
                        g.Add(new Gauge(Dial.Climb, u + 0.212, 0.076, 0.043));
                        g.Add(new Gauge(Dial.Load, u + 0.212, 0.178, 0.043));
                    }
                    g.Add(new Gauge(Dial.Captions, mid, 0.040, 0.178, 0.016));
                    g.Add(new Gauge(Dial.Fuel, mid - 0.110, 0.292, 0.042));
                    g.Add(new Gauge(Dial.Sweep, mid, 0.292, 0.042));
                    g.Add(new Gauge(Dial.Thrust, mid + 0.110, 0.292, 0.042));
                    g.Add(new Gauge(Dial.Gear, -0.322, 0.090, 0.034));
                    g.Add(new Gauge(Dial.Switches, -0.420, 0.110, 0.045, 0.070));
                    Engines(g, 6, mid, 0.092, 0.0265, Dial.Rpm, Dial.Temp, Dial.Flow);
                    return new CockpitPlan(Shell.Deck, 1.05, g, Grip.Yoke, rgb(0.62, 0.62, 0.60), false, 0);
                // Pale grey, a green screen in front of each pilot, thirty-two engine dials with the eight fire handles over them.
                case "hb":
                    foreach (double u in new[] { 0.0, 2 * mid })
                    {
                        g.Add(new Gauge(Dial.GreenScreen, u + 0.020, 0.112, 0.090));
                        g.Add(new Gauge(Dial.Attitude, u - 0.142, 0.080, 0.054));
                        g.Add(new Gauge(Dial.Compass, u - 0.142, 0.200, 0.054));
                        g.Add(new Gauge(Dial.Airspeed, u - 0.250, 0.078, 0.047));
                        g.Add(new Gauge(Dial.Mach, u - 0.250, 0.186, 0.047));
                        g.Add(new Gauge(Dial.Altitude, u + 0.172, 0.080, 0.048));
                        g.Add(new Gauge(Dial.Climb, u + 0.172, 0.188, 0.048));
                        g.Add(new Gauge(Dial.Load, u - 0.030, 0.260, 0.042));
                        g.Add(new Gauge(Dial.Alpha, u + 0.070, 0.260, 0.042));
                    }
                    g.Add(new Gauge(Dial.Fire, mid, 0.044, 0.195, 0.022));
                    g.Add(new Gauge(Dial.Captions, mid - 0.055, 0.302, 0.130, 0.024));
                    g.Add(new Gauge(Dial.Fuel, mid + 0.135, 0.312, 0.042));
                    g.Add(new Gauge(Dial.Gear, -0.345, 0.090, 0.034));
                    Engines(g, 8, mid, 0.098, 0.0215, Dial.Thrust, Dial.Rpm, Dial.Temp, Dial.Flow);
                    return new CockpitPlan(Shell.Deck, 1.08, g, Grip.Yoke, rgb(0.72, 0.72, 0.70), false, 0);
                // White under a round top, black dials: how hard the air pushes, height and speed by the inertial platform.
                case "rp":
                    g.Add(new Gauge(Dial.Clock, 0.0, -0.002, 0.026));
                    g.Add(new Gauge(Dial.Attitude, 0.0, 0.108, 0.066));
                    g.Add(new Gauge(Dial.Compass, 0.0, 0.248, 0.058));
                    g.Add(new Gauge(Dial.Alpha, -0.132, 0.092, 0.046));
                    g.Add(new Gauge(Dial.Mach, -0.132, 0.198, 0.046));
                    g.Add(new Gauge(Dial.Pressure, 0.132, 0.092, 0.046));
                    g.Add(new Gauge(Dial.Climb, 0.132, 0.198, 0.046));
                    g.Add(new Gauge(Dial.Airspeed, -0.236, 0.122, 0.046));
                    g.Add(new Gauge(Dial.Altitude, -0.236, 0.226, 0.046));
                    g.Add(new Gauge(Dial.Height, 0.236, 0.122, 0.046));
                    g.Add(new Gauge(Dial.Velocity, 0.236, 0.226, 0.046));
                    g.Add(new Gauge(Dial.Load, -0.120, 0.298, 0.042));
                    g.Add(new Gauge(Dial.Thrust, 0.105, 0.296, 0.034));
                    g.Add(new Gauge(Dial.Fuel, 0.182, 0.312, 0.034));
                    g.Add(new Gauge(Dial.Gear, -0.322, 0.185, 0.030));
                    g.Add(new Gauge(Dial.Captions, 0.322, 0.215, 0.030, 0.075));
                    return new CockpitPlan(Shell.Framed, 0.38, g, Grip.Stick, rgb(0.70, 0.70, 0.68), true, 0.035);
                default: throw new ArgumentException("No cockpit for " + spec.id);
            }
        }

        // ---- Dials ---------------------------------------------------------------------------------

        /// <summary>What a round dial reads: from lo to hi over the angles from to to.</summary>
        private sealed class Scale
        {
            public readonly double lo, hi, from, to;
            public Scale(double lo, double hi, double from = -2.4, double to = 2.4) { this.lo = lo; this.hi = hi; this.from = from; this.to = to; }
            public double Angle(double v) => from + (to - from) * M.Clamp((v - lo) / (hi - lo), -0.01, 1.01);
        }

        private static Scale ScaleOf(AircraftSpec spec, Dial d)
        {
            switch (d)
            {
                case Dial.Airspeed: return new Scale(0, Math.Ceiling(spec.maxEquivalentKt * 1.1 / 100) * 100);
                case Dial.Mach: return new Scale(0, spec.maxMach < 1.5 ? 1.4 : Math.Ceiling(spec.maxMach + 0.2));
                case Dial.Climb: return new Scale(-6000, 6000, -Math.PI / 2 - 2.6, -Math.PI / 2 + 2.6);
                case Dial.Load: return new Scale(-2, Math.Ceiling(spec.maxLoadFactor) + 1);
                case Dial.Alpha: return new Scale(-5, 25);
                case Dial.Rpm: return new Scale(0, 110);
                case Dial.Temp: return new Scale(0, 1000);
                case Dial.Thrust: case Dial.Flow: case Dial.Fuel: return new Scale(0, 100);
                case Dial.Sweep: return new Scale(0, 80);
                case Dial.Pressure: return new Scale(0, 2500);
                case Dial.Height: return new Scale(0, 400);
                case Dial.Velocity: return new Scale(0, 7);
                case Dial.Clock: return new Scale(0, 60, 0, 2 * Math.PI);
                default: return null;
            }
        }

        private double Value(Dial d, Telemetry t)
        {
            switch (d)
            {
                case Dial.Airspeed: return t.calibratedKt;
                case Dial.Mach: return t.mach;
                case Dial.Climb: return t.verticalSpeedFpm;
                case Dial.Load: return t.loadFactor;
                case Dial.Alpha: return t.alphaDeg;
                case Dial.Thrust: return Thrust(t);
                case Dial.Fuel: return 100 * t.fuelKg / t.fuelCapacityKg;
                // The simulator has no turbines to ask, so these follow the throttle and the fuel really burnt.
                case Dial.Rpm: return t.flameout ? 12 : 62 + 38 * Dry(t);
                case Dial.Temp: return t.flameout ? 90 : 380 + 420 * Dry(t) + 80 * t.afterburner;
                case Dial.Flow: return 100 * t.fuelKg / t.enduranceS / (spec.tsfcWet * spec.thrustWetN);
                case Dial.Sweep: return spec.sweep == null ? 0 : spec.sweep.forwardDeg + (spec.sweep.aftDeg - spec.sweep.forwardDeg) * t.wingSweep;
                // Pounds a square foot, thousands of feet, thousands of feet a second: what its pilots flew by.
                case Dial.Pressure: { double v = t.equivalentKt * 0.514444; return 0.5 * 1.225 * v * v / 47.88; }
                case Dial.Height: return t.altitudeFt / 1000;
                case Dial.Velocity: return t.trueKt * 1.68781 / 1000;
                case Dial.Clock: return t.timeS % 60;
                default: return 0;
            }
        }

        /// <summary>How far up its range without afterburner the throttle is, 0 to 1.</summary>
        private static double Dry(Telemetry t) => M.Clamp01(t.throttle / PilotInput.AfterburnerStart);
        /// <summary>Percent of the most the engines give at sea level.</summary>
        private double Thrust(Telemetry t) => M.Clamp(100 * t.thrustN / spec.thrustWetN, 0, 130);

        private static readonly string[] Captions = {
            "STALL", "OVER G", "SPEED", "FUEL LO", "ENG OUT", "GEAR", "BRAKE", "AIRBRK", "BURNER", "FLAPS", "THRUST", "DROP",
            "OIL P", "HYD 1", "HYD 2", "GEN 1", "GEN 2", "BLEED", "CABIN", "OXY", "ICE", "DOOR", "TRIM", "PITOT", "BATT", "AC BUS", "DC BUS", "APU", "RADAR", "ANTISKD" };
        private const int Lights = 12;

        /// <summary>What light number i shows: null when it is out.</summary>
        private Color32? Alight(int i, Telemetry t)
        {
            switch (i)
            {
                case 0: return t.stallWarning ? red : (Color32?)null;
                case 1: return t.loadFactor > spec.maxLoadFactor ? red : (Color32?)null;
                case 2: return t.equivalentKt > spec.maxEquivalentKt || t.mach > spec.maxMach ? red : (Color32?)null;
                case 3: return t.fuelKg < 0.15 * t.fuelCapacityKg ? amber : (Color32?)null;
                case 4: return t.flameout ? red : (Color32?)null;
                case 5: return t.gearPosition > 0 && t.gearPosition < 1 ? red : (Color32?)null;
                case 6: return t.brakes ? amber : (Color32?)null;
                case 7: return t.speedBrakePosition > 0.02 ? amber : (Color32?)null;
                case 8: return t.afterburner > 0.05 ? green : (Color32?)null;
                case 9: return t.flapPosition > 0.02 ? green : (Color32?)null;
                case 10: return t.reactionControl ? amber : (Color32?)null;
                case 11: return t.canDrop ? green : (Color32?)null;
                default: return null;
            }
        }

        private static readonly Dial[] TapeDials = { Dial.Rpm, Dial.Temp, Dial.Flow };
        private static readonly double[] Legs = { 0.0, -0.35, -0.5, 0.45, 0.5, 0.45 };
        private static readonly double[] Square = { -1, -1, 1, -1, 1, 1, -1, 1 };
        private static readonly double[] Circle = Round();
        private static double[] Round()
        {
            var c = new double[56];
            for (int i = 0; i < 28; i++) { double a = 2 * Math.PI * i / 28; c[2 * i] = Math.Sin(a); c[2 * i + 1] = -Math.Cos(a); }
            return c;
        }

        private void Show(Telemetry t, Gauge g)
        {
            double r = g.r;
            pen.At(g.u, g.v);
            pen.lift = 0.006;
            switch (g.dial)
            {
                case Dial.Attitude:
                    Attitude(t, Circle, r * 0.92, g);
                    pen.lift = 0.009;
                    pen.At(g.u, g.v);
                    for (int deg = -60; deg <= 60; deg += 30) pen.Ray(M.Rad(deg), r * 0.92, r * 1.02, r * 0.05, white);
                    pen.At(g.u, g.v, -M.Rad(t.rollDeg));
                    pen.Tri(0, -r * 0.90, -r * 0.09, -r * 0.72, r * 0.09, -r * 0.72, white);
                    break;
                case Dial.Compass: Compass(t, g.u, g.v, r * 0.95, faint); break;
                case Dial.Altitude:
                {
                    double ft = Math.Max(t.altitudeFt, 0);
                    pen.Box(-r * 0.42, r * 0.17, r * 0.42, r * 0.47, dark);
                    pen.lift = 0.007;
                    pen.Text(((int)(ft / 10) * 10).ToString(), r * 0.36, r * 0.32, r * 0.19, white, 1);
                    pen.Ray(2 * Math.PI * (ft % 100000) / 100000, 0, r * 0.45, r * 0.09, white, r * 0.05);
                    pen.lift = 0.008;
                    pen.Ray(2 * Math.PI * (ft % 1000) / 1000, -r * 0.15, r * 0.88, r * 0.06, white, r * 0.02);
                    pen.Ring(0, r * 0.08, bezel, segments: 10);
                    break;
                }
                case Dial.Gear:
                    for (int i = 0; i < 6; i += 2)
                    {
                        // One lamp a leg: green locked down, red on the way, out when up.
                        pen.At(g.u + Legs[i] * r, g.v + Legs[i + 1] * r);
                        pen.Ring(0, r * 0.22, t.gearPosition >= 1 ? green : t.gearPosition <= 0 ? shut : red, segments: 12);
                    }
                    break;
                case Dial.Captions:
                {
                    int across = Math.Max(1, Whole(g.r / 0.0225)), down = Math.Max(1, Whole(g.h / 0.0085));
                    for (int i = 0; i < Math.Min(across * down, Lights); i++)
                    {
                        var c = Alight(i, t);
                        if (c == null) continue;
                        double w = g.r / across * 0.92, h = g.h / down * 0.88;
                        pen.At(g.u + g.r * ((2 * (i % across) + 1.0) / across - 1), g.v + g.h * ((2 * (i / across) + 1.0) / down - 1));
                        pen.lift = 0.006;
                        pen.Box(-w, -h, w, h, c.Value);
                        pen.lift = 0.007;
                        pen.Text(Captions[i], 0, 0, Math.Min(h * 1.05, w * 1.72 * 6 / (Captions[i].Length * 5.6 - 1.6)), ink);
                    }
                    break;
                }
                case Dial.SpeedTape: Tape(g, t.calibratedKt, 10, 5); break;
                case Dial.HeightTape: Tape(g, t.altitudeFt, 100, 5); break;
                case Dial.EngineTapes:
                {
                    int n = spec.engineCount;
                    for (int group = 0; group < 3; group++)
                    {
                        var s = scales[(int)TapeDials[group]];
                        double part = M.Clamp01((Value(TapeDials[group], t) - s.lo) / (s.hi - s.lo));
                        for (int i = 0; i < n; i++)
                        {
                            double u = g.r * ((group - 1) * 0.66 + (i - (n - 1) / 2.0) * 0.54 / n), wide = g.r * 0.15 / n;
                            pen.Box(u - wide, g.h * (0.86 - 1.56 * part), u + wide, g.h * 0.86, white);
                        }
                    }
                    break;
                }
                case Dial.Figures:
                {
                    // Three plain figures: the fighter's are pale green, the Mach 3 jet's red.
                    var col = spec.id == "asf" ? green : red;
                    double h = g.h * 0.44;
                    for (int i = 0; i < 3; i++)
                    {
                        double v = g.h * (i - 1) * 0.62;
                        string value = i == 0 ? F("{0:0}", t.calibratedKt) : i == 1 ? F("{0:0}", t.altitudeFt) : F("{0:0.00}", t.mach);
                        pen.Text(i == 0 ? "KT" : i == 1 ? "FT" : "M", -r * 0.92, v, Math.Min(h * 0.72, r * 0.22), faint, -1);
                        pen.Text(value, r * 0.92, v, Math.Min(h, r * 1.30 * 6 / (value.Length * 5.6)), col, 1);
                    }
                    break;
                }
                case Dial.Switches: case Dial.Keys: case Dial.Fire: break;
                case Dial.GreenScreen: GreenScreen(t, g); break;
                case Dial.FlightScreen: FlightScreen(t, g); break;
                case Dial.MapScreen: MapScreen(t, g); break;
                case Dial.EngineScreen: EngineScreen(t, g); break;
                case Dial.SystemsScreen: if (fighter) Shape(t, g); else SystemsScreen(t, g); break;
                default:
                {
                    var s = scales[(int)g.dial];
                    if (s == null) break;
                    pen.Ray(s.Angle(Value(g.dial, t)), -r * 0.18, r * 0.86, r * 0.07, white, r * 0.02);
                    pen.lift = 0.007;
                    pen.Ring(0, r * 0.10, bezel, segments: 10);
                    break;
                }
            }
        }

        /// <summary>A strip of figures that runs past a fixed mark, one line every step and a figure every so many lines.</summary>
        private void Tape(Gauge g, double value, double step, int every)
        {
            double gap = g.h / 8.5;
            int first = (int)Math.Ceiling(value / step - 7.4);
            for (int i = first; i <= first + 14; i++)
            {
                double v = (value / step - i) * gap;
                if (Math.Abs(v) > g.h * 0.88 || i < 0) continue;
                pen.Line(g.r * 0.95, v, g.r * (i % every == 0 ? 0.55 : 0.72), v, 0.0011, white);
                if (i % every != 0 || Math.Abs(v) <= g.h * 0.16) continue;
                string s = Whole(i * step).ToString();
                pen.Text(s, g.r * 0.46, v, Math.Min(g.r * 0.30, g.r * 1.36 * 6 / (s.Length * 5.6)), white, 1);
            }
            pen.lift = 0.007;
            pen.Box(-g.r, -g.h * 0.11, g.r, g.h * 0.11, dark);
            pen.Frame(-g.r, -g.h * 0.11, g.r, g.h * 0.11, 0.0011, amber);
            pen.lift = 0.008;
            string now = Whole(value).ToString();
            pen.Text(now, g.r * 0.88, 0, Math.Min(g.h * 0.13, g.r * 1.70 * 6 / (now.Length * 5.6)), white, 1);
        }

        private static string Heading(Telemetry t) => F("{0:000}", Whole(t.headingDeg) % 360);

        /// <summary>A television picture in one colour: the horizon, height, speed and heading, as on the heavy bomber.</summary>
        private void GreenScreen(Telemetry t, Gauge g)
        {
            double r = g.r, roll = -M.Rad(t.rollDeg);
            pen.lift = 0.0045;
            pen.Box(-r * 0.96, -r * 0.96, r * 0.96, r * 0.96, phosphorDark);
            pen.lift = 0.0055;
            pen.Below(Square, r * 0.96, M.Clamp(t.pitchDeg * r / 30, -r * 0.90, r * 0.90), roll, phosphorGround);
            pen.lift = 0.0065;
            pen.At(g.u, g.v, roll);
            for (int deg = -90; deg <= 90; deg += 10)
            {
                double v = (t.pitchDeg - deg) * r / 30;
                if (Math.Abs(v) > r * 0.55) continue;
                double u = deg == 0 ? r * 0.66 : r * 0.24;
                pen.Line(-u, v, -r * 0.10, v, r * 0.018, phosphor); pen.Line(r * 0.10, v, u, v, r * 0.018, phosphor);
            }
            pen.At(g.u, g.v);
            pen.Frame(-r * 0.045, -r * 0.045, r * 0.045, r * 0.045, r * 0.016, phosphor);
            double h = r * 0.14;
            pen.Text(Whole(t.calibratedKt).ToString(), -r * 0.88, -r * 0.82, h, phosphor, -1);
            pen.Text(Heading(t), 0, -r * 0.82, h, phosphor);
            pen.Text(Whole(t.altitudeFt).ToString(), r * 0.88, -r * 0.82, h, phosphor, 1);
            pen.Text(F("M{0:0.00}", t.mach), -r * 0.88, r * 0.82, h * 0.85, phosphor, -1);
            var (turn, away) = Home(t);
            pen.Text(F("{0:0}", away / 1852), r * 0.88, r * 0.82, h * 0.85, phosphor, 1);
            // A mark along the bottom towards the airfield, at the edge when it is off to the side.
            double aside = M.Clamp(Math.Atan2(Math.Sin(turn), Math.Cos(turn)) / (Math.PI / 4), -1, 1) * r * 0.80;
            pen.Tri(aside, r * 0.56, aside - r * 0.05, r * 0.66, aside + r * 0.05, r * 0.66, phosphor);
        }

        /// <summary>Sky over ground in a shape size times outline, with a pitch ladder; 30 degrees from the middle to the edge.</summary>
        private void Attitude(Telemetry t, double[] outline, double size, Gauge g)
        {
            double roll = -M.Rad(t.rollDeg), perDeg = size / 30;
            pen.At(g.u, g.v);
            pen.Below(outline, size, -9, 0, sky);
            pen.lift += 0.001;
            // Nose up, and the horizon goes down the picture.
            pen.Below(outline, size, M.Clamp(t.pitchDeg * perDeg, -size * 0.88, size * 0.88), roll, earth);
            pen.lift += 0.001;
            pen.At(g.u, g.v, roll);
            for (int deg = -90; deg <= 90; deg += 5)
            {
                double v = (t.pitchDeg - deg) * perDeg;
                if (Math.Abs(v) > size * 0.80) continue;
                double u = Math.Min(deg == 0 ? size : deg % 10 == 0 ? size * 0.34 : size * 0.16, Math.Sqrt(size * size * 0.88 - v * v));
                pen.Line(-u, v, u, v, size * 0.022, white);
            }
            pen.lift += 0.0006;
            pen.At(g.u, g.v);
            // The aircraft: fixed, while the world moves behind it.
            for (int s = -1; s <= 1; s += 2) { pen.Line(s * size * 0.62, 0, s * size * 0.24, 0, size * 0.055, amber); pen.Line(s * size * 0.24, 0, s * size * 0.12, size * 0.13, size * 0.045, amber); }
            pen.Box(-size * 0.03, -size * 0.03, size * 0.03, size * 0.03, amber);
        }

        private static readonly string[] Points = { "N", "3", "6", "E", "12", "15", "S", "21", "24", "W", "30", "33" };

        /// <summary>Which way the airfield is from the nose, radians clockwise, and how far, metres.</summary>
        private static (double turn, double away) Home(Telemetry t)
        {
            double n = FlightSim.RunwayLengthM / 2 - t.position.x, e = -t.position.y;
            return (Math.Atan2(e, n) - M.Rad(t.headingDeg), M.Hypot(n, e));
        }

        /// <summary>A compass card that turns under a fixed mark, with a hand to the airfield.</summary>
        private void Compass(Telemetry t, double u, double v, double r, Color32 marks)
        {
            double low = pen.lift;
            for (int i = 0; i < 36; i++)
            {
                double a = M.Rad(i * 10 - t.headingDeg);
                pen.At(u, v);
                pen.Ray(a, r * (i % 3 == 0 ? 0.82 : 0.89), r * 0.97, r * 0.022, i % 3 == 0 ? white : marks);
                if (i % 3 != 0) continue;
                pen.At(u + r * 0.68 * Math.Sin(a), v - r * 0.68 * Math.Cos(a), a);
                pen.Text(Points[i / 3], 0, 0, r * 0.17, white);
            }
            pen.lift = low + 0.001;
            pen.At(u, v, Home(t).turn);
            pen.Line(0, r * 0.50, 0, -r * 0.38, r * 0.045, cyan);
            pen.Tri(0, -r * 0.56, -r * 0.09, -r * 0.36, r * 0.09, -r * 0.36, cyan);
            pen.lift = low + 0.002;
            pen.At(u, v);
            pen.Line(0, -r * 1.0, 0, -r * 0.80, r * 0.05, amber);
            pen.Line(0, -r * 0.14, 0, r * 0.20, r * 0.05, amber);
            pen.Line(-r * 0.16, 0, r * 0.16, 0, r * 0.05, amber);
            pen.Line(-r * 0.07, r * 0.17, r * 0.07, r * 0.17, r * 0.04, amber);
        }

        /// <summary>A tall screen has a square picture at its top and rows of figures under it: this is the square.</summary>
        private static Gauge SquareOf(Gauge g) => g.h > g.r * 1.2 ? new Gauge(g.dial, g.u, g.v - g.h + g.r, g.r) : g;

        private static string Flaps(Telemetry t) => t.flapPosition < 0.02 ? "UP" : F("{0:0}%", 100 * t.flapPosition);
        private static string RadarHeight(Telemetry t) => t.heightAboveGroundM < 1524 ? F("{0:0}", t.heightAboveGroundM / 0.3048) : "----";
        private static string Climbing(Telemetry t) => F("{0:+0;-0;+0}", Whole(t.verticalSpeedFpm / 100) * 100);

        private void FlightScreen(Telemetry t, Gauge whole)
        {
            var g = SquareOf(whole);
            double r = g.r;
            if (g != whole)
            {
                pen.At(g.u, g.v);
                Row(r, 1.18, "G", F("{0:0.0}", t.loadFactor), white);
                Row(r, 1.40, "ALPHA", F("{0:0}", t.alphaDeg), t.stallWarning ? red : white);
                Row(r, 1.62, "FLAPS", Flaps(t), t.flapPosition < 0.02 ? white : green);
                Row(r, 1.84, "RADAR", RadarHeight(t), white);
            }
            Attitude(t, Square, r * 0.98, g);
            pen.At(g.u, g.v);
            pen.lift = 0.0094;
            pen.Box(-r * 0.98, -r * 0.13, -r * 0.52, r * 0.13, screen); pen.Box(r * 0.42, -r * 0.13, r * 0.98, r * 0.13, screen);
            pen.Box(-r * 0.24, -r * 0.98, r * 0.24, -r * 0.74, screen);
            pen.Box(-r * 0.98, r * 0.76, r * 0.98, r * 0.98, screen);
            pen.lift = 0.0100;
            double h = r * 0.17;
            pen.Text(Whole(t.calibratedKt).ToString(), -r * 0.56, 0, h, white, 1);
            pen.Text(Whole(t.altitudeFt).ToString(), r * 0.95, 0, t.altitudeFt > 99999 ? h * 0.8 : h, white, 1);
            pen.Text(Heading(t), 0, -r * 0.86, h, white);
            pen.Text(F("M{0:0.00}", t.mach), -r * 0.92, r * 0.87, h * 0.85, green, -1);
            pen.Text(Climbing(t), r * 0.92, r * 0.87, h * 0.85, green, 1);
        }

        private static readonly int[] Ranges = { 5, 10, 20, 40, 80, 160, 320, 640 };

        private void MapScreen(Telemetry t, Gauge whole)
        {
            var g = SquareOf(whole);
            double r = g.r;
            if (g != whole)
            {
                pen.At(g.u, g.v);
                Row(r, 1.18, "TAS", F("{0:0}", t.trueKt), white);
                Row(r, 1.40, "TRACK", F("{0:000}", M.FloorMod(Whole(M.Deg(Math.Atan2(t.velocity.y, t.velocity.x))), 360)), white);
                Row(r, 1.62, "FUEL", F("{0:0}", t.fuelKg), t.fuelKg < 0.15 * t.fuelCapacityKg ? amber : white);
                Row(r, 1.84, "MINUTES", t.enduranceS < 59940 ? F("{0:0}", t.enduranceS / 60) : "----", white);
            }
            double rose = r * 0.80, v0 = g.v + r * 0.08;
            Compass(t, g.u, v0, rose, faint);
            var (turn, away) = Home(t);
            // The smallest range that has the airfield on the map.
            double nm = away / 1852;
            int range = Ranges[Ranges.Length - 1];
            foreach (int k in Ranges) if (k > nm) { range = k; break; }
            pen.At(g.u, v0);
            pen.lift = 0.006;
            pen.Ring(rose * 0.40, rose * 0.415, faint);
            // The runway, north and south, where it is on the map.
            double out_ = rose * 0.80 * Math.Min(nm / range, 1);
            pen.At(g.u + out_ * Math.Sin(turn), v0 - out_ * Math.Cos(turn), -M.Rad(t.headingDeg));
            pen.lift = 0.009;
            pen.Box(-r * 0.03, -r * 0.09, r * 0.03, r * 0.09, green);
            if (fighter) Contacts(t, g.u, v0, rose * 0.80 / (range * 1852.0), rose * 0.80);
            pen.At(g.u, g.v);
            double h = r * 0.125;
            pen.Box(-r * 0.20, -r * 0.98, r * 0.20, -r * 0.80, screen);
            pen.lift = 0.0095;
            pen.Text(Heading(t), 0, -r * 0.88, h, white);
            pen.Text("HOME", -r * 0.94, -r * 0.88, h * 0.8, cyan, -1);
            pen.Text(F(nm < 100 ? "{0:0.0}" : "{0:0}", nm), -r * 0.94, -r * 0.70, h, cyan, -1);
            pen.Text("RNG", r * 0.94, -r * 0.88, h * 0.8, faint, 1);
            pen.Text(range.ToString(), r * 0.94, -r * 0.70, h, white, 1);
            pen.Text("GS", -r * 0.94, r * 0.72, h * 0.8, faint, -1);
            pen.Text(Whole(t.groundKt).ToString(), -r * 0.94, r * 0.89, h, white, -1);
            // The wind up here: where it is from over how strong it is.
            double wind = M.Hypot(t.wind.x, t.wind.y) * 1.943844;
            if (wind <= 0.5) return;
            pen.Text("WIND", r * 0.94, r * 0.72, h * 0.8, faint, 1);
            pen.Text(F("{0:000}/{1:00}", M.FloorMod(Whole(M.Deg(Math.Atan2(-t.wind.y, -t.wind.x))), 360), Whole(wind)), r * 0.94, r * 0.89, h, white, 1);
        }

        /// <summary>The others around, as arrowheads that point where they go: green traffic, red opponents. A diamond is the next ring.</summary>
        private void Contacts(Telemetry t, double u, double v, double scale, double reach)
        {
            double own = M.Rad(t.headingDeg);
            (double u, double v)? Spot(Vec3 at, bool hold)
            {
                double n = at.x - t.position.x, e = at.y - t.position.y, away = M.Hypot(n, e) * scale;
                if (away > reach) { if (!hold) return null; away = reach; }
                double a = Math.Atan2(e, n) - own;
                return (u + away * Math.Sin(a), v - away * Math.Cos(a));
            }
            pen.lift = 0.0092;
            foreach (var (at, heading, foe) in Around)
            {
                var p = Spot(at, foe);
                if (p == null) continue;
                pen.At(p.Value.u, p.Value.v, heading - own);
                pen.Tri(0, -reach * 0.095, -reach * 0.06, reach * 0.055, reach * 0.06, reach * 0.055, foe ? red : green);
            }
            if (Next == null) return;
            var q = Spot(Next.Value, true).Value;
            pen.At(q.u, q.v, Math.PI / 4);
            pen.Frame(-reach * 0.06, -reach * 0.06, reach * 0.06, reach * 0.06, reach * 0.022, amber);
        }

        private void EngineScreen(Telemetry t, Gauge g)
        {
            double r = g.r, h = r * 0.15, power = Thrust(t);
            pen.Text("THRUST", 0, -r * 0.86, h * 0.8, faint);
            int n = spec.engineCount;
            double room = r * 1.7 / n;
            for (int i = 0; i < n; i++)
            {
                pen.At(g.u + (i + 0.5 - n / 2.0) * room, g.v - r * 0.36);
                double rad = Math.Min(room * 0.40, r * 0.36);
                pen.Ring(rad * 0.86, rad, faint, -2.2, 2.2);
                pen.Ring(rad * 0.62, rad * 0.84, t.afterburner > 0.05 ? amber : green, -2.2, -2.2 + 4.4 * Math.Min(power / 100, 1));
                pen.Text(Whole(power).ToString(), 0, rad * 0.62, Math.Max(rad * 0.42, h * 0.7), white);
            }
            pen.At(g.u, g.v);
            Row(r, 0.24, "FUEL", F("{0:0}", t.fuelKg), t.fuelKg < 0.15 * t.fuelCapacityKg ? amber : white);
            pen.Frame(-r * 0.90, r * 0.38, r * 0.90, r * 0.50, r * 0.012, faint);
            pen.Box(-r * 0.88, r * 0.40, -r * 0.88 + r * 1.76 * M.Clamp01(t.fuelKg / t.fuelCapacityKg), r * 0.48, green);
            Row(r, 0.68, "BURNER", t.afterburner > 0.05 ? "ON" : "OFF", t.afterburner > 0.05 ? amber : white);
            Row(r, 0.88, "MACH", F("{0:0.00}", t.mach), white);
        }

        private void SystemsScreen(Telemetry t, Gauge g)
        {
            double r = g.r;
            Row(r, -0.84, "GEAR", t.gearPosition >= 1 ? "DOWN" : t.gearPosition <= 0 ? "UP" : "MOVING", t.gearPosition >= 1 ? green : t.gearPosition <= 0 ? white : amber);
            Row(r, -0.60, "FLAPS", Flaps(t), t.flapPosition < 0.02 ? white : green);
            Row(r, -0.36, "BRAKE", t.brakes ? "ON" : "OFF", t.brakes ? amber : white);
            Row(r, -0.12, "AIRBRK", t.speedBrakePosition > 0.02 ? "OUT" : "IN", t.speedBrakePosition > 0.02 ? amber : white);
            Row(r, 0.16, "G", F("{0:0.0}", t.loadFactor), t.loadFactor > spec.maxLoadFactor ? red : white);
            Row(r, 0.40, "ALPHA", F("{0:0}", t.alphaDeg), t.stallWarning ? red : white);
            Row(r, 0.64, "CLIMB", Climbing(t), white);
            Row(r, 0.88, "RADAR", RadarHeight(t), white);
        }

        /// <summary>Half of the fighter from above, nose up, as shares of the screen: forward and right.</summary>
        private static readonly double[][] Halves =
        {
            new[] { 0.90, 0.0, 0.62, 0.075, 0.46, 0.13, 0.40, 0.13, 0.36, 0.20, 0.16, 0.20, -0.44, 0.20, -0.44, 0.0 },
            new[] { 0.16, 0.20, -0.20, 0.66, -0.30, 0.66, -0.30, 0.20 },
        };

        /// <summary>
        /// The fighter's own shape seen from above, with every surface that moves in amber when it is
        /// away from its place, the wheels as lamps, and what is set under it.
        /// </summary>
        private void Shape(Telemetry t, Gauge g)
        {
            double r = g.r, k = r * 0.86, up = r * 0.10;
            var body = Lit(0.13, 0.17, 0.19);
            void Piece(double[] q, Color32 c)
            {
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 2; i + 3 < q.Length; i += 2)
                        pen.Tri(s * q[1] * k, -q[0] * k - up, s * q[i + 1] * k, -q[i] * k - up, s * q[i + 3] * k, -q[i + 2] * k - up, c);
            }
            foreach (var h in Halves) Piece(h, body);
            pen.lift += 0.0006;
            for (int s = -1; s <= 1; s += 2)
                foreach (var h in Halves)
                    for (int i = 0; i + 3 < h.Length; i += 2)
                        if (h[i + 1] > 0.001 || h[i + 3] > 0.001) pen.Line(s * h[i + 1] * k, -h[i] * k - up, s * h[i + 3] * k, -h[i + 2] * k - up, r * 0.014, faint);
            Color32 Moved(double a) => Math.Abs(a) > 0.03 ? amber : green;
            double pitch = t.elevatorRad / spec.elevatorMax, roll = t.aileronRad / spec.aileronMax, yaw = t.rudderRad / spec.rudderMax;
            for (int s = -1; s <= 1; s += 2)
            {
                // Tailplanes, flaps, ailerons, fins: a bar each.
                pen.Tri(s * 0.20 * k, 0.42 * k - up, s * 0.46 * k, 0.62 * k - up, s * 0.20 * k, 0.66 * k - up, Moved(pitch));
                pen.Box(s < 0 ? -0.42 * k : 0.22 * k, 0.32 * k - up, s < 0 ? -0.22 * k : 0.42 * k, 0.38 * k - up, t.flapPosition > 0.02 ? amber : green);
                pen.Box(s < 0 ? -0.64 * k : 0.45 * k, 0.32 * k - up, s < 0 ? -0.45 * k : 0.64 * k, 0.38 * k - up, Moved(roll));
                pen.Line(s * 0.13 * k, 0.24 * k - up, s * 0.16 * k, 0.42 * k - up, r * 0.045, Moved(yaw));
            }
            if (t.speedBrakePosition > 0.02) pen.Box(-0.07 * k, -0.02 * k - up, 0.07 * k, 0.14 * k - up, amber);
            var lamp = t.gearPosition >= 1 ? green : t.gearPosition <= 0 ? shut : red;
            double[] wheels = { 0, -0.44, -0.13, 0.12, 0.13, 0.12 };
            for (int i = 0; i < 6; i += 2) pen.Box((wheels[i] - 0.035) * k, (wheels[i + 1] - 0.055) * k - up, (wheels[i] + 0.035) * k, (wheels[i + 1] + 0.055) * k - up, lamp);
            double h1 = r * 0.115;
            void Say(double u, double v, string name, string value, Color32 c, int align)
            {
                pen.Text(name, u * r, v * r, h1 * 0.80, faint, align);
                pen.Text(value, u * r, (v + 0.19) * r, h1, c, align);
            }
            Say(-0.93, -0.86, "GEAR", t.gearPosition >= 1 ? "DOWN" : t.gearPosition <= 0 ? "UP" : "MOVING", t.gearPosition >= 1 ? green : t.gearPosition <= 0 ? white : amber, -1);
            Say(0.93, -0.86, "FLAPS", Flaps(t), t.flapPosition < 0.02 ? white : green, 1);
            Say(-0.93, 0.70, "BRAKE", t.brakes ? "ON" : "OFF", t.brakes ? amber : white, -1);
            Say(0.93, 0.70, "AIRBRK", t.speedBrakePosition > 0.02 ? "OUT" : "IN", t.speedBrakePosition > 0.02 ? amber : white, 1);
            pen.Text("G", -0.18 * r, 0.89 * r, h1 * 0.80, faint); pen.Text(F("{0:0.0}", t.loadFactor), 0.05 * r, 0.89 * r, h1, t.loadFactor > spec.maxLoadFactor ? red : white);
        }

        private void Row(double r, double v, string name, string value, Color32 col)
        {
            pen.Text(name, -r * 0.92, r * v, r * 0.125, faint, -1);
            pen.Text(value, r * 0.92, r * v, r * 0.145, col, 1);
        }

        // ---- Stick and throttle ----------------------------------------------------------------------

        private void Stick(Vec3 foot, double high, double back, double side)
        {
            var top = foot + new Vec3(-back, side, -high);
            if (fighter)
            {
                Handle(top, (top - foot).Normalized());
                pen.Tube(foot, top, 0.011, 0.011, bezel);
                return;
            }
            pen.Bar(foot, top, 0.010, bezel);
            pen.Bar(top, top + (top - foot).Normalized() * 0.11, 0.019, black);
        }

        /// <summary>The fighter's stick: a grip shaped to a hand, leaning forward, with a trigger, a hat and two buttons.</summary>
        private void Handle(Vec3 at, Vec3 up)
        {
            var fore = (Vec3.X - up * Vec3.X.Dot(up)).Normalized();
            Vec3 On(double f, double u, double y = 0) => at + fore * f + up * u + new Vec3(0, y, 0);
            pen.Tube(On(0, -0.004), On(0, 0.008), 0.024, 0.026, black, 14);
            pen.Tube(On(0, 0.008), On(0.004, 0.040), 0.019, 0.0165, black, 14);
            pen.Tube(On(0.004, 0.040), On(0.012, 0.085), 0.0165, 0.0190, black, 14);
            pen.Tube(On(0.012, 0.085), On(0.018, 0.112), 0.0190, 0.0215, black, 14);
            pen.Tube(On(0.018, 0.112), On(0.016, 0.124), 0.0215, 0.0130, black, 14);
            pen.Tube(On(0.030, 0.088), On(0.034, 0.068), 0.0045, 0.0030, bezel, 8);
            pen.Tube(On(0.004, 0.122), On(0.001, 0.131), 0.0050, 0.0062, bezel, 10);
            pen.Tube(On(0.018, 0.122, 0.011), On(0.018, 0.128, 0.011), 0.0040, 0.0038, Rgb(0.45, 0.07, 0.05, 0.2), 8);
            pen.Tube(On(0.018, 0.122, -0.011), On(0.018, 0.128, -0.011), 0.0040, 0.0038, bezel, 8);
        }

        /// <summary>The fighter's two throttles, side by side, on arms that swing in the slide.</summary>
        private void Throttles(Vec3 foot, double lean)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                var at = foot + new Vec3(0, s * 0.013, 0.012);
                var top = at + new Vec3(Math.Sin(lean), 0, -Math.Cos(lean)) * 0.112;
                pen.Tube(at, top, 0.0050, 0.0050, bezel, 8);
                var side = new Vec3(0, s * 0.0105, 0);
                pen.Tube(top + side + new Vec3(-0.036, 0, 0.007), top + side + new Vec3(-0.012, 0, -0.002), 0.0110, 0.0150, black, 12);
                pen.Tube(top + side + new Vec3(-0.012, 0, -0.002), top + side + new Vec3(0.030, 0, 0.000), 0.0150, 0.0140, black, 12);
                pen.Tube(top + side + new Vec3(0.030, 0, 0.000), top + side + new Vec3(0.040, 0, 0.003), 0.0140, 0.0070, black, 12);
                pen.Tube(top + side + new Vec3(0.010, 0, -0.013), top + side + new Vec3(0.010, 0, -0.019), 0.0048, 0.0042, s < 0 ? bezel : Rgb(0.45, 0.46, 0.47, 0.3), 8);
            }
        }

        /// <summary>A column from the floor; the wheel on it turns with the ailerons.</summary>
        private void Yoke(Vec3 foot, double back, double side)
        {
            var hub = foot + new Vec3(-0.12 - back, 0, -0.49);
            double c = Math.Cos(side * 14), s = Math.Sin(side * 14);
            Vec3 On(double y, double up) => hub + new Vec3(-0.02, y * c + up * s, y * s - up * c);
            pen.Bar(foot, hub, 0.017, bezel);
            pen.Bar(On(-0.12, 0), On(0.12, 0), 0.015, black);
            for (int h = -1; h <= 1; h += 2) { pen.Bar(On(h * 0.12, -0.02), On(h * 0.145, 0.085), 0.014, black); pen.Bar(On(h * 0.145, 0.085), On(h * 0.115, 0.105), 0.012, black); }
            pen.Bar(On(-0.035, 0) - new Vec3(0.012, 0, 0), On(0.035, 0) - new Vec3(0.012, 0, 0), 0.022, dark);
        }

        private void Levers(Telemetry t, Vec3 e)
        {
            double back = -t.elevatorRad / spec.elevatorMax * 0.05, side = t.aileronRad / spec.aileronMax * 0.05;
            bool deck = plan.shell == Shell.Deck;
            for (int i = 0; i < (deck ? 2 : 1); i++)
            {
                var seat = e + new Vec3(0, -2 * spec.cockpit.y * i, 0);
                if (plan.grip == Grip.SideStick) Stick(seat + new Vec3(0.22, plan.half - 0.09, 0.50), 0.05, back * 0.4, side * 0.4);
                else if (plan.grip == Grip.Stick) Stick(seat + new Vec3(0.40, 0, 0.92), 0.40, back, side);
                else Yoke(seat + new Vec3(0.62, 0, 0.94), back, side);
            }
            // The rocket plane has another at each side, for when the pilot is pushed back in the seat or steers by thrusters.
            if (plan.arch) Stick(e + new Vec3(0.22, plan.half - 0.09, 0.50), 0.05, back * 0.4, side * 0.4);
            // A lever for each engine between the seats, or for all of them on the left console.
            int levers = deck ? spec.engineCount : 1;
            var at = deck ? new Vec3(e.x + 0.52, 0, e.z + 0.508) : e + new Vec3(0.20, -plan.half + 0.085, 0.49);
            double lean = (t.throttle - 0.5) * 1.1, apart = Math.Min(0.052, 0.27 / levers), thick = Math.Min(0.017, apart * 0.36);
            if (fighter) { Throttles(at, lean); return; }
            for (int i = 0; i < levers; i++)
            {
                var foot = at + new Vec3(0, (i - (levers - 1) / 2.0) * apart, 0);
                var top = foot + new Vec3(Math.Sin(lean), 0, -Math.Cos(lean)) * 0.12;
                pen.Bar(foot, top, 0.005, plan.knobs);
                pen.Bar(top - new Vec3(0.022, 0, 0), top + new Vec3(0.022, 0, 0), thick, plan.knobs);
            }
        }
    }
}
