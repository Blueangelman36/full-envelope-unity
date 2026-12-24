package jetsim.render

import jetsim.physics.Vec3
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin
import kotlin.math.sqrt

/**
 * Lettering and insignia on the aircraft's skin.
 *
 * They are shapes, not pictures: letters are strokes and the star is triangles, and the skin itself
 * is cut along them and given their colour. So they need no texture, stay sharp at any distance,
 * follow curves, never stand off the surface, and turn with whatever they are painted on (a
 * swinging wing, an all-moving fin). They keep the skin's gloss, so panel lines and wear run through them.
 */
internal object Markings {
    /** One mark: convex shapes, in metres right of and above [at], seen from the side [out] points to. */
    class Mark(val at: Vec3, val out: Vec3, val up: Vec3, val shapes: List<Shape>, val depth: Double = 0.9)

    /** A convex polygon and its colour. */
    class Shape(val points: List<DoubleArray>, val color: FloatArray)

    private val AHEAD = Vec3.X
    private val UP = Vec3(0.0, 0.0, -1.0)
    private val DOWN = Vec3.Z

    private val black = rgb(0.035f, 0.035f, 0.04f)
    private val white = rgb(0.76f, 0.76f, 0.74f)
    private val blue = rgb(0.035f, 0.065f, 0.17f)
    private val red = rgb(0.52f, 0.05f, 0.06f)
    private val yellow = rgb(0.80f, 0.58f, 0.08f)

    // ---- What each aircraft wears ------------------------------------------------------
    // Positions are in the drawing's coordinates, like the rest of each model.

    /** The rocket plane: white on black, and the space agency's yellow band across the fin. */
    fun rocket(): List<Mark> = bothSides { s ->
        side(s, 0.75, 0.05, text("U.S. AIR FORCE", 0.30, white)) +
            band(s, -6.0, -1.52, 4.0, 0.42, "NASA", 0.29, textX = -6.05) +
            side(s, -6.45, -0.86, text("66670", 0.25, white))
    } + wings(2.10, -2.40, star(0.30, blue, white, red), text("USAF", 0.46, white))

    /** The Mach 3 bomber as it flew for the space agency: black on white, full-colour stars. */
    fun mach3Bomber(): List<Mark> = bothSides { s ->
        side(s, 9.6, -1.15, text("U.S. AIR FORCE", 0.72, black)) +
            side(s, 4.9, -1.15, star(0.55, blue, white, red)) +
            fins(s, 4.39) { band(it, -26.2, -3.10, 9.0, 0.80, "NASA", 0.56, textX = -26.4) + side(it, -25.9, -2.25, text("20001", 0.48, black)) }
    } + wings(7.2, -17.0, star(0.95, blue, white, red), text("USAF", 1.5, black))

    /** The Mach 3 reconnaissance aircraft: white on black along the body, dull red numbers on the fins. */
    fun mach3(): List<Mark> = bothSides { s ->
        val out = Vec3(0.0, s * 0.80, -0.60); val up = Vec3(0.0, -s * 0.60, -0.80)
        listOf(
            Mark(Vec3(4.6, s * 0.72, -0.62), out, up, text("U.S. AIR FORCE", 0.44, white)),
            Mark(Vec3(1.2, s * 0.72, -0.62), out, up, star(0.34, blue, white, red)),
        ) + listOf(1.0, -1.0).map { face ->
            val finUp = Vec3(0.0, -s * 0.2588, -0.9659)
            Mark(Vec3(-11.9, s * 4.28, -1.08) + finUp * 1.35, Vec3(0.0, s * 0.9659, -0.2588) * face, finUp, text("17972", 0.42, rgb(0.62f, 0.09f, 0.07f)))
        }
    } + wings(6.7, -10.4, star(0.36, blue, white, red), text("USAF", 0.62, white))

    /** The stealth fighter: everything in one darker grey, so that it doesn't stand out. */
    fun fighter(): List<Mark> {
        val ink = rgb(0.24f, 0.25f, 0.265f)
        return bothSides { s ->
            val a = Math.toRadians(26.0)
            val up = Vec3(0.0, s * sin(a), -cos(a)); val out = Vec3(0.0, s * cos(a), sin(a))
            val root = Vec3(0.0, s * 1.58, -0.30)
            listOf(
                Mark(root + up * 1.95 + Vec3(-4.75, 0.0, 0.0), out, up, text("ED", 0.62, ink)),
                Mark(root + up * 1.38 + Vec3(-4.75, 0.0, 0.0), out, up, text("AF 91-4001", 0.17, ink)),
            )
        } + wings(4.9, -2.75, star(0.36, ink, null, ink), text("USAF", 0.60, ink))
    }

    /** The swing-wing bomber: near-black on dark grey. */
    fun swingWing(): List<Mark> {
        val ink = rgb(0.10f, 0.105f, 0.115f)
        return bothSides { s ->
            side(s, 11.2, -1.55, text("U.S. AIR FORCE", 0.50, ink)) +
                side(s, 7.6, -1.35, star(0.38, ink, null, ink)) +
                side(s, -17.2, -5.10, text("DY", 1.00, ink)) +
                side(s, -16.9, -4.28, text("AF 86-103", 0.28, ink))
        } + wings(12.5, -2.95, star(0.50, ink, null, ink), text("USAF", 1.00, ink))
    }

    /** The flying wing: small and pale, the only marks it has, and no fin to put more on. */
    fun flyingWing(): List<Mark> {
        val ink = rgb(0.44f, 0.455f, 0.48f)
        return wings(15.6, -2.9, star(0.46, ink, null, ink), text("USAF", 0.90, ink))
    }

    /** The heavy bomber: near-black on grey, the wing's letters lying along the swept wing. */
    fun heavy(): List<Mark> {
        val ink = rgb(0.09f, 0.095f, 0.105f)
        return bothSides { s ->
            side(s, 15.6, -0.75, text("U.S. AIR FORCE", 0.72, ink)) +
                side(s, -9.6, -0.45, star(0.55, ink, null, ink)) +
                side(s, -17.0, -5.30, text("MT", 1.15, ink)) +
                side(s, -16.6, -4.25, text("AF 60-034", 0.34, ink))
        } + wings(17.0, -1.0, star(0.62, ink, null, ink), text("USAF", 1.45, ink), z = -1.0, sweep = 35.0)
    }

    private fun bothSides(marks: (Double) -> List<Mark>) = marks(-1.0) + marks(1.0)

    /** On the aircraft's side (or a fin's face) that looks out to [s]. */
    private fun side(s: Double, x: Double, z: Double, shapes: List<Shape>, y: Double = 0.0, depth: Double = 3.0) =
        listOf(Mark(Vec3(x, y, z), Vec3(0.0, s, 0.0), UP, shapes, depth))

    /** Both faces of an upright fin [y] metres out on side [s]. */
    private fun fins(s: Double, y: Double, marks: (Double) -> List<Mark>) = listOf(-1.0, 1.0).flatMap(marks)
        .map { Mark(Vec3(it.at.x, s * y, it.at.z), it.out, it.up, it.shapes, 0.5) }

    /** The space agency's band: yellow with black letters, right across a fin. */
    private fun band(s: Double, x: Double, z: Double, length: Double, height: Double, words: String, letters: Double, textX: Double): List<Mark> =
        side(s, x, z, listOf(rectangle(-length / 2, -height / 2, length / 2, height / 2, yellow))) +
            side(s, textX, z, text(words, letters, black))

    /**
     * The usual four on the wings: the star on the left one's top and the right one's bottom,
     * the letters on the other two. All are upright seen from behind.
     */
    private fun wings(y: Double, x: Double, star: List<Shape>, letters: List<Shape>, z: Double = 0.0, sweep: Double = 0.0): List<Mark> {
        fun on(s: Double, out: Vec3, shapes: List<Shape>): Mark {
            // Up the page is towards the nose, or square to a swept wing's leading edge.
            val a = Math.toRadians(sweep) * s
            return Mark(Vec3(x, s * y, z), out, AHEAD * cos(a) + Vec3.Y * sin(a), shapes)
        }
        return listOf(on(-1.0, UP, star), on(1.0, UP, letters), on(1.0, DOWN, star), on(-1.0, DOWN, letters))
    }

    // ---- Shapes ------------------------------------------------------------------------

    private fun rectangle(x0: Double, y0: Double, x1: Double, y1: Double, color: FloatArray) =
        Shape(listOf(doubleArrayOf(x0, y0), doubleArrayOf(x1, y0), doubleArrayOf(x1, y1), doubleArrayOf(x0, y1)), color)

    /**
     * The national insignia, [r] the radius of its disc: a white star in a blue disc between
     * two white bars with a red stripe, all with a blue border. Without a [light] colour only
     * the dark parts are painted, as on aircraft that would rather not be seen. The shapes
     * meet but don't overlap, so none can flicker through another.
     */
    fun star(r: Double, dark: FloatArray, light: FloatArray?, stripe: FloatArray): List<Shape> {
        val shapes = mutableListOf<Shape>()
        fun add(color: FloatArray, vararg p: DoubleArray) { shapes += Shape(p.map { doubleArrayOf(it[0] * r, it[1] * r) }, color) }
        fun ray(deg: Double, d: Double) = Math.toRadians(deg).let { doubleArrayOf(d * cos(it), d * sin(it)) }
        val rim = 1.125
        for (k in 0 until 5) {
            val tip = 90.0 + 72 * k; val notch = tip + 36; val next = tip + 72
            if (light != null) add(light, ray(0.0, 0.0), ray(tip - 36, 0.382), ray(tip, 1.0), ray(notch, 0.382))
            add(dark, ray(notch, 0.382), ray(tip, 1.0), ray(tip, rim))
            for (j in 0 until 4) add(dark, ray(notch, 0.382), ray(tip + 18 * j, rim), ray(tip + 18 * (j + 1), rim))
            add(dark, ray(notch, 0.382), ray(next, rim), ray(next, 1.0))
        }
        // The bars, in level strips from the disc's rim outwards.
        val top = 0.309; val foot = top - 0.5; val third = 0.5 / 3
        fun strip(s: Double, y0: Double, y1: Double, end: Double, color: FloatArray) = add(color,
            doubleArrayOf(s * sqrt(rim * rim - y0 * y0), y0), doubleArrayOf(s * end, y0), doubleArrayOf(s * end, y1), doubleArrayOf(s * sqrt(rim * rim - y1 * y1), y1))
        for (s in listOf(-1.0, 1.0)) {
            strip(s, top, top + 0.125, 2.125, dark)
            strip(s, foot - 0.125, foot, 2.125, dark)
            add(dark, doubleArrayOf(s * 2.0, foot), doubleArrayOf(s * 2.125, foot), doubleArrayOf(s * 2.125, top), doubleArrayOf(s * 2.0, top))
            strip(s, foot + third, top - third, 2.0, stripe)
            if (light != null) { strip(s, foot, foot + third, 2.0, light); strip(s, top - third, top, 2.0, light) }
        }
        return shapes
    }

    /** A line of capitals and figures, [height] metres tall, centred. */
    fun text(words: String, height: Double, color: FloatArray): List<Shape> {
        val gap = 0.17
        val width = words.sumOf { widthOf(it) + gap } - gap
        var x = -width / 2
        return words.flatMap { c ->
            val x0 = x
            x += widthOf(c) + gap
            glyph(c).map { p -> Shape(p.map { doubleArrayOf((x0 + it[0]) * height, (it[1] - 0.5) * height) }, color) }
        }
    }

    private const val W = 0.62
    private const val STROKE = 0.155

    private fun widthOf(c: Char) = when (c) { '.' -> STROKE; 'I' -> STROKE; ' ' -> 0.28; 'M' -> 0.80; '-' -> 0.36; '1' -> 0.36; else -> W }

    /**
     * A letter of the block alphabet painted on aircraft, one unit tall: straight strokes with
     * the corners cut off. Each is given by the middle lines of its strokes.
     */
    private fun glyph(c: Char): List<List<DoubleArray>> {
        val h = STROKE / 2
        val l = h; val r = W - h; val b = h; val t = 1 - h; val m = 0.5; val k = 0.13
        val out = mutableListOf<List<DoubleArray>>()
        fun line(vararg p: Double, closed: Boolean = false) { out += strokes(p.toList().chunked(2).map { doubleArrayOf(it[0], it[1]) }, closed) }
        fun slab(vararg p: Double) { out += p.toList().chunked(2).map { doubleArrayOf(it[0], it[1]) } }
        when (c) {
            'A' -> { line(l, 0.0, l, t - k, l + k, t, r - k, t, r, t - k, r, 0.0); line(l + h, 0.40, r - h, 0.40) }
            'C' -> line(r, 0.67, r, t - k, r - k, t, l + k, t, l, t - k, l, b + k, l + k, b, r - k, b, r, b + k, r, 0.33)
            'D' -> line(l, b, l, t, r - k, t, r, t - k, r, b + k, r - k, b, closed = true)
            'E' -> { line(W, t, l, t, l, b, W, b); line(l + h, m, W - 0.09, m) }
            'F' -> { line(W, t, l, t, l, 0.0); line(l + h, m, W - 0.09, m) }
            'I' -> line(h, 0.0, h, 1.0)
            'M' -> { line(l, 0.0, l, 1.0); line(0.80 - h, 0.0, 0.80 - h, 1.0); slab(2 * h, 1.0, 2 * h, 0.72, 0.40, 0.28, 0.40, 0.56); slab(0.40, 0.56, 0.40, 0.28, 0.80 - 2 * h, 0.72, 0.80 - 2 * h, 1.0) }
            'N' -> { line(l, 0.0, l, 1.0); line(r, 0.0, r, 1.0); slab(2 * h, 1.0, 2 * h, 0.68, W - 2 * h, 0.0, W - 2 * h, 0.32) }
            'O', '0' -> line(l, b + k, l, t - k, l + k, t, r - k, t, r, t - k, r, b + k, r - k, b, l + k, b, closed = true)
            'R' -> { line(l, 0.0, l, t, r - k, t, r, t - k, r, m + k - 0.03, r - k, m - 0.03, l + h, m - 0.03); line(r - k, m - 0.03, r, m - k - 0.03, r, 0.0) }
            'S' -> line(r, 0.70, r, t - k, r - k, t, l + k, t, l, t - k, l, m + k, l + k, m, r - k, m, r, m - k, r, b + k, r - k, b, l + k, b, l, b + k, l, 0.30)
            'T' -> { line(0.0, t, W, t); line(W / 2, t - h, W / 2, 0.0) }
            'U' -> line(l, 1.0, l, b + k, l + k, b, r - k, b, r, b + k, r, 1.0)
            'Y' -> { line(l, 1.0, l, 0.60, W / 2, 0.42, r, 0.60, r, 1.0); line(W / 2, 0.42, W / 2, 0.0) }
            '1' -> { line(0.22, 0.0, 0.22, 1.0); slab(0.22 - h, 1.0, 0.0, 0.84, 0.0, 0.70, 0.22 - h, 0.82) }
            '2' -> line(l, 0.70, l, t - k, l + k, t, r - k, t, r, t - k, r, 0.60, l, 0.27, l, b, W, b)
            '3' -> { line(l, 0.72, l, t - k, l + k, t, r - k, t, r, t - k, r, m + k, r - k, m, r, m - k, r, b + k, r - k, b, l + k, b, l, b + k, l, 0.28); line(l + k, m, r - k, m) }
            '4' -> { line(W - 0.19, 0.0, W - 0.19, 1.0); line(0.0, 0.28, W, 0.28); slab(0.0, 0.28, 0.16, 0.28, W - 0.19 - h, 0.78, W - 0.19 - h, 1.0) }
            '6' -> { line(l, b + k, l, 0.58 - k, l + k, 0.58, r - k, 0.58, r, 0.58 - k, r, b + k, r - k, b, l + k, b, closed = true); line(l, 0.58 - k, l, t - k, l + k, t, r - k, t, r, t - k, r, 0.73) }
            '7' -> { line(0.0, t, W, t); slab(W - 0.17, 1 - 2 * h, W, 1 - 2 * h, 0.34, 0.0, 0.17, 0.0) }
            '8' -> { line(l, b + k, l, t - k, l + k, t, r - k, t, r, t - k, r, b + k, r - k, b, l + k, b, closed = true); line(l + h, m, r - h, m) }
            '9' -> { line(l, 0.42 + k, l, t - k, l + k, t, r - k, t, r, t - k, r, 0.42 + k, r - k, 0.42, l + k, 0.42, closed = true); line(r, 0.42 + k, r, b + k, r - k, b, l + k, b, l, b + k, l, 0.27) }
            '.' -> line(h, 0.0, h, STROKE)
            '-' -> line(0.0, 0.46, 0.36, 0.46)
            ' ' -> {}
            else -> error("no shape for the letter '$c'")
        }
        return out
    }

    /** One four-cornered piece for each stretch of a line, [STROKE] wide, their ends cut to meet at the corners. */
    private fun strokes(p: List<DoubleArray>, closed: Boolean): List<List<DoubleArray>> {
        val n = p.size
        fun direction(i: Int): DoubleArray {
            val a = p[i % n]; val b = p[(i + 1) % n]
            val d = sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]))
            return doubleArrayOf((b[0] - a[0]) / d, (b[1] - a[1]) / d)
        }
        // From each corner to the left edge of the stroke; the right edge is the opposite way.
        val offsets = (0 until n).map { i ->
            val before = if (i > 0 || closed) direction((i + n - 1) % n) else null
            val after = if (i < n - 1 || closed) direction(i) else null
            val a = before ?: after!!; val b = after ?: before!!
            val s = STROKE / 2 / (1 + a[0] * b[0] + a[1] * b[1])
            doubleArrayOf(-(a[1] + b[1]) * s, (a[0] + b[0]) * s)
        }
        return (0 until if (closed) n else n - 1).map { i ->
            val j = (i + 1) % n
            listOf(
                doubleArrayOf(p[i][0] + offsets[i][0], p[i][1] + offsets[i][1]), doubleArrayOf(p[j][0] + offsets[j][0], p[j][1] + offsets[j][1]),
                doubleArrayOf(p[j][0] - offsets[j][0], p[j][1] - offsets[j][1]), doubleArrayOf(p[i][0] - offsets[i][0], p[i][1] - offsets[i][1]),
            )
        }
    }

    // ---- Laying them on the skin -------------------------------------------------------

    /** Paints [marks] into every part they fall on, in order. Call before [ModelKit.shaded], so that the shade in wing roots falls on the paint too. */
    fun paint(parts: List<Part>, marks: List<Mark>): List<Part> = parts.map { part ->
        if (part.kind !in PAINTED) return@map part
        val m = MeshBuilder().apply { add(part.mesh) }
        for (mark in marks) {
            val right = mark.up cross mark.out
            for (shape in mark.shapes) {
                val points = shape.points.map { mark.at + right * it[0] + mark.up * it[1] }
                m.within(Fence.round(points, mark.out, mark.depth), facing = 0.3, takes = { it > 0.25f && it < 0.35f }) { piece ->
                    listOf(piece.map { it.painted(shape.color, it[9]) })
                }
            }
        }
        Part(part.kind, m.build(), part.pivot, part.axis, part.side, part.leg, part.travel, part.swingPivot)
    }

    /** The parts that take paint. */
    val PAINTED = setOf(
        PartKind.BODY, PartKind.NOSE, PartKind.RUDDER, PartKind.WINGTIP, PartKind.FLAP, PartKind.FLAP_PLUG, PartKind.FLAPERON, PartKind.ELEVON, PartKind.AILERON,
        PartKind.SPEED_BRAKE, PartKind.SPOILER,
    )
}
