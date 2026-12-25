package jetsim.render

import jetsim.physics.AircraftSpec
import jetsim.physics.Vec3
import jetsim.render.ModelKit.cap
import jetsim.render.ModelKit.duct
import jetsim.render.ModelKit.flush
import jetsim.render.ModelKit.loft
import jetsim.render.ModelKit.mark
import jetsim.render.ModelKit.mesh
import jetsim.render.ModelKit.mirrored
import jetsim.render.ModelKit.navLight
import jetsim.render.ModelKit.onWing
import jetsim.render.ModelKit.panelOf
import jetsim.render.ModelKit.plate
import jetsim.render.ModelKit.stitch
import jetsim.render.ModelKit.surface
import jetsim.render.ModelKit.wheel
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.pow
import kotlin.math.sign
import kotlin.math.sin

/**
 * The stealth fighter: a chined forebody between two slanted intakes, clipped diamond wings,
 * canted fins, hexagonal tailplanes on short booms and flat nozzles. Outlines follow a
 * public three-view drawing of the F-22 class, measured to about 0.1 m.
 */
internal object ModelFighter {
    private val skin = ModelKit.skin(0.56f, 0.58f, 0.60f)
    private val wing = skin.onWing()
    /** The paler border round every edge of the aircraft: radar-absorbent, no panel lines. */
    private val edge = rgb(0.61f, 0.63f, 0.645f, 0.20f)
    private val glass = rgb(0.60f, 0.47f, 0.20f, 1.0f)
    private val nozzlePaint = rgb(0.30f, 0.295f, 0.29f, 0.18f)

    // Half cross-section, one row a station:
    // x, spine z, shoulder (y, z), upper side (y, z), chine (y, z), lower corner (y, z), belly z.
    private val hull = Curve(listOf(
        doubleArrayOf(9.80, 0.10, 0.01, 0.11, 0.02, 0.12, 0.02, 0.14, 0.01, 0.16, 0.17),
        doubleArrayOf(9.45, 0.00, 0.08, 0.01, 0.16, 0.06, 0.20, 0.13, 0.09, 0.28, 0.29),
        doubleArrayOf(9.12, -0.13, 0.14, -0.11, 0.27, 0.00, 0.35, 0.12, 0.15, 0.37, 0.39),
        doubleArrayOf(8.51, -0.32, 0.22, -0.28, 0.43, -0.11, 0.54, 0.09, 0.22, 0.51, 0.53),
        doubleArrayOf(7.90, -0.47, 0.28, -0.42, 0.55, -0.20, 0.67, 0.04, 0.27, 0.59, 0.61),
        doubleArrayOf(7.28, -0.60, 0.33, -0.54, 0.64, -0.28, 0.77, 0.00, 0.30, 0.65, 0.67),
        doubleArrayOf(6.40, -0.68, 0.38, -0.62, 0.71, -0.35, 0.85, -0.05, 0.31, 0.72, 0.74),
        doubleArrayOf(5.45, -0.74, 0.45, -0.68, 0.76, -0.42, 0.90, -0.10, 0.30, 0.79, 0.81),
        doubleArrayOf(4.60, -0.84, 0.50, -0.74, 0.80, -0.48, 0.92, -0.14, 0.28, 0.85, 0.87),
        doubleArrayOf(4.00, -1.02, 0.46, -0.84, 0.95, -0.55, 1.15, -0.12, 0.40, 0.86, 0.88),
        doubleArrayOf(3.30, -1.08, 0.45, -0.90, 1.30, -0.55, 1.98, -0.05, 1.22, 0.86, 0.88),
        doubleArrayOf(2.40, -0.97, 0.48, -0.86, 1.36, -0.56, 2.08, -0.04, 1.30, 0.87, 0.88),
        doubleArrayOf(1.20, -0.85, 0.60, -0.81, 1.40, -0.56, 2.24, -0.02, 1.34, 0.87, 0.88),
        doubleArrayOf(-1.00, -0.81, 0.70, -0.80, 1.42, -0.55, 2.10, 0.00, 1.36, 0.86, 0.87),
        doubleArrayOf(-3.00, -0.80, 0.78, -0.79, 1.42, -0.52, 2.00, 0.02, 1.34, 0.78, 0.80),
        doubleArrayOf(-4.60, -0.76, 0.80, -0.75, 1.36, -0.62, 1.80, 0.04, 1.26, 0.62, 0.64),
        doubleArrayOf(-5.50, -0.585, 0.80, -0.583, 1.22, -0.570, 1.62, 0.05, 1.16, 0.565, 0.565),
    ))

    /** Points added along each side of the hull between the measured ones. */
    private val fine: Int get() = if (Detail.level > 0.5) 5 else 2
    private val chine: Int get() = 3 * fine
    /** The rounded lower corner is three points: the middle one lies on the measured corner's inside. */
    private val creases: Set<Int> get() = setOf(chine, 2 * (chine + 4 + fine) - chine)

    /**
     * The right half of the cross-section at [x]: one smooth curve from the spine over the shoulder
     * to the chine, a flat side down to a rounded corner, and a flat belly.
     */
    private fun half(x: Double): List<Pair<Double, Double>> = hull.at(x).let { s ->
        val p = listOf(doubleArrayOf(0.0, s[1]), doubleArrayOf(s[2], s[3]), doubleArrayOf(s[4], s[5]), doubleArrayOf(s[6], s[7]))
        val d = DoubleArray(3) { hypot(p[it + 1][0] - p[it][0], p[it + 1][1] - p[it][1]).coerceAtLeast(1e-6) }
        fun secant(i: Int, k: Int) = (p[i + 1][k] - p[i][k]) / d[i]
        val slopes = Array(4) { i -> DoubleArray(2) { k -> when (i) {
            0 -> if (k == 0) 1.0 else 0.0
            3 -> secant(2, k)
            else -> (secant(i - 1, k) * d[i] + secant(i, k) * d[i - 1]) / (d[i - 1] + d[i])
        } } }
        val out = ArrayList<Pair<Double, Double>>()
        for (i in 0..2) for (j in 0 until fine) {
            val t = j.toDouble() / fine
            fun v(k: Int) = (1 + 2 * t) * (1 - t) * (1 - t) * p[i][k] + t * (1 - t) * (1 - t) * d[i] * slopes[i][k] + t * t * (3 - 2 * t) * p[i + 1][k] + t * t * (t - 1) * d[i] * slopes[i + 1][k]
            out += v(0) to v(1)
        }
        val a = p[3]; val c = doubleArrayOf(s[8], s[9]); val e = doubleArrayOf(0.0, s[10])
        val la = hypot(a[0] - c[0], a[1] - c[1]); val le = hypot(e[0] - c[0], e[1] - c[1])
        val r = minOf(0.09, 0.3 * la, 0.3 * le)
        val c1 = doubleArrayOf(c[0] + (a[0] - c[0]) * r / la, c[1] + (a[1] - c[1]) * r / la); val c3 = doubleArrayOf(c[0] + (e[0] - c[0]) * r / le, c[1] + (e[1] - c[1]) * r / le)
        out += a[0] to a[1]
        out += (a[0] + c1[0]) / 2 to (a[1] + c1[1]) / 2
        out += c1[0] to c1[1]
        out += (c1[0] + 2 * c[0] + c3[0]) / 4 to (c1[1] + 2 * c[1] + c3[1]) / 4
        out += c3[0] to c3[1]
        for (j in 1..fine) out += c3[0] * (1 - j.toDouble() / fine) to c3[1] + (e[1] - c3[1]) * j / fine
        out
    }

    /** The belly's z at [x], [y]. */
    private fun belly(x: Double, y: Double): Double {
        val s = hull.at(x)
        val a = abs(y)
        return if (a <= s[8]) s[10] + (s[9] - s[10]) * a / s[8] else s[9] + (s[7] - s[9]) * ((a - s[8]) / (s[6] - s[8])).coerceAtMost(1.0)
    }

    /** The upper skin at [x], [y]. */
    private fun top(x: Double, y: Double): Vec3 {
        val h = half(x); val a = abs(y)
        val i = (0 until chine).firstOrNull { a <= h[it + 1].first } ?: (chine - 1)
        val t = ((a - h[i].first) / (h[i + 1].first - h[i].first)).coerceIn(0.0, 1.0)
        return Vec3(x, y, h[i].second + (h[i + 1].second - h[i].second) * t)
    }

    private fun wingPlan(side: Double) = Planform(listOf(
        Planform.Station(Vec3(1.45, side * 1.90, -0.03), Vec3(-6.05, side * 1.90, -0.03), 0.26, 0.22),
        Planform.Station(Vec3(0.55, side * 3.03, 0.00), Vec3(-5.78, side * 3.03, 0.00), 0.17, 0.13),
        Planform.Station(Vec3(-2.06, side * 6.05, 0.09), Vec3(-4.72, side * 6.05, 0.09), 0.065, 0.05),
        Planform.Station(Vec3(-2.78, side * 6.80, 0.12), Vec3(-3.97, side * 6.80, 0.12), 0.02, 0.02),
    ), ModelKit.UP)

    private fun tailPlan(side: Double) = Planform(listOf(
        Planform.Station(Vec3(-4.45, side * 1.30, 0.06), Vec3(-7.75, side * 1.30, 0.06), 0.10, 0.09),
        Planform.Station(Vec3(-5.85, side * 2.89, 0.06), Vec3(-9.15, side * 2.89, 0.06), 0.075, 0.07),
        Planform.Station(Vec3(-7.34, side * 4.52, 0.06), Vec3(-8.64, side * 4.52, 0.06), 0.02, 0.02),
    ), ModelKit.UP)

    private val cant = Math.toRadians(26.0)
    private fun finPlan(side: Double): Planform {
        val up = Vec3(0.0, side * sin(cant), -cos(cant))
        val root = Vec3(0.0, side * 1.58, -0.30)
        fun s(le: Double, te: Double, h: Double, t: Double) = Planform.Station(root + Vec3(le, 0.0, 0.0) + up * h, root + Vec3(te, 0.0, 0.0) + up * h, t, t)
        return Planform(listOf(s(-3.10, -7.35, 0.0, 0.15), s(-4.45, -6.02, 2.95, 0.045), s(-4.62, -5.86, 3.12, 0.015)), Vec3(0.0, side * cos(cant), sin(cant)))
    }

    private const val LEF_V = 0.13
    private const val TE_V = 0.74

    fun build(spec: AircraftSpec): List<Part> {
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()

        val xs = hull.rings(9.80, -5.50, Detail.step(0.65))
        body.stitch(xs.map { mirrored(it, half(it)) }, creases) { r, _ -> if (xs[r] > 9.1) edge else skin }
        body.cap(mirrored(9.80, half(9.80)), edge, Vec3.X)
        body.cap(mirrored(-5.50, half(-5.50)), ModelKit.fanFace, ModelKit.BACK)

        for (side in listOf(-1.0, 1.0)) {
            intake(body, side)
            nozzle(body, side)
            // The boom outboard of the nozzle that carries the fin and tailplane.
            body.loft(Body(listOf(
                doubleArrayOf(-3.6, 0.50, 0.56, 0.56, 0.06, side * 1.40), doubleArrayOf(-4.6, 0.46, 0.52, 0.52, 0.07, side * 1.40), doubleArrayOf(-6.0, 0.27, 0.36, 0.36, 0.06, side * 1.39),
                doubleArrayOf(-7.2, 0.12, 0.16, 0.16, 0.06, side * 1.35), doubleArrayOf(-7.80, 0.03, 0.04, 0.04, 0.06, side * 1.32),
            ), power = 2.5), skin, around = 14, step = 0.6)
        }

        for (side in listOf(-1.0, 1.0)) {
            val w = wingPlan(side)
            val u1 = w.us[1]; val u2 = w.us[2]; val mid = w.uAt(4.63)
            body.panelOf(w, 0.0, 1.0, LEF_V, TE_V, wing, nu = 8, nv = 5)
            // On into the hull, so the wing grows out of the side instead of standing against it.
            val root = Planform.Station(Vec3(1.45, side * 1.90, -0.03), Vec3(-6.05, side * 1.90, -0.03), 0.26, 0.22)
            body.panelOf(Planform(listOf(Planform.Station(root.le.copy(y = side * 1.40), root.te.copy(y = side * 1.40), 0.24, 0.20), root), ModelKit.UP), 0.0, 1.0, 0.0, 1.0, wing, nu = 1, nv = 7)
            body.panelOf(w, 0.0, 0.07, 0.0, LEF_V, edge, nu = 1, nv = 3)
            body.panelOf(w, u2, 1.0, 0.0, LEF_V, edge, nu = 2, nv = 3)
            body.panelOf(w, 0.0, u1, TE_V, 1.0, wing, nu = 1, nv = 2)
            body.panelOf(w, u2, 1.0, TE_V, 1.0, edge, nu = 1, nv = 2)
            parts += surface(PartKind.LEADING_EDGE_FLAP, w, 0.07, u2, 0.0, LEF_V, edge, side).let { p ->
                // A leading edge is hinged at its back, not its front.
                val (pivot, axis) = w.hinge(0.07, u2, LEF_V)
                Part(p.kind, p.mesh, pivot, axis, side)
            }
            parts += surface(PartKind.FLAPERON, w, u1, mid, TE_V, 1.0, edge, side)
            parts += surface(PartKind.AILERON, w, mid, u2, TE_V, 1.0, edge, side)
            body.navLight(w.at(1.0, 0.3), side)

            val f = finPlan(side)
            body.panelOf(f, 0.0, 1.0, 0.0, 0.70, wing, nu = 6, nv = 5)
            body.panelOf(f, 0.0, 0.06, 0.70, 1.0, wing, nu = 1, nv = 2)
            body.panelOf(f, 0.93, 1.0, 0.70, 1.0, edge, nu = 1, nv = 2)
            parts += surface(PartKind.RUDDER, f, 0.06, 0.93, 0.70, 1.0, edge, side, upward = true)
            for (s in listOf(true, false)) {
                body.mark(f, 0.06 to 0.004, 0.97 to 0.004, 0.97 to 0.11, 0.06 to 0.07, edge, s)
                body.mark(w, 0.10 to LEF_V, u2 to LEF_V, u2 to LEF_V + 0.05, 0.10 to LEF_V + 0.02, edge, s)
            }

            val st = tailPlan(side)
            parts += Part(PartKind.STAB, mesh {
                panelOf(st, 0.0, 1.0, 0.0, 1.0, wing, nu = 5, nv = 6)
                for (s in listOf(true, false)) {
                    mark(st, 0.0 to 0.004, 0.98 to 0.004, 0.98 to 0.20, 0.0 to 0.09, edge, s, 6)
                    mark(st, 0.0 to 0.90, 0.98 to 0.80, 0.98 to 0.99, 0.0 to 0.99, edge, s, 6)
                }
            }, Vec3(-7.0, side * 1.30, 0.06), Vec3.Y, side)
        }

        details(body)
        // A panel of the spine behind the cockpit, hinged at its front edge, over a dark well.
        body.decal(listOf(top(0.48, -0.40), top(0.48, 0.40), top(-1.48, 0.40), top(-1.48, -0.40)), ModelKit.UP, rgb(0.08f, 0.08f, 0.085f, 0.06f), 0.2)
        parts += Part(PartKind.SPEED_BRAKE, mesh { flush(6, 6, skin, ModelKit.UP) { u, v -> top(0.5 - 2.0 * u, -0.42 + 0.84 * v) } }, Vec3(0.5, 0.0, hull.at(0.5)[1]), Vec3.Y)
        parts += Part(PartKind.BODY, body.build())
        parts += Part(PartKind.CANOPY, canopy())
        parts += Part(PartKind.PILOT, mesh { frame(); cockpit(spec.cockpit) })
        parts += CockpitFighter.build(spec, spec.cockpit)
        gear(spec, parts)

        parts += Part(PartKind.STROBES, mesh {
            for (side in listOf(-1.0, 1.0)) box(finPlan(side).at(1.0, 0.5), Vec3(0.08, 0.04, 0.05), ModelKit.white)
            box(Vec3(-1.0, 0.0, 0.89), Vec3(0.08, 0.08, 0.03), ModelKit.red)
        })
        parts += Part(PartKind.NOZZLE_GLOW, mesh {
            for (n in spec.nozzles) for ((x, k) in listOf(0.75 to 0.95f, 0.02 to 0.35f)) {
                val c = n + Vec3(x, 0.0, 0.0)
                quad(c + Vec3(0.0, -0.36, -0.20), c + Vec3(0.0, 0.36, -0.20), c + Vec3(0.0, 0.36, 0.20), c + Vec3(0.0, -0.36, 0.20), floatArrayOf(1.0f, 0.62f, 0.28f, k))
            }
        })
        val bays = mutableListOf(Openings.pair(PartKind.NOSE_DOOR, 5.75, 3.92, 0.28, 0.12), Opening(rim(0.045), -0.10, up = true, paint = rgb(0.10f, 0.105f, 0.11f, 0.08f), ribs = false))
        for (s in listOf(-1.0, 1.0)) bays += Openings.single(PartKind.MAIN_DOOR, -0.80, -3.20, s * 1.70, s * 0.62, -0.12, 80.0)
        return ModelKit.finish(spec, parts, Markings.fighter(), spec.nozzles.map { it to 0.55 }, bays, apart = spec.cockpit.x - 0.75)
    }

    /**
     * One intake and the trunk behind it: a parallelogram mouth raked back from its inner
     * top corner to its outer bottom one, standing off the forebody by a narrow gap.
     */
    private fun intake(m: MeshBuilder, side: Double) {
        fun ring(vararg p: Vec3) = p.map { Vec3(it.x, side * it.y, it.z) }.let { if (side < 0) listOf(it[1], it[0], it[3], it[2]) else it }
        // Inner top, outer top, outer bottom, inner bottom.
        val lip = ring(Vec3(4.95, 1.02, -0.24), Vec3(4.15, 1.80, -0.10), Vec3(3.62, 1.22, 0.86), Vec3(4.40, 0.50, 0.80))
        val s = hull.at(3.0)
        val back = ring(Vec3(3.0, 1.02, -0.68), Vec3(3.0, s[6], s[7]), Vec3(3.0, s[8], s[9]), Vec3(3.0, 0.30, 0.86))
        val near = ring(Vec3(3.9, 1.02, -0.50), Vec3(3.55, 1.95, -0.07), Vec3(3.30, 1.24, 0.87), Vec3(3.7, 0.42, 0.85))
        m.stitch(listOf(lip, near, back), setOf(0, 1, 2, 3)) { r, _ -> if (r == 0) edge else skin }
        m.duct(lip, 3.0, 0.05, edge, Vec3(0.0, -side * 0.45, 0.0), creases = setOf(0, 1, 2, 3))
    }

    /**
     * One flat nozzle: an upper and a lower flap, each a thick wedge whose back edge comes to a
     * shallow point, between two side walls, with the burner's struts dark inside.
     */
    private fun nozzle(m: MeshBuilder, side: Double) {
        val yc = side * 0.60; val h = 0.47
        val across = 8; val along = 6
        val shell = Curve(listOf(doubleArrayOf(-4.7, 0.66), doubleArrayOf(-5.5, 0.555), doubleArrayOf(-6.2, 0.375), doubleArrayOf(-7.0, 0.235)))
        val throat = Curve(listOf(doubleArrayOf(-5.1, 0.33), doubleArrayOf(-5.7, 0.245), doubleArrayOf(-6.2, 0.232), doubleArrayOf(-7.0, 0.218)))
        fun q(j: Int) = -1 + 2.0 * j / across
        fun back(j: Int) = -6.50 - 0.42 * (1 - abs(q(j)))
        for (s in listOf(-1.0, 1.0)) {
            fun grid(from: Double, c: Curve) = (0..along).map { i -> (0..across).map { j -> val x = from + (back(j) - from) * i / along; Vec3(x, yc + h * q(j), s * c.at(x)[1]) } }
            val outer = grid(-4.7, shell); val inner = grid(-5.1, throat)
            fun sheet(g: List<List<Vec3>>, out: Double, paint: (Int, Int) -> FloatArray) {
                fun n(i: Int, j: Int): Vec3 {
                    val v = ((g[minOf(i + 1, along)][j] - g[maxOf(i - 1, 0)][j]) cross Vec3.Y).normalized()
                    return if (v.z * out < 0) v * -1.0 else v
                }
                for (i in 0 until along) for (j in 0 until across) quadN(m, g[i][j], n(i, j), g[i + 1][j], n(i + 1, j), g[i + 1][j + 1], n(i + 1, j + 1), g[i][j + 1], n(i, j + 1), paint(i, j))
            }
            sheet(outer, s) { _, _ -> nozzlePaint }
            sheet(inner, -s) { i, _ -> ModelKit.hot.shade(0.30f + 0.12f * i) }
            for (j in 0 until across) m.plate(listOf(outer[along][j], outer[along][j + 1], inner[along][j + 1], inner[along][j]), ModelKit.hot, ModelKit.BACK)
            for (j in listOf(0, across)) for (i in 0 until along) m.plate(listOf(outer[i][j], outer[i + 1][j], inner[i + 1][j], inner[i][j]), nozzlePaint.shade(0.7f), Vec3(0.0, sign(q(j)), 0.0))
            // Joints between the tiles, running back.
            val up = Vec3(0.0, 0.0, s)
            for (y in listOf(-0.235, 0.0, 0.235)) m.decal(listOf(Vec3(-5.55, yc + y - 0.006, s * 0.4), Vec3(-5.55, yc + y + 0.006, s * 0.4), Vec3(-6.95, yc + y + 0.006, s * 0.4), Vec3(-6.95, yc + y - 0.006, s * 0.4)), up, ModelKit.gasket, 0.2)
            m.decal(listOf(Vec3(-5.92, yc - h, s * 0.4), Vec3(-5.92, yc + h, s * 0.4), Vec3(-5.935, yc + h, s * 0.4), Vec3(-5.935, yc - h, s * 0.4)), up, ModelKit.gasket, 0.2)
        }
        // The side walls.
        for (s in listOf(-1.0, 1.0)) {
            val flank = listOf(-4.7 to -0.64, -5.5 to -0.545, -6.2 to -0.365, -6.42 to -0.30, -6.52 to 0.0, -6.42 to 0.30, -6.2 to 0.365, -5.5 to 0.545, -4.7 to 0.64)
            fun at(y: Double) = flank.map { (x, z) -> Vec3(x, yc + s * y, z) }
            val near = at(h + 0.002); val far = at(h + 0.060); val out = Vec3(0.0, s, 0.0)
            m.plate(far, nozzlePaint, out)
            m.plate(near, ModelKit.hot.shade(0.7f), out * -1.0)
            for (i in 0 until flank.size - 1) {
                val n = ((near[i + 1] - near[i]) cross out).normalized().let { if ((it dot (near[i] - Vec3(-5.2, near[i].y, 0.0))) < 0) it * -1.0 else it }
                m.plate(listOf(near[i], near[i + 1], far[i + 1], far[i]), nozzlePaint.shade(0.85f), n)
            }
        }
        m.plate(listOf(Vec3(-5.1, yc - h, -0.34), Vec3(-5.1, yc + h, -0.34), Vec3(-5.1, yc + h, 0.34), Vec3(-5.1, yc - h, 0.34)), ModelKit.intakeDark, ModelKit.BACK)
        for (y in listOf(-0.24, 0.0, 0.24)) m.box(Vec3(-5.14, yc + y, 0.0), Vec3(0.02, 0.018, 0.31), ModelKit.hot.shade(0.5f))
        for (z in listOf(-0.12, 0.12)) m.box(Vec3(-5.15, yc, z), Vec3(0.02, 0.45, 0.018), ModelKit.hot.shade(0.5f))
    }

    private fun quadN(m: MeshBuilder, a: Vec3, na: Vec3, b: Vec3, nb: Vec3, c: Vec3, nc: Vec3, d: Vec3, nd: Vec3, color: FloatArray) = m.quadN(a, na, b, nb, c, nc, d, nd, color)

    /** An area of the belly in another colour. */
    private fun MeshBuilder.under(x0: Double, x1: Double, y0: Double, y1: Double, color: FloatArray) =
        decal(listOf(x0 to y0, x0 to y1, x1 to y1, x1 to y0).map { (x, y) -> Vec3(x, y, belly(x, y)) }, Vec3.Z, color, 0.15)

    /** Hatches, vents and seams that sit on the hull. */
    private fun details(m: MeshBuilder) {
        val seam = rgb(0.30f, 0.31f, 0.32f, 0.10f)
        fun patch(x0: Double, x1: Double, y0: Double, y1: Double, color: FloatArray, skew: Double = 0.0) =
            m.decal(listOf(top(x0, y0), top(x0 - skew, y1), top(x1 - skew, y1), top(x1, y0)), ModelKit.UP, color, 0.15)
        /** A vent: dark slots with slats between them. */
        fun slats(x0: Double, x1: Double, y0: Double, y1: Double, skew: Double = 0.0) {
            patch(x0, x1, y0, y1, seam, skew)
            val n = ((x0 - x1) / 0.07).toInt()
            val w = (x0 - x1) / n
            for (k in 0 until n) patch(x0 - w * (k + 0.2), x0 - w * (k + 0.8), y0, y1, rgb(0.07f, 0.07f, 0.075f, 0.06f), skew)
        }
        val bare = rgb(0.47f, 0.465f, 0.45f, 0.38f)
        for (s in listOf(-1.0, 1.0)) {
            // Bleed vents behind the cockpit, bypass doors over the ducts, and the exhaust shields.
            slats(3.05, 2.50, s * 0.56, s * 0.94)
            slats(3.05, 2.70, s * 1.12, s * 1.34, 0.12)
            patch(-3.35, -4.40, s * 0.28, s * 1.02, bare)
        }
        // Weapon bay doors down the belly.
        fun under(x0: Double, x1: Double, y0: Double, y1: Double, color: FloatArray) = m.under(x0, x1, y0, y1, color)
        under(2.9, -1.2, -0.012, 0.012, seam)
        for (y in listOf(-0.62, 0.62)) under(2.9, -1.2, y - 0.012, y + 0.012, seam)
        for (x in listOf(2.9, -1.2)) under(x + 0.012, x - 0.012, -0.62, 0.62, seam)
        // A data probe either side of the nose.
        for (s in listOf(-1.0, 1.0)) m.cylinder(Vec3(7.55, s * 0.62, 0.20), Vec3(7.85, s * 0.72, 0.20), 0.018, ModelKit.metal, 6)
    }

    /** The canopy: x, half width where it meets the hull, height of its top above the datum. */
    private val bubble = Curve(listOf(
        doubleArrayOf(7.25, 0.03, -0.615), doubleArrayOf(6.85, 0.27, -0.84), doubleArrayOf(6.35, 0.42, -1.12),
        doubleArrayOf(5.70, 0.50, -1.33), doubleArrayOf(5.20, 0.51, -1.34), doubleArrayOf(4.60, 0.47, -1.25),
        doubleArrayOf(3.95, 0.28, -1.10), doubleArrayOf(3.60, 0.06, -1.055),
    ))

    /** A point of the bubble: [a] goes from 0 on the left edge over the top to PI on the right one. */
    private fun glassAt(x: Double, a: Double): Vec3 {
        val s = bubble.at(x)
        val foot = top(x, s[1]).z + 0.012
        return Vec3(x, -s[1] * cos(a), foot + (s[2] - foot) * sin(a).coerceAtLeast(0.0).pow(0.92))
    }

    private fun glassNormal(x: Double, a: Double): Vec3 {
        val e = 1e-3
        val xx = x.coerceIn(3.60 + e, 7.25 - e); val aa = a.coerceIn(0.02, PI - 0.02)
        val n = ((glassAt(xx, aa + e) - glassAt(xx, aa - e)) cross (glassAt(xx + e, aa) - glassAt(xx - e, aa))).normalized()
        val out = Vec3(0.0, -cos(aa), -sin(aa) - 0.2)
        return if (!n.isFinite() || n.length() < 0.5) ModelKit.UP else if ((n dot out) < 0) n * -1.0 else n
    }

    /** The outline of the cockpit's opening, [inside] metres within the canopy's edge, seen from above. */
    private fun rim(inside: Double): List<Plan> {
        val right = (0..14).map { k -> val x = 6.98 - 3.24 * k / 14; Plan(x, (bubble.at(x)[1] - inside).coerceAtLeast(0.02)) }
        // Left out where the outline bends inwards, since a hole has to be convex.
        val kept = ArrayList<Plan>()
        for (p in right) {
            while (kept.size >= 2) {
                val a = kept[kept.size - 2]; val b = kept.last()
                if ((b.x - a.x) * (p.y - b.y) - (b.y - a.y) * (p.x - b.x) > 1e-9) break
                kept.removeAt(kept.size - 1)
            }
            kept += p
        }
        return kept + kept.reversed().map { Plan(it.x, -it.y) }
    }

    /** One long bubble of gold-tinted glass with no bow across it. */
    private fun canopy(): FloatArray {
        val arc = if (Detail.level > 0.5) 28 else 12
        val xs = bubble.rings(7.25, 3.60, Detail.step(0.35))
        return mesh {
            for (r in 0 until xs.size - 1) for (k in 0 until arc) {
                val a = PI * k / arc; val b = PI * (k + 1) / arc; val x = xs[r]; val y = xs[r + 1]
                quadN(glassAt(x, a), glassNormal(x, a), glassAt(x, b), glassNormal(x, b), glassAt(y, b), glassNormal(y, b), glassAt(y, a), glassNormal(y, a), glass)
            }
        }
    }

    /** The canopy's metal edge, sitting on the hull all the way round, with a rubber seal along its foot. */
    private fun MeshBuilder.frame() {
        val xs = bubble.rings(7.25, 3.60, Detail.step(0.35))
        // How far up the arc it reaches: 5 cm over the hull, but never more than a third of the way.
        fun reach(x: Double): Double { val high = top(x, bubble.at(x)[1]).z - bubble.at(x)[2]; return kotlin.math.asin((0.055 / high.coerceAtLeast(0.02)).coerceAtMost(0.45)) }
        for (side in listOf(false, true)) {
            fun p(x: Double, t: Double, off: Double): Vec3 { val a = reach(x) * t; val b = if (side) PI - a else a; return glassAt(x, b) + glassNormal(x, b) * off }
            fun n(x: Double, t: Double): Vec3 { val a = reach(x) * t; return glassNormal(x, if (side) PI - a else a) }
            for (r in 0 until xs.size - 1) {
                val x = xs[r]; val y = xs[r + 1]
                fun strip(t0: Double, o0: Double, t1: Double, o1: Double, paint: FloatArray, turn: Double = 1.0, flat: Vec3? = null) =
                    quadN(p(x, t0, o0), flat ?: n(x, t0) * turn, p(x, t1, o1), flat ?: n(x, t1) * turn, p(y, t1, o1), flat ?: n(y, t1) * turn, p(y, t0, o0), flat ?: n(y, t0) * turn, paint)
                val sill = Vec3(0.0, 0.0, 0.04)
                quadN(p(x, 0.0, 0.012) + sill, n(x, 0.0), p(x, 0.0, 0.012), n(x, 0.0), p(y, 0.0, 0.012), n(y, 0.0), p(y, 0.0, 0.012) + sill, n(y, 0.0), ModelKit.gasket)
                strip(0.0, 0.012, 0.25, 0.012, ModelKit.gasket)
                strip(0.25, 0.012, 1.0, 0.010, edge)
                strip(1.0, 0.010, 1.0, -0.012, edge.shade(0.6f), flat = ModelKit.UP)
                strip(0.0, -0.012, 1.0, -0.012, edge.shade(0.35f), -1.0)
            }
        }
    }

    /** What is under the glass, for an eye at [e]: panel, consoles, seat and pilot. */
    private fun MeshBuilder.cockpit(e: Vec3) {
        val black = rgb(0.045f, 0.045f, 0.05f, 0.08f); val grey = rgb(0.20f, 0.21f, 0.22f, 0.12f); val olive = rgb(0.16f, 0.18f, 0.13f, 0.06f)
        val strap = rgb(0.24f, 0.25f, 0.22f, 0.08f); val helmet = rgb(0.50f, 0.51f, 0.51f, 0.35f)
        fun pod(paint: FloatArray, power: Double, vararg row: DoubleArray) = loft(Body(row.map { r -> doubleArrayOf(e.x + r[0], r[1], r[2], r[3], e.z + r[4], r.getOrElse(5) { 0.0 }) }, power), paint, around = 14, step = 0.3, capFront = paint, capBack = paint)
        // The hood over the instruments, filling the bubble's front, and the panel's glass under it.
        pod(black, 2.3, doubleArrayOf(1.58, 0.08, 0.02, 0.24, 0.37), doubleArrayOf(1.38, 0.18, 0.06, 0.32, 0.31), doubleArrayOf(1.10, 0.28, 0.12, 0.40, 0.27), doubleArrayOf(0.88, 0.33, 0.13, 0.42, 0.27))
        for (y in listOf(-0.19, 0.0, 0.19)) box(Vec3(e.x + 0.875, y, e.z + 0.38), Vec3(0.008, 0.085, 0.085), rgb(0.03f, 0.05f, 0.06f, 0.9f))
        // The head-up display's frame.
        for (s in listOf(-1.0, 1.0)) cylinder(Vec3(e.x + 0.98, s * 0.10, e.z + 0.16), Vec3(e.x + 0.84, s * 0.085, e.z - 0.015), 0.006, grey, 6)
        cylinder(Vec3(e.x + 0.84, -0.085, e.z - 0.015), Vec3(e.x + 0.84, 0.085, e.z - 0.015), 0.006, grey, 6)
        for (s in listOf(-1.0, 1.0)) {
            // No further forward or out than this, or they come through the hull where the opening narrows.
            box(Vec3(e.x + 0.06, s * 0.345, e.z + 0.53), Vec3(0.60, 0.070, 0.16), grey.shade(0.8f))
            for (k in 0..5) box(Vec3(e.x + 0.54 - 0.18 * k, s * 0.345, e.z + 0.367), Vec3(0.065, 0.055, 0.006), black)
        }
        // The seat, between its rails.
        box(e + Vec3(-0.42, 0.0, 0.42), Vec3(0.06, 0.215, 0.52), black)
        box(e + Vec3(-0.335, 0.0, 0.02), Vec3(0.045, 0.13, 0.13), rgb(0.09f, 0.09f, 0.095f, 0.1f))
        for (s in listOf(-1.0, 1.0)) { box(e + Vec3(-0.36, s * 0.185, 0.06), Vec3(0.09, 0.018, 0.20), grey); cylinder(e + Vec3(-0.50, s * 0.15, -0.14), e + Vec3(-0.62, s * 0.15, 0.85), 0.028, grey, 8) }
        box(e + Vec3(-0.05, 0.0, 0.80), Vec3(0.36, 0.21, 0.06), olive)
        // Avionics on the shelf behind it.
        box(e + Vec3(-0.98, 0.0, 0.42), Vec3(0.40, 0.32, 0.30), grey.shade(0.55f))
        for (y in listOf(-0.17, 0.08)) box(e + Vec3(-0.90, y, 0.09), Vec3(0.17, 0.10, 0.05), black)
        // The pilot.
        pod(helmet, 2.0, doubleArrayOf(0.055, 0.02, 0.02, 0.02, -0.02), doubleArrayOf(0.03, 0.090, 0.085, 0.09, -0.01), doubleArrayOf(-0.04, 0.125, 0.125, 0.13, -0.005), doubleArrayOf(-0.12, 0.135, 0.140, 0.14, 0.0), doubleArrayOf(-0.20, 0.110, 0.115, 0.13, 0.01), doubleArrayOf(-0.26, 0.03, 0.03, 0.05, 0.02))
        pod(rgb(0.02f, 0.02f, 0.025f, 0.92f), 2.0, doubleArrayOf(0.075, 0.02, 0.02, 0.02, -0.005), doubleArrayOf(0.045, 0.085, 0.060, 0.040, -0.005), doubleArrayOf(-0.02, 0.120, 0.085, 0.040, -0.005), doubleArrayOf(-0.08, 0.134, 0.09, 0.035, -0.005))
        pod(black, 2.4, doubleArrayOf(0.115, 0.025, 0.025, 0.03, 0.10), doubleArrayOf(0.08, 0.045, 0.035, 0.05, 0.09), doubleArrayOf(0.0, 0.060, 0.04, 0.05, 0.085))
        pod(olive, 2.3, doubleArrayOf(0.02, 0.05, 0.05, 0.05, 0.42), doubleArrayOf(-0.02, 0.155, 0.15, 0.24, 0.42), doubleArrayOf(-0.12, 0.215, 0.225, 0.30, 0.42), doubleArrayOf(-0.24, 0.225, 0.235, 0.30, 0.42), doubleArrayOf(-0.33, 0.17, 0.17, 0.28, 0.42))
        for (s in listOf(-1.0, 1.0)) {
            box(e + Vec3(-0.035, s * 0.085, 0.32), Vec3(0.045, 0.022, 0.13), strap)
            val shoulder = e + Vec3(-0.17, s * 0.225, 0.27); val elbow = e + Vec3(-0.02, s * 0.285, 0.52); val hand = e + Vec3(0.28, s * 0.265, 0.47)
            cylinder(shoulder, elbow, 0.058, olive, 10); cylinder(elbow, hand, 0.045, olive, 10)
            sphere(shoulder, 0.068, olive); sphere(elbow, 0.056, olive); sphere(hand, 0.050, black)
            cylinder(e + Vec3(-0.08, s * 0.10, 0.70), e + Vec3(0.50, s * 0.14, 0.62), 0.080, olive, 10)
        }
        cylinder(e + Vec3(0.09, 0.02, 0.14), e + Vec3(0.02, 0.13, 0.42), 0.017, grey, 8)
    }

    private fun gear(spec: AircraftSpec, parts: MutableList<Part>) {
        val strut = ModelKit.strut; val chrome = ModelKit.chrome
        for ((i, leg) in spec.gear.withIndex()) {
            val p = leg.position
            if (i == 0) {
                val pivot = Vec3(p.x, 0.0, 0.60)
                val r = 0.29
                val axle = Vec3(p.x, 0.0, p.z - r)
                parts += Part(PartKind.NOSE_GEAR, mesh {
                    val knee = pivot.z + 0.45 * (axle.z - pivot.z)
                    cylinder(pivot, Vec3(p.x, 0.0, knee + 0.05), 0.075, strut, 12)
                    cylinder(Vec3(p.x, 0.0, knee), axle, 0.05, chrome, 12)
                    cylinder(Vec3(p.x, 0.0, knee), Vec3(p.x + 0.65, 0.0, 0.62), 0.035, strut, 8)
                    for (s in listOf(-1.0, 1.0)) cylinder(Vec3(p.x, s * 0.13, axle.z - 0.36), Vec3(p.x, s * 0.13, axle.z), 0.03, strut, 8)
                    box(Vec3(p.x, 0.0, axle.z - 0.37), Vec3(0.05, 0.16, 0.04), strut)
                    wheel(axle, r, 0.10)
                    for (s in listOf(-1.0, 1.0)) box(Vec3(p.x + 0.10, s * 0.10, knee), Vec3(0.03, 0.06, 0.06), ModelKit.white)
                }, pivot, Vec3.Y, 0.0, i, travel = Math.toRadians(95.0))
            } else {
                val side = if (p.y < 0) -1.0 else 1.0
                val pivot = Vec3(p.x, p.y - side * 0.12, 0.60)
                val r = 0.43
                val axle = Vec3(p.x, p.y + side * 0.14, p.z - r)
                parts += Part(PartKind.MAIN_GEAR, mesh {
                    val foot = Vec3(p.x, p.y - side * 0.05, axle.z)
                    val knee = pivot + (foot - pivot) * 0.55
                    cylinder(pivot, knee, 0.095, strut, 12)
                    cylinder(knee, foot, 0.065, chrome, 12)
                    cylinder(foot, axle, 0.055, strut, 10)
                    cylinder(knee, Vec3(p.x, p.y - side * 0.75, 0.70), 0.045, strut, 8)
                    cylinder(knee, Vec3(p.x + 0.55, p.y - side * 0.10, 0.62), 0.035, strut, 8)
                    wheel(axle, r, 0.15)
                }, pivot, Vec3.X, side, i, travel = side * Math.toRadians(90.0))
            }
        }
    }
}
