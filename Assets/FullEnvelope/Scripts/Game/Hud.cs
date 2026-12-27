using System;
using System.Collections.Generic;
using System.Globalization;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>
    /// Everything drawn over the picture while flying. A quiet white; only the head-up display's glass glows
    /// green. Sizes are in units of 1/24 of the screen's short side.
    /// </summary>
    public sealed class Hud
    {
        public const double KmhPerKt = 1.852, MPerFt = 0.3048;
        private const float Strip = 2.2f, WarningsY = 5.7f, LadderTop = 6.3f, DialRadius = 1f;
        private const double AirportCloseM = 3500.0;

        public static readonly Color32 White = Rgb(226, 232, 236), Caption = Rgb(172, 184, 192), Green = Rgb(92, 246, 132), Red = Rgb(255, 70, 60), Amber = Rgb(255, 192, 64),
            AirportBlue = Rgb(96, 214, 255), Gold = Rgb(255, 190, 70), Foe = Rgb(255, 120, 96), TrafficWhite = Rgb(214, 226, 238);
        public static Color32 Rgb(int r, int g, int b, int a = 255) => new Color32((byte)r, (byte)g, (byte)b, (byte)a);

        private readonly App app;
        private Brush b;
        private float unit, width, height, margin, text;
        private Session session => app.session;
        private Controls controls => app.controls;
        private bool metric => session.settings.Metric;
        public double frameRate;
        /// <summary>A line to show along the bottom for a while.</summary>
        public string banner = "";
        public float bannerUntil;
        /// <summary>Achievements still to be told of, one after another, and when the first of them goes.</summary>
        private readonly Queue<Achievement> earned = new Queue<Achievement>();
        private float earnedUntil;
        private const float EarnedFor = 4f;

        public Hud(App app) { this.app = app; }

        public void Restart() => earned.Clear();
        public void Earned(Achievement a)
        {
            if (earned.Count == 0) earnedUntil = Time.unscaledTime + EarnedFor;
            earned.Enqueue(a);
        }

        public static string F(string format, params object[] a) => string.Format(CultureInfo.InvariantCulture, format, a);
        private static int Whole(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

        public void Draw(Brush brush, Sights s)
        {
            b = brush;
            width = Screen.width; height = Screen.height;
            unit = controls.unit; margin = controls.margin; text = unit * 0.85f;
            b.width = unit * 0.075f; b.ink = White;
            var t = session.now;
            var challenge = session.challenge;
            bool airport = session.settings.showAirport && !t.onGround && challenge == null;
            if (airport) Runway(s);
            Sky(s, challenge);
            // A fixed camera on the ground sees no world for the symbols to lie on that helps the pilot.
            bool follows = app.rig.view == CameraView.Chase || app.rig.view == CameraView.Locked;
            if (s.glass != null || (session.settings.outsideSymbols && follows)) Symbols(s);
            // The figures are on the head-up display while that can be read, and along the top otherwise.
            if (!s.readable) Readings(t);
            if (airport) AirportPointer(t, s, s.readable ? margin + unit * 0.9f : margin + unit * (Strip + 1f));
            if (challenge != null) Progress(challenge);
            Warnings(t, challenge);
            Throttle(t);
            Buttons(t);
            if (session.settings.touchStick && controls.stickHeld) Stick();
            float now = Time.unscaledTime;
            if (now < controls.hintUntil && !App.Posed) Hint();
            if (challenge != null && challenge.message.Length > 0)
                Notice(challenge.message, challenge.good ? Gold : Red, text * (challenge.message.Length > 40 ? 0.8f : 1.15f));
            else if (now < bannerUntil) Notice(banner, Amber, text * 0.8f);
            else if (t.canDrop)
                Notice(session.sim.spec.engineKind == EngineKind.Rocket ? "On the B-52's wing · DROP to let go, then open the throttle"
                    : "X-15 on the right wing · DROP takes you into its cockpit", Amber, text * 0.8f);
            if (earned.Count > 0 && now > earnedUntil) { earned.Dequeue(); earnedUntil = now + EarnedFor; }
            // Above the other notices, which may be up at the same time.
            if (earned.Count > 0) Notice("Achievement: " + Achievements.Label(earned.Peek()) + " · " + Achievements.How(earned.Peek(), metric), Gold, text * 0.8f, 1.5f);
            if (session.settings.showFrameRate) Label(F("{0:0} fps", frameRate), controls.left, margin + unit * 0.8f, White, text * 0.75f, Align.Left);
        }

        // ---- Bits --------------------------------------------------------------------------------

        private void Label(string s, float x, float y, Color32 c, float size, Align align = Align.Centre)
        {
            b.Text(s, x + unit * 0.05f, y + unit * 0.05f, size, Rgb(0, 0, 0, 150), align);
            b.Text(s, x, y, size, c, align);
        }

        private Vector2 P((double x, double y) p) => new Vector2((float)((p.x + 1) * width / 2), (float)((1 - p.y) * height / 2));

        /// <summary>Draws with a soft dark edge under it, so thin lines stay readable over snow and cloud.</summary>
        private void Edged(Color32 c, Action draw)
        {
            float w = b.width;
            b.ink = Rgb(0, 0, 0, 70); b.width = unit * 0.2f; draw();
            b.ink = c; b.width = w; draw();
            b.ink = White;
        }

        /// <summary>A solid arrowhead with its point at a place, turned clockwise from pointing down.</summary>
        private void Caret(Vector2 tip, float turnDeg, float size, Color32 c)
        {
            float a = turnDeg * Mathf.Deg2Rad, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector2 Turn(float x, float y) => tip + new Vector2(x * cos - y * sin, x * sin + y * cos);
            var at = new[] { tip, Turn(-size * 0.8f, -size * 1.4f), Turn(size * 0.8f, -size * 1.4f) };
            b.ink = Rgb(0, 0, 0, 70); float w = b.width; b.width = unit * 0.2f; b.Outline(at);
            b.width = w; b.ink = White;
            b.Fill(c, at);
        }

        private string Distance(double m)
        {
            double far = m / (metric ? 1000.0 : 1852.0);
            return F(far < 9.95 ? "{0:0.0}" : "{0:#,0}", far) + (metric ? " km" : " NM");
        }

        /// <summary>Close in, where tenths of a mile are too coarse: metres or feet.</summary>
        private string CloseDistance(double m) => m > 1852 ? Distance(m) : metric ? F("{0:#,0} m", Whole(m / 50) * 50) : F("{0:#,0} ft", Whole(m / MPerFt / 100) * 100);

        private string Climb(Telemetry t)
        {
            if (metric)
            {
                double ms = t.verticalSpeedFpm * MPerFt / 60.0;
                return (ms >= 0.05 ? "+" : "") + F(Math.Abs(ms) < 10 ? "{0:0.0}" : "{0:#,0}", ms);
            }
            int vs = Whole(t.verticalSpeedFpm / 10) * 10;
            return (vs > 0 ? "+" : "") + F("{0:#,0}", vs);
        }

        /// <summary>The radar altimeter: height above the ground, when it is close (5,000 ft, 1,500 m).</summary>
        private string Radar(Telemetry t)
        {
            if (t.heightAboveGroundM >= 1524 || t.onGround) return null;
            int step = metric ? 5 : 10;
            return F("{0:#,0}", Whole((metric ? t.heightAboveGroundM : t.heightAboveGroundM / MPerFt) / step) * step);
        }

        // ---- The flight symbols ----------------------------------------------------------------

        /// <summary>
        /// Pitch ladder, horizon, nose and flight path. Each is a direction in the world, put where the camera
        /// has it, so the horizon line lies on the horizon. In the cockpit they are on the glass and nowhere else.
        /// </summary>
        private void Symbols(Sights s)
        {
            var t = s.t;
            var nose = s.picture.Way(s.OffNose(0, 0));
            if (nose == null) return;
            var n = P(nose.Value);
            bool glass = s.glass != null;
            // Pixels to a degree in the middle of the picture; the figures are sized by it, like the glass.
            float ppd = (float)(height / 2 / Math.Tan(M.Rad(s.picture.fovDeg / 2)) * Math.PI / 180);
            if (glass)
            {
                var c = new[] { P(s.glass[0]), P(s.glass[1]), P(s.glass[2]), P(s.glass[3]) };
                // The glass takes a little of the light away, which is what lets the symbols show over cloud.
                // Its corners are cut as the model's are round.
                const float cut = 0.055f, tall = 0.070f;
                b.Fill(Rgb(6, 30, 22, 62), Vector2.Lerp(c[0], c[1], cut), Vector2.Lerp(c[0], c[1], 1 - cut), Vector2.Lerp(c[1], c[2], tall), Vector2.Lerp(c[1], c[2], 1 - tall),
                    Vector2.Lerp(c[2], c[3], cut), Vector2.Lerp(c[2], c[3], 1 - cut), Vector2.Lerp(c[3], c[0], tall), Vector2.Lerp(c[3], c[0], 1 - tall));
                b.clip = c;
            }
            b.ink = Green;
            b.width = glass ? ppd * 0.12f : unit * 0.075f;
            float size = glass ? ppd * 1.55f : text * 0.7f;
            double outer = glass ? 4.6 : 7.0, gap = glass ? 1.9 : 3.0;
            int first = (int)(Math.Floor((t.pitchDeg - 25) / 5) * 5);
            for (int k = first; k <= first + 50; k += 5)
            {
                if (k < -90 || k > 90) continue;
                double far = k == 0 ? outer * (glass ? 1.4 : 2.2) : outer;
                for (int side = -1; side <= 1; side += 2)
                {
                    var p0 = s.picture.Way(s.Level(k, side * gap)); var p1 = s.picture.Way(s.Level(k, side * far));
                    if (p0 == null || p1 == null) continue;
                    Vector2 v0 = P(p0.Value), v1 = P(p1.Value);
                    // From outside, not over the aircraft, nor under the readings along the top.
                    if (!glass && ((k < 0 && v1.y > height * 0.62f) || Mathf.Min(v0.y, v1.y) < unit * LadderTop)) continue;
                    // On the glass, not over the heading.
                    if (glass && Mathf.Min(v0.y, v1.y) < n.y - ppd * 6.3f) continue;
                    if (k < 0) b.Dashed(v0, v1, unit * 0.5f, unit * 0.35f); else b.Line(v0, v1);
                    if (k == 0) continue;
                    // The ends point to the horizon.
                    var p2 = s.picture.Way(s.Level(k > 0 ? k - 0.7 : k + 0.7, side * far));
                    if (p2 == null) continue;
                    b.Line(v1, P(p2.Value));
                    if (side > 0)
                    {
                        var way = (v1 - v0).normalized;
                        string figure = Math.Abs(k).ToString();
                        var at = v1 + way * (size * 0.3f + b.Measure(figure, size * 0.85f) / 2);
                        b.Text(figure, at.x, at.y + size * 0.3f, size * 0.85f, Green);
                    }
                }
            }
            if (!controls.InDogfight)
            {
                // Where the nose points: a flat W. In a dogfight the gun's cross is there instead.
                float w = ppd * 0.65f;
                b.Path(n + new Vector2(-w * 2, 0), n + new Vector2(-w, 0), n + new Vector2(-w / 2, w * 0.8f), n, n + new Vector2(w / 2, w * 0.8f), n + new Vector2(w, 0), n + new Vector2(w * 2, 0));
            }
            if (t.trueKt > 30)
            {
                // Where the aircraft is really going, held at the edge of the glass if that is off it. Over the
                // ground, so in a crosswind it stands beside the nose, over where you will arrive.
                var way = t.attitude.InverseRotate(t.velocity);
                double below = M.Deg(Math.Atan2(way.z, Math.Max(way.x, 1))), aside = M.Deg(Math.Atan2(way.y, Math.Max(way.x, 1)));
                var p = s.picture.Way(s.OffNose(-M.Clamp(below, -7.0, 8.5), M.Clamp(aside, -7, 7)));
                if (p != null)
                {
                    var q = P(p.Value);
                    float r = ppd * 0.55f;
                    b.Circle(q.x, q.y, r);
                    b.Line(q.x - r * 2.4f, q.y, q.x - r, q.y);
                    b.Line(q.x + r, q.y, q.x + r * 2.4f, q.y);
                    b.Line(q.x, q.y - r, q.x, q.y - r * 2);
                }
            }
            if (glass) GlassFigures(t, n.x, n.y, ppd, size);
            b.clip = null;
            b.width = unit * 0.075f;
            b.ink = White;
        }

        /// <summary>Heading along the top of the head-up display, speed on its left, height on its right.</summary>
        private void GlassFigures(Telemetry t, float nx, float ny, float ppd, float size)
        {
            // The heading tape, two degrees of heading to one across the glass.
            float top = ny - ppd * 7.3f;
            int from = (int)(Math.Floor(t.headingDeg / 5) * 5);
            for (int k = -4; k <= 4; k++)
            {
                int hdg = from + k * 5;
                float x = nx + (float)((hdg - t.headingDeg) * ppd * 0.42);
                if (Mathf.Abs(x - nx) > ppd * 6.3f) continue;
                b.Line(x, top, x, top - ppd * (hdg % 10 == 0 ? 0.55f : 0.3f));
                if (hdg % 10 == 0 && Mathf.Abs(x - nx) < ppd * 5.6f) b.Text(F("{0:00}", M.FloorMod(hdg, 360) / 10), x, top - ppd * 0.75f, size * 0.8f, Green);
            }
            b.Line(nx, top + ppd * 0.15f, nx, top + ppd * 0.75f);
            float l = nx - ppd * 7.6f, r = nx + ppd * 11.5f;
            void Figure(string s, float x, float y, float k) => b.Text(s, x, y, size * k, Green, Align.Right);
            Figure(Whole(metric ? t.calibratedKt * KmhPerKt : t.calibratedKt).ToString(), l, ny + size * 0.35f, 1.15f);
            b.Frame(Rect.MinMaxRect(l - ppd * 3.9f, ny - size * 0.75f, l + ppd * 0.4f, ny + size * 0.65f));
            Figure(Whole(metric ? t.altitudeFt * MPerFt : t.altitudeFt).ToString(), r, ny + size * 0.35f, 1.15f);
            b.Frame(Rect.MinMaxRect(r - ppd * 4.9f, ny - size * 0.75f, r + ppd * 0.3f, ny + size * 0.65f));
            float Below(int k) => ny + size * (0.9f + 1.15f * k);
            Figure(F("M{0:0.00}", t.mach), l, Below(1), 0.9f);
            Figure(F("G{0:0.0}", t.loadFactor), l, Below(2), 0.9f);
            Figure(F("α{0:0}", t.alphaDeg), l, Below(3), 0.9f);
            Figure(Climb(t), r, Below(1), 0.9f);
            string low = Radar(t);
            if (low != null) Figure("R" + low, r, Below(2), 0.9f);
        }

        // ---- The readings along the top --------------------------------------------------------

        /// <summary>For every view but the head-up display's: small, in plain white on one dark strip, bank and pitch on a dial in the middle.</summary>
        private void Readings(Telemetry t)
        {
            var spec = session.sim.spec;
            float cx = width / 2;
            // Between the challenge's figures on the left and MENU on the right.
            float room = width - unit * 19.5f;
            // Three figures a side on a squarish screen, where four would be too small to read.
            int side = room / 8 < unit * 2.6f ? 3 : 4;
            float cell = Mathf.Min(unit * 4.1f, room / (2 * side)), dial = unit * (DialRadius + 0.45f), half = dial + side * cell;
            b.Plate(Rect.MinMaxRect(cx - half, margin, cx + half, margin + unit * Strip), unit * 0.3f, Rgb(8, 12, 16, 150));
            void Cell(int i, string name, string value, Color32? c = null)
            {
                if (i < 4 - side || i > 3 + side) return;
                float x = i < 4 ? cx - dial - (3.5f - i) * cell : cx + dial + (i - 3.5f) * cell;
                b.Text(name, x, margin + unit * 0.72f, Mathf.Min(text * 0.56f, cell / 6.2f), Caption);
                b.Text(value, x, margin + unit * 1.75f, Mathf.Min(text * 1.1f, cell / 4.1f), c ?? White);
            }
            if (spec.sweep != null) Cell(0, "WING", F("{0}°", Whole(spec.sweep.forwardDeg + (spec.sweep.aftDeg - spec.sweep.forwardDeg) * t.wingSweep)));
            else Cell(0, "ALPHA", F("{0:0}°", t.alphaDeg));
            Cell(1, "G", F("{0:0.0}", t.loadFactor), t.loadFactor > spec.maxLoadFactor ? Red : White);
            Cell(2, "MACH", F("{0:0.00}", t.mach));
            Cell(3, metric ? "KM/H" : "KNOTS", Whole(metric ? t.calibratedKt * KmhPerKt : t.calibratedKt).ToString());
            double alt = metric ? t.altitudeFt * MPerFt : t.altitudeFt;
            Cell(4, metric ? "METRES" : "FEET", alt < 1000 ? Whole(alt).ToString() : F("{0:#,0}", Whole(alt / 10) * 10));
            Cell(5, metric ? "M/S" : "FT/MIN", Climb(t));
            string low = Radar(t);
            // With one place for both, the height above the ground matters more near it.
            int last = side == 3 && low != null && t.heightAboveGroundM < 305 ? 6 : 7;
            if (last == 7) Cell(6, "HEADING", F("{0:000}°", Whole(t.headingDeg) % 360));
            if (low != null) Cell(last, "RADAR", low, t.heightAboveGroundM < 152 ? Amber : White);
            else Cell(7, metric ? "GROUND KM/H" : "GROUND KT", Whole(metric ? t.groundKt * KmhPerKt : t.groundKt).ToString());
            Dial(t, cx, margin + unit * Strip / 2, unit * DialRadius);
        }

        /// <summary>Bank and pitch on a small dial: from outside, haze can hide the horizon.</summary>
        private void Dial(Telemetry t, float cx, float cy, float r)
        {
            b.Disc(cx, cy, r, Rgb(74, 104, 134));
            // The ground: the part of the disc below the horizon, 30 degrees of pitch to the edge.
            float drop = (float)M.Clamp(t.pitchDeg / 30.0, -0.9, 0.9), edge = Mathf.Asin(drop), turn = (float)-M.Rad(t.rollDeg);
            Vector2 At(float a) => new Vector2(cx + r * Mathf.Cos(a + turn), cy + r * Mathf.Sin(a + turn));
            var ground = new Vector2[17];
            for (int i = 0; i < ground.Length; i++) ground[i] = At(Mathf.Lerp(edge, Mathf.PI - edge, i / (ground.Length - 1f)));
            b.Fill(Rgb(92, 72, 50), ground);
            b.ink = White; b.Line(ground[0], ground[16]);
            b.ink = Amber;
            b.Line(cx - r * 0.6f, cy, cx - r * 0.2f, cy);
            b.Line(cx + r * 0.2f, cy, cx + r * 0.6f, cy);
            b.Line(cx, cy - r * 0.05f, cx, cy + r * 0.05f);
            b.ink = White;
        }

        // ---- The airport -------------------------------------------------------------------------

        /// <summary>The runway's outline over the picture, with a caret above it while it is too small to see.</summary>
        private void Runway(Sights s)
        {
            if (s.runway == null) return;
            var c = new Vector2[4];
            for (int i = 0; i < 4; i++) c[i] = P(s.runway[i]);
            var m = (c[0] + c[1] + c[2] + c[3]) / 4;
            if (m.x < 0 || m.x > width || m.y < 0 || m.y > height) return;
            // Hidden by the instrument panel, whose top is 13 degrees below the nose.
            if (s.inside) { var panel = s.picture.Way(s.OffNose(-13, 0)); if (panel != null && m.y > P(panel.Value).y) return; }
            Edged(AirportBlue, () => b.Outline(c));
            if (s.airportM <= AirportCloseM) return;
            var tip = new Vector2(m.x, Mathf.Min(Mathf.Min(c[0].y, c[1].y), Mathf.Min(c[2].y, c[3].y)) - unit * 0.25f);
            Caret(tip, 0, unit * 0.45f, AirportBlue);
            // No word on the head-up display, among its figures, nor at the edges, under the throttle or the buttons.
            if (!s.readable && Clear(m.x)) Label("AIRPORT", m.x, tip.y - unit * 0.95f, AirportBlue, text * 0.7f);
        }

        private bool Clear(float x) => x > controls.throttleBar.xMax + unit * 2 && x < controls.buttons[0].rect.xMin - unit * 2;

        /// <summary>Which way to turn for the airport, and how far it is: the arrow points up when it is dead ahead.</summary>
        private void AirportPointer(Telemetry t, Sights s, float y)
        {
            double turn = M.FloorMod(s.airportBearingDeg - t.headingDeg + 180.0, 360.0) - 180.0;
            // With the wind there, as a tower gives it: where from, and how strong.
            var w = session.settings.weather;
            int from = Whole(w.windFromDeg) % 360;
            string wind = w.windKt < 0.5 ? "" : F(" · WIND {0:000}/{1:0}", from == 0 ? 360 : from, metric ? w.windKt * KmhPerKt : w.windKt);
            string words = "AIRPORT " + Distance(s.airportM) + wind;
            float size = text * 0.75f, x = width / 2 - b.Measure(words, size) / 2;
            var mid = new Vector2(x - unit * 0.6f, y - size * 0.35f);
            float a = (float)M.Rad(180 + turn), cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector2 Turn(float px, float py) => mid + new Vector2(px * cos - py * sin, px * sin + py * cos) * unit;
            b.Fill(AirportBlue, Turn(0, 0.55f), Turn(0.36f, -0.45f), Turn(0, -0.2f), Turn(-0.36f, -0.45f));
            Label(words, x + unit * 0.2f, y, AirportBlue, size, Align.Left);
        }

        // ---- Others in the sky -------------------------------------------------------------------

        /// <summary>The next ring, the opponent and other traffic, each marked where it is. A ring or an opponent out of the picture gets an arrow.</summary>
        private void Sky(Sights s, ChallengeState challenge)
        {
            float cx = width / 2, cy = height / 2;
            foreach (var m in s.marks)
            {
                var c = m.kind == MarkKind.Ring ? Gold : m.kind == MarkKind.Opponent ? Foe : TrafficWhite;
                if (m.ahead && Math.Abs(m.x) < 0.97 && Math.Abs(m.y) < 0.95)
                {
                    var at = P((m.x, m.y));
                    float r = (float)m.size * cy;
                    // Plain to see by now: no mark over it.
                    if (r > unit * 2.2f) continue;
                    float half = Mathf.Max(r * 1.25f, unit * 0.5f);
                    bool clear = !(at.y < unit * 6.8f && Mathf.Abs(at.x - cx) < unit * 9f) && Clear(at.x);
                    if (m.kind == MarkKind.Traffic)
                    {
                        if (!clear) continue;
                        Caret(new Vector2(at.x, at.y - half * 0.7f), 0, unit * 0.28f, c);
                        Label(CloseDistance(m.distanceM), at.x, at.y - half * 0.7f - unit * 0.6f, c, text * 0.6f);
                        continue;
                    }
                    if (m.kind == MarkKind.Ring) Edged(c, () => b.Circle(at.x, at.y, half));
                    else Edged(c, () => b.Frame(new Rect(at.x - half, at.y - half, half * 2, half * 2)));
                    if (clear) Label(CloseDistance(m.distanceM), at.x, at.y + half + unit * 0.8f, c, text * 0.7f);
                }
                else if (m.kind != MarkKind.Traffic)
                {
                    // Pictures are wider than they are high, so an off-screen x counts for more.
                    float dx = (float)(m.ahead ? m.x * width / height : m.x), dy = (float)-m.y, d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < 1e-3f) { dx = 1; dy = 0; } else { dx /= d; dy /= d; }
                    // Not as far up as down: the warnings are there.
                    var at = new Vector2(cx + dx * unit * 7.8f, cy + dy * unit * (dy < 0 ? 4.6f : 6.2f));
                    Caret(at, Mathf.Atan2(-dx, dy) * Mathf.Rad2Deg, unit * 0.75f, c);
                    Label(CloseDistance(m.distanceM), at.x, at.y + unit * (1.2f + 0.7f * Mathf.Max(-dy, 0)), c, text * 0.7f);
                }
            }
            if (s.nose != null)
            {
                var n = P(s.nose.Value);
                float a = unit * 0.3f, e = unit;
                Edged(White, () => { b.Line(n.x - e, n.y, n.x - a, n.y); b.Line(n.x + a, n.y, n.x + e, n.y); b.Line(n.x, n.y - e, n.x, n.y - a); b.Line(n.x, n.y + a, n.x, n.y + e); });
            }
            if (s.lead != null)
            {
                var l = P(s.lead.Value);
                bool ready = challenge != null && challenge.onTarget;
                Edged(ready ? Red : Gold, () => b.Circle(l.x, l.y, unit * 0.5f));
                if (ready) b.Disc(l.x, l.y, unit * 0.22f, Red);
            }
        }

        public static string Clock(double s) => F("{0}:{1:00.0}", (int)(s / 60), s % 60);

        /// <summary>How the challenge is going, at the top left, above the throttle.</summary>
        private void Progress(ChallengeState c)
        {
            float x = controls.left, y = margin + unit * (session.settings.showFrameRate ? 1.8f : 0.8f);
            void Row(string s, Color32 colour, float k = 0.8f) { Label(s, x, y, colour, text * k, Align.Left); y += unit * 1.05f; }
            void Bar(double share, Color32 colour)
            {
                var r = new Rect(x, y - unit * 0.86f, unit * 5, unit * 0.36f);
                b.Box(r, Rgb(0, 0, 0, 130));
                r.width *= (float)M.Clamp01(share);
                if (r.width > 0.5f) b.Box(r, colour);
            }
            Row(Clock(c.clockS), Gold, 1f);
            if (c.kind == ChallengeKind.MountainRun)
            {
                Row(F("RING {0} of {1}", Math.Min(c.next + 1, MountainRun.Gates.Length), MountainRun.Gates.Length), White);
                if (c.missed > 0) Row(c.missed + " MISSED", Amber);
                return;
            }
            Row(F("OPPONENT {0} of {1}", c.round + 1, Dogfight.Skills.Length), White);
            Bar(c.theirs, Foe);
            y += unit * 0.6f;
            Row("YOU", White);
            Bar(c.yours, c.yours < 0.35 ? Red : White);
        }

        /// <summary>One row of warnings under the readings, on dark plates; nothing over the aircraft.</summary>
        private void Warnings(Telemetry t, ChallengeState challenge)
        {
            var w = new List<(string s, Color32 c, bool flash)>();
            WarningsNow(t, session.sim.spec, challenge, w);
            if (w.Count == 0) return;
            // A flashing warning keeps its place while it is off, so the others don't jump about.
            bool lit = (int)(t.timeS * 3) % 2 == 0;
            float y = unit * WarningsY, pad = unit * 0.4f, size = text * 0.9f, sum = pad * (w.Count - 1);
            foreach (var one in w) sum += b.Measure(one.s, size) + 2 * pad;
            float x = (width - sum) / 2;
            foreach (var one in w)
            {
                float wide = b.Measure(one.s, size) + 2 * pad;
                if (lit || !one.flash)
                {
                    b.Plate(Rect.MinMaxRect(x, y - unit * 0.85f, x + wide, y + unit * 0.35f), unit * 0.25f, Rgb(0, 0, 0, 150));
                    b.Text(one.s, x + wide / 2, y, size, one.c);
                }
                x += wide + pad;
            }
        }

        /// <summary>What there is to warn about; Sound listens to it too.</summary>
        public static void WarningsNow(Telemetry t, AircraftSpec spec, ChallengeState challenge, List<(string s, Color32 c, bool flash)> w)
        {
            if (challenge != null && challenge.underFire) w.Add(("TAKING HITS", Red, true));
            else if (challenge != null && challenge.onYourTail) w.Add(("ON YOUR TAIL", Amber, false));
            if (t.stallWarning) w.Add(("STALL", Red, true));
            double sink = -t.verticalSpeedFpm / 196.85;
            if (!t.onGround && sink > 5 && t.heightAboveGroundM / sink < 8) w.Add(("PULL UP", Red, true));
            if (t.loadFactor > spec.maxLoadFactor) w.Add(("OVER-G", Red, false));
            if (t.mach > spec.maxMach || t.equivalentKt > spec.maxEquivalentKt) w.Add(("OVERSPEED", Red, true));
            if (spec.engineKind == EngineKind.Rocket) { if (t.fuelKg <= 0 && t.timeS < 30 && !t.onGround) w.Add(("GLIDING", Amber, false)); }
            else if (t.flameout) w.Add(("FLAMEOUT", Red, false));
            else if (t.fuelKg < t.fuelCapacityKg * 0.15) w.Add(("FUEL LOW", Amber, false));
            if (t.reactionControl) w.Add(("RCS", Amber, false));
            if (t.gearPosition < 1 && t.heightAboveGroundM < 300 && t.calibratedKt < 200 && !t.onGround) w.Add(("GEAR UP", Amber, false));
            if (t.brakes) w.Add(("BRAKES", Amber, false));
            if (t.speedBrake) w.Add(("SPEED BRAKE", Amber, false));
        }

        /// <summary>One line along the bottom, on a dark plate: some cockpit panels are nearly white.</summary>
        private void Notice(string s, Color32 c, float size, float up = 0f)
        {
            float half = b.Measure(s, size) / 2 + unit * 0.4f, y = height - margin - unit * (1.6f + up);
            b.Plate(Rect.MinMaxRect(width / 2 - half, y - unit * 0.85f, width / 2 + half, y + unit * 0.35f), unit * 0.25f, Rgb(0, 0, 0, 150));
            b.Text(s, width / 2, y, size, c);
        }

        // ---- The controls ------------------------------------------------------------------------

        private void Throttle(Telemetry t)
        {
            var r = controls.throttleBar;
            var spec = session.sim.spec;
            bool rocket = spec.engineKind == EngineKind.Rocket;
            double throttle = controls.throttle;
            b.Plate(r, unit * 0.4f, Rgb(0, 0, 0, 110));
            float hot = spec.HasAfterburner ? r.yMax - r.height * (float)PilotInput.AfterburnerStart : r.yMax - r.height * 0.05f;
            // A rocket's bottom 5% is "off"; above it, it burns from its lowest setting to full.
            if (spec.HasAfterburner || rocket) b.Plate(Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, hot), unit * 0.4f, Rgb(255, 140, 40, 60));
            float level = r.yMax - r.height * (float)throttle;
            b.Plate(Rect.MinMaxRect(r.xMin, level, r.xMax, r.yMax), unit * 0.4f, Rgb(196, 208, 216, 120));
            b.ink = Rgb(226, 232, 236, 90);
            b.PlateEdge(r, unit * 0.4f);
            b.ink = White;
            b.Line(r.xMin - unit * 0.3f, level, r.xMax + unit * 0.3f, level);
            string pct = Whole(throttle * 100) + "%";
            bool lit = rocket ? throttle >= 0.05 && t.fuelKg > 0 && !t.canDrop : throttle > PilotInput.AfterburnerStart;
            string word = rocket ? (lit ? pct : "OFF") : lit ? (spec.HasAfterburner ? "AB" : "MAX") : pct;
            Label(word, r.center.x, r.yMin - unit * 0.5f, lit && (rocket || spec.HasAfterburner) ? Amber : White, text);
            string fuel = !rocket ? F("FUEL {0:0}", t.fuelKg) : M.Finite(t.enduranceS) ? F("BURN {0:0} s", t.enduranceS) : F("PROP {0:0}", t.fuelKg);
            Label(fuel, r.xMin - unit * 0.3f, r.yMax + unit, White, text * 0.75f, Align.Left);
        }

        private void Buttons(Telemetry t)
        {
            foreach (var (act, r) in controls.buttons)
            {
                if (controls.Absent(act)) continue;
                string s; bool on = false;
                switch (act)
                {
                    case Act.Gear: s = t.gearPosition >= 1 ? "GEAR DN" : t.gearPosition <= 0 ? "GEAR UP" : "GEAR ···"; on = t.gearDown; break;
                    case Act.Flaps: s = controls.flaps < 0.25 ? "FLAPS UP" : controls.flaps < 0.75 ? "FLAPS 1/2" : "FLAPS DN"; on = controls.flaps > 0; break;
                    case Act.Brake: s = "BRAKE"; on = controls.brakes; break;
                    case Act.SpeedBrake: s = "SPD BRK"; on = controls.speedBrake; break;
                    case Act.View: s = app.rig.view == CameraView.FlyBy ? "FLY-BY" : app.rig.view.ToString().ToUpperInvariant(); break;
                    case Act.Drop: s = "DROP"; break;
                    default: s = "MENU"; break;
                }
                bool drop = act == Act.Drop;
                b.Plate(r, unit * 0.4f, drop ? Rgb(90, 64, 10, 190) : on ? Rgb(96, 128, 146, 150) : Rgb(8, 12, 16, 105));
                b.ink = drop ? Amber : on ? Rgb(226, 232, 236, 200) : Rgb(226, 232, 236, 70);
                b.PlateEdge(r, unit * 0.4f);
                b.Text(s, r.center.x, r.center.y + unit * 0.24f, text * 0.72f, drop ? Amber : White);
            }
            if (controls.InDogfight)
            {
                var r = controls.FireButton();
                b.Plate(r, unit * 0.7f, controls.firing ? Rgb(190, 50, 36, 200) : Rgb(90, 24, 18, 140));
                b.ink = Foe;
                b.PlateEdge(r, unit * 0.7f);
                b.Text("FIRE", r.center.x, r.center.y + unit * 0.35f, text * 1.1f, Rgb(255, 255, 255));
            }
            b.ink = White;
            if (controls.TiltMissing) Label("No tilt sensor: switch to touch stick in MENU", width / 2, height * 0.9f, Amber, text);
        }

        private void Hint()
        {
            bool mouse = !Application.isMobilePlatform;
            string zoom = mouse ? "wheel" : "pinch";
            string s = app.rig.view == CameraView.Cockpit ? $"Drag to look around · {zoom} to zoom · double-tap to look ahead"
                : app.rig.view == CameraView.Tower || app.rig.view == CameraView.FlyBy ? $"{(mouse ? "Wheel" : "Pinch")} to zoom · double-tap to reset"
                : $"Drag to move the camera · {zoom} to zoom · double-tap to reset";
            Label(s, width / 2, height - margin - unit * 0.2f, White, text * 0.75f);
        }

        private void Stick()
        {
            float r = unit * 4.5f;
            var o = controls.stickOrigin;
            b.ink = Rgb(226, 232, 236, 140);
            b.Circle(o.x, o.y, r);
            b.Disc(o.x + controls.stick.x * r, o.y - controls.stick.y * r, unit * 0.9f, Rgb(226, 232, 236, 120));
            b.ink = White;
        }
    }
}
