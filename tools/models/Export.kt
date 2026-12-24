package jetsim.render

// Writes every 3D model into Assets/FullEnvelope/Resources/Models, in the layout ModelFile.cs reads.
// The aircraft are built by the files beside this one; the airfield, villages and windsock still
// come from the original's own code. Run it with models.ps1.

import jetsim.physics.Aircraft
import jetsim.physics.Terrain
import jetsim.physics.Vec3
import java.io.ByteArrayOutputStream
import java.io.DataOutputStream
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.roundToInt

private class Out {
    private val bytes = ByteArrayOutputStream()
    private val data = DataOutputStream(bytes)
    private fun put(n: Int, fill: (ByteBuffer) -> Unit) = data.write(ByteBuffer.allocate(n).order(ByteOrder.LITTLE_ENDIAN).also(fill).array())
    fun int(v: Int) = put(4) { it.putInt(v) }
    fun float(v: Double) = put(4) { it.putFloat(v.toFloat()) }
    fun short(v: Int) = put(2) { it.putShort(v.toShort()) }
    fun byte(v: Int) = data.write(v)
    fun vec(v: Vec3) { float(v.x); float(v.y); float(v.z) }
    fun text(s: String) { val b = s.toByteArray(Charsets.UTF_8); int(b.size); data.write(b) }
    fun save(f: File) { f.parentFile.mkdirs(); f.writeBytes(bytes.toByteArray()) }
}

/** A mesh with equal vertices shared: position as floats, normal in 16 bits, colour in 8, gloss with 0 kept for lights. */
private fun Out.mesh(m: FloatArray): Pair<Int, Int> {
    val seen = LinkedHashMap<List<Int>, Int>()
    val index = IntArray(m.size / 10)
    for (v in index.indices) {
        val i = v * 10
        val key = ArrayList<Int>(10)
        for (k in 0..2) key += java.lang.Float.floatToIntBits(m[i + k] + 0f)
        for (k in 3..5) key += (m[i + k].coerceIn(-1f, 1f) * 32767).roundToInt()
        for (k in 6..8) key += (m[i + k].coerceIn(0f, 1f) * 255).roundToInt()
        key += if (m[i + 9] < 0) 0 else 1 + (m[i + 9].coerceIn(0f, 1f) * 254).roundToInt()
        index[v] = seen.getOrPut(key) { seen.size }
    }
    int(seen.size)
    int(index.size)
    for (k in seen.keys) {
        for (j in 0..2) int(k[j])
        for (j in 3..5) short(k[j])
        for (j in 6..9) byte(k[j])
    }
    for (i in index) int(i)
    return seen.size to index.size / 3
}

private fun Out.part(p: Part): Pair<Int, Int> {
    text(p.kind.name)
    vec(p.pivot); vec(p.axis.normalized()); float(p.side); int(p.leg); float(p.travel)
    val s = p.swingPivot
    int(if (s == null) 0 else 1)
    vec(s ?: Vec3.ZERO)
    return mesh(p.mesh)
}

private const val MAGIC = 0x31414546   // "FEA1"

/** Each aircraft twice: as it is seen close by, and with a fraction of the triangles, for far off and for slow phones. */
private fun aircraft(dir: File, far: Boolean) {
    Detail.level = if (far) 0.12 else 1.0
    // One after another they take half a minute; they don't depend on each other.
    Aircraft.all.parallelStream().forEach { spec ->
        val m = AircraftModels.build(spec)
        val o = Out()
        o.int(MAGIC)
        o.float(m.skin.panelM.toDouble()); o.float(m.skin.sweep.toDouble()); o.float(m.skin.gloss.toDouble()); o.float(m.skin.wear.toDouble())
        o.int(if (m.skin.twoGreys) 1 else 0)
        o.float(m.flameWidth); o.float(m.flameLength); o.float(m.radius)
        val (z, q) = AircraftModels.stance(spec)
        o.float(-z); o.float(q.pitch())
        val parts = m.parts.filter { it.mesh.isNotEmpty() }
        o.int(parts.size)
        var v = 0; var t = 0
        for (p in parts) { val (a, b) = o.part(p); v += a; t += b }
        o.save(File(dir, spec.id + (if (far) "-far" else "") + ".bytes"))
        println("${spec.id}${if (far) " far" else ""}: ${parts.size} parts, $v vertices, $t triangles: " + parts.groupBy { it.kind }.map { (k, l) -> k to l.sumOf { it.mesh.size / 30 } }.sortedByDescending { it.second }.take(5).joinToString { "${it.first} ${it.second}" })
    }
}

private fun others(dir: File) {
    fun single(name: String, mesh: FloatArray) {
        val o = Out()
        o.int(MAGIC)
        repeat(4) { o.float(0.0) }; o.int(0); o.float(1.0); o.float(1.0); o.float(0.0); o.float(0.0); o.float(0.0)
        o.int(1)
        val (v, t) = o.part(Part(PartKind.BODY, mesh))
        o.save(File(dir, "$name.bytes"))
        println("$name: $v vertices, $t triangles")
    }
    single("airfield", Meshes.buildings())
    single("windsock", Meshes.windsock())
    single("villages", MeshBuilder().also { Villages.build(it) { n, e -> -Terrain.height(e, n) } }.build())
}

/** How much of what is seen of an aircraft may be the back of something: rounding at grazing edges, no more. */
private const val OPEN = 0.0008

fun main(args: Array<String>) {
    others(File(args[0]))
    var bad = false
    for (far in listOf(true, false)) { aircraft(File(args[0]), far); for (spec in Aircraft.all) {
        val parts = AircraftModels.build(spec).parts
        for ((name, spot) in listOf("wheels up" to OpenEdges.look(parts, false), "wheels down" to OpenEdges.look(parts, true), "controls moved" to OpenEdges.look(parts, false, 0.35))) {
            println("%s%s, %s: %.4f%% open".format(spec.id, if (far) " far" else "", name, spot.share * 100))
            if (spot.share > OPEN) { bad = true; println("    " + spot.worst.joinToString("; ")) }
        }
    } }
    if (bad) error("the inside of the skin shows")
}
