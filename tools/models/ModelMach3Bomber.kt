package jetsim.render

import jetsim.physics.AircraftSpec
import jetsim.physics.Vec3
import jetsim.render.ModelKit.UP
import jetsim.render.ModelKit.blade
import jetsim.render.ModelKit.cap
import jetsim.render.ModelKit.duct
import jetsim.render.ModelKit.jetPipe
import jetsim.render.ModelKit.line
import jetsim.render.ModelKit.loft
import jetsim.render.ModelKit.mesh
import jetsim.render.ModelKit.mirrored
import jetsim.render.ModelKit.navLight
import jetsim.render.ModelKit.onWing
import jetsim.render.ModelKit.panelOf
import jetsim.render.ModelKit.patch
import jetsim.render.ModelKit.plate
import jetsim.render.ModelKit.stitch
import jetsim.render.ModelKit.surface
import jetsim.render.ModelKit.window
import kotlin.math.abs
import kotlin.math.sign

/**
 * The six-engine Mach 3 bomber. Its outline follows a dimensioned three-view drawing of the
 * XB-70 class, measured to about 0.1 m, and photographs. The drawing's origin here is 28 m
 * behind the nose, level with the wing.
 */
internal object ModelMach3Bomber {
    private fun station(side: Double, y: Double, le: Double, te: Double, z: Double, above: Double, below: Double = above, flap: Double = 0.2) =
        Planform.Station(Vec3(le, side * y, z), Vec3(te, side * y, z), above, below, flap)

    /** Where the wingtips fold, metres from the centre line. */
    private const val FOLD_Y = 9.8
    private const val HINGE_X = -25.0
    private const val TE_X = -28.04

    /** The wing's straight leading edge, swept 65.5 degrees. */
    private fun le(y: Double) = -5.45 - (y - 6.1) * 2.177

    fun build(spec: AircraftSpec): List<Part> {
        val skin = ModelKit.skin(0.80f, 0.80f, 0.78f)
        val wingPaint = skin.onWing()
        val moving = wingPaint.shade(0.95f)
        val seam = rgb(0.34f, 0.34f, 0.34f, 0.12f)
        val black = rgb(0.03f, 0.03f, 0.035f, 0.10f)
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()
        val glow = MeshBuilder()
        val eye = spec.cockpit

        // A long neck: round ahead of the wing, sinking into it behind.
        val fus = Body(listOf(
            doubleArrayOf(28.05, 0.05, 0.05, 0.05, -0.38), doubleArrayOf(27.4, 0.35, 0.18, 0.17, -0.38),
            doubleArrayOf(26.6, 0.62, 0.36, 0.28, -0.35), doubleArrayOf(25.0, 0.92, 0.68, 0.50, -0.35),
            doubleArrayOf(23.2, 1.10, 1.00, 0.60, -0.43), doubleArrayOf(22.0, 1.18, 1.21, 0.64, -0.52),
            doubleArrayOf(20.7, 1.22, 1.44, 0.68, -0.66), doubleArrayOf(19.8, 1.25, 1.51, 0.81, -0.82),
            doubleArrayOf(18.5, 1.27, 1.53, 0.92, -0.97), doubleArrayOf(17.5, 1.27, 1.55, 1.00, -1.05),
            doubleArrayOf(7.5, 1.27, 1.52, 1.03, -1.05), doubleArrayOf(5.0, 1.23, 1.45, 1.00, -1.01),
            doubleArrayOf(2.7, 1.16, 1.43, 0.90, -0.92), doubleArrayOf(0.5, 1.06, 1.42, 0.75, -0.72),
            doubleArrayOf(-5.0, 0.88, 1.41, 0.45, -0.40), doubleArrayOf(-11.3, 0.87, 1.14, 0.30, -0.25),
            doubleArrayOf(-17.0, 0.90, 0.72, 0.20, -0.23), doubleArrayOf(-21.0, 0.91, 0.43, 0.15, -0.21),
            doubleArrayOf(-26.4, 0.91, 0.10, 0.08, -0.12),
        ), power = 2.1)
        ModelKit.fuselage(parts, body, fus, eye.x - 1.2, skin) {
            cylinder(Vec3(28.0, 0.0, -0.38), Vec3(29.1, 0.0, -0.38), 0.035, ModelKit.metal, 8)
            // Matt black over the nose, so the crew aren't dazzled, running back round the windows.
            for (k in 0 until 7) {
                patch(fus, 27.6, 23.4, 34.0 + 16.0 * k, 50.0 + 16.0 * k, black)
                patch(fus, 23.4, 19.90, 34.0 + 16.0 * k, 50.0 + 16.0 * k, black)
            }
            for ((a, b) in listOf(56.0 to 72.0, 74.5 to 89.0, 91.0 to 105.5, 108.0 to 124.0)) window(fus, 22.15, 20.85, a, b, seal = 0.05)
            for ((x0, x1) in listOf(21.75 to 20.95, 20.80 to 20.05)) {
                window(fus, x0, x1, 37.0, 51.0, skew = 0.12, seal = 0.05)
                window(fus, x0, x1, 143.0, 129.0, skew = 0.12, seal = 0.05)
            }
        }
        // The crew door, and the escape capsules' hatches.
        for ((a, b) in listOf(8.0 to 40.0, 172.0 to 140.0)) body.patch(fus, 18.75, 18.71, a, b, seam)
        for ((a, b) in listOf(56.0 to 82.0, 98.0 to 124.0)) for (x in listOf(18.6, 17.0)) body.patch(fus, x, x - 0.04, a, b, seam)
        body.blade(Vec3(15.0, 0.0, -2.58), 0.6, 0.3, skin)

        for (side in listOf(-1.0, 1.0)) {
            // The canard, with flaps along its back edge.
            val cz = -1.85
            val can = Planform(listOf(
                station(side, 0.95, 19.39, 12.15, cz, 0.12, 0.10, 0.355),
                station(side, 4.25, 15.72, 13.03, cz, 0.05, 0.04, 0.36),
                station(side, 4.39, 15.50, 13.05, cz, 0.015, 0.015, 0.36),
            ), UP)
            body.panelOf(can, 0.0, 1.0, 0.0, 0.8, wingPaint, nu = 4, nv = 6)
            body.panelOf(can, 0.0, 0.10, 0.8, 1.0, wingPaint, nu = 1, nv = 1)
            parts += surface(PartKind.FLAP, can, 0.10, 0.985, 0.8, 1.0, moving, side)

            // The wing in to the fold: a thin pointed apex under the neck, then a clean delta.
            fun inner(y: Double, le: Double, te: Double, t: Double) = station(side, y, le, te, 0.0, t, t, (HINGE_X - te) / (le - te))
            val w = Planform(listOf(
                inner(0.0, 9.1, -26.7, 0.20), inner(1.27, 6.1, -26.7, 0.23), inner(2.5, le(2.5), -26.7, 0.25),
                inner(4.6, le(4.6), -26.7, 0.24), inner(5.45, le(5.45), TE_X, 0.23), inner(FOLD_Y, le(FOLD_Y), TE_X, 0.18),
            ), UP)
            fun u(y: Double) = w.uAt(y)
            body.panelOf(w, 0.0, 1.0, 0.0, 0.8, wingPaint, nu = 10, nv = 10)
            body.panelOf(w, 0.0, u(5.5), 0.8, 1.0, wingPaint, nu = 4, nv = 2)
            for ((a, b) in listOf(5.5 to 6.9, 6.9 to 8.3, 8.3 to 9.72)) parts += surface(PartKind.ELEVON, w, u(a), u(b), 0.8, 1.0, moving, side)

            // The folding tip: as big as a fighter's wing, hinged along the line of flight.
            fun tip(y: Double, le: Double, z: Double, t: Double) = station(side, y, le, TE_X, z, t, t, (HINGE_X - TE_X).coerceAtMost(0.6 * (le - TE_X)) / (le - TE_X))
            val outer = Planform(listOf(
                tip(FOLD_Y, le(FOLD_Y), 0.0, 0.18), tip(11.7, le(11.7), 0.05, 0.13), tip(14.5, le(14.5), 0.14, 0.07), tip(16.0, le(16.0) + 0.0, 0.20, 0.015),
            ), UP)
            fun uo(y: Double) = outer.uAt(y)
            val hinge = Vec3(0.0, side * FOLD_Y, 0.0)
            parts += Part(PartKind.WINGTIP, mesh {
                panelOf(outer, 0.0, 1.0, 0.0, 1.0, wingPaint, nu = 6, nv = 9)
                // Its own two elevons lock when it folds; the gaps still show.
                for (upper in listOf(true, false)) {
                    line(outer, 0.0, 0.8, uo(11.7), 0.8, 0.05, seam, upper)
                    for (y in listOf(10.75, 11.7)) line(outer, uo(y), 0.8, uo(y), 0.99, 0.05, seam, upper)
                }
                navLight(Vec3(-27.4, side * 16.0, 0.20), side)
            }, hinge, Vec3.X, side)
            // The hinge itself: a black-lined slot, covered by a slim fairing on top.
            for (upper in listOf(true, false)) body.line(w, u(9.72), 0.02, u(9.72), 0.98, 0.10, black, upper)

            // Fins on the edges of the engine box: only the foot is fixed.
            val y = side * 4.39
            fun f(le: Double, te: Double, h: Double, t: Double) = Planform.Station(Vec3(le, y, -h), Vec3(te, y, -h), t, t)
            val out = Vec3(0.0, side, 0.0)
            body.panelOf(Planform(listOf(f(-20.2, -27.6, 0.05, 0.16), f(-21.35, -27.85, 0.85, 0.15)), out), 0.0, 1.0, 0.0, 1.0, wingPaint, 1, 6)
            val fin = Planform(listOf(f(-21.4, -27.87, 0.88, 0.15), f(-26.1, -28.55, 4.55, 0.06), f(-26.5, -28.6, 4.83, 0.02)), out)
            parts += Part(PartKind.RUDDER, mesh { panelOf(fin, 0.0, 1.0, 0.0, 1.0, wingPaint, nu = 5, nv = 6) }, Vec3(-25.2, y, -0.9), UP, side)
        }

        // ---- The box under the wing: two intakes, six engines, the wheels and the bomb bay ----

        // x, half width, floor z. Its front edge is a V: the splitter leads, the outer lips follow.
        val box = Curve(listOf(
            doubleArrayOf(5.5, 2.20, 1.86), doubleArrayOf(0.8, 2.30, 1.95), doubleArrayOf(-2.0, 2.92, 2.07), doubleArrayOf(-7.5, 3.86, 2.10),
            doubleArrayOf(-13.0, 4.48, 2.08), doubleArrayOf(-18.0, 4.65, 1.95), doubleArrayOf(-25.2, 4.65, 1.67),
        ))
        val top = 0.10
        val round = 0.45
        fun half(w: Double, floor: Double): List<Pair<Double, Double>> = listOf(
            0.0 to top, 0.5 * w to top, w to top, w to (top + floor) / 2, w to floor - round,
            w - 0.29 * round to floor - 0.29 * round, w - round to floor, 0.5 * w to floor, 0.0 to floor,
        )
        val creases = setOf(2, 14)
        fun lipX(y: Double) = 5.5 - 4.7 * (abs(y) / 2.2).coerceAtMost(1.0)
        val front = mirrored(0.0, half(2.2, 1.86)).map { Vec3(lipX(it.y), it.y, it.z) }
        val shell = listOf(front) + box.rings(-1.2, -25.2, 3.0).map { x -> box.at(x).let { mirrored(x, half(it[1], it[2])) } }
        body.stitch(shell, creases) { _, _ -> skin }
        body.cap(shell.last(), rgb(0.07f, 0.07f, 0.075f, 0.10f), ModelKit.BACK)
        for (side in listOf(-1.0, 1.0)) {
            // Each mouth: a tall slot beside the splitter, slanting back to the outer lip.
            fun p(y: Double, z: Double) = Vec3(lipX(y) - 0.02, side * y, z)
            val lip = listOf(p(0.05, 0.16), p(1.1, 0.16), p(2.16, 0.16), p(2.16, 0.95), p(2.16, 1.80), p(1.1, 1.82), p(0.05, 1.82), p(0.05, 0.95))
            body.duct(if (side > 0) lip else lip.reversed(), 9.0, 0.06, skin, Vec3(0.0, side * 0.55, 0.05), narrow = 0.8, creases = lip.indices.toSet())
            // The movable ramps that slow the air down, on the splitter's sides.
            body.plate(listOf(Vec3(5.2, side * 0.09, 0.20), Vec3(-1.6, side * 0.62, 0.20), Vec3(-1.6, side * 0.62, 1.80), Vec3(5.2, side * 0.09, 1.80)), skin.shade(0.72f), Vec3(0.0, side, 0.0))
            for (n in spec.nozzles) if (n.y * side > 0) body.jetPipe(n, 0.56, 1.5, glow, base = 0.64)
        }
        // The keel fairing under the intakes, which holds the nose wheel; it stops at a step.
        body.loft(Body(listOf(
            doubleArrayOf(5.3, 0.10, 0.05, 0.06, 1.84), doubleArrayOf(4.2, 0.62, 0.06, 0.30, 1.86), doubleArrayOf(2.8, 0.98, 0.06, 0.44, 1.90),
            doubleArrayOf(1.0, 1.06, 0.06, 0.46, 1.93), doubleArrayOf(-2.4, 1.06, 0.06, 0.36, 2.02),
        ), power = 3.0), skin, around = 18, capBack = seam, step = 1.2)
        // Cooling louvres and the bomb bay's sliding doors along the floor.
        fun floor(x0: Double, x1: Double, y0: Double, y1: Double, color: FloatArray) = body.decal(
            listOf(x0 to y0, x0 to y1, x1 to y1, x1 to y0).map { (x, y) -> Vec3(x, y, box.at(x)[2]) }, Vec3(0.0, 0.0, 1.0), color)
        for (y in listOf(-0.98, 0.94)) floor(-3.0, -12.5, y, y + 0.04, seam)
        for (x in listOf(-3.0, -7.7, -12.5)) floor(x, x - 0.05, -0.98, 0.98, seam)
        for (y in listOf(-3.63, -2.18, -0.73, 0.73, 2.18, 3.63)) for (x in listOf(-19.2, -20.0, -20.8)) floor(x, x - 0.28, y - 0.42, y + 0.42, seam)

        parts += Part(PartKind.BODY, body.build())
        parts += Part(PartKind.NOZZLE_GLOW, glow.build())

        // The nose leg folds back into the keel, the main legs inwards between the ducts.
        val nose = spec.gear[0].position
        parts += ModelKit.gearLeg(spec, 0, 1.55, 0.53, ModelKit.pair(0.34), PartKind.NOSE_GEAR, Vec3.Y, Math.toRadians(-95.0), 0.15, brace = -1.3, light = true)
        for (i in 1..2) {
            val p = spec.gear[i].position
            val s = sign(p.y)
            parts += ModelKit.gearLeg(spec, i, 1.35, 0.53, ModelKit.bogie(1.0, 0.51), PartKind.MAIN_GEAR, Vec3.X, s * Math.toRadians(90.0), 0.20, brace = 1.4)
        }
        parts += Cockpits.build(spec, eye)
        parts += ModelKit.strobes(Vec3(-3.0, 0.0, 2.12), Vec3(0.0, 0.0, -2.18))
        val main = spec.gear[1].position.x
        val bays = listOf(Openings.pair(PartKind.NOSE_DOOR, nose.x + 0.7, nose.x - 3.3, 0.60, 1.90)) +
            listOf(-1.0, 1.0).map { s -> Openings.single(PartKind.MAIN_DOOR, main + 1.25, main - 1.25, s * 4.0, s * 2.45, 0.95) }
        return ModelKit.finish(spec, parts, Markings.mach3Bomber(), spec.nozzles.map { it to 0.6 }, bays)
    }
}
