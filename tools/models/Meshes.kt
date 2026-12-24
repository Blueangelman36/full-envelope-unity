package jetsim.render

import jetsim.physics.Vec3
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.sin

/** How finely curves are divided: 1 for an aircraft seen close by, less for the copy drawn far away. */
object Detail {
    var level = 1.0

    /** Points round a circle that was good enough with [n] of them on an older phone: a multiple of four. */
    fun round(n: Int) = (n * (0.35 + 1.45 * level) / 4).toInt().coerceAtLeast(2) * 4
    fun count(n: Int, more: Double = 2.0) = kotlin.math.ceil(n * (1 + (more - 1) * level)).toInt()
    /** The longest step along a body, metres. */
    fun step(m: Double) = m * (1.0 - 0.62 * level)
}

/**
 * Triangles with per-vertex normal and colour: 10 floats a vertex (position, normal,
 * colour with gloss in the fourth channel; see Shaders.LIT_FS).
 */
class MeshBuilder {
    private var data = FloatArray(4096)
    private var size = 0

    private fun put(v: Float) {
        if (size == data.size) data = data.copyOf(size * 2)
        data[size++] = v
    }

    fun vertex(p: Vec3, n: Vec3, c: FloatArray) {
        put(p.x.toFloat()); put(p.y.toFloat()); put(p.z.toFloat())
        put(n.x.toFloat()); put(n.y.toFloat()); put(n.z.toFloat())
        put(c[0]); put(c[1]); put(c[2]); put(c[3])
    }

    /** A vertex as it stands in another mesh. */
    fun corner(v: FloatArray) { for (k in 0..9) put(v[k]) }

    /** All the triangles of [mesh]. */
    fun add(mesh: FloatArray) { for (v in mesh) put(v) }

    /**
     * Puts something else in place of some triangles. [near] looks at one quickly, from the numbers and
     * where it starts in them; [change] gets its corners and returns flat shapes, or null to leave it.
     */
    fun replace(near: (FloatArray, Int) -> Boolean, change: (List<FloatArray>) -> List<List<FloatArray>>?) {
        val new = ArrayList<List<FloatArray>>()
        val end = size
        var keep = 0
        for (i in 0 until end step 30) {
            val shapes = if (near(data, i)) change(List(3) { data.copyOfRange(i + it * 10, i + it * 10 + 10) }) else null
            if (shapes != null) { new += shapes; continue }
            if (keep != i) data.copyInto(data, keep, i, i + 30)
            keep += 30
        }
        size = keep
        for (shape in new) for (i in 1 until shape.size - 1) { corner(shape[0]); corner(shape[i]); corner(shape[i + 1]) }
    }

    /** A flat-shaded triangle. */
    fun tri(a: Vec3, b: Vec3, c: Vec3, color: FloatArray) {
        val n = ((b - a) cross (c - a)).normalized()
        if (!n.isFinite() || n.length() < 0.5) return
        vertex(a, n, color); vertex(b, n, color); vertex(c, n, color)
    }

    fun quad(a: Vec3, b: Vec3, c: Vec3, d: Vec3, color: FloatArray) {
        tri(a, b, c, color)
        tri(a, c, d, color)
    }

    /** A smooth-shaded quad: each corner has its own normal. */
    fun quadN(a: Vec3, na: Vec3, b: Vec3, nb: Vec3, c: Vec3, nc: Vec3, d: Vec3, nd: Vec3, color: FloatArray) {
        triN(a, na, b, nb, c, nc, color, color, color)
        triN(a, na, c, nc, d, nd, color, color, color)
    }

    /**
     * A smooth-shaded triangle, wound to agree with its normals. The lit shader turns the
     * normal round on a back face, so a mirrored panel wound the other way was lit from
     * underneath: the right half of every aircraft was dark until 2026-12-22. Each corner
     * has its own colour.
     */
    fun triN(a: Vec3, na: Vec3, b: Vec3, nb: Vec3, c: Vec3, nc: Vec3, ca: FloatArray, cb: FloatArray, cc: FloatArray) {
        val backwards = (((b - a) cross (c - a)) dot (na + nb + nc)) < 0
        vertex(a, na, ca)
        if (backwards) { vertex(c, nc, cc); vertex(b, nb, cb) } else { vertex(b, nb, cb); vertex(c, nc, cc) }
    }

    /** A round disc facing back along -x, shading from [middle] to [rim]. */
    fun disc(center: Vec3, radius: Double, middle: FloatArray, rim: FloatArray, segments: Int = 14) {
        val back = Vec3(-1.0, 0.0, 0.0)
        fun p(i: Int): Vec3 { val a = 2 * PI * i / segments; return center + Vec3(0.0, radius * cos(a), radius * sin(a)) }
        for (i in 0 until segments) { vertex(center, back, middle); vertex(p(i + 1), back, rim); vertex(p(i), back, rim) }
    }

    /** Axis-aligned box in the mesh's own frame. */
    fun box(center: Vec3, half: Vec3, color: FloatArray) {
        fun p(sx: Int, sy: Int, sz: Int) = Vec3(center.x + sx * half.x, center.y + sy * half.y, center.z + sz * half.z)
        quad(p(1, -1, -1), p(1, 1, -1), p(1, 1, 1), p(1, -1, 1), color)
        quad(p(-1, -1, -1), p(-1, -1, 1), p(-1, 1, 1), p(-1, 1, -1), color)
        quad(p(-1, 1, -1), p(-1, 1, 1), p(1, 1, 1), p(1, 1, -1), color)
        quad(p(-1, -1, -1), p(1, -1, -1), p(1, -1, 1), p(-1, -1, 1), color)
        quad(p(-1, -1, -1), p(-1, 1, -1), p(1, 1, -1), p(1, -1, -1), color)
        quad(p(-1, -1, 1), p(1, -1, 1), p(1, 1, 1), p(-1, 1, 1), color)
    }

    /** A cone-roofed tree standing on [base] (z down). */
    fun tree(base: Vec3, radius: Double, height: Double, color: FloatArray) {
        val top = base + Vec3(0.0, 0.0, -height)
        val ring = (0 until 6).map { k ->
            val a = 2 * PI * k / 6
            base + Vec3(radius * cos(a), radius * sin(a), -height * 0.25)
        }
        for (i in 0 until 6) tri(ring[i], ring[(i + 1) % 6], top, color)
        for (i in 0 until 6) tri(ring[(i + 1) % 6], ring[i], base, color.shade(0.7f))
    }

    /** A smooth cylinder from [a] to [b], capped. */
    fun cylinder(a: Vec3, b: Vec3, r: Double, color: FloatArray, segments: Int = 10, cap: FloatArray = color) {
        val segments = Detail.round(segments)
        val axis = (b - a).normalized()
        val ref = if (abs(axis.z) < 0.9) Vec3.Z else Vec3.X
        val u = (axis cross ref).normalized()
        val v = axis cross u
        fun dir(k: Int): Vec3 {
            val t = 2 * PI * k / segments
            return u * cos(t) + v * sin(t)
        }
        for (k in 0 until segments) {
            val d0 = dir(k); val d1 = dir(k + 1)
            quadN(a + d0 * r, d0, b + d0 * r, d0, b + d1 * r, d1, a + d1 * r, d1, color)
            tri(b, b + d1 * r, b + d0 * r, cap)
            tri(a, a + d0 * r, a + d1 * r, cap)
        }
    }

    /** A smooth sphere. */
    fun sphere(c: Vec3, r: Double, color: FloatArray, stacks: Int = Detail.round(8), slices: Int = Detail.round(12)) {
        fun p(i: Int, j: Int): Vec3 {
            val th = PI * i / stacks
            val ph = 2 * PI * j / slices
            return Vec3(sin(th) * cos(ph), sin(th) * sin(ph), cos(th))
        }
        for (i in 0 until stacks) for (j in 0 until slices) {
            val a = p(i, j); val b = p(i + 1, j); val d = p(i + 1, j + 1); val e = p(i, j + 1)
            quadN(c + a * r, a, c + b * r, b, c + d * r, d, c + e * r, e, color)
        }
    }

    fun build(): FloatArray = data.copyOf(size)
}

/** Colour with gloss (0 matt .. 1 glass; below 0 = a light, unlit). */
fun rgb(r: Float, g: Float, b: Float, gloss: Float = 0.08f) = floatArrayOf(r, g, b, gloss)

fun FloatArray.shade(f: Float) = floatArrayOf(this[0] * f, this[1] * f, this[2] * f, this[3])

/** Which way a part of the aircraft moves, and what moves it; see SceneRenderer.partAngle. */
enum class PartKind {
    BODY, CANOPY, PILOT, COCKPIT,
    /** The fuselage around and ahead of the cockpit: left out in the cockpit view, where the camera is inside it. */
    NOSE,
    /** A copy of what the pilot sees of it over the panel: drawn in the cockpit view only. */
    PROW,
    STAB, FLAPERON, AILERON, LEADING_EDGE_FLAP, RUDDER, SPEED_BRAKE,
    FLAP, ELEVON, ELEVATOR,
    /** The outer wing of an aircraft whose tips fold down: it turns with the "sweep". */
    WINGTIP,
    SPOILER, DRAG_RUDDER_UPPER, DRAG_RUDDER_LOWER,
    NOSE_GEAR, MAIN_GEAR, NOSE_DOOR, MAIN_DOOR,
    STROBES, NOZZLE_GLOW,
    /** What a bomber carries the rocket plane on: only there on a wing drop. */
    PYLON,
    /** The piece of the heavy bomber's flap that is cut away for the rocket plane's fin: only there when it carries nothing. */
    FLAP_PLUG,
}

/**
 * A piece of the aircraft model that moves as one: it rotates by an angle about [axis]
 * through [pivot] (body frame). [side] is -1 left, +1 right, 0 centre; [leg] is the
 * landing-gear leg it belongs to, for strut travel. [travel] is how far a gear leg or
 * door turns when fully up (radians). A part on a swing wing also turns about
 * [swingPivot] (about +z, by side x the sweep) before its own hinge.
 */
class Part(
    val kind: PartKind,
    val mesh: FloatArray,
    val pivot: Vec3 = Vec3.ZERO,
    val axis: Vec3 = Vec3.Y,
    val side: Double = 0.0,
    val leg: Int = -1,
    val travel: Double = 0.0,
    val swingPivot: Vec3? = null,
)
