package jetsim.render

import jetsim.physics.Vec3
import jetsim.render.ModelKit.mesh
import kotlin.math.abs
import kotlin.math.hypot
import kotlin.math.sign

// Cutting a finished skin along lines. Paint, windows and markings are pieces of the skin itself in
// another colour, and doors are pieces of the hull itself on a hinge: so nothing lies on top of
// anything, nothing stands off the surface, and a shut door fits its hole exactly.

/** A corner of a triangle as [MeshBuilder] keeps it: place, normal, colour and gloss. */
internal typealias Corner = FloatArray

internal fun Corner.at() = Vec3(this[0].toDouble(), this[1].toDouble(), this[2].toDouble())
internal fun Corner.normal() = Vec3(this[3].toDouble(), this[4].toDouble(), this[5].toDouble())
internal fun Corner.painted(c: FloatArray, gloss: Float = c[3]) = copyOf().also { it[6] = c[0]; it[7] = c[1]; it[8] = c[2]; it[9] = gloss }

/** What lies within some planes, no further than [depth] from [centre] along [out]. */
internal class Fence(val planes: List<Plane>, val centre: Vec3, val radius: Double, val out: Vec3, val depth: Double) {
    /** A plane through [p]; [n] points out of the fence. */
    class Plane(val p: Vec3, val n: Vec3) {
        fun side(v: Corner): Double {
            val d = (v[0] - p.x) * n.x + (v[1] - p.y) * n.y + (v[2] - p.z) * n.z
            return if (abs(d) < 2e-5) 0.0 else d
        }
    }

    companion object {
        /** Round the convex shape [points], cutting along [normals] (or all along [out]). */
        fun round(points: List<Vec3>, out: Vec3, depth: Double, normals: List<Vec3>? = null): Fence {
            val c = points.fold(Vec3.ZERO) { s, p -> s + p } / points.size.toDouble()
            val planes = points.indices.mapNotNull { i ->
                val j = (i + 1) % points.size
                if ((points[j] - points[i]).length() < 1e-5) return@mapNotNull null
                val along = if (normals == null) out else normals[i] + normals[j]
                val n = ((points[j] - points[i]) cross along).normalized()
                Plane(points[i], if (((c - points[i]) dot n) > 0) n * -1.0 else n)
            }
            return Fence(planes, c, points.maxOf { (it - c).length() } + 1e-3, out.normalized(), depth)
        }
    }

    /** The parts of a flat [shape] outside the fence, and the one inside (or null). */
    fun split(shape: List<Corner>): Pair<List<List<Corner>>, List<Corner>?> {
        val outside = ArrayList<List<Corner>>()
        var left = shape
        for (plane in planes) {
            val d = DoubleArray(left.size) { plane.side(left[it]) }
            if (d.all { it <= 0 }) continue
            if (d.all { it >= 0 }) return Pair(outside + listOf(left), null)
            val out = ArrayList<Corner>(); val within = ArrayList<Corner>()
            for (i in left.indices) {
                val j = (i + 1) % left.size
                if (d[i] >= 0) out += left[i]
                if (d[i] <= 0) within += left[i]
                if (d[i] * d[j] < 0) between(left[i], d[i], left[j], d[j]).let { out += it; within += it }
            }
            if (out.size >= 3) outside += out
            left = within
            if (left.size < 3) return Pair(outside, null)
        }
        return Pair(outside, if (area(left) < 1e-9) null else left)
    }
}

internal fun area(shape: List<Corner>): Double {
    var s = Vec3.ZERO
    for (i in 1 until shape.size - 1) s += (shape[i].at() - shape[0].at()) cross (shape[i + 1].at() - shape[0].at())
    return s.length() / 2
}

internal fun middle(shape: List<Corner>) = shape.fold(Vec3.ZERO) { s, p -> s + p.at() } / shape.size.toDouble()

/** Where the edge from [a] to [b] is cut: the same to the last bit from whichever end the triangle comes. */
private fun between(a: Corner, da: Double, b: Corner, db: Double): Corner {
    if (compareValuesBy(a, b, { it[0] }, { it[1] }, { it[2] }) > 0) return between(b, db, a, da)
    val t = (da / (da - db)).toFloat()
    return FloatArray(10) { a[it] + (b[it] - a[it]) * t }
}

/**
 * Cuts the triangles that face [Fence.out] along the [fence] and gives the pieces inside it to
 * [change], which returns what stands there instead, or null to leave the triangle as it was.
 */
internal fun MeshBuilder.within(fence: Fence, facing: Double = 0.15, takes: (Float) -> Boolean = { true }, change: (List<Corner>) -> List<List<Corner>>?) {
    val c = fence.centre; val r = fence.radius + fence.depth; val out = fence.out
    replace({ d, i ->
        var apart = false
        for (k in 0..2) {
            val at = if (k == 0) c.x else if (k == 1) c.y else c.z
            val a = d[i + k]; val b = d[i + 10 + k]; val e = d[i + 20 + k]
            if (minOf(a, b, e) > at + r || maxOf(a, b, e) < at - r) { apart = true; break }
        }
        !apart && takes(d[i + 9])
    }) { t ->
        val n = ((t[1].at() - t[0].at()) cross (t[2].at() - t[0].at())).normalized()
        if (!n.isFinite() || (n dot out) < facing) return@replace null
        val (outside, inside) = fence.split(t)
        if (inside == null || abs((middle(inside) - c) dot out) > fence.depth) return@replace null
        change(inside)?.let { outside + it }
    }
}

/** Paints the convex shape [points] onto whatever skin lies there facing [out]. */
internal fun MeshBuilder.decal(points: List<Vec3>, out: Vec3, color: FloatArray, depth: Double = 0.12, normals: List<Vec3>? = null) =
    within(Fence.round(points, out, depth, normals), takes = { it >= 0f }) { piece -> listOf(piece.map { it.painted(color) }) }

/** [decal] with a border [seal] metres wide round it. */
internal fun MeshBuilder.decal(points: List<Vec3>, out: Vec3, color: FloatArray, seal: Double, border: FloatArray, depth: Double = 0.12) {
    if (seal > 0) {
        // Every side moved outwards by the same distance, not every corner.
        val c = points.fold(Vec3.ZERO) { s, p -> s + p } / points.size.toDouble()
        val n = points.size
        fun away(i: Int): Vec3 { val e = (points[(i + 1) % n] - points[i % n]) cross out; return e.normalized().let { if (((c - points[i % n]) dot it) > 0) it * -1.0 else it } }
        decal(points.indices.map { i -> val a = away(i + n - 1); val b = away(i); points[i] + (a + b) * (seal / (1 + (a dot b))) }, out, border, depth)
    }
    decal(points, out, color, depth)
}

// ---- Openings and their doors ------------------------------------------------------------------

/** A point of a plan seen from above or below: [x] forward, [y] right. */
internal class Plan(val x: Double, val y: Double)

internal fun box(x0: Double, x1: Double, y0: Double, y1: Double) = listOf(Plan(x0, y0), Plan(x0, y1), Plan(x1, y1), Plan(x1, y0))

/** One door of an opening: its own [outline], hinged along [a]-[b], swinging [openDeg] when the gear is out. */
internal class Leaf(val kind: PartKind, val outline: List<Plan>, val a: Plan, val b: Plan, val openDeg: Double, val side: Double)

/**
 * A hole in the hull with straight sides going in to [roof] (a z). [up]: it is in the top. [paint]
 * is its lining's. [ribs]: frames and pipes on the inside, as in a wheel bay.
 */
internal class Opening(
    val outline: List<Plan>, val roof: Double, val leaves: List<Leaf> = emptyList(), val up: Boolean = false,
    val paint: FloatArray = ModelKit.bayPaint, val ribs: Boolean = true,
)

internal object Openings {
    private const val THICK = 0.035
    private const val GAP = 0.005

    /** A wheel bay under a pair of doors that meet on the centre line, hinged along their outer edges. */
    fun pair(kind: PartKind, x0: Double, x1: Double, half: Double, roof: Double, openDeg: Double = 88.0) = Opening(
        box(x0, x1, -half, half), roof,
        listOf(-1.0, 1.0).map { s -> Leaf(kind, box(x0, x1, 0.0, s * half), Plan(x0, s * half), Plan(x1, s * half), openDeg, s) },
    )

    /** A wheel bay under one door hinged along y = [hinge], the other edge at [free]. */
    fun single(kind: PartKind, x0: Double, x1: Double, hinge: Double, free: Double, roof: Double, openDeg: Double = 85.0) = Opening(
        box(x0, x1, hinge, free), roof, listOf(Leaf(kind, box(x0, x1, hinge, free), Plan(x0, hinge), Plan(x1, hinge), openDeg, sign(hinge))),
    )

    private fun inset(p: List<Plan>, by: Double): List<Plan> {
        val cx = p.map { it.x }.average(); val cy = p.map { it.y }.average()
        val n = p.size
        fun away(i: Int): Plan {
            val a = p[i % n]; val b = p[(i + 1) % n]; val l = hypot(b.x - a.x, b.y - a.y)
            val nx = (b.y - a.y) / l; val ny = -(b.x - a.x) / l
            return if ((cx - a.x) * nx + (cy - a.y) * ny > 0) Plan(-nx, -ny) else Plan(nx, ny)
        }
        return p.indices.map { i -> val a = away(i + n - 1); val b = away(i); val k = by / (1 + a.x * b.x + a.y * b.y); Plan(p[i].x - (a.x + b.x) * k, p[i].y - (a.y + b.y) * k) }
    }

    /** Cuts [openings] into the hull parts among [parts] and hangs the doors in them. */
    fun cut(parts: List<Part>, openings: List<Opening>): List<Part> {
        val hull = parts.indices.filter { parts[it].kind == PartKind.BODY && parts[it].swingPivot == null || parts[it].kind == PartKind.NOSE }
        val builders = hull.associateWith { MeshBuilder().apply { add(parts[it].mesh) } }
        val doors = ArrayList<Part>()
        for (o in openings) {
            val dir = if (o.up) -1.0 else 1.0
            val out = Vec3(0.0, 0.0, dir)
            fun fence(p: List<Plan>) = Fence.round(p.map { Vec3(it.x, it.y, o.roof) }, out, 9.0)
            val hole = fence(o.outline)
            // Everything standing in the hole, whichever way it faces: some of it is the skin, the rest was hidden inside.
            val found = ArrayList<List<Corner>>()
            var home: MeshBuilder? = null
            var most = 0
            for (m in builders.values) {
                val before = found.size
                m.within(hole, facing = -2.0) { piece -> if (middle(piece).z * dir > o.roof * dir) { found += piece; emptyList() } else null }
                if (found.size - before > most) { most = found.size - before; home = m }
            }
            val into = home ?: error("an opening at ${o.outline[0].x}, ${o.outline[0].y} misses the hull")
            val skin = found.filter { piece ->
                val c = middle(piece)
                val n = (piece[1].at() - piece[0].at()) cross (piece[2].at() - piece[0].at())
                n.z * dir > 0 && found.none { other -> (heightOver(other, c.x, c.y, dir) ?: -1e9) > c.z * dir + 0.04 }
            }
            into.lining(o, skin, hole, dir)
            for (leaf in o.leaves) {
                val f = fence(inset(leaf.outline, GAP))
                val m = MeshBuilder()
                for (piece in skin) f.split(piece).second?.let { p ->
                    m.fan(p)
                    m.fan(p.reversed().map { v -> v.copyOf().also { it[2] -= (dir * THICK).toFloat(); for (k in 3..5) it[k] = -it[k] }.painted(ModelKit.bayPaint) })
                    for ((a, b, plane) in rim(p, f)) m.quadN(a, plane.n, b, plane.n, b - out * THICK, plane.n, a - out * THICK, plane.n, ModelKit.bayPaint.shade(0.55f))
                }
                val z = skin.maxOf { p -> p.maxOf { it[2] * dir } } * dir
                fun on(p: Plan) = Vec3(p.x, p.y, skin.mapNotNull { heightOver(it, p.x * 0.999 + o.outline.map { q -> q.x }.average() * 0.001, p.y * 0.98 + leaf.outline.map { q -> q.y }.average() * 0.02, dir) }.maxOrNull()?.times(dir) ?: z)
                val a = on(leaf.a); val b = on(leaf.b)
                val across = leaf.outline.map { it.y }.average() - (a.y + b.y) / 2
                doors += Part(leaf.kind, m.build(), (a + b) / 2.0, (b - a).normalized().let { if (it.x < 0) it * -1.0 else it }, leaf.side, travel = sign(across) * Math.toRadians(leaf.openDeg))
            }
        }
        return parts.mapIndexed { i, p -> builders[i]?.let { Part(p.kind, it.build(), p.pivot, p.axis, p.side, p.leg, p.travel, p.swingPivot) } ?: p } + doors
    }

    /** How high (along [dir] z) the flat [shape] stands over (x, y), or null if it isn't over it. */
    private fun heightOver(shape: List<Corner>, x: Double, y: Double, dir: Double): Double? {
        for (i in 1 until shape.size - 1) {
            val a = shape[0]; val b = shape[i]; val c = shape[i + 1]
            val d = (b[0] - a[0]).toDouble() * (c[1] - a[1]) - (c[0] - a[0]).toDouble() * (b[1] - a[1])
            if (abs(d) < 1e-12) continue
            val u = ((x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (y - a[1])) / d
            val v = ((b[0] - a[0]) * (y - a[1]) - (x - a[0]) * (b[1] - a[1])) / d
            if (u >= -1e-6 && v >= -1e-6 && u + v <= 1 + 1e-6) return dir * (a[2] + (b[2] - a[2]) * u + (c[2] - a[2]) * v)
        }
        return null
    }

    /** The edges of a cut piece that lie on the fence. */
    private fun rim(piece: List<Corner>, f: Fence): List<Triple<Vec3, Vec3, Fence.Plane>> = piece.indices.mapNotNull { i ->
        val a = piece[i]; val b = piece[(i + 1) % piece.size]
        f.planes.firstOrNull { abs(it.side(a)) < 6e-5 && abs(it.side(b)) < 6e-5 }?.let { Triple(a.at(), b.at(), it) }
    }

    /** The hole's walls, from the skin's cut edge in to a flat roof, with a few frames and pipes. */
    private fun MeshBuilder.lining(o: Opening, skin: List<List<Corner>>, hole: Fence, dir: Double) {
        val rimPaint = o.paint.shade(0.62f); val deep = o.paint.shade(0.24f)
        for (piece in skin) for ((a, b, plane) in rim(piece, hole)) {
            val n = plane.n * -1.0
            val a1 = Vec3(a.x, a.y, o.roof); val b1 = Vec3(b.x, b.y, o.roof)
            triN(a, n, b, n, b1, n, rimPaint, rimPaint, deep)
            triN(a, n, b1, n, a1, n, rimPaint, deep, deep)
        }
        val out = Vec3(0.0, 0.0, dir)
        val roof = o.outline.map { Vec3(it.x, it.y, o.roof) }
        for (i in 1 until roof.size - 1) triN(roof[0], out, roof[i], out, roof[i + 1], out, deep, deep, deep)
        if (!o.ribs) return
        val x0 = o.outline.maxOf { it.x }; val x1 = o.outline.minOf { it.x }; val y0 = o.outline.minOf { it.y }; val y1 = o.outline.maxOf { it.y }
        val n = ((x0 - x1) / 0.45).toInt().coerceIn(1, 9)
        for (k in 1 until n) box(Vec3(x0 + (x1 - x0) * k / n, (y0 + y1) / 2, o.roof + dir * 0.03), Vec3(0.02, (y1 - y0) / 2, 0.035), o.paint.shade(0.36f))
        for ((t, r) in listOf(0.22 to 0.022, 0.31 to 0.014, 0.80 to 0.018)) {
            val y = y0 + (y1 - y0) * t
            cylinder(Vec3(x0, y, o.roof + dir * 0.09), Vec3(x1, y, o.roof + dir * 0.09), r, if (r > 0.015) ModelKit.metal.shade(0.7f) else ModelKit.gasket, 6)
        }
    }
}

/** A flat convex shape as triangles. */
internal fun MeshBuilder.fan(shape: List<Corner>) {
    for (i in 1 until shape.size - 1) { corner(shape[0]); corner(shape[i]); corner(shape[i + 1]) }
}
