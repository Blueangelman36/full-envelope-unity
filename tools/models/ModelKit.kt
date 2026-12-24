package jetsim.render

import jetsim.physics.AircraftSpec
import jetsim.physics.Vec3
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.pow
import kotlin.math.sign
import kotlin.math.sin
import kotlin.math.sqrt

/**
 * Columns of numbers that change along x, front first, joined by smooth curves that never
 * overshoot (monotone cubics): a few measured stations give a skin with no kinks.
 */
internal class Curve(rows: List<DoubleArray>) {
    private val rows = rows.sortedByDescending { it[0] }
    val xs = this.rows.map { it[0] }
    private val columns = rows[0].size
    private val slopes = this.rows.indices.map { i -> DoubleArray(columns) { k -> slope(i, k) } }

    private fun secant(i: Int, k: Int) = (rows[i + 1][k] - rows[i][k]) / (rows[i + 1][0] - rows[i][0])

    private fun slope(i: Int, k: Int): Double {
        if (k == 0) return 1.0
        if (i == 0) return secant(0, k)
        if (i == rows.size - 1) return secant(i - 1, k)
        val a = secant(i - 1, k); val b = secant(i, k)
        return if (a * b <= 0) 0.0 else 2 * a * b / (a + b)
    }

    fun at(x: Double): DoubleArray {
        if (x >= xs.first()) return rows.first()
        if (x <= xs.last()) return rows.last()
        val i = (0 until rows.size - 1).first { x <= xs[it] && x >= xs[it + 1] }
        val h = xs[i + 1] - xs[i]
        val t = (x - xs[i]) / h
        val h00 = (1 + 2 * t) * (1 - t) * (1 - t); val h10 = t * (1 - t) * (1 - t)
        val h01 = t * t * (3 - 2 * t); val h11 = t * t * (t - 1)
        return DoubleArray(columns) { k ->
            if (k == 0) x
            else h00 * rows[i][k] + h10 * h * slopes[i][k] + h01 * rows[i + 1][k] + h11 * h * slopes[i + 1][k]
        }
    }

    /** The stations from [x0] back to [x1], with extra ones wherever they are over [step] apart. */
    fun rings(x0: Double, x1: Double, step: Double): List<Double> {
        val given = (xs.filter { it < x0 && it > x1 } + listOf(x0, x1)).sortedDescending()
        val out = mutableListOf(given[0])
        for (i in 1 until given.size) {
            val n = kotlin.math.ceil((given[i - 1] - given[i]) / step).toInt().coerceAtLeast(1)
            for (k in 1..n) out += given[i - 1] + (given[i] - given[i - 1]) * k / n
        }
        return out
    }
}

/**
 * A fuselage, nacelle or pod: stations along x (front first), each giving x, half width,
 * height above and depth below its centre, the centre's z and its y. Cross-sections are
 * superellipses: [power] 2 is an ellipse, larger is boxier.
 */
internal class Body(stations: List<DoubleArray>, private val power: Double = 2.0) {
    private val curve = Curve(stations.map { s -> DoubleArray(6) { k -> s.getOrElse(k) { 0.0 } } })
    val front get() = curve.xs.first()
    val back get() = curve.xs.last()

    fun at(x: Double) = curve.at(x)
    fun rings(x0: Double, x1: Double, step: Double) = curve.rings(x0, x1, step)

    /** The surface point at [x], angle [a]: 0 right (+y), PI/2 top, PI left, 3PI/2 bottom. */
    fun point(x: Double, a: Double): Vec3 {
        val s = at(x)
        val c = cos(a); val sn = sin(a)
        val e = 2.0 / power
        return Vec3(x, s[5] + s[1] * sign(c) * abs(c).pow(e), s[4] + (if (sn > 0) -s[2] else s[3]) * abs(sn).pow(e))
    }

    fun centre(x: Double): Vec3 = at(x).let { Vec3(x, it[5], it[4] + (it[3] - it[2]) / 2) }

    fun normal(x: Double, a: Double): Vec3 {
        val e = 1e-3
        val inside = x.coerceIn(back + e, front - e)
        val da = point(inside, a + e) - point(inside, a - e)
        val dx = point(inside + e, a) - point(inside - e, a)
        var n = (da cross dx).normalized()
        val out = point(inside, a) - centre(inside)
        if (!n.isFinite() || n.length() < 0.5) n = out.normalized()
        return if ((n dot out) < 0) n * -1.0 else n
    }
}

/**
 * A wing, fin or tailplane: stations from root to tip, each with its leading and trailing
 * edge, and how far the surface stands above and below the plane between them at its
 * thickest. [at] takes u (root 0 to tip 1) and v (leading edge 0 to trailing edge 1).
 */
internal class Planform(private val st: List<Station>, val up: Vec3, private val smooth: Boolean = false) {
    /**
     * [flap] is how much of the chord here lies behind v = 0.8. Left at 0.2, v is simply the
     * fraction of the chord; set to depth / chord it keeps a hinge at v = 0.8 parallel to a
     * trailing edge that the chord narrows towards.
     */
    class Station(val le: Vec3, val te: Vec3, val above: Double, val below: Double = 0.75 * above, val flap: Double = 0.2) {
        /** Everything that changes along the span, for [Curve]. */
        fun row(u: Double) = doubleArrayOf(-u, le.x, le.y, le.z, te.x, te.y, te.z, above, below, flap)
    }

    /** A plain four-cornered surface; [tRoot] and [tTip] are its thickness there. */
    constructor(rootLe: Vec3, rootTe: Vec3, tipLe: Vec3, tipTe: Vec3, tRoot: Double, tTip: Double, up: Vec3) :
        this(listOf(Station(rootLe, rootTe, tRoot / 2), Station(tipLe, tipTe, tTip / 2)), up)

    /** Where each station lies between root (0) and tip (1), measured across the span. */
    val us: List<Double>

    init {
        var sum = 0.0
        val d = mutableListOf(0.0)
        for (i in 1 until st.size) {
            val a = (st[i - 1].le + st[i - 1].te) / 2.0; val b = (st[i].le + st[i].te) / 2.0
            sum += hypot(b.y - a.y, b.z - a.z)
            d += sum
        }
        us = d.map { it / sum }
    }

    /** With [smooth], the outline is one curve through the stations instead of straight lines between them. */
    private val curve = if (smooth) Curve(st.indices.map { st[it].row(us[it]) }) else null

    /** The distance from root to tip, metres. */
    val span: Double get() = ((st.last().le + st.last().te) / 2.0 - (st.first().le + st.first().te) / 2.0).let { hypot(it.y, it.z) }

    private inline fun <T> between(u: Double, mix: (Station, Station, Double) -> T): T {
        curve?.at(-u)?.let { r -> val s = Station(Vec3(r[1], r[2], r[3]), Vec3(r[4], r[5], r[6]), r[7], r[8], r[9]); return mix(s, s, 0.0) }
        val i = (0 until st.size - 1).firstOrNull { u <= us[it + 1] } ?: (st.size - 2)
        return mix(st[i], st[i + 1], (u - us[i]) / (us[i + 1] - us[i]))
    }

    private fun chord(a: Station, b: Station, t: Double, v: Double): Double {
        val flap = a.flap + (b.flap - a.flap) * t
        return if (v <= 0.8) v / 0.8 * (1 - flap) else 1 - flap + (v - 0.8) / 0.2 * flap
    }

    fun at(u: Double, v: Double): Vec3 = between(u) { a, b, t -> lerp(lerp(a.le, b.le, t), lerp(a.te, b.te, t), chord(a, b, t, v)) }
    fun above(u: Double, v: Double) = between(u) { a, b, t -> (a.above + (b.above - a.above) * t) * airfoil(chord(a, b, t, v)) }
    fun below(u: Double, v: Double) = between(u) { a, b, t -> (a.below + (b.below - a.below) * t) * airfoil(chord(a, b, t, v)) }
    fun top(u: Double, v: Double) = at(u, v) + up * above(u, v)
    fun bottom(u: Double, v: Double) = at(u, v) - up * below(u, v)

    /** The u of the point [y] metres out from the centre line. */
    fun uAt(y: Double): Double {
        val ys = st.map { abs(it.le.y) }
        val i = (0 until st.size - 1).firstOrNull { abs(y) <= ys[it + 1] } ?: (st.size - 2)
        return us[i] + (us[i + 1] - us[i]) * ((abs(y) - ys[i]) / (ys[i + 1] - ys[i])).coerceIn(0.0, 1.0)
    }

    /**
     * A hinge along constant v, from u0 to u1. Its axis is turned to point right (+y), or
     * up (-z) for a fin, so one angle moves both sides' surfaces the same way.
     */
    fun hinge(u0: Double, u1: Double, v: Double, upward: Boolean = false): Pair<Vec3, Vec3> {
        val a = at(u0, v)
        var axis = (at(u1, v) - a).normalized()
        if (if (upward) axis.z > 0 else axis.y < 0) axis = axis * -1.0
        return Pair(a, axis)
    }

    companion object {
        fun lerp(a: Vec3, b: Vec3, t: Double) = a + (b - a) * t

        /** Half thickness along the chord: 1 at a third of the way back, 0 at both edges. */
        fun airfoil(v: Double) = 2.6 * sqrt(v.coerceIn(0.0, 1.0)) * (1 - v.coerceIn(0.0, 1.0))
    }
}

/** The pieces every aircraft model is built from. */
internal object ModelKit {
    val intakeDark = rgb(0.02f, 0.02f, 0.025f, 0.02f)
    val fanFace = rgb(0.10f, 0.10f, 0.11f, 0.20f)
    val metal = rgb(0.34f, 0.33f, 0.32f, 0.60f)
    val hot = rgb(0.22f, 0.19f, 0.17f, 0.45f)
    val tyre = rgb(0.06f, 0.06f, 0.06f, 0.05f)
    val hub = rgb(0.72f, 0.73f, 0.73f, 0.30f + 0.10f)
    val strut = rgb(0.80f, 0.81f, 0.82f, 0.45f)
    val chrome = rgb(0.85f, 0.86f, 0.88f, 0.85f)
    val pane = rgb(0.05f, 0.07f, 0.09f, 0.93f)
    val gasket = rgb(0.10f, 0.10f, 0.11f, 0.10f)
    val bay = rgb(0.20f, 0.21f, 0.20f, 0.05f)
    val bayPaint = rgb(0.80f, 0.81f, 0.79f, 0.12f)
    val white = rgb(0.92f, 0.92f, 0.90f, -1f)
    val red = rgb(1.0f, 0.12f, 0.08f, -1f)
    val green = rgb(0.15f, 1.0f, 0.3f, -1f)
    private val glow = floatArrayOf(1.0f, 0.72f, 0.38f, 0.95f)
    private val glowRim = floatArrayOf(1.0f, 0.42f, 0.12f, 0.45f)
    val BACK = Vec3(-1.0, 0.0, 0.0)
    val UP = Vec3(0.0, 0.0, -1.0)

    /** Paint for skin that gets panel lines and wear: on a body, or on a wing, fin or tail. */
    fun skin(r: Float, g: Float, b: Float) = rgb(r, g, b, SKIN_BODY)
    fun FloatArray.onWing() = floatArrayOf(this[0], this[1], this[2], SKIN_WING)
    const val SKIN_BODY = 0.27f
    const val SKIN_WING = 0.32f

    fun mesh(build: MeshBuilder.() -> Unit) = MeshBuilder().apply(build).build()

    // ---- Skins ------------------------------------------------------------------------

    /** Skins [b] between x = [x0] and [x1] (front to back). A pointed end is closed; a wide one is left open unless it has a cap. */
    fun MeshBuilder.loft(
        b: Body, color: FloatArray, x0: Double = b.front, x1: Double = b.back, around: Int = 20,
        capFront: FloatArray? = null, capBack: FloatArray? = null, step: Double = 1.6,
    ) {
        val seg = Detail.round(around)
        val xs = b.rings(x0, x1, Detail.step(step))
        val points = xs.map { x -> (0 until seg).map { b.point(x, 2 * PI * it / seg) } }
        val normals = xs.map { x -> (0 until seg).map { b.normal(x, 2 * PI * it / seg) } }
        for (r in 0 until xs.size - 1) for (k in 0 until seg) {
            val j = (k + 1) % seg
            quadN(points[r][k], normals[r][k], points[r][j], normals[r][j], points[r + 1][j], normals[r + 1][j], points[r + 1][k], normals[r + 1][k], color)
        }
        fun pointed(x: Double) = b.at(x).let { it[1] < 0.12 }
        (capFront ?: color.takeIf { x0 == b.front && pointed(x0) })?.let { cap(points.first(), it, Vec3.X) }
        (capBack ?: color.takeIf { x1 == b.back && pointed(x1) })?.let { cap(points.last(), it, BACK) }
    }

    /** [b]'s cross-section at [x] as a ring for [stitch]: top, right side, bottom, left side. It has the points [loft] gives it. */
    fun ringOf(b: Body, x: Double, points: Int = 20): List<Vec3> = Detail.round(points).let { n -> (0 until n).map { b.point(x, PI / 2 - 2 * PI * it / n) } }

    /** The fuselage split for the cockpit view: [PartKind.NOSE] ahead of [split], body behind. */
    fun fuselage(parts: MutableList<Part>, body: MeshBuilder, b: Body, split: Double, color: FloatArray, around: Int = 28, nose: MeshBuilder.() -> Unit = {}) {
        body.loft(b, color, split, b.back, around, capBack = color)
        parts += Part(PartKind.NOSE, mesh { loft(b, color, b.front, split, around, step = 0.8); nose() })
    }

    /** Closes a ring of points with a flat face looking along [n]. */
    fun MeshBuilder.cap(ring: List<Vec3>, color: FloatArray, n: Vec3) {
        val c = ring.fold(Vec3.ZERO) { s, p -> s + p } / ring.size.toDouble()
        for (k in ring.indices) triN(c, n, ring[k], n, ring[(k + 1) % ring.size], n, color, color, color)
    }

    /**
     * A ring across the body at [x] from its right half, listed as (y, z) from the top centre
     * down to the bottom centre and mirrored to the left: top, right side, bottom, left side.
     */
    fun mirrored(x: Double, half: List<Pair<Double, Double>>): List<Vec3> =
        half.map { (y, z) -> Vec3(x, y, z) } + half.subList(1, half.size - 1).reversed().map { (y, z) -> Vec3(x, -y, z) }

    /**
     * Joins rings of points (front to back, each going round top, right, bottom, left) into a
     * skin, smooth except along the [creases], which are places in the ring. [inward] turns it
     * inside out, for a duct; [faceOut] turns every face to that side, for a rim. [color] is asked
     * for each ring and place.
     */
    fun MeshBuilder.stitch(rings: List<List<Vec3>>, creases: Set<Int> = emptySet(), inward: Boolean = false, faceOut: Vec3? = null, color: (Int, Int) -> FloatArray) {
        val np = rings[0].size
        val faces = Array(rings.size - 1) { r ->
            Array(np) { i ->
                val j = (i + 1) % np
                // From the diagonals, so a face with one side shrunk to a point still has a normal.
                val n = ((rings[r + 1][i] - rings[r][j]) cross (rings[r + 1][j] - rings[r][i])).normalized()
                val out = if (n.isFinite() && n.length() > 0.5) n else Vec3.ZERO
                // A rim turns from facing out to facing in, so which way it goes round can't tell its front.
                if (inward || (faceOut != null && (out dot faceOut) < -1e-9)) out * -1.0 else out
            }
        }
        fun normal(r: Int, i: Int, face: Int): Vec3 {
            var sum = Vec3.ZERO
            for (rr in r - 1..r) {
                if (rr < 0 || rr >= rings.size - 1) continue
                sum += faces[rr][face]
                if (i !in creases) sum += faces[rr][if (face == i) (i - 1 + np) % np else i]
            }
            val n = sum.normalized()
            return if (n.isFinite() && n.length() > 0.5) n else faces[r.coerceAtMost(rings.size - 2)][face]
        }
        for (r in 0 until rings.size - 1) for (i in 0 until np) {
            val j = (i + 1) % np
            if (faces[r][i].length() < 0.5) continue
            val a = color(r, i); val b = color(r + 1, i)
            val pa = rings[r][i]; val pb = rings[r][j]; val pc = rings[r + 1][j]; val pd = rings[r + 1][i]
            val na = normal(r, i, i); val nb = normal(r, j, i); val nc = normal(r + 1, j, i); val nd = normal(r + 1, i, i)
            triN(pa, na, pb, nb, pc, nc, a, a, b)
            triN(pa, na, pc, nc, pd, nd, a, b, b)
        }
    }

    /**
     * An air intake you can see into: from the mouth [lip] (a ring of points, as in [stitch])
     * a rounded rim [wall] metres thick, then a duct running [depth] back to the engine's fan,
     * shifting by [shift] on the way and darkening as less of the sky gets in.
     */
    fun MeshBuilder.duct(lip: List<Vec3>, depth: Double, wall: Double, paint: FloatArray, shift: Vec3 = Vec3.ZERO, narrow: Double = 0.85, creases: Set<Int> = emptySet(), fan: Boolean = false) {
        val c = lip.fold(Vec3.ZERO) { s, p -> s + p } / lip.size.toDouble()
        val radius = lip.map { (it - c).length() }.average()
        val inner = lip.map { c + (it - c) * (1 - wall / radius) }
        fun ring(t: Double) = inner.map { p ->
            val towards = c + (p - c) * (1 + (narrow - 1) * t)
            Vec3(towards.x + (c.x - depth - towards.x) * t, towards.y, towards.z) + shift * (t * t * (3 - 2 * t))
        }
        val bend = Detail.count(2, 3.0)
        val rim = (0..bend).map { k ->
            val a = PI * k / bend
            lip.indices.map { i -> (inner[i] + lip[i]) / 2.0 + (inner[i] - lip[i]) * (cos(a) / 2) + Vec3.X * (sin(a) * wall / 2) }
        }
        stitch(rim, creases, faceOut = Vec3.X) { _, _ -> paint }
        val ts = listOf(0.0, 0.06, 0.14, 0.25, 0.4, 0.6, 0.8, 1.0)
        val shades = ts.map { t -> val d = depth * t / radius; paint.shade((0.80 / (1 + 0.55 * d + 0.30 * d * d)).toFloat()).also { it[3] = 0.06f } }
        stitch(ts.map(::ring), creases, inward = true) { r, _ -> shades[r] }
        val end = ring(1.0)
        if (fan) {
            val mid = end.fold(Vec3.ZERO) { s, p -> s + p } / end.size.toDouble()
            fan(mid, end.map { (it - mid).length() }.average(), shades.last()[0] / paint[0])
        }
        cap(end, if (fan) shades.last().shade(0.35f) else shades.last().shade(0.7f), Vec3.X)
    }

    /** An engine's front fan at [c]: twisted blades round a spinner, in light dimmed to [light]. */
    fun MeshBuilder.fan(c: Vec3, r: Double, light: Float) {
        val blades = if (Detail.level > 0.5) 24 else 12
        val metal = rgb(0.52f, 0.53f, 0.55f, 0.45f).shade((light * 1.5f).coerceAtMost(1f))
        fun p(a: Double, rad: Double, x: Double) = c + Vec3(x, rad * cos(a), rad * sin(a))
        for (k in 0 until blades) {
            val a = 2 * PI * k / blades; val w = 2 * PI / blades * 0.85
            quad(p(a, r * 0.28, 0.16), p(a + w * 0.7, r * 0.28, 0.04), p(a + w * 1.25, r * 0.985, 0.03), p(a + w * 0.45, r * 0.985, 0.10), metal.shade(if (k % 2 == 0) 1f else 0.88f))
        }
        loft(Body(listOf(doubleArrayOf(c.x + 0.16 + r * 0.42, 0.01, 0.01, 0.01, c.z, c.y), doubleArrayOf(c.x + 0.16 + r * 0.2, r * 0.17, r * 0.17, r * 0.17, c.z, c.y), doubleArrayOf(c.x, r * 0.29, r * 0.29, r * 0.29, c.z, c.y))), metal.shade(0.8f), around = 10, step = 0.2)
    }

    // ---- Wings, fins and their moving parts ------------------------------------------------

    /** The dark inside of the slot in front of a hinged surface. */
    private val slot = rgb(0.075f, 0.075f, 0.08f, 0.06f)

    /**
     * Part of a wing, between u0..u1 and v0..v1, closed round its edges, with rows at the planform's
     * own stations and close together at the leading edge, where it curves.
     *
     * Where it is cut behind the leading edge it ends in a round nose centred on the hinge line, and
     * where it is cut ahead of the trailing edge the skins run on past a hollow end. So a surface
     * turns with its nose in the slot of the piece ahead, and no angle opens a gap through the wing.
     */
    fun MeshBuilder.panelOf(w: Planform, u0: Double, u1: Double, v0: Double, v1: Double, color: FloatArray, nu: Int = 6, nv: Int = 5) =
        slab(w, u0, u1, v0, v1, color, nu, nv, w::top, w::bottom)

    /** The upper or lower half of a split surface over part of a planform. */
    fun MeshBuilder.halfPanel(w: Planform, u0: Double, u1: Double, v0: Double, v1: Double, upper: Boolean, color: FloatArray) =
        if (upper) slab(w, u0, u1, v0, v1, color, 4, 3, w::top, { u, v -> w.at(u, v) + w.up * 0.004 })
        else slab(w, u0, u1, v0, v1, color, 4, 3, { u, v -> w.at(u, v) - w.up * 0.004 }, w::bottom)

    private fun MeshBuilder.slab(
        w: Planform, u0: Double, u1: Double, v0: Double, v1: Double, color: FloatArray, nu: Int, nv: Int,
        top: (Double, Double) -> Vec3, bottom: (Double, Double) -> Vec3,
    ) {
        val cuts = (listOf(u0, u1) + w.us.filter { it > u0 + 1e-6 && it < u1 - 1e-6 }).sorted()
        val us = mutableListOf(u0)
        for (i in 1 until cuts.size) {
            val share = cuts[i] - cuts[i - 1]
            val n = maxOf(nu * share / (u1 - u0), w.span * share / (3.0 - 2.1 * Detail.level)).let { kotlin.math.ceil(it - 1e-6).toInt() }.coerceAtLeast(1)
            for (k in 1..n) us += cuts[i - 1] + share * k / n
        }
        val leading = v0 < 1e-9
        val rows = Detail.count(nv, if (leading) 2.2 else 1.6)
        val vs = (0..rows).map { k -> val t = k.toDouble() / rows; v0 + (v1 - v0) * (if (leading) t * t * (1.6 - 0.6 * t) else t) }
        val upN = w.up.normalized(); val down = upN * -1.0
        /** Forwards along the wing here, square to its edge. */
        fun ahead(u: Double, v: Double): Vec3 {
            val edge = w.at((u + 1e-3).coerceAtMost(1.0), v) - w.at((u - 1e-3).coerceAtLeast(0.0), v)
            val n = (edge cross upN).normalized()
            return if ((n dot (w.at(u, 0.0) - w.at(u, 1.0))) < 0) n * -1.0 else n
        }
        fun normal(s: (Double, Double) -> Vec3, u: Double, v: Double, out: Vec3): Vec3 {
            if (leading && v == 0.0) return ahead(u, 0.0)
            val e = 1e-3
            val du = s((u + e).coerceAtMost(1.0), v) - s((u - e).coerceAtLeast(0.0), v)
            val vv = v.coerceIn(0.0015, 0.999)
            val dv = s(u, vv + e) - s(u, vv - e)
            val n = (du cross dv).normalized()
            if (!n.isFinite() || n.length() < 0.5) return out
            return if ((n dot out) < 0) n * -1.0 else n
        }
        val t = us.map { u -> vs.map { v -> top(u, v) } }; val tn = us.map { u -> vs.map { v -> normal(top, u, v, upN) } }
        val b = us.map { u -> vs.map { v -> bottom(u, v) } }; val bn = us.map { u -> vs.map { v -> normal(bottom, u, v, down) } }
        val last = vs.size - 1
        for (i in 0 until us.size - 1) for (j in 0 until last) {
            quadN(t[i][j], tn[i][j], t[i + 1][j], tn[i + 1][j], t[i + 1][j + 1], tn[i + 1][j + 1], t[i][j + 1], tn[i][j + 1], color)
            quadN(b[i][j], bn[i][j], b[i][j + 1], bn[i][j + 1], b[i + 1][j + 1], bn[i + 1][j + 1], b[i + 1][j], bn[i + 1][j], color)
        }
        // The nose: a half circle about the hinge, from the top skin round to the bottom one.
        val bend = Detail.count(3, 2.0)
        fun rise(i: Int) = (t[i][0] - w.at(us[i], v0)) dot upN
        fun fall(i: Int) = (w.at(us[i], v0) - b[i][0]) dot upN
        // Half of a split surface has only that half of the nose.
        val lowerHalf = us.indices.all { rise(it) < 0.006 } && us.indices.any { fall(it) > 0.012 }
        val upperHalf = us.indices.all { fall(it) < 0.006 } && us.indices.any { rise(it) > 0.012 }
        fun nose(i: Int): List<Pair<Vec3, Vec3>> {
            val u = us[i]; val c = w.at(u, v0); val f = ahead(u, v0)
            val high = rise(i).coerceAtLeast(0.0); val low = fall(i).coerceAtLeast(0.0); val r = maxOf(high, low)
            return (0..2 * bend).map { k ->
                val a = PI * k / (2 * bend)
                val h = if (k < bend) high else low
                val p = c + upN * (cos(a) * (if (k <= bend) high else low)) + f * (r * sin(a))
                Pair(p, (upN * (cos(a) / h.coerceAtLeast(1e-3)) + f * (sin(a) / r.coerceAtLeast(1e-3))).normalized())
            }.filterIndexed { k, _ -> !(lowerHalf && k < bend) && !(upperHalf && k > bend) }
        }
        val hidden = color.shade(0.62f)
        val noses = if (leading) null else us.indices.map(::nose)
        if (noses != null) for (i in 0 until us.size - 1) for (k in 0 until noses[i].size - 1) {
            val (p, np) = noses[i][k]; val (q, nq) = noses[i][k + 1]; val (r, nr) = noses[i + 1][k + 1]; val (s, ns) = noses[i + 1][k]
            quadN(p, np, q, nq, r, nr, s, ns, hidden)
        }
        // Halves of a split surface: join the nose to the flat inner side.
        if (noses != null) for (i in 0 until us.size - 1) {
            fun lid(p: Vec3, q: Vec3, r: Vec3, s: Vec3, n: Vec3) { if ((p - q).length() > 1e-4) quadN(p, n, q, n, r, n, s, n, hidden) }
            lid(b[i][0], noses[i].last().first, noses[i + 1].last().first, b[i + 1][0], down)
            lid(t[i][0], noses[i].first().first, noses[i + 1].first().first, t[i + 1][0], upN)
        }
        // The hollow back edge: each skin's inner side, and a wall far enough in to leave room for a nose.
        if (v1 < 0.999) {
            fun wall(i: Int): List<Vec3> {
                val u = us[i]; val a = t[i][last]; val z = b[i][last]
                // Measured along the skins, which close in towards the leading edge.
                val chord = (w.at(u, v1) - w.at(u, 0.0)).length() / v1
                val inside = v1 - (((a - z).length() * 0.62 + 0.025) / chord).coerceAtMost(0.65 * (v1 - v0))
                val p = top(u, inside); val q = bottom(u, inside); val lip = upN * minOf(0.012, (p - q).length() * 0.2)
                return listOf(a, p - lip, q + lip, z)
            }
            for (i in 0 until us.size - 1) {
                val p = wall(i); val q = wall(i + 1); val back = ahead(us[i], v1) * -1.0
                quadN(p[0], down, q[0], down, q[1], down, p[1], down, slot)
                quadN(p[1], back, q[1], back, q[2], back, p[2], back, slot)
                quadN(p[2], upN, q[2], upN, q[3], upN, p[3], upN, slot)
            }
        }
        // The two ends.
        for ((i, u) in listOf(0 to u0, us.size - 1 to u1)) {
            val paint = if (u < 1e-6 || u > 1 - 1e-6) color else hidden
            val n = (w.at(u1, (v0 + v1) / 2) - w.at(u0, (v0 + v1) / 2)).let { it - upN * (it dot upN) }.let { it - ahead(u, 0.5) * (it dot ahead(u, 0.5)) }.normalized() * (if (i == 0) -1.0 else 1.0)
            for (j in 0 until last) quadN(t[i][j], n, t[i][j + 1], n, b[i][j + 1], n, b[i][j], n, paint)
            noses?.get(i)?.let { arc -> val c = w.at(u, v0); for (k in 0 until arc.size - 1) triN(c, n, arc[k].first, n, arc[k + 1].first, n, paint, paint, paint) }
        }
    }

    /** A movable surface cut from planform [w], hinged along its front edge at v = [v0]. */
    fun surface(
        kind: PartKind, w: Planform, u0: Double, u1: Double, v0: Double, v1: Double, color: FloatArray,
        side: Double, swing: Vec3? = null, upward: Boolean = false,
    ): Part {
        val (pivot, axis) = w.hinge(u0, u1, v0, upward)
        // A finger's gap round it, the same on every aircraft, so the cut shows as a thin dark line.
        val middle = (u0 + u1) / 2
        val gu = 0.006 / w.span
        val gv = 0.007 / (w.at(middle, 1.0) - w.at(middle, 0.0)).length()
        val back = if (v1 < 0.999) v1 - gv else v1
        return Part(kind, mesh { panelOf(w, u0 + gu, u1 - gu, if (v0 > 1e-9) v0 + gv else 0.0, back, color, nu = 4, nv = 3) }, pivot, axis, side, swingPivot = swing)
    }

    /** A plate that lies in a skin and swings up out of it about its front edge: [skin] gives the points under it. */
    fun MeshBuilder.flush(nx: Int, ny: Int, color: FloatArray, up: Vec3, skin: (Double, Double) -> Vec3) {
        val n = up.normalized()
        fun p(i: Int, j: Int, h: Double) = skin(i.toDouble() / nx, j.toDouble() / ny) + n * h
        val high = 0.005; val low = -0.030
        fun normal(i: Int, j: Int): Vec3 {
            val a = p(minOf(i + 1, nx), j, 0.0) - p(maxOf(i - 1, 0), j, 0.0); val b = p(i, minOf(j + 1, ny), 0.0) - p(i, maxOf(j - 1, 0), 0.0)
            return (a cross b).normalized().let { if ((it dot n) < 0) it * -1.0 else it }
        }
        val under = bayPaint.shade(0.7f)
        for (i in 0 until nx) for (j in 0 until ny) {
            quadN(p(i, j, high), normal(i, j), p(i + 1, j, high), normal(i + 1, j), p(i + 1, j + 1, high), normal(i + 1, j + 1), p(i, j + 1, high), normal(i, j + 1), color)
            quadN(p(i, j, low), n * -1.0, p(i + 1, j, low), n * -1.0, p(i + 1, j + 1, low), n * -1.0, p(i, j + 1, low), n * -1.0, under)
        }
        val mid = skin(0.5, 0.5)
        fun edge(a0: Vec3, b0: Vec3, a1: Vec3, b1: Vec3) {
            var out = ((b0 - a0) cross n).normalized()
            if (((a0 - mid) dot out) < 0) out = out * -1.0
            quadN(a0, out, b0, out, b1, out, a1, out, color.shade(0.45f))
        }
        for (i in 0 until nx) for (j in listOf(0, ny)) edge(p(i, j, high), p(i + 1, j, high), p(i, j, low), p(i + 1, j, low))
        for (j in 0 until ny) for (i in listOf(0, nx)) edge(p(i, j, high), p(i, j + 1, high), p(i, j, low), p(i, j + 1, low))
    }

    /** A spoiler lying in the top of [w], hinged at its front, over a dark well painted on [under]. */
    fun spoiler(under: MeshBuilder, w: Planform, u0: Double, u1: Double, v0: Double, v1: Double, color: FloatArray, side: Double, swing: Vec3? = null): Part {
        fun at(s: Double, t: Double) = w.top(u0 + (u1 - u0) * s, v0 + (v1 - v0) * t)
        under.mark(w, u0 to v0, u1 to v0, u1 to v1, u0 to v1, slot)
        val (pivot, axis) = w.hinge(u0, u1, v0)
        return Part(PartKind.SPOILER, mesh { flush(4, 3, color, w.up, ::at) }, pivot + w.up * (w.above(u0, v0)), axis, side, swingPivot = swing)
    }

    // ---- Paint and small things on the skin ------------------------------------------------

    /** A painted four-cornered area of [w]'s upper (or lower) skin; corners are (u, v). */
    fun MeshBuilder.mark(w: Planform, a: Pair<Double, Double>, b: Pair<Double, Double>, c: Pair<Double, Double>, d: Pair<Double, Double>, color: FloatArray, upper: Boolean = true, pieces: Int = 4) {
        val n = if (upper) w.up.normalized() else w.up.normalized() * -1.0
        fun p(q: Pair<Double, Double>) = if (upper) w.top(q.first, q.second) else w.bottom(q.first, q.second)
        fun mix(p: Pair<Double, Double>, q: Pair<Double, Double>, t: Double) = Pair(p.first + (q.first - p.first) * t, p.second + (q.second - p.second) * t)
        for (k in 0 until pieces) {
            val s = k.toDouble() / pieces; val t = (k + 1.0) / pieces
            decal(listOf(p(mix(a, b, s)), p(mix(a, b, t)), p(mix(d, c, t)), p(mix(d, c, s))), n, color, 0.3)
        }
    }

    /** A painted line on [w] from ([u0], [v0]) to ([u1], [v1]), [width] metres wide. */
    fun MeshBuilder.line(w: Planform, u0: Double, v0: Double, u1: Double, v1: Double, width: Double, color: FloatArray, upper: Boolean = true) {
        val chord = (w.at(u0, 1.0) - w.at(u0, 0.0)).length()
        val span = (w.at(1.0, 0.5) - w.at(0.0, 0.5)).length()
        // Widened across its own direction, in u for a line that runs back and in v for one that runs out.
        val runsBack = abs(v1 - v0) * chord > abs(u1 - u0) * span
        val du = if (runsBack) width / 2 / span else 0.0
        val dv = if (runsBack) 0.0 else width / 2 / chord
        mark(w, Pair(u0 - du, v0 - dv), Pair(u1 - du, v1 - dv), Pair(u1 + du, v1 + dv), Pair(u0 + du, v0 + dv), color, upper, 6)
    }

    /** An area of [b]'s skin in another colour, between x [x0] > [x1] and angles [a0] < [a1] (degrees). */
    fun MeshBuilder.patch(b: Body, x0: Double, x1: Double, a0: Double, a1: Double, color: FloatArray, skew: Double = 0.0) {
        val na = kotlin.math.ceil(abs(a1 - a0) / 9.0).toInt().coerceIn(1, 24); val nx = kotlin.math.ceil(abs(x0 - x1) / 0.9).toInt().coerceIn(1, 20)
        // [skew] slides the edge at a1 back, for windows with slanting posts.
        fun p(i: Int, j: Int): Pair<Vec3, Vec3> {
            val t = j.toDouble() / na
            val x = x0 + (x1 - x0) * i / nx - skew * t
            val a = Math.toRadians(a0 + (a1 - a0) * t)
            return Pair(b.point(x, a), b.normal(x, a))
        }
        for (i in 0 until nx) for (j in 0 until na) {
            val q = listOf(p(i, j), p(i, j + 1), p(i + 1, j + 1), p(i + 1, j))
            decal(q.map { it.first }, q.fold(Vec3.ZERO) { s, v -> s + v.second }.normalized(), color, 0.08, q.map { it.second })
        }
    }

    /** A window in [b]'s skin with a dark seal round it, as [patch]. */
    fun MeshBuilder.window(b: Body, x0: Double, x1: Double, a0: Double, a1: Double, skew: Double = 0.0, seal: Double = 0.05) {
        val r = b.at((x0 + x1) / 2).let { hypot(it[1], it[2]) / 1.4 }
        val da = Math.toDegrees(seal / r) * sign(a1 - a0)
        patch(b, x0 + seal, x1 - seal, a0 - da, a1 + da, gasket, skew)
        patch(b, x0, x1, a0, a1, pane, skew)
    }

    /** A flat plate (corners in order) facing [out]. */
    fun MeshBuilder.plate(corners: List<Vec3>, color: FloatArray, out: Vec3) {
        var n = ((corners[1] - corners[0]) cross (corners[2] - corners[0])).normalized()
        if ((n dot out) < 0) n = n * -1.0
        for (k in 1 until corners.size - 1) triN(corners[0], n, corners[k], n, corners[k + 1], n, color, color, color)
    }

    fun MeshBuilder.navLight(at: Vec3, side: Double) {
        box(at, Vec3(0.12, 0.03, 0.035), if (side < 0) red else green)
    }

    /** Anti-collision strobes, drawn only while they flash. */
    fun strobes(vararg at: Vec3) = Part(PartKind.STROBES, mesh { for (p in at) box(p, Vec3(0.08, 0.06, 0.05), white) })

    /** A blade aerial or a small vane standing on the skin at [p]. */
    fun MeshBuilder.blade(p: Vec3, length: Double, height: Double, color: FloatArray, up: Vec3 = UP) {
        val w = Planform(p + Vec3(length / 2, 0.0, 0.0), p - Vec3(length / 2, 0.0, 0.0), p + Vec3(0.05 * length, 0.0, 0.0) + up * height, p - Vec3(0.45 * length, 0.0, 0.0) + up * height, 0.05, 0.03, (up cross Vec3.X).normalized())
        panelOf(w, 0.0, 1.0, 0.0, 1.0, color, 1, 3)
    }

    // ---- Engines --------------------------------------------------------------------------

    /**
     * A round exhaust ending at [n]: narrowing petals outside, a hollow pipe inside, and
     * [glowParts] gets the disc that lights up in afterburner.
     */
    fun MeshBuilder.jetPipe(n: Vec3, r: Double, length: Double, glowParts: MeshBuilder, base: Double = r * 1.18, petals: FloatArray = metal) {
        val petal = 16
        val seg = petal * (if (Detail.level > 0.5) 3 else 1)
        fun ring(x: Double, rad: Double) = (0 until seg).map { k -> val a = 2 * PI * k / seg; Vec3(n.x + x, n.y + rad * sin(a), n.z - rad * cos(a)) }
        val alternate = petals.shade(0.84f); val seam = petals.shade(0.42f)
        val each = seg / petal
        stitch(listOf(ring(length, base), ring(length * 0.75, base * 1.0), ring(length * 0.45, base * 0.975), ring(length * 0.2, (base + r) / 2 * 0.995), ring(0.0, r))) { _, i ->
            if (each > 1 && i % each == 0) seam else if (i / each % 2 == 0) petals else alternate
        }
        cap(ring(length, base), petals.shade(0.5f), Vec3.X)
        // The petals' ends, thick enough to see, then the pipe down to the flame holder and the turbine.
        stitch(listOf(ring(0.0, r), ring(-0.012, r * 0.975), ring(0.0, r * 0.95)), faceOut = BACK) { _, _ -> hot }
        stitch(listOf(ring(length * 0.95, r * 0.80), ring(length * 0.7, r * 0.86), ring(length * 0.4, r * 0.90), ring(length * 0.15, r * 0.93), ring(0.0, r * 0.95)), inward = true) { k, i ->
            hot.shade((0.22f + 0.17f * k) * (if (each > 1 && i % each == 0) 0.6f else 1f))
        }
        cap(ring(length * 0.95, r * 0.80), intakeDark, BACK)
        for (k in 1..2) stitch(listOf(ring(length * 0.90, r * 0.27 * k), ring(length * 0.86, r * (0.27 * k + 0.035)), ring(length * 0.90, r * (0.27 * k + 0.07))), faceOut = BACK) { _, _ -> hot.shade(0.5f) }
        loft(Body(listOf(doubleArrayOf(n.x + length * 0.94, r * 0.22, r * 0.22, r * 0.22, n.z, n.y), doubleArrayOf(n.x + length * 0.7, r * 0.12, r * 0.12, r * 0.12, n.z, n.y), doubleArrayOf(n.x + length * 0.55, 0.01, 0.01, 0.01, n.z, n.y))), hot.shade(0.45f), around = 8, step = 0.4)
        glowParts.disc(n + Vec3(length * 0.5, 0.0, 0.0), r * 0.87, glow, glowRim, seg)
        glowParts.disc(n + Vec3(0.02, 0.0, 0.0), r * 0.94, glowRim, floatArrayOf(1f, 0.4f, 0.1f, 0.1f), seg)
    }

    // ---- Landing gear -----------------------------------------------------------------------

    /**
     * A landing-gear leg for [spec].gear[[i]], hanging from [topZ]: a strut, a sliding oleo
     * with its scissor link, a drag brace reaching [brace] forward (or back), and wheels of
     * radius [r] at [wheels] (x, y offsets from the axle's centre), or a skid. It turns by
     * [travel] about [axis] as it retracts.
     */
    fun gearLeg(
        spec: AircraftSpec, i: Int, topZ: Double, r: Double, wheels: List<Pair<Double, Double>>,
        kind: PartKind, axis: Vec3, travel: Double, strutR: Double = 0.1, brace: Double = 0.0, light: Boolean = false,
    ): Part {
        val p = spec.gear[i].position
        val side = if (p.y < -0.1) -1.0 else if (p.y > 0.1) 1.0 else 0.0
        val m = MeshBuilder()
        val pivot = Vec3(p.x, p.y, topZ)
        if (spec.gear[i].skid) {
            val inboard = Vec3(p.x + 0.8, p.y * 0.4, topZ)
            m.cylinder(inboard, Vec3(p.x, p.y, p.z - 0.12), strutR, strut)
            m.cylinder(Vec3(p.x - 0.1, p.y * 0.42, topZ), Vec3(p.x, p.y, p.z - 0.14), strutR * 0.6, strut, 8)
            m.box(Vec3(p.x - 0.1, p.y, p.z - 0.05), Vec3(0.75, 0.08, 0.04), metal)
            for (dy in listOf(-0.045, 0.0, 0.045)) m.cylinder(Vec3(p.x + 0.62, p.y + dy, p.z - 0.05), Vec3(p.x + 0.85, p.y + dy, p.z - 0.20), 0.036, metal, 8)
            return Part(kind, m.build(), inboard, axis, side, i, travel)
        }
        val axle = Vec3(p.x, p.y, p.z - r)
        val oleoTop = topZ + 0.55 * (axle.z - topZ)
        m.cylinder(pivot, Vec3(p.x, p.y, oleoTop + 0.1), strutR, strut, 12)
        m.cylinder(Vec3(p.x, p.y, oleoTop - 0.02), Vec3(p.x, p.y, oleoTop + 0.12), strutR * 1.25, strut, 12)
        m.cylinder(Vec3(p.x, p.y, oleoTop), Vec3(p.x, p.y, axle.z), strutR * 0.7, chrome, 12)
        // The scissor link that stops the oleo turning.
        val knee = Vec3(p.x - strutR * 3.2, p.y, (oleoTop + axle.z) / 2 + 0.05)
        m.cylinder(Vec3(p.x - strutR, p.y, oleoTop + 0.05), knee, strutR * 0.3, strut, 6)
        m.cylinder(knee, Vec3(p.x - strutR * 0.6, p.y, axle.z - 0.05), strutR * 0.3, strut, 6)
        if (brace != 0.0) m.cylinder(Vec3(p.x, p.y, oleoTop), Vec3(p.x + brace, p.y, topZ), strutR * 0.45, strut, 8)
        val halfWidth = r * 0.30
        val xs = wheels.map { it.first }
        if (xs.max() - xs.min() > 0.1) {
            // A bogie beam joining the wheels fore and aft.
            m.box(Vec3(p.x + (xs.max() + xs.min()) / 2, p.y, axle.z), Vec3((xs.max() - xs.min()) / 2 + 0.1, 0.08, 0.08), strut)
        }
        for (dx in xs.distinct()) {
            val ys = wheels.filter { it.first == dx }.map { it.second }
            if (ys.max() - ys.min() > 0.1) m.cylinder(Vec3(p.x + dx, p.y + ys.min(), axle.z), Vec3(p.x + dx, p.y + ys.max(), axle.z), 0.06, strut, 8)
        }
        for ((dx, dy) in wheels) m.wheel(Vec3(axle.x + dx, axle.y + dy, axle.z), r, halfWidth)
        if (light) for (s in listOf(-1.0, 1.0)) m.box(Vec3(p.x + strutR + 0.04, p.y + s * 0.13, oleoTop - 0.1), Vec3(0.03, 0.08, 0.08), white)
        return Part(kind, m.build(), pivot, axis, side, i, travel)
    }

    /** A tyre with rounded shoulders and grooves, and a hub with a dark brake behind it. */
    fun MeshBuilder.wheel(c: Vec3, r: Double, halfWidth: Double) {
        val seg = Detail.round(14)
        fun ring(dy: Double, rad: Double) = (0 until seg).map { k -> val a = 2 * PI * k / seg; Vec3(c.x + rad * cos(a), c.y + dy, c.z + rad * sin(a)) }
        val h = halfWidth
        val half = listOf(h * 0.70 to 0.60, h * 0.97 to 0.72, h to 0.80, h * 0.95 to 0.89, h * 0.80 to 0.955, h * 0.34 to 0.998, h * 0.30 to 0.985, h * 0.24 to 0.985, h * 0.20 to 1.0)
        val section = half.map { (y, q) -> -y to q } + half.reversed()
        stitch(section.map { (y, q) -> ring(y, r * q) }) { i, _ -> if (i in 1..3 || i in 13..15) tyre.shade(1.35f) else tyre }
        for (s in listOf(-1.0, 1.0)) {
            // The wheel: a rim, a dished face with holes for the brake's heat, and the axle's nut.
            val out = Vec3(0.0, s, 0.0)
            stitch(listOf(ring(s * h * 0.70, r * 0.60), ring(s * h * 0.78, r * 0.57), ring(s * h * 0.46, r * 0.50)), faceOut = out) { _, _ -> hub }
            stitch(listOf(ring(s * h * 0.46, r * 0.50), ring(s * h * 0.62, r * 0.26), ring(s * h * 0.62, r * 0.17)), faceOut = out) { _, _ -> hub.shade(0.86f) }
            cylinder(c + out * (h * 0.5), c + out * (h * 0.92), r * 0.17, strut, 10)
            if (Detail.level > 0.5) for (k in 0 until 8) {
                val a = 2 * PI * (k + 0.5) / 8
                decal((0 until 6).map { j -> val b = 2 * PI * j / 6; Vec3(c.x + r * (0.375 * cos(a) + 0.055 * cos(b)), c.y + s * h * 0.54, c.z + r * (0.375 * sin(a) + 0.055 * sin(b))) }, out, intakeDark, 0.05)
            }
        }
    }

    fun pair(dy: Double) = listOf(0.0 to -dy, 0.0 to dy)
    fun bogie(dx: Double, dy: Double) = listOf(-dx to -dy, -dx to dy, dx to -dy, dx to dy)

    // ---- Shading worked out once ---------------------------------------------------------------

    /** Paint that soot settles on: skin, but not glass, lights, tyres or bare metal. */
    private fun isSkin(gloss: Float) = gloss > 0.25f && gloss < 0.35f

    /**
     * Works out, once when the model is built, how much of the sky each point of the skin can
     * see past the rest of the aircraft, and darkens its paint to match: wing roots, the
     * foot of a fin, the gap between nacelles. Then dirties the skin round the exhausts at
     * [soot] (point, radius). Costs nothing per frame.
     *
     * The aircraft is filled into a coarse grid of cells and each point looks out through it
     * in a few directions; landing gear is left out, because it moves.
     */
    fun shaded(parts: List<Part>, soot: List<Pair<Vec3, Double>> = emptyList()): List<Part> {
        val moving = setOf(PartKind.NOSE_GEAR, PartKind.MAIN_GEAR, PartKind.NOSE_DOOR, PartKind.MAIN_DOOR)
        val unlit = setOf(PartKind.STROBES, PartKind.NOZZLE_GLOW, PartKind.COCKPIT, PartKind.CANOPY)
        val solid = parts.filter { it.kind !in moving && it.kind !in unlit }
        val reach = solid.maxOf { p -> (p.mesh.indices step 10).maxOf { maxOf(abs(p.mesh[it]), abs(p.mesh[it + 1])) } } + 1f
        val high = 14f
        val cell = (reach / 110f).coerceAtLeast(0.07f)
        val n = (2 * reach / cell).toInt() + 1; val nz = (2 * high / cell).toInt() + 1
        val filled = java.util.BitSet(n * n * nz)
        fun index(x: Float, y: Float, z: Float): Int {
            val i = ((x + reach) / cell).toInt(); val j = ((y + reach) / cell).toInt(); val k = ((z + high) / cell).toInt()
            return if (i < 0 || j < 0 || k < 0 || i >= n || j >= n || k >= nz) -1 else (i * n + j) * nz + k
        }
        for (p in solid) for (t in p.mesh.indices step 30) {
            val m = p.mesh
            fun edge(a: Int, b: Int) = sqrt((0..2).sumOf { ((m[t + a * 10 + it] - m[t + b * 10 + it]).toDouble()).pow(2) })
            val steps = kotlin.math.ceil(maxOf(edge(0, 1), edge(1, 2), edge(0, 2)) / (cell * 0.7)).toInt().coerceIn(1, 200)
            for (a in 0..steps) for (b in 0..steps - a) {
                val u = a.toFloat() / steps; val v = b.toFloat() / steps; val w = 1 - u - v
                fun c(k: Int) = m[t + k] * w + m[t + 10 + k] * u + m[t + 20 + k] * v
                val at = index(c(0), c(1), c(2))
                if (at >= 0) filled.set(at)
            }
        }
        // Directions spread evenly over a sphere; each point uses those on its own side.
        val rays = (0 until 64).map { k ->
            val z = 1 - (2 * k + 1) / 64.0; val r = sqrt(1 - z * z); val a = k * 2.39996
            floatArrayOf((r * cos(a)).toFloat(), (r * sin(a)).toFloat(), z.toFloat())
        }
        val known = HashMap<Long, Float>()
        fun openness(m: FloatArray, i: Int): Float {
            val x = m[i]; val y = m[i + 1]; val z = m[i + 2]; val nx = m[i + 3]; val ny = m[i + 4]; val nzz = m[i + 5]
            fun q(v: Float, s: Float) = ((v * s).toInt() and 0xfff).toLong()
            val key = q(x, 20f) or (q(y, 20f) shl 12) or (q(z, 20f) shl 24) or (q(nx, 3f) shl 36) or (q(ny, 3f) shl 45) or (q(nzz, 3f) shl 54)
            return known.getOrPut(key) {
                var open = 0f; var all = 0f
                for (d in rays) {
                    val facing = d[0] * nx + d[1] * ny + d[2] * nzz
                    if (facing < 0.15f) continue
                    all += facing
                    var blocked = 0f
                    var s = 0
                    while (s < 13) {
                        val far = cell * (0.6f + 1.15f * s)
                        val at = index(x + nx * cell * 1.6f + d[0] * far, y + ny * cell * 1.6f + d[1] * far, z + nzz * cell * 1.6f + d[2] * far)
                        if (at >= 0 && filled.get(at)) { blocked = 1f - 0.05f * s; break }
                        s++
                    }
                    open += facing * (1 - blocked)
                }
                open / all
            }
        }
        for (p in parts) {
            if (p.kind in unlit) continue
            val m = p.mesh
            for (i in m.indices step 10) {
                val gloss = m[i + 9]
                if (gloss < 0f || gloss > 0.95f) continue
                var f = if (p.kind in moving) 0.92f else 0.42f + 0.58f * openness(m, i).pow(0.8f)
                if (isSkin(gloss)) for ((c, r) in soot) {
                    val along = m[i] - c.x
                    val off = hypot(m[i + 1] - c.y, m[i + 2] - c.z)
                    val near = (1 - (off / (r * 2.2)).coerceIn(0.0, 1.0)) * (1 - (abs(along) / (r * 5.0)).coerceIn(0.0, 1.0))
                    f *= (1 - 0.45 * near).toFloat()
                }
                for (k in 6..8) m[i + k] *= f
            }
        }
        return parts
    }

    /**
     * The last steps, the same for every aircraft: markings painted into the skin, shade and soot,
     * a copy of the nose for the pilot's view, and only then the holes for wheels and cockpit.
     * [apart]: everything of the body that reaches ahead of this x becomes part of the nose.
     */
    fun finish(spec: AircraftSpec, parts: List<Part>, marks: List<Markings.Mark>, soot: List<Pair<Vec3, Double>>, openings: List<Opening>, apart: Double? = null): List<Part> {
        val done = shaded(Markings.paint(parts, marks), soot).flatMap { if (it.kind == PartKind.BODY && apart != null) noseApart(it, apart) else listOf(it) }
        val prow = done.filter { it.kind == PartKind.NOSE }.map { CockpitWindows.prow(spec, withoutWindows(it), spec.cockpit) }.filter { it.mesh.isNotEmpty() }
        return Openings.cut(done, openings) + prow
    }

    /** The body in two: what reaches ahead of [x], round the pilot, is left out in the cockpit view, where it came up through the floor. */
    private fun noseApart(body: Part, x: Double): List<Part> {
        val (nose, rest) = (0 until body.mesh.size / 30).partition { t -> (0..2).any { body.mesh[t * 30 + it * 10] > x } }
        fun of(kind: PartKind, triangles: List<Int>): Part {
            val out = FloatArray(triangles.size * 30)
            for ((i, t) in triangles.withIndex()) body.mesh.copyInto(out, i * 30, t * 30, t * 30 + 30)
            return Part(kind, out)
        }
        return listOf(of(PartKind.NOSE, nose), of(PartKind.BODY, rest))
    }

    /** The windows are pieces of the skin, and the pilot's view leaves windows out: painted over here, so that no hole is left in the nose. */
    private fun withoutWindows(nose: Part): Part {
        val m = nose.mesh.copyOf()
        val i0 = (m.indices step 10).first { isSkin(m[it + 9]) }
        for (i in m.indices step 10) if (m[i + 9] == pane[3] || m[i + 9] == gasket[3]) for (k in 6..9) m[i + k] = m[i0 + k]
        return Part(nose.kind, m, nose.pivot, nose.axis, nose.side)
    }
}
