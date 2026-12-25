package jetsim.render

import jetsim.physics.AircraftSpec
import jetsim.physics.Vec3
import java.util.stream.IntStream
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.floor
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin
import kotlin.math.sqrt
import kotlin.math.tan

/**
 * The stealth fighter's cockpit: four screens in a grey panel under a padded glare shield, a keypad
 * and small standby instruments under a wide head-up display, consoles at both sides with the
 * throttles on the left and the stick on the right, and an ejection seat.
 *
 * The other aircraft have the original's cockpits (`Cockpits`). This one is laid out for the same eye,
 * the same windscreen (`CockpitWindows`, which cuts the nose seen over the panel) and the same
 * head-up display glass as Sights.cs has. What moves is drawn by Instruments.cs: an instrument moved
 * here must be moved in its plan for "asf" too.
 *
 * Positions are from the pilot's eye: x forward, y right, z down.
 */
internal object CockpitFighter {
    private fun paint(r: Double, g: Double, b: Double, gloss: Double = 0.1) = floatArrayOf(r.toFloat(), g.toFloat(), b.toFloat(), gloss.toFloat())
    private fun lit(r: Double, g: Double, b: Double) = paint(r, g, b, -1.0)

    private val pad = paint(0.125, 0.128, 0.132, 0.03)
    private val grey = paint(0.36, 0.375, 0.39, 0.12)
    private val wall = paint(0.41, 0.43, 0.445, 0.10)
    private val console = paint(0.33, 0.345, 0.36, 0.12)
    private val plate = paint(0.155, 0.16, 0.168, 0.14)
    private val bezel = paint(0.115, 0.118, 0.124, 0.2)
    private val key = paint(0.25, 0.255, 0.265, 0.16)
    private val metal = paint(0.50, 0.51, 0.52, 0.45)
    private val black = paint(0.06, 0.06, 0.065, 0.12)
    private val cushion = paint(0.27, 0.285, 0.235, 0.03)
    private val strap = paint(0.36, 0.35, 0.29, 0.04)
    private val yellow = paint(0.74, 0.60, 0.10, 0.15)
    private val guard = paint(0.50, 0.07, 0.05, 0.18)
    private val white = lit(0.80, 0.81, 0.78)
    private val faint = lit(0.52, 0.54, 0.53)
    private val screen = lit(0.012, 0.018, 0.022)
    private val shut = lit(0.10, 0.10, 0.10)

    private const val HALF = 0.43
    /** The panel's top edge at the middle, and which way down it is: as in Instruments.cs, with its "low". */
    private val PANEL = Vec3(0.83, 0.0, 0.242)
    private val DOWN = Vec3(-0.25, 0.0, 1.0).normalized()
    private const val FOOT = 0.405
    private const val LIP = 0.216
    /** The consoles' tops, and how far out they begin. */
    private const val TOP = 0.500
    private const val INNER = 0.262

    /** A flat place to put things on: u to the right, v down, both as its reader sees them, and height towards the reader. */
    private class Face(val o: Vec3, val r: Vec3, val d: Vec3) {
        val n = d cross r
        fun at(u: Double, v: Double, up: Double = 0.0) = o + r * u + d * v + n * up
        fun moved(u: Double, v: Double, up: Double = 0.0) = Face(at(u, v, up), r, d)
    }

    fun build(spec: AircraftSpec, e: Vec3): Part {
        // Only the pilot sees it, so the copy for far away has one triangle to keep its place in the list.
        if (Detail.level < 0.5) return Part(PartKind.COCKPIT, MeshBuilder().also { it.tri(e, e + Vec3(0.0, 0.01, 0.0), e + Vec3(0.0, 0.0, 0.01), black) }.build())
        val solid = MeshBuilder()
        val pen = Pen(FloatArray(300000))
        Maker(solid, pen, spec).all()
        val mesh = shaded(solid.build(), pen.build()) + Maker(MeshBuilder(), pen, spec).screen()
        for (i in mesh.indices step 10) { mesh[i] += e.x.toFloat(); mesh[i + 1] += e.y.toFloat(); mesh[i + 2] += e.z.toFloat() }
        return Part(PartKind.COCKPIT, mesh)
    }

    private class Maker(val m: MeshBuilder, val pen: Pen, val spec: AircraftSpec) {
        val windows = CockpitWindows.of(spec)
        val panel = Face(PANEL, Vec3.Y, DOWN)

        fun all() {
            shield(); panel(); display(); sides(); left(); right(); seat(); feet()
        }

        // ---- Shapes ------------------------------------------------------------------------------

        /** A box with rounded edges of radius [r]: [h] is half its size along the right, the down and the out of [f]. */
        fun soft(f: Face, h: Vec3, r: Double, c: FloatArray, fine: Boolean = false) {
            val turns = if (fine) listOf(PI / 4, PI / 8, 0.0) else listOf(PI / 4, 0.0)
            val rad = min(r, min(h.x, min(h.y, h.z)) * 0.98)
            val steps = turns.map { -1.0 to it } + turns.reversed().map { 1.0 to it }
            val axes = listOf(f.r to h.x, f.d to h.y, f.n to h.z)
            for (k in 0..2) for (s in listOf(-1.0, 1.0)) {
                val (w, hw) = axes[k]; val (a, ha) = axes[(k + 1) % 3]; val (b, hb) = axes[(k + 2) % 3]
                fun corner(i: Int, j: Int): Pair<Vec3, Vec3> {
                    val (su, tu) = steps[i]; val (sv, tv) = steps[j]
                    val n = (w * s + a * (su * tan(tu)) + b * (sv * tan(tv))).normalized()
                    return f.o + w * (s * (hw - rad)) + a * (su * (ha - rad)) + b * (sv * (hb - rad)) + n * rad to n
                }
                for (i in 0 until steps.size - 1) for (j in 0 until steps.size - 1) {
                    val p = corner(i, j); val q = corner(i + 1, j); val t = corner(i + 1, j + 1); val v = corner(i, j + 1)
                    m.quadN(p.first, p.second, q.first, q.second, t.first, t.second, v.first, v.second, c)
                }
            }
        }

        fun soft(x: Double, y: Double, z: Double, hx: Double, hy: Double, hz: Double, r: Double, c: FloatArray, fine: Boolean = false) =
            soft(Face(Vec3(x, y, z), Vec3.Y, Vec3.X * -1.0), Vec3(hy, hx, hz), r, c, fine)

        /** A key: its foot [w] by [h] (halves) on [f] at [u], [v], standing [up], a little smaller at its top. */
        fun key(f: Face, u: Double, v: Double, w: Double, h: Double, up: Double, c: FloatArray, base: Double = 0.0) {
            val t = min(w, h) * 0.22
            val a = listOf(-1 to -1, 1 to -1, 1 to 1, -1 to 1)
            val low = a.map { (x, y) -> f.at(u + x * w, v + y * h, base) }; val high = a.map { (x, y) -> f.at(u + x * (w - t), v + y * (h - t), base + up) }
            m.triN(high[0], f.n, high[1], f.n, high[2], f.n, c, c, c); m.triN(high[0], f.n, high[2], f.n, high[3], f.n, c, c, c)
            val mid = f.at(u, v, 0.0)
            for (i in 0..3) {
                val j = (i + 1) % 4
                val out = ((low[i] + low[j]) * 0.5 - mid).normalized() + f.n * 0.3
                m.quadN(low[i], out, low[j], out, high[j], out, high[i], out, c)
            }
        }

        /** A smooth sheet through rows of points, lit on the side towards [to]. */
        fun sheet(g: List<List<Vec3>>, c: FloatArray, to: Vec3 = Vec3(0.0, 0.0, 0.1)) {
            fun n(i: Int, j: Int): Vec3 {
                val a = g[min(i + 1, g.size - 1)][j] - g[max(i - 1, 0)][j]; val b = g[i][min(j + 1, g[i].size - 1)] - g[i][max(j - 1, 0)]
                val k = (a cross b).normalized()
                return if ((k dot (to - g[i][j])) < 0) k * -1.0 else k
            }
            for (i in 0 until g.size - 1) for (j in 0 until g[i].size - 1)
                m.quadN(g[i][j], n(i, j), g[i + 1][j], n(i + 1, j), g[i + 1][j + 1], n(i + 1, j + 1), g[i][j + 1], n(i, j + 1), c)
        }

        /** A flat piece whose lit side is towards [to]. */
        fun flat(a: Vec3, b: Vec3, c: Vec3, d: Vec3, col: FloatArray, to: Vec3 = Vec3(0.0, 0.0, 0.1)) {
            if ((((b - a) cross (c - a)) dot (to - a)) >= 0) m.quad(a, b, c, d, col) else m.quad(a, d, c, b, col)
        }

        /** A round tube along [path], [r] thick at each point; [color] is asked for each piece of it. */
        fun tube(path: List<Vec3>, r: (Int) -> Double, sides: Int = 10, color: (Int) -> FloatArray) {
            val rings = path.indices.map { i ->
                val way = (path[min(i + 1, path.size - 1)] - path[max(i - 1, 0)]).normalized()
                val u = (way cross (if (abs(way.y) < 0.8) Vec3.Y else Vec3.X)).normalized(); val v = way cross u
                (0..sides).map { k -> val a = 2 * PI * k / sides; val n = u * cos(a) + v * sin(a); path[i] + n * r(i) to n }
            }
            for (i in 0 until path.size - 1) for (k in 0 until sides) {
                val a = rings[i][k]; val b = rings[i + 1][k]; val c = rings[i + 1][k + 1]; val d = rings[i][k + 1]
                m.quadN(a.first, a.second, b.first, b.second, c.first, c.second, d.first, d.second, color(i))
            }
        }

        fun curve(points: List<Vec3>, each: Int): List<Vec3> {
            val out = ArrayList<Vec3>()
            for (i in 0 until points.size - 1) for (k in 0 until each) {
                val p0 = points[max(i - 1, 0)]; val p1 = points[i]; val p2 = points[i + 1]; val p3 = points[min(i + 2, points.size - 1)]
                val t = k.toDouble() / each
                out += (p1 * 2.0 + (p2 - p0) * t + (p0 * 2.0 - p1 * 5.0 + p2 * 4.0 - p3) * (t * t) + (p1 * 3.0 - p0 - p2 * 3.0 + p3) * (t * t * t)) * 0.5
            }
            return out + points.last()
        }

        /** A knob with a line on it to say where it points. */
        fun knob(f: Face, u: Double, v: Double, r: Double, turn: Double, high: Double = r * 1.1, c: FloatArray = bezel) {
            m.cylinder(f.at(u, v, 0.0), f.at(u, v, high * 0.25), r * 1.35, key, 12)
            m.cylinder(f.at(u, v, 0.0), f.at(u, v, high), r, c, 12)
            pen.on(f.o, f.r, f.d); pen.at(u, v); pen.lift = high + 0.0006
            pen.ray(turn, 0.0, r * 0.92, r * 0.22, white)
        }

        /** A switch with a round bat, up or down. */
        fun toggle(f: Face, u: Double, v: Double, up: Boolean, size: Double = 1.0) {
            m.cylinder(f.at(u, v, 0.0), f.at(u, v, 0.003 * size), 0.0052 * size, metal, 6)
            val tip = f.at(u, v + (if (up) -0.0062 else 0.0062) * size, 0.0150 * size)
            tube(listOf(f.at(u, v, 0.002), tip), { if (it == 0) 0.0013 * size else 0.0024 * size }, 6) { metal }
            m.sphere(tip, 0.0025 * size, metal, 4, 6)
        }

        fun words(f: Face, s: String, u: Double, v: Double, h: Double, c: FloatArray = white, align: Int = 0, lift: Double = 0.0012) {
            pen.on(f.o, f.r, f.d); pen.at(0.0, 0.0); pen.lift = lift
            pen.text(s, u, v, h, c, align)
        }

        fun screw(f: Face, u: Double, v: Double, r: Double = 0.0032) {
            m.cylinder(f.at(u, v, -0.001), f.at(u, v, 0.0011), r, metal.shade(0.75f), 6)
            pen.on(f.o, f.r, f.d); pen.at(u, v, u * 40 + v * 23); pen.lift = 0.0016
            pen.rect(-r * 0.75, -r * 0.14, r * 0.75, r * 0.14, black)
        }

        // ---- In front ------------------------------------------------------------------------------

        /** How far down the panel its top edge is, [y] out from the middle. */
        fun edge(y: Double) = 0.070 * (y / HALF).let { it * it * it * it }

        /** The padded shield over the panel, rolled over at its edge, out to the windscreen's foot. */
        fun shield() {
            val corner = windows.foot.last()
            val n = 36
            val rows = (0..n).map { k ->
                val y = (2.0 * k / n - 1) * HALF
                val z = LIP + edge(y)
                val foot = CockpitWindows.footAt(windows, y / HALF * corner.y)
                val roll = (0..6).map { i -> val a = PI * (-0.42 + 1.05 * i / 6); Vec3(0.802 - 0.017 * cos(a), y, z + 0.013 - 0.017 * sin(a)) }
                roll + (1..7).map { i ->
                    val t = i / 7.0; val from = roll.last()
                    from + (foot - from) * t + Vec3(0.0, 0.0, -0.004 * sin(PI * t))
                }
            }
            sheet(rows, pad, Vec3(0.3, 0.0, -3.0))
            for (s in listOf(-1.0, 1.0)) {
                // What closes the corner between panel, sill and windscreen.
                val end = Vec3(0.795, s * HALF, LIP + edge(HALF)); val out = Vec3(corner.x, s * corner.y, corner.z)
                flat(end, out, Vec3(0.80, s * HALF, 0.45), Vec3(0.80, s * HALF, windows.sill + 0.011), pad)
            }
        }

        /**
         * A dark sheet close under the shield and round the footwell. Pieces of them that the pilot can't see have been left
         * out; without this the sun would come in where they were, and light the panel from behind.
         */
        fun screen(): FloatArray {
            val corner = windows.foot.last()
            val n = 16
            val rows = (0..n).map { k ->
                val y = (2.0 * k / n - 1) * HALF
                val foot = CockpitWindows.footAt(windows, y / HALF * corner.y)
                listOf(Vec3(0.812, y, LIP + edge(y) + 0.008), foot + Vec3(-0.004, 0.0, 0.010), foot + Vec3(0.0, 0.0, 0.2))
            }
            val dark = black.shade(0.4f)
            sheet(rows, dark, Vec3(0.3, 0.0, 3.0))
            // And round the footwell, whose upper part is hidden by the panel.
            flat(Vec3(1.256, -0.45, 0.42), Vec3(1.256, 0.45, 0.42), Vec3(1.256, 0.45, 0.96), Vec3(1.256, -0.45, 0.96), dark)
            for (s in listOf(-1.0, 1.0)) flat(Vec3(1.256, s * 0.442, 0.42), Vec3(0.70, s * 0.442, 0.36), Vec3(0.70, s * 0.442, 0.96), Vec3(1.256, s * 0.442, 0.96), dark)
            return m.build()
        }

        fun panel() {
            val n = 24
            for (k in 0 until n) {
                val a = (2.0 * k / n - 1) * HALF; val b = (2.0 * (k + 1) / n - 1) * HALF
                fun v(y: Double, t: Int) = (edge(y) - 0.019).let { it + (FOOT - it) * t / 8 }
                for (i in 0 until 8) flat(panel.at(a, v(a, i)), panel.at(b, v(b, i)), panel.at(b, v(b, i + 1)), panel.at(a, v(a, i + 1)), grey)
            }
            // Its lower edge is turned under.
            flat(panel.at(-HALF, FOOT), panel.at(HALF, FOOT), panel.at(HALF, FOOT, -0.06), panel.at(-HALF, FOOT, -0.06), grey.shade(0.7f), Vec3(0.0, 0.0, 3.0))

            // Plates on it: under each screen's frame, at the sides, and the block between the knees.
            fun slab(u: Double, v: Double, w: Double, h: Double, thick: Double, c: FloatArray = grey, screws: Boolean = true) {
                soft(panel.moved(u, v, thick / 2 - 0.004), Vec3(w, h, thick / 2 + 0.004), 0.004, c)
                if (screws) for (x in listOf(-1, 1)) for (y in listOf(-1, 1)) screw(panel.moved(0.0, 0.0, thick), u + x * (w - 0.008), v + y * (h - 0.008))
            }
            soft(panel.moved(0.0, 0.395, -0.036), Vec3(0.096, 0.094, 0.036), 0.008, grey, true)
            soft(0.755, 0.0, 0.83, 0.040, 0.070, 0.13, 0.010, grey.shade(0.85f))
            slab(-0.357, 0.190, 0.037, 0.104, 0.0035, plate); slab(0.357, 0.190, 0.037, 0.104, 0.0035, plate)
            slab(-0.172, 0.346, 0.060, 0.050, 0.0035, plate); slab(0.172, 0.346, 0.060, 0.050, 0.0035, plate)

            mfd(0.0, 0.193, 0.090); mfd(-0.215, 0.187, 0.080); mfd(0.215, 0.187, 0.080); mfd(0.0, 0.393, 0.068)

            // The keypad.
            soft(panel.moved(0.0, 0.050, 0.004), Vec3(0.056, 0.034, 0.010), 0.005, bezel)
            val front = panel.moved(0.0, 0.0, 0.014)
            for (i in 0 until 5) for (j in 0 until 3) {
                val u = (i - 2) * 0.0205; val v = 0.050 + (j - 1) * 0.0200
                key(front, u, v, 0.0084, 0.0078, 0.0035, key)
                val s = if (i in 1..3) "${j * 3 + i}" else listOf("NAV", "COM", "IFF", "CLR", "0", "ENT")[(if (i == 0) 0 else 3) + j]
                words(front, s, u, v, if (s.length > 1) 0.0050 else 0.0080, white, 0, 0.0042)
            }
            // The small green figures and the row of warning lights.
            frame(-0.112, 0.050, 0.045, 0.030, 0.0045)
            frame(0.245, 0.060, 0.088, 0.022, 0.0045)
            for (i in 0 until 12) {
                val u = 0.245 + 0.088 * ((2 * (i % 4) + 1.0) / 4 - 1); val v = 0.060 + 0.022 * ((2 * (i / 4) + 1.0) / 3 - 1)
                val w = 0.088 / 4 * 0.92; val h = 0.022 / 3 * 0.88
                pen.on(panel.o, panel.r, panel.d); pen.at(u, v); pen.lift = 0.0040
                pen.rect(-w, -h, w, h, paint(0.075, 0.075, 0.08, 0.3))
                val s = LIGHTS[i]
                words(panel, s, u, v, min(h * 1.05, w * 1.72 * 6 / (s.length * 5.6 - 1.6)), shut, 0, 0.0050)
            }
            // The standby horizon, in its round case.
            val at = panel.moved(0.105, 0.050)
            for ((r0, h0, r1, h1) in listOf(doubleArrayOf(0.039, 0.0, 0.0385, 0.007), doubleArrayOf(0.0385, 0.007, 0.0345, 0.0095), doubleArrayOf(0.0345, 0.0095, 0.0312, 0.0045)))
                ring(at, r0, h0, r1, h1, bezel)
            pen.on(at.o, at.r, at.d); pen.at(0.0, 0.0); pen.lift = 0.0040; pen.ring(0.0, 0.0315, black)
            knob(at.moved(0.0, 0.0, 0.004), 0.029, 0.031, 0.0045, 0.4)

            // The gear: three lamps and a handle with a wheel for its end.
            soft(panel.moved(-0.205, 0.058, 0.0), Vec3(0.026, 0.026, 0.004), 0.003, plate)
            words(panel, "GEAR", -0.205, 0.0385, 0.0075, white, 0, 0.0052)
            soft(panel.moved(-0.285, 0.060, 0.0), Vec3(0.042, 0.023, 0.004), 0.003, plate)
            for (i in 0..3) { toggle(panel.moved(0.0, 0.0, 0.004), -0.314 + i * 0.0195, 0.062, i % 3 != 1); words(panel, listOf("BATT", "GEN", "APU", "EXT")[i], -0.314 + i * 0.0195, 0.0435, 0.0048, white, 0, 0.0052) }

            // Switches down the outsides, and along the panel's foot.
            val f = panel.moved(0.0, 0.0, 0.0035)
            words(f, "LIGHTS", -0.357, 0.100, 0.0065); words(f, "AIR", 0.357, 0.100, 0.0065)
            for (s in listOf(-1.0, 1.0)) {
                for (i in 0..1) { knob(f, s * 0.357 + (i - 0.5) * 0.034, 0.125, 0.0085, -1.0 + i * 1.7); }
                for (i in 0..2) for (j in 0..1) {
                    val u = s * 0.357 + (i - 1) * 0.022; val v = 0.170 + j * 0.040
                    toggle(f, u, v, (i + j) % 2 == 0)
                    words(f, listOf("ON", "AUTO", "HI", "BIT", "TEST", "ARM")[i + j * 3], u, v - 0.0165, 0.0046)
                }
                knob(f, s * 0.357, 0.262, 0.0135, 0.7 * s, 0.011)
                words(f, if (s < 0) "FLOOD" else "TEMP", s * 0.357, 0.240, 0.0050)
            }
            for (s in listOf(-1.0, 1.0)) {
                words(f, if (s < 0) "STORES" else "ENGINES", s * 0.172, 0.307, 0.0065)
                for (i in 0..3) {
                    val u = s * 0.172 + (i % 2 - 0.5) * 0.052; val v = 0.327 + (i / 2) * 0.036
                    key(f, u, v, 0.017, 0.0095, 0.005, if (i == 3) guard else key)
                    words(f, (if (s < 0) listOf("L BAY", "R BAY", "GUN", "DUMP") else listOf("ENG L", "ENG R", "START", "FIRE"))[i], u, v + 0.018, 0.0055)
                }
            }
        }

        /** A ring of revolution on [f]: from radius [r0] at height [h0] to [r1] at [h1]. */
        fun ring(f: Face, r0: Double, h0: Double, r1: Double, h1: Double, c: FloatArray, seg: Int = 32) {
            for (k in 0 until seg) {
                fun p(i: Int, r: Double, h: Double) = (2 * PI * i / seg).let { a -> f.at(r * sin(a), -r * cos(a), h) }
                fun n(i: Int) = (2 * PI * i / seg).let { a -> ((f.r * sin(a) - f.d * cos(a)) * (h1 - h0) + f.n * (r0 - r1)).normalized() }
                m.quadN(p(k, r0, h0), n(k), p(k + 1, r0, h0), n(k + 1), p(k + 1, r1, h1), n(k + 1), p(k, r1, h1), n(k), c)
            }
        }

        /** A raised frame round a dark glass, [w] by [h] in halves, [b] wide. */
        fun frame(u: Double, v: Double, w: Double, h: Double, b: Double, high: Double = 0.0065) {
            // Out from the glass: up the inner slope, across the top, down the outside.
            val steps = listOf(0.0 to 0.0036, b * 0.45 to high, b * 0.90 to high, b to high - 0.0015, b to -0.001)
            for (i in 0 until steps.size - 1) for (side in 0..3) {
                fun p(o: Double, up: Double, end: Int): Vec3 {
                    val x = w + o; val y = h + o
                    val (a, c) = listOf(-x to -y, x to -y, x to y, -x to y)[(side + end) % 4]
                    return panel.at(u + a, v + c, up)
                }
                val (o0, h0) = steps[i]; val (o1, h1) = steps[i + 1]
                val a = p(o0, h0, 0); val c = p(o0, h0, 1); val d = p(o1, h1, 1); val e = p(o1, h1, 0)
                val out = listOf(panel.d * -1.0, panel.r, panel.d, panel.r * -1.0)[side]
                val n = (panel.n * (o1 - o0) + out * (h0 - h1)).normalized()
                m.quadN(a, n, c, n, d, n, e, n, bezel)
            }
            pen.on(panel.o, panel.r, panel.d); pen.at(u, v); pen.lift = 0.0036
            pen.rect(-w, -h, w, h, screen)
        }

        /** A screen in a frame with five keys to a side. */
        fun mfd(u: Double, v: Double, r: Double) {
            val b = 0.0165; val high = 0.0100
            frame(u, v, r, r, b, high)
            val f = panel.moved(u, v, high)
            for (i in -2..2) for (s in listOf(-1.0, 1.0)) {
                key(f, i * r * 0.36, s * (r + b * 0.68), 0.0070, 0.0040, 0.0028, key); key(f, s * (r + b * 0.68), i * r * 0.36, 0.0040, 0.0070, 0.0028, key)
                pen.on(f.o, f.r, f.d); pen.at(0.0, 0.0); pen.lift = 0.0034
                pen.rect(i * r * 0.36 - 0.0028, s * (r + b * 0.68) - 0.0005, i * r * 0.36 + 0.0028, s * (r + b * 0.68) + 0.0005, faint)
                pen.rect(s * (r + b * 0.68) - 0.0005, i * r * 0.36 - 0.0028, s * (r + b * 0.68) + 0.0005, i * r * 0.36 + 0.0028, faint)
            }
            for (x in listOf(-1.0, 1.0)) for (y in listOf(-1.0, 1.0)) key(f, x * (r + b * 0.45), y * (r + b * 0.45), 0.0050, 0.0050, 0.0022, key.shade(0.75f))
        }

        /** The head-up display: the projector on the shield, two arms, and the edge of the glass. */
        fun display() {
            soft(Face(Vec3(0.945, 0.0, 0.232), Vec3.Y, Vec3(-1.0, 0.0, 0.12).normalized()), Vec3(0.092, 0.125, 0.026), 0.012, bezel, true)
            val top = Face(Vec3(0.945, 0.0, 0.232), Vec3.Y, Vec3(-1.0, 0.0, 0.12).normalized()).moved(0.0, 0.0, 0.0262)
            fun rect(u: Double, v: Double, w: Double, h: Double, up: Double, c: FloatArray) = flat(top.at(u - w, v - h, up), top.at(u + w, v - h, up), top.at(u + w, v + h, up), top.at(u - w, v + h, up), c, Vec3(0.9, 0.0, -3.0))
            rect(0.0, -0.005, 0.070, 0.082, 0.0004, black); rect(0.0, -0.005, 0.064, 0.076, 0.0008, paint(0.02, 0.055, 0.05, 0.93))
            for (s in listOf(-1.0, 1.0)) {
                val g = Cockpits.GLASS_HALF
                tube(curve(listOf(Vec3(0.905, s * 0.080, 0.226), Vec3(0.875, s * 0.145, 0.212), Vec3(0.846, s * (g + 0.004), 0.168), Vec3(0.842, s * (g + 0.004), 0.080)), 6), { 0.0075 - 0.00022 * it }, 10) { bezel }
            }
            // The glass's own edge, thin, round at the corners.
            val g = Cockpits.GLASS_HALF; val t = Cockpits.GLASS_TOP; val z = Cockpits.GLASS_BOTTOM; val c = 0.030
            val path = ArrayList<Vec3>()
            fun arc(y: Double, zz: Double, from: Double) { for (i in 0..5) { val a = from + PI / 2 * i / 5; path += Vec3(Cockpits.GLASS_X, y + c * cos(a), zz + c * sin(a)) } }
            arc(g - c, z - c, 0.0); arc(-g + c, z - c, PI / 2); arc(-g + c, t + c, PI); arc(g - c, t + c, 1.5 * PI)
            tube(path + path[0], { 0.0013 }, 6) { paint(0.13, 0.17, 0.155, 0.4) }
        }

        // ---- At the sides ----------------------------------------------------------------------------

        fun sides() {
            val sill = windows.sill
            for (s in listOf(-1.0, 1.0)) {
                fun p(x: Double, y: Double, z: Double) = Vec3(x, s * y, z)
                // The rail the canopy closes on, its seal, and the hooks that hold it.
                soft(0.05, s * 0.446, sill, 0.80, 0.036, 0.020, 0.012, grey.shade(0.9f), true)
                tube((0..16).map { p(0.85 - 1.6 * it / 16, 0.452, sill - 0.021) }, { 0.0070 }, 8) { black }
                for (x in listOf(0.58, 0.22, -0.14, -0.50)) { soft(x, s * 0.424, sill - 0.020, 0.022, 0.010, 0.012, 0.004, metal.shade(0.8f)); soft(x + 0.006, s * 0.424, sill - 0.034, 0.012, 0.007, 0.008, 0.003, metal) }
                // The wall: out under the rail, then down to the console.
                val xs = (0..12).map { 0.84 - 1.56 * it / 12 }
                sheet(xs.map { x -> listOf(p(x, 0.416, sill + 0.012), p(x, 0.426, sill + 0.035), p(x, 0.430, sill + 0.10), p(x, 0.430, TOP + 0.02)) }, wall)
                // Under the shield, beside the pedals.
                flat(p(1.25, 0.434, 0.47), p(0.74, 0.434, 0.36), p(0.74, 0.434, 0.95), p(1.25, 0.434, 0.95), wall.shade(0.35f))
                // A padded strip, and the joints of the panels above and below it.
                val side = Face(p(0.0, 0.4295, 0.0), Vec3.X * -s, Vec3.Z)
                fun u(x: Double) = -s * x
                soft(side.moved(u(0.13), 0.352), Vec3(0.40, 0.030, 0.012), 0.010, pad, true)
                for (x in listOf(0.70, 0.545, -0.285, -0.50)) { pen.on(side.o, side.r, side.d); pen.at(0.0, 0.0); pen.lift = 0.0012; pen.rect(u(x) - 0.0012, 0.300, u(x) + 0.0012, TOP, wall.shade(0.45f)) }
                // Circuit breakers below it.
                soft(side.moved(u(0.13), 0.440), Vec3(0.30, 0.042, 0.004), 0.003, plate)
                for (i in 0 until 14) for (j in 0..2) {
                    if ((i * 5 + j * 3) % 11 == 4) continue
                    val at = side.moved(u(0.13) + (i - 6.5) * 0.041, 0.416 + j * 0.026, 0.004)
                    m.cylinder(at.o, at.at(0.0, 0.0, 0.006), 0.0045, bezel, 8); m.cylinder(at.o, at.at(0.0, 0.0, 0.0085), 0.0028, if ((i + j) % 4 == 0) metal else key, 6)
                    words(at, listOf("5", "10", "15", "20")[(i + 2 * j) % 4], 0.0, 0.0105, 0.0046, faint)
                }
                // An air outlet that swivels, near the front.
                val duct = Face(p(0.625, 0.418, 0.345), (Vec3.X * -s + Vec3.Y * 0.35).normalized(), Vec3.Z)
                soft(side.moved(u(0.625), 0.345), Vec3(0.045, 0.040, 0.012), 0.010, plate)
                ring(duct, 0.027, 0.0, 0.025, 0.012, bezel, 20); ring(duct, 0.025, 0.012, 0.019, 0.013, bezel, 20); ring(duct, 0.019, 0.013, 0.016, 0.001, black, 20)
                for (k in -1..1) soft(duct.moved(0.0, k * 0.009, 0.006), Vec3(0.017, 0.0010, 0.005), 0.0008, key)
                // The console's body, with a soft inner edge.
                flat(p(0.80, INNER, TOP), p(-0.72, INNER, TOP), p(-0.72, INNER, 0.95), p(0.80, INNER, 0.95), console.shade(0.9f))
                flat(p(0.80, INNER, TOP), p(-0.72, INNER, TOP), p(-0.72, HALF, TOP), p(0.80, HALF, TOP), console)
                tube((0..10).map { p(0.80 - 1.52 * it / 10, INNER + 0.004, TOP + 0.004) }, { 0.0085 }, 10) { console }
            }
            // Behind the seat: a shelf with black boxes, and the bulkhead.
            for (s in listOf(-1.0, 1.0)) soft(-0.60, s * 0.27, 0.235, 0.105, 0.120, 0.055, 0.012, bezel)
            soft(-0.60, 0.0, 0.31, 0.115, 0.43, 0.030, 0.006, grey.shade(0.7f))
            flat(Vec3(-0.72, -HALF, 0.17), Vec3(-0.72, HALF, 0.17), Vec3(-0.72, HALF, 0.95), Vec3(-0.72, -HALF, 0.95), wall.shade(0.8f))
        }

        /** A plate of a console with its name along the top: from [x1] back to [x0], on side [s]. Gives the face things stand on. */
        fun plateOn(s: Double, x0: Double, x1: Double, name: String): Face {
            val f = Face(Vec3((x0 + x1) / 2, s * (INNER + HALF) / 2 + s * 0.004, TOP), Vec3.Y, Vec3.X * -1.0)
            val h = (x1 - x0) / 2 - 0.002
            soft(f, Vec3(0.074, h, 0.005), 0.003, plate)
            val top = f.moved(0.0, 0.0, 0.005)
            for (x in listOf(-1, 1)) for (y in listOf(-1, 1)) screw(top, x * 0.067, y * (h - 0.007), 0.0028)
            words(top, name, 0.0, -h + 0.009, 0.0068)
            return top
        }

        fun left() {
            // The throttles' slide; the levers themselves are drawn by the app.
            val q = plateOn(-1.0, 0.070, 0.410, "THROTTLE")
            soft(q.moved(0.0, 0.004, 0.006), Vec3(0.050, 0.128, 0.008), 0.006, bezel)
            for (u in listOf(-0.013, 0.013)) { pen.on(q.o, q.r, q.d); pen.at(0.0, 0.0); pen.lift = 0.0146; pen.rect(u - 0.0045, -0.105, u + 0.0045, 0.112, paint(0.015, 0.015, 0.018, 0.02)) }
            for ((v, s) in listOf(-0.095 to "MAX", -0.035 to "MIL", 0.095 to "IDLE")) words(q, s, 0.037, v, 0.0068, white, 0, 0.0146)

            val fuel = plateOn(-1.0, 0.420, 0.560, "FUEL")
            knob(fuel, -0.035, 0.005, 0.014, 0.6, 0.013); for (i in 0..2) { toggle(fuel, 0.012 + i * 0.021, 0.0, i != 1); words(fuel, listOf("L", "BAL", "R")[i], 0.012 + i * 0.021, -0.020, 0.0055) }
            for (i in 0..3) { key(fuel, -0.045 + i * 0.030, 0.042, 0.011, 0.008, 0.004, key) }
            val trim = plateOn(-1.0, -0.060, 0.060, "TRIM")
            m.sphere(trim.at(-0.030, 0.008, 0.004), 0.013, black, 6, 10); ring(trim.moved(-0.030, 0.008), 0.020, 0.0, 0.0165, 0.004, metal, 18)
            for (i in 0..1) { toggle(trim, 0.018 + i * 0.026, 0.010, i == 0); words(trim, listOf("YAW", "ROLL")[i], 0.018 + i * 0.026, -0.012, 0.0055) }
            val com = plateOn(-1.0, -0.230, -0.070, "RADIO")
            for (i in 0..1) for (j in 0..1) knob(com, -0.038 + i * 0.076, -0.018 + j * 0.052, 0.012, -1.2 + i * 1.0 + j * 0.6)
            for (j in 0..3) key(com, 0.0, -0.030 + j * 0.021, 0.011, 0.0075, 0.004, key)
            val test = plateOn(-1.0, -0.420, -0.240, "TEST")
            for (i in 0..3) for (j in 0..2) if ((i + j) % 4 != 3) toggle(test, -0.045 + i * 0.030, -0.030 + j * 0.040, (i * j) % 2 == 0) else knob(test, -0.045 + i * 0.030, -0.030 + j * 0.040, 0.008, 0.3)
            // To throw the canopy off: striped, on the wall.
            stripes(curve(listOf(Vec3(0.475, -0.418, 0.392), Vec3(0.480, -0.392, 0.396), Vec3(0.445, -0.385, 0.398), Vec3(0.410, -0.392, 0.396), Vec3(0.415, -0.418, 0.392)), 6), 0.0055)
            // Air for the pilot and the suit.
            tube(curve(listOf(Vec3(-0.16, -0.300, 0.505), Vec3(-0.15, -0.285, 0.455), Vec3(-0.17, -0.240, 0.450), Vec3(-0.22, -0.205, 0.560), Vec3(-0.27, -0.175, 0.660)), 14), { if (it % 2 == 0) 0.0165 else 0.0140 }, 10) { black.shade(1.4f) }
        }

        fun right() {
            // Where the stick stands, in a rubber boot, with a rest for the arm behind it.
            val base = plateOn(1.0, 0.130, 0.330, "")
            ring(base.moved(0.0, 0.004), 0.050, 0.0, 0.047, 0.008, bezel, 24)
            for (i in 0..4) ring(base.moved(0.0, 0.004), 0.046 - i * 0.006, 0.008 + i * 0.006, 0.040 - i * 0.006, if (i % 2 == 0) 0.016 + i * 0.006 else 0.013 + i * 0.006, pad, 20)
            soft(-0.045, 0.350, 0.478, 0.140, 0.052, 0.024, 0.016, pad, true)

            val nav = plateOn(1.0, 0.340, 0.480, "NAV")
            knob(nav, 0.034, 0.006, 0.014, -0.5, 0.013)
            for (i in 0..2) for (j in 0..2) key(nav, -0.050 + i * 0.022, -0.018 + j * 0.024, 0.009, 0.008, 0.004, key)
            val lights = plateOn(1.0, 0.490, 0.600, "OXYGEN")
            for (i in 0..2) { toggle(lights, -0.040 + i * 0.040, 0.012, i == 1, 1.15); words(lights, listOf("EMER", "100", "ON")[i], -0.040 + i * 0.040, -0.014, 0.0055) }
            val air = plateOn(1.0, -0.420, -0.200, "ANTI ICE")
            for (i in 0..2) { knob(air, -0.044 + i * 0.044, -0.045, 0.012, -0.8 + i * 0.8); for (j in 0..1) toggle(air, -0.044 + i * 0.044, 0.010 + j * 0.045, (i + j) % 2 == 0) }
        }

        /** A pull handle in yellow and black. */
        fun stripes(path: List<Vec3>, r: Double) = tube(path, { r }, 8) { if (it / 2 % 2 == 0) yellow else black }

        // ---- The seat, and what is in front of it -----------------------------------------------------

        fun seat() {
            val frame = paint(0.17, 0.175, 0.18, 0.16)
            soft(-0.055, 0.0, 0.800, 0.235, 0.195, 0.048, 0.030, cushion, true)
            soft(-0.055, 0.0, 0.875, 0.245, 0.225, 0.055, 0.012, frame)
            for (s in listOf(-1.0, 1.0)) {
                soft(-0.060, s * 0.218, 0.780, 0.245, 0.018, 0.085, 0.010, frame)
                soft(-0.405, s * 0.225, 0.400, 0.055, 0.022, 0.470, 0.012, frame)
                // The handles that fire it.
                stripes(curve(listOf(Vec3(0.145, s * 0.205, 0.742), Vec3(0.150, s * 0.206, 0.690), Vec3(0.100, s * 0.206, 0.670), Vec3(0.045, s * 0.206, 0.690), Vec3(0.040, s * 0.205, 0.742)), 7), 0.0085)
                // Shoulder straps, and the lap belt lying open on the cushion.
                ribbon(curve(listOf(Vec3(-0.352, s * 0.075, 0.115), Vec3(-0.296, s * 0.085, 0.200), Vec3(-0.288, s * 0.100, 0.420), Vec3(-0.282, s * 0.120, 0.640), Vec3(-0.215, s * 0.135, 0.744)), 6), 0.022, strap)
                ribbon(curve(listOf(Vec3(-0.230, s * 0.192, 0.725), Vec3(-0.140, s * 0.150, 0.744), Vec3(-0.050, s * 0.070, 0.748)), 6), 0.022, strap)
                soft(-0.040, s * 0.060, 0.744, 0.020, 0.026, 0.006, 0.004, metal)
                soft(-0.290, s * 0.098, 0.400, 0.007, 0.028, 0.022, 0.004, metal.shade(0.8f))
            }
            soft(-0.335, 0.0, 0.440, 0.036, 0.185, 0.300, 0.028, cushion, true)
            for (z in listOf(0.30, 0.44, 0.58)) soft(-0.300, 0.0, z, 0.004, 0.170, 0.002, 0.0015, cushion.shade(0.55f))
            // The box with the parachute, its cushion, and the spikes that break the canopy.
            soft(-0.440, 0.0, 0.010, 0.070, 0.165, 0.125, 0.022, frame, true)
            soft(-0.362, 0.0, 0.015, 0.020, 0.105, 0.085, 0.016, pad, true)
            for (s in listOf(-1.0, 1.0)) { soft(-0.450, s * 0.150, -0.135, 0.030, 0.012, 0.040, 0.006, metal.shade(0.7f)); soft(-0.372, s * 0.138, 0.015, 0.012, 0.018, 0.070, 0.008, frame.shade(1.3f)) }
            soft(-0.368, 0.0, -0.092, 0.003, 0.060, 0.014, 0.002, yellow)
        }

        /** A strap along [path], [w] wide in halves. */
        fun ribbon(path: List<Vec3>, w: Double, c: FloatArray) = sheet(path.map { p -> listOf(-1.0, -0.8, 0.8, 1.0).map { p + Vec3(if (abs(it) < 0.9) 0.004 else 0.0, it * w, if (abs(it) < 0.9) -0.003 else 0.0) } }, c, Vec3(0.6, 0.0, -0.4))

        fun feet() {
            val floor = paint(0.23, 0.235, 0.24, 0.12)
            flat(Vec3(1.25, -HALF, 0.95), Vec3(1.25, HALF, 0.95), Vec3(-0.72, HALF, 0.95), Vec3(-0.72, -HALF, 0.95), floor)
            flat(Vec3(1.25, -HALF, 0.40), Vec3(1.25, HALF, 0.40), Vec3(1.25, HALF, 0.95), Vec3(1.25, -HALF, 0.95), floor.shade(0.3f))
            for (s in listOf(-1.0, 1.0)) {
                soft(0.52, s * 0.135, 0.944, 0.30, 0.085, 0.008, 0.004, metal.shade(0.6f))
                for (k in 0..11) soft(0.28 + k * 0.044, s * 0.135, 0.934, 0.003, 0.075, 0.003, 0.0015, metal.shade(0.8f))
                val pedal = Face(Vec3(0.965, s * 0.135, 0.760), Vec3.Y, Vec3(-0.30, 0.0, 1.0).normalized())
                soft(pedal, Vec3(0.058, 0.082, 0.009), 0.006, metal.shade(0.7f), true)
                for (k in -2..2) soft(pedal.moved(0.0, k * 0.027, 0.010), Vec3(0.050, 0.004, 0.003), 0.002, black)
                soft(1.03, s * 0.135, 0.72, 0.070, 0.014, 0.014, 0.006, metal.shade(0.6f))
            }
        }
    }

    private val LIGHTS = listOf("STALL", "OVER G", "SPEED", "FUEL LO", "ENG OUT", "GEAR", "BRAKE", "AIRBRK", "BURNER", "FLAPS", "THRUST", "DROP")

    // ---- Light ---------------------------------------------------------------------------------------

    /**
     * Darkens every point by how much of the sky it can't see, which is what makes a hole look deep. Rays
     * go out from each through [solid]; big faces are cut up first, so that the shade can change across them.
     */
    private fun shaded(solid: FloatArray, drawn: FloatArray): FloatArray {
        val fine = cut(solid, 0.10f)
        val cell = 0.04f
        val lo = floatArrayOf(-0.85f, -0.55f, -0.25f)
        val n = intArrayOf(56, 28, 32)
        val held = Array(n[0] * n[1] * n[2]) { IntArray(0) }
        fun slot(v: Float, k: Int) = floor((v - lo[k]) / cell).toInt().coerceIn(0, n[k] - 1)
        for (t in solid.indices step 30) {
            val a = IntArray(3); val b = IntArray(3)
            for (k in 0..2) { a[k] = slot(minOf(solid[t + k], solid[t + 10 + k], solid[t + 20 + k]) - 0.001f, k); b[k] = slot(maxOf(solid[t + k], solid[t + 10 + k], solid[t + 20 + k]) + 0.001f, k) }
            for (x in a[0]..b[0]) for (y in a[1]..b[1]) for (z in a[2]..b[2]) { val i = (x * n[1] + y) * n[2] + z; held[i] = held[i] + t }
        }
        val rays = (0 until 96).map { k -> val z = 1 - (2 * k + 1) / 96.0; val r = sqrt(1 - z * z); val a = k * 2.39996; doubleArrayOf(r * cos(a), r * sin(a), z) }

        /** Whether a ray from [p] along [d] meets anything within the cockpit, before [far] times [d]. */
        fun blocked(p: DoubleArray, d: DoubleArray, far: Double = 1e9): Boolean {
            val at = IntArray(3); val step = IntArray(3); val next = DoubleArray(3); val each = DoubleArray(3)
            for (k in 0..2) {
                val g = (p[k] - lo[k]) / cell
                at[k] = floor(g).toInt()
                if (at[k] < 0 || at[k] >= n[k]) return false
                step[k] = if (d[k] >= 0) 1 else -1
                each[k] = if (abs(d[k]) < 1e-9) 1e9 else cell / abs(d[k])
                next[k] = if (abs(d[k]) < 1e-9) 1e9 else (if (d[k] >= 0) at[k] + 1 - g else g - at[k]) * each[k]
            }
            while (true) {
                for (t in held[(at[0] * n[1] + at[1]) * n[2] + at[2]]) if (hits(solid, t, p, d, far)) return true
                val k = if (next[0] < next[1]) (if (next[0] < next[2]) 0 else 2) else (if (next[1] < next[2]) 1 else 2)
                at[k] += step[k]
                if (at[k] < 0 || at[k] >= n[k]) return false
                next[k] += each[k]
            }
        }

        val every = seen(fine) + drawn
        // What the pilot can't see from anywhere the head goes is left out: the insides and the backs of things.
        val heads = listOf(Vec3.ZERO, Vec3(0.05, 0.0, 0.0), Vec3(0.0, 0.05, 0.0), Vec3(0.0, -0.05, 0.0), Vec3(0.0, 0.0, 0.05))
        val shown = BooleanArray(every.size / 30)
        IntStream.range(0, shown.size).parallel().forEach { k ->
            val t = k * 30
            fun at(b: Double, c: Double) = Vec3(every[t] * (1 - b - c) + every[t + 10] * b + every[t + 20] * c, every[t + 1] * (1 - b - c) + every[t + 11] * b + every[t + 21] * c, every[t + 2] * (1 - b - c) + every[t + 12] * b + every[t + 22] * c)
            val a = at(0.0, 0.0); val b = at(1.0, 0.0); val c = at(0.0, 1.0)
            // From a place every centimetre: it may show only through a slit.
            val steps = (max((b - a).length(), max((c - b).length(), (a - c).length())) / 0.010).toInt().coerceIn(3, 9)
            shown[k] = every[t + 9] < 0f || (0..steps).any { i -> (0..steps - i).any { j ->
                val p = at(0.01 + 0.97 * i / steps, 0.01 + 0.97 * j / steps)
                heads.any { h -> val d = h - p; val off = d.normalized() * 0.0015; !blocked(doubleArrayOf(p.x + off.x, p.y + off.y, p.z + off.z), doubleArrayOf(d.x, d.y, d.z), 1.0) }
            } }
        }
        val out = MeshBuilder()
        for (k in shown.indices) if (shown[k]) for (c in 0..2) out.corner(every.copyOfRange(k * 30 + c * 10, k * 30 + c * 10 + 10))
        val all = out.build()
        IntStream.range(0, all.size / 10).parallel().forEach { v ->
            val i = v * 10
            if (all[i + 9] < 0f) return@forEach
            val nn = Vec3(all[i + 3].toDouble(), all[i + 4].toDouble(), all[i + 5].toDouble()).normalized()
            val p = doubleArrayOf(all[i] + nn.x * 0.004, all[i + 1] + nn.y * 0.004, all[i + 2] + nn.z * 0.004)
            var open = 0.0; var sum = 0.0
            for (d in rays) {
                val facing = d[0] * nn.x + d[1] * nn.y + d[2] * nn.z
                if (facing < 0.05) continue
                sum += facing
                if (!blocked(p, d)) open += facing
            }
            // What isn't lit by the sky is lit a little by the rest of the cockpit.
            val f = (0.34 + 0.74 * (open / sum).pow(0.7)).pow(1 / 2.2).toFloat()
            for (k in 6..8) all[i + k] = (all[i + k] * f).coerceAtMost(1f)
        }
        return all
    }

    /** [mesh] without what faces away from the pilot, wherever the head is. */
    private fun seen(mesh: FloatArray): FloatArray {
        val out = MeshBuilder()
        for (t in mesh.indices step 30) {
            val towards = (0..2).any { k ->
                val i = t + k * 10
                val x = -mesh[i]; val y = -mesh[i + 1]; val z = -mesh[i + 2]
                (x * mesh[i + 3] + y * mesh[i + 4] + z * mesh[i + 5]) > -0.15f - 0.05f * sqrt(x * x + y * y + z * z)
            }
            if (towards) for (k in 0..2) out.corner(mesh.copyOfRange(t + k * 10, t + k * 10 + 10))
        }
        return out.build()
    }

    /** Whether the ray meets the triangle that starts at [t]. */
    private fun hits(m: FloatArray, t: Int, p: DoubleArray, d: DoubleArray, far: Double): Boolean {
        val ax = m[t].toDouble(); val ay = m[t + 1].toDouble(); val az = m[t + 2].toDouble()
        val e1x = m[t + 10] - ax; val e1y = m[t + 11] - ay; val e1z = m[t + 12] - az
        val e2x = m[t + 20] - ax; val e2y = m[t + 21] - ay; val e2z = m[t + 22] - az
        val px = d[1] * e2z - d[2] * e2y; val py = d[2] * e2x - d[0] * e2z; val pz = d[0] * e2y - d[1] * e2x
        val det = e1x * px + e1y * py + e1z * pz
        if (abs(det) < 1e-12) return false
        val sx = p[0] - ax; val sy = p[1] - ay; val sz = p[2] - az
        val u = (sx * px + sy * py + sz * pz) / det
        if (u < 0 || u > 1) return false
        val qx = sy * e1z - sz * e1y; val qy = sz * e1x - sx * e1z; val qz = sx * e1y - sy * e1x
        val v = (d[0] * qx + d[1] * qy + d[2] * qz) / det
        if (v < 0 || u + v > 1) return false
        return ((e2x * qx + e2y * qy + e2z * qz) / det).let { it > 0.002 && it < far }
    }

    /** Halves the longest side of every triangle until none is longer than [most] metres. */
    private fun cut(mesh: FloatArray, most: Float): FloatArray {
        val out = MeshBuilder()
        fun go(a: FloatArray, b: FloatArray, c: FloatArray) {
            fun d(p: FloatArray, q: FloatArray) = (p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2])
            val ab = d(a, b); val bc = d(b, c); val ca = d(c, a)
            val long = maxOf(ab, bc, ca)
            fun half(p: FloatArray, q: FloatArray) = FloatArray(10) { (p[it] + q[it]) / 2 }
            when {
                long <= most * most -> { out.corner(a); out.corner(b); out.corner(c) }
                long == ab -> half(a, b).let { go(a, it, c); go(it, b, c) }
                long == bc -> half(b, c).let { go(a, b, it); go(a, it, c) }
                else -> half(c, a).let { go(a, b, it); go(it, b, c) }
            }
        }
        for (t in mesh.indices step 30) go(mesh.copyOfRange(t, t + 10), mesh.copyOfRange(t + 10, t + 20), mesh.copyOfRange(t + 20, t + 30))
        return out.build()
    }
}
