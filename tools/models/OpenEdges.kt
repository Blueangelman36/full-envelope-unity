package jetsim.render

import jetsim.physics.Quat
import jetsim.physics.Vec3
import java.util.stream.IntStream
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.sin
import kotlin.math.sqrt

/**
 * Looks at an aircraft from many sides and finds where the back of its skin shows: an edge that
 * hangs open, a hole, a plate with nothing behind it. On a closed model the nearest thing in every
 * direction is always the front of a surface.
 */
internal object OpenEdges {
    private const val SIZE = 700

    class Spot(val share: Double, val worst: List<String>)

    /** [down]: with the wheels out and their doors open. [move]: how far every hinged surface is turned, radians. */
    fun look(parts: List<Part>, down: Boolean, move: Double = 0.0, views: Int = 60): Spot {
        val apart = setOf(PartKind.CANOPY, PartKind.COCKPIT, PartKind.PROW, PartKind.STROBES, PartKind.NOZZLE_GLOW, PartKind.PYLON)
        val gear = setOf(PartKind.NOSE_GEAR, PartKind.MAIN_GEAR); val doors = setOf(PartKind.NOSE_DOOR, PartKind.MAIN_DOOR)
        val hinged = setOf(PartKind.FLAP, PartKind.FLAP_PLUG, PartKind.FLAPERON, PartKind.AILERON, PartKind.ELEVON, PartKind.ELEVATOR, PartKind.RUDDER)
        val shown = parts.filter { it.kind !in apart && (down || it.kind !in gear) }
        val names = ArrayList<PartKind>()
        val points = ArrayList<FloatArray>()
        for (p in shown) {
            val angle = if (down && p.kind in doors) p.travel else if (p.kind in hinged) move else if (move != 0.0 && p.kind == PartKind.LEADING_EDGE_FLAP) -abs(move) else 0.0
            val turn = p.axis.normalized() * sin(angle / 2); val q = Quat(cos(angle / 2), turn.x, turn.y, turn.z)
            val out = FloatArray(p.mesh.size / 10 * 3)
            for (i in p.mesh.indices step 10) {
                var v = Vec3(p.mesh[i].toDouble(), p.mesh[i + 1].toDouble(), p.mesh[i + 2].toDouble())
                if (angle != 0.0) v = p.pivot + q.rotate(v - p.pivot)
                out[i / 10 * 3] = v.x.toFloat(); out[i / 10 * 3 + 1] = v.y.toFloat(); out[i / 10 * 3 + 2] = v.z.toFloat()
            }
            points += out; names += p.kind
        }
        var x0 = 1e9f; var x1 = -1e9f; var reach = 0f
        for (m in points) for (i in m.indices step 3) { x0 = minOf(x0, m[i]); x1 = maxOf(x1, m[i]); reach = maxOf(reach, abs(m[i + 1]), abs(m[i + 2])) }
        val mx = (x0 + x1) / 2; val r = sqrt((x1 - x0) * (x1 - x0) / 4 + reach * reach) + 0.1f
        val seen = java.util.concurrent.atomic.AtomicLong(); val wrong = java.util.concurrent.atomic.AtomicLong()
        val places = java.util.concurrent.ConcurrentHashMap<String, Int>()
        IntStream.range(0, views).parallel().forEach { k ->
            val z = 1 - (2 * k + 1) / views.toDouble(); val h = sqrt(1 - z * z); val a = k * 2.399963 + 0.1
            val d = Vec3(h * cos(a), h * sin(a), z)
            val u = (d cross (if (abs(d.z) < 0.9) Vec3.Z else Vec3.X)).normalized(); val w = d cross u
            val depth = FloatArray(SIZE * SIZE) { -1e9f }; val mark = IntArray(SIZE * SIZE)
            val scale = SIZE / (2 * r)
            val s = FloatArray(9)
            for ((n, m) in points.withIndex()) for (i in m.indices step 9) {
                for (c in 0..2) {
                    val px = m[i + c * 3] - mx; val py = m[i + c * 3 + 1]; val pz = m[i + c * 3 + 2]
                    s[c * 3] = ((px * u.x + py * u.y + pz * u.z).toFloat() + r) * scale
                    s[c * 3 + 1] = ((px * w.x + py * w.y + pz * w.z).toFloat() + r) * scale
                    s[c * 3 + 2] = (px * d.x + py * d.y + pz * d.z).toFloat()
                }
                val area = (s[3] - s[0]) * (s[7] - s[1]) - (s[6] - s[0]) * (s[4] - s[1])
                if (abs(area) < 1e-6f) continue
                val iy0 = maxOf(0, minOf(s[1], s[4], s[7]).toInt()); val iy1 = minOf(SIZE - 1, maxOf(s[1], s[4], s[7]).toInt())
                val ix0 = maxOf(0, minOf(s[0], s[3], s[6]).toInt()); val ix1 = minOf(SIZE - 1, maxOf(s[0], s[3], s[6]).toInt())
                for (y in iy0..iy1) for (x in ix0..ix1) {
                    val fx = x + 0.5f - s[0]; val fy = y + 0.5f - s[1]
                    val b = (fx * (s[7] - s[1]) - (s[6] - s[0]) * fy) / area; val c = ((s[3] - s[0]) * fy - fx * (s[4] - s[1])) / area
                    if (b < 0 || c < 0 || b + c > 1) continue
                    val at = s[2] + (s[5] - s[2]) * b + (s[8] - s[2]) * c
                    val p = y * SIZE + x
                    // The nearer wins; of two at the same depth, the one seen from its front.
                    if (at > depth[p] + 1e-4f || (at > depth[p] - 1e-4f && area > 0)) { depth[p] = at; mark[p] = if (area > 0) 1 else -1 - n }
                }
            }
            for (p in mark.indices) if (mark[p] != 0) {
                seen.incrementAndGet()
                if (mark[p] > 0) continue
                // One stray pixel is two triangles missing each other by a rounding error; a gap is wider.
                val x = p % SIZE; val y = p / SIZE
                if (x == 0 || y == 0 || x == SIZE - 1 || y == SIZE - 1) continue
                if (listOf(p - 1, p + 1, p - SIZE, p + SIZE).count { mark[it] < 0 } < 1) continue
                wrong.incrementAndGet()
                val a1 = (x + 0.5) / scale - r; val b1 = (y + 0.5) / scale - r
                val v = u * a1 + w * b1 + d * depth[p].toDouble()
                places.merge("%s x%.0f y%.0f z%.0f".format(names[-1 - mark[p]], v.x + mx, v.y, v.z), 1, Int::plus)
            }
        }
        return Spot(wrong.get().toDouble() / seen.get(), places.entries.sortedByDescending { it.value }.take(9).map { "${it.key}: ${it.value}" })
    }
}
