package jetsim.render

import jetsim.physics.AircraftSpec
import jetsim.physics.Vec3
import jetsim.render.ModelKit.UP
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
import jetsim.render.ModelKit.ringOf
import jetsim.render.ModelKit.stitch
import jetsim.render.ModelKit.surface
import jetsim.render.ModelKit.window
import kotlin.math.sign

/**
 * The Mach 3 jet and the rocket plane. Outlines follow public three-view drawings of the
 * SR-71 and X-15 classes, measured to about 0.1 m.
 */
internal object ModelHighSpeed {
    private fun station(side: Double, y: Double, le: Double, te: Double, z: Double, above: Double, below: Double = above, flap: Double = 0.2) =
        Planform.Station(Vec3(le, side * y, z), Vec3(te, side * y, z), above, below, flap)

    // ---- Mach 3 reconnaissance jet -----------------------------------------------------

    fun mach3(spec: AircraftSpec): List<Part> {
        val skin = ModelKit.skin(0.115f, 0.118f, 0.13f)
        val wingPaint = skin.onWing()
        val moving = wingPaint.shade(0.88f)
        val redLine = rgb(0.62f, 0.17f, 0.12f, 0.10f)
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()
        val glow = MeshBuilder()
        val eye = spec.cockpit

        // x, half width at the chine, half width of the round body, spine z, chine z, belly z.
        val hull = Curve(listOf(
            doubleArrayOf(15.50, 0.03, 0.02, 0.17, 0.20, 0.23), doubleArrayOf(15.0, 0.50, 0.24, 0.02, 0.20, 0.34),
            doubleArrayOf(14.3, 0.82, 0.44, -0.20, 0.18, 0.46), doubleArrayOf(13.4, 1.10, 0.60, -0.38, 0.15, 0.54),
            doubleArrayOf(12.46, 1.31, 0.70, -0.54, 0.12, 0.58), doubleArrayOf(11.3, 1.50, 0.77, -0.72, 0.10, 0.60),
            doubleArrayOf(10.0, 1.68, 0.81, -0.90, 0.08, 0.61), doubleArrayOf(8.4, 1.81, 0.83, -1.01, 0.06, 0.61),
            doubleArrayOf(6.5, 1.86, 0.83, -1.04, 0.05, 0.61), doubleArrayOf(0.5, 1.86, 0.83, -1.04, 0.05, 0.61),
            doubleArrayOf(-3.5, 1.62, 0.83, -1.04, 0.04, 0.60), doubleArrayOf(-9.0, 1.30, 0.80, -1.02, 0.00, 0.54),
            doubleArrayOf(-12.2, 0.95, 0.62, -0.94, -0.12, 0.34), doubleArrayOf(-14.2, 0.55, 0.38, -0.82, -0.35, -0.02),
            doubleArrayOf(-15.74, 0.05, 0.04, -0.60, -0.56, -0.52),
        ))
        // A bell: round on top, sweeping out to the sharp chine, shallow and flat underneath.
        fun half(x: Double): List<Pair<Double, Double>> = hull.at(x).let { (_, w, r, top, chine, belly) ->
            val h = chine - top; val b = belly - chine
            listOf(
                0.0 to top, 0.40 * r to top + 0.05 * h, 0.72 * r to top + 0.21 * h, 0.95 * r to top + 0.47 * h,
                r + 0.17 * (w - r) to top + 0.71 * h, r + 0.45 * (w - r) to top + 0.88 * h, r + 0.75 * (w - r) to top + 0.965 * h,
                w to chine, 0.68 * w to chine + 0.62 * b, 0.36 * w to chine + 0.92 * b, 0.0 to belly,
            )
        }
        val chines = setOf(7, 13)
        fun MeshBuilder.hull(x0: Double, x1: Double, step: Double) =
            stitch(hull.rings(x0, x1, step).map { mirrored(it, half(it)) }, chines) { _, _ -> skin }
        val split = eye.x - 1.2
        body.hull(split, -15.74, 1.4)

        // The crew's two humps in the spine, each with a pair of raked triangular panes in
        // front and a bigger pane each side.
        val cab = Body(listOf(
            doubleArrayOf(12.30, 0.02, 0.03, 0.3, -0.54), doubleArrayOf(11.95, 0.22, 0.20, 0.3, -0.55),
            doubleArrayOf(11.4, 0.42, 0.47, 0.3, -0.56), doubleArrayOf(10.7, 0.50, 0.58, 0.3, -0.56),
            doubleArrayOf(9.8, 0.52, 0.59, 0.3, -0.57), doubleArrayOf(9.1, 0.52, 0.62, 0.3, -0.57),
            doubleArrayOf(8.2, 0.48, 0.58, 0.3, -0.57), doubleArrayOf(7.0, 0.32, 0.49, 0.3, -0.57), doubleArrayOf(5.6, 0.05, 0.45, 0.3, -0.57),
        ))
        parts += Part(PartKind.NOSE, mesh {
            hull(15.50, split, 0.7)
            cylinder(Vec3(15.4, 0.0, 0.20), Vec3(17.0, 0.0, 0.24), 0.035, ModelKit.metal, 8)
            loft(cab, skin, cab.front, split, 20, step = 0.35)
            for ((a, b) in listOf(40.0 to 84.0, 140.0 to 96.0)) {
                val s = if (a < 90) 1.0 else -1.0
                window(cab, 12.05, 11.50, a, b, skew = 0.0, seal = 0.035)
                window(cab, 11.35, 10.65, 90 - s * 74.0, 90 - s * 34.0, skew = 0.18, seal = 0.035)
            }
        })
        body.loft(cab, skin, split, cab.back, 20, step = 0.4)
        for (s in listOf(-1.0, 1.0)) {
            body.window(cab, 9.42, 8.98, 90 - s * 78.0, 90 - s * 40.0, skew = 0.12, seal = 0.035)
            body.window(cab, 9.44, 9.20, 90 - s * 34.0, 90 - s * 8.0, skew = -0.10, seal = 0.03)
        }
        // The star tracker's window and the refuelling door on the spine.
        fun spine(x0: Double, x1: Double, y: Double, color: FloatArray, seal: Double, border: FloatArray) = body.decal(
            listOf(x0 to -y, x0 to y, x1 to y, x1 to -y).map { (x, yy) -> Vec3(x, yy, hull.at(x)[3]) }, UP, color, seal, border)
        spine(6.3, 5.6, 0.16, ModelKit.pane, 0.05, redLine)
        spine(5.2, 4.5, 0.15, skin.shade(1.25f), 0.02, ModelKit.gasket)

        for (side in listOf(-1.0, 1.0)) {
            // Between the body and the engine.
            val inner = Planform(listOf(
                station(side, 0.50, 1.6, -14.45, 0.02, 0.36, 0.34, 0.075),
                station(side, 1.80, 0.5, -14.15, 0.03, 0.27, 0.26, 0.078),
                station(side, 2.72, -1.15, -13.90, 0.04, 0.22, 0.21, 0.085),
                station(side, 3.30, -2.25, -12.60, 0.04, 0.20, 0.19, 0.09),
                station(side, 4.30, -4.0, -12.40, 0.04, 0.18, 0.17, 0.10),
            ), UP)
            fun ui(y: Double) = inner.uAt(y)
            body.panelOf(inner, 0.0, 1.0, 0.0, 0.8, wingPaint, nu = 6, nv = 8)
            body.panelOf(inner, 0.0, ui(0.85), 0.8, 1.0, wingPaint, nu = 1, nv = 1)
            body.panelOf(inner, ui(2.72), 1.0, 0.8, 1.0, wingPaint, nu = 2, nv = 1)
            parts += surface(PartKind.ELEVON, inner, ui(0.85), ui(2.72), 0.8, 1.0, moving, side)
            // Outboard: a fairing that wraps the engine, then the swept outer wing.
            val outer = Planform(listOf(
                station(side, 4.70, -1.9, -13.2, 0.02, 0.62, 0.62, 0.09),
                station(side, 5.10, -2.2, -13.2, 0.03, 0.42, 0.44, 0.09),
                station(side, 5.55, -3.2, -13.25, 0.04, 0.26, 0.28, 0.095),
                station(side, 5.95, -5.0, -13.2, 0.05, 0.19, 0.18, 0.11),
                station(side, 6.10, -7.3, -13.1, 0.05, 0.16, 0.14, 0.15),
                station(side, 7.90, -10.5, -12.65, 0.07, 0.08, 0.08, 0.36),
                station(side, 8.30, -11.35, -12.45, 0.08, 0.05, 0.05, 0.4),
                station(side, 8.45, -11.8, -12.15, 0.08, 0.01, 0.01, 0.4),
            ), UP)
            fun uo(y: Double) = outer.uAt(y)
            body.panelOf(outer, 0.0, 1.0, 0.0, 0.8, wingPaint, nu = 9, nv = 7)
            body.panelOf(outer, 0.0, uo(5.55), 0.8, 1.0, wingPaint, nu = 1, nv = 1)
            body.panelOf(outer, uo(7.9), 1.0, 0.8, 1.0, wingPaint, nu = 1, nv = 1)
            parts += surface(PartKind.ELEVON, outer, uo(5.55), uo(7.9), 0.8, 1.0, moving, side)
            body.navLight(outer.at(0.99, 0.5), side)
            // The red "no step" boundary round each inner wing.
            fun v(x: Double, y: Double): Double { val u = ui(y); val a = inner.at(u, 0.0).x; return 0.8 * (a - x) / (a - inner.at(u, 0.8).x) }
            val path = listOf(1.05 to -1.6, 1.05 to -11.9, 3.20 to -11.3, 3.20 to -4.0, 2.55 to -2.4, 1.05 to -1.6)
            for (k in 0 until path.size - 1) body.line(inner, ui(path[k].first), v(path[k].second, path[k].first), ui(path[k + 1].first), v(path[k + 1].second, path[k + 1].first), 0.07, redLine)

            // The engine: a sharp-lipped mouth round a cone, a long barrel, petals and doors behind.
            val y = side * 4.24
            val nac = Body(listOf(
                doubleArrayOf(-1.55, 0.68, 0.68, 0.68, -0.10, y), doubleArrayOf(-2.6, 0.78, 0.82, 0.76, -0.13, y),
                doubleArrayOf(-4.5, 0.86, 0.94, 0.82, -0.18, y), doubleArrayOf(-8.5, 0.89, 1.00, 0.86, -0.22, y),
                doubleArrayOf(-11.0, 0.86, 0.94, 0.82, -0.23, y), doubleArrayOf(-12.35, 0.79, 0.80, 0.76, -0.24, y),
            ))
            body.loft(nac, skin, around = 24, step = 1.2)
            body.duct(ringOf(nac, -1.55, 24), 3.0, 0.025, skin.shade(0.8f), narrow = 0.9)
            body.loft(Body(listOf(
                doubleArrayOf(0.10, 0.01, 0.01, 0.01, -0.06, y), doubleArrayOf(-1.55, 0.43, 0.43, 0.43, -0.09, y),
                doubleArrayOf(-2.3, 0.53, 0.53, 0.53, -0.10, y), doubleArrayOf(-3.6, 0.30, 0.30, 0.30, -0.12, y),
            )), skin.shade(1.25f), around = 18, step = 0.6)
            for (k in 0 until 8) {
                // Suck-in doors just ahead of the nozzle, and bypass louvres behind the mouth.
                val a = 22.5 + 45.0 * k
                body.patch(nac, -11.25, -11.85, a - 13, a + 13, ModelKit.gasket)
                if (k < 4) body.patch(nac, -3.55, -3.95, a - 10, a + 10, ModelKit.gasket)
            }
            val n = spec.nozzles.first { it.y * side > 0 }
            body.jetPipe(n, 0.60, 1.25, glow, base = 0.79, petals = rgb(0.25f, 0.24f, 0.24f, 0.50f))

            // All-moving fins on the nacelles, canted 15 degrees inwards.
            val up = Vec3(0.0, -side * 0.2588, -0.9659)
            val root = Vec3(0.0, y + side * 0.04, -1.08)
            fun f(le: Double, te: Double, h: Double, t: Double) = Planform.Station(root + Vec3(le, 0.0, 0.0) + up * h, root + Vec3(te, 0.0, 0.0) + up * h, t, t)
            val out = Vec3(0.0, side * 0.9659, -0.2588)
            // Its foot sinks towards the back as the nozzle narrows, or it would hang over it.
            val foot = Planform.Station(root + Vec3(-8.6, 0.0, 0.0) + up * -0.1, root + Vec3(-13.45, 0.0, 0.0) + up * -0.25, 0.15, 0.15)
            val stub = Planform(listOf(foot, f(-8.95, -13.75, 0.35, 0.13)), out)
            body.panelOf(stub, 0.0, 1.0, 0.0, 1.0, wingPaint, 1, 6)
            val fin = Planform(listOf(f(-8.95, -13.85, 0.353, 0.13), f(-10.85, -13.40, 2.60, 0.05), f(-11.05, -13.36, 2.72, 0.01)), out)
            parts += Part(PartKind.RUDDER, mesh { panelOf(fin, 0.0, 1.0, 0.0, 1.0, wingPaint, nu = 5, nv = 6) }, root + Vec3(-11.9, 0.0, 0.0), up, side)
        }
        parts += Part(PartKind.BODY, body.build())
        parts += Part(PartKind.NOZZLE_GLOW, glow.build())

        parts += ModelKit.gearLeg(spec, 0, 0.45, 0.32, ModelKit.pair(0.19), PartKind.NOSE_GEAR, Vec3.Y, Math.toRadians(95.0), 0.09, brace = 0.8, light = true)
        for (i in 1..2) {
            val side = sign(spec.gear[i].position.y)
            parts += ModelKit.gearLeg(spec, i, 0.15, 0.35, listOf(0.0 to -0.33, 0.0 to 0.0, 0.0 to 0.33), PartKind.MAIN_GEAR, Vec3.X, side * Math.toRadians(90.0), 0.11, brace = 0.8)
        }
        val noseX = spec.gear[0].position.x; val mainX = spec.gear[1].position.x
        // Each main bay has two doors: one hinged by the body, one outboard of the wheels.
        val bays = listOf(Openings.pair(PartKind.NOSE_DOOR, noseX + 2.2, noseX - 0.25, 0.32, -0.20)) + listOf(-1.0, 1.0).map { s ->
            Opening(box(mainX + 1.0, mainX - 1.0, s * 0.95, s * 2.92), -0.10, listOf(
                Leaf(PartKind.MAIN_DOOR, box(mainX + 1.0, mainX - 1.0, s * 0.95, s * 1.90), Plan(mainX + 1.0, s * 0.95), Plan(mainX - 1.0, s * 0.95), 88.0, s),
                Leaf(PartKind.MAIN_DOOR, box(mainX + 1.0, mainX - 1.0, s * 1.90, s * 2.92), Plan(mainX + 1.0, s * 2.92), Plan(mainX - 1.0, s * 2.92), 88.0, s),
            ))
        }
        parts += Cockpits.build(spec, eye)
        parts += ModelKit.strobes(Vec3(-2.0, 0.0, 0.63), Vec3(-2.0, 0.0, -1.07))
        return ModelKit.finish(spec, parts, Markings.mach3(), spec.nozzles.map { it to 0.8 }, bays)
    }

    private operator fun DoubleArray.component6() = this[5]

    // ---- Rocket plane ------------------------------------------------------------------

    fun rocket(spec: AircraftSpec): List<Part> {
        val skin = ModelKit.skin(0.125f, 0.125f, 0.135f)
        val wingPaint = skin.onWing()
        val moving = wingPaint.shade(0.88f)
        val yellow = rgb(0.80f, 0.60f, 0.10f, 0.20f)
        val whitePaint = rgb(0.78f, 0.78f, 0.76f, 0.15f)
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()
        val glow = MeshBuilder()
        val eye = spec.cockpit
        val split = eye.x - 1.2

        val fus = Body(listOf(
            doubleArrayOf(6.62, 0.05, 0.05, 0.05, -0.04), doubleArrayOf(6.17, 0.18, 0.16, 0.16, -0.04),
            doubleArrayOf(5.64, 0.31, 0.27, 0.27, -0.01), doubleArrayOf(5.10, 0.43, 0.39, 0.38, 0.0),
            doubleArrayOf(4.58, 0.51, 0.47, 0.46, 0.0), doubleArrayOf(4.05, 0.58, 0.53, 0.54, 0.0),
            doubleArrayOf(3.50, 0.63, 0.58, 0.61, 0.0), doubleArrayOf(2.90, 0.66, 0.62, 0.65, 0.0),
            doubleArrayOf(2.00, 0.67, 0.65, 0.67, 0.0), doubleArrayOf(0.50, 0.67, 0.68, 0.69, 0.0),
            doubleArrayOf(-5.0, 0.67, 0.66, 0.71, 0.0), doubleArrayOf(-6.4, 0.64, 0.62, 0.69, 0.0),
            doubleArrayOf(-7.1, 0.59, 0.56, 0.62, 0.0), doubleArrayOf(-7.6, 0.50, 0.48, 0.52, 0.01),
        ))
        // A metal canopy with two small windows, faired into the spine.
        val cab = Body(listOf(
            doubleArrayOf(4.85, 0.02, 0.08, 0.1, -0.32), doubleArrayOf(4.45, 0.22, 0.24, 0.1, -0.31),
            doubleArrayOf(4.05, 0.33, 0.40, 0.1, -0.30), doubleArrayOf(3.55, 0.38, 0.51, 0.1, -0.30),
            doubleArrayOf(2.95, 0.38, 0.51, 0.1, -0.30), doubleArrayOf(2.40, 0.35, 0.48, 0.1, -0.30),
            doubleArrayOf(1.60, 0.26, 0.42, 0.1, -0.30), doubleArrayOf(0.70, 0.08, 0.38, 0.1, -0.30),
        ), power = 2.2)
        ModelKit.fuselage(parts, body, fus, split, skin) {
            cylinder(Vec3(6.6, 0.0, -0.04), Vec3(7.85, 0.0, -0.03), 0.025, ModelKit.metal, 8)
            loft(cab, skin, cab.front, split, 18, step = 0.3)
            window(cab, 4.38, 3.35, 32.0, 78.0, skew = 0.10, seal = 0.035)
            window(cab, 4.38, 3.35, 148.0, 102.0, skew = 0.10, seal = 0.035)
            // White nozzle ring of the nose thrusters, and two rescue flashes.
            patch(fus, 5.78, 5.64, 20.0, 160.0, whitePaint)
            for (s in listOf(-1.0, 1.0)) patch(fus, 4.35, 3.75, 90 - s * 78.0, 90 - s * 92.0, yellow, skew = 0.25)
        }
        body.loft(cab, skin, split, cab.back, 18, step = 0.5)
        for (side in listOf(-1.0, 1.0)) {
            // Side fairings carrying the propellant lines, nearly the whole length.
            val ty = side * 0.68
            body.loft(Body(listOf(
                doubleArrayOf(2.75, 0.02, 0.04, 0.04, 0.07, side * 0.60), doubleArrayOf(2.4, 0.15, 0.17, 0.17, 0.07, ty),
                doubleArrayOf(1.9, 0.24, 0.25, 0.25, 0.07, ty), doubleArrayOf(1.2, 0.33, 0.30, 0.30, 0.07, ty),
                doubleArrayOf(0.2, 0.45, 0.33, 0.33, 0.07, ty), doubleArrayOf(-6.6, 0.45, 0.33, 0.33, 0.07, ty),
            ), power = 2.5), skin, around = 16, capBack = ModelKit.gasket)

            val w = Planform(listOf(
                station(side, 0.95, -0.80, -3.82, -0.04, 0.11, 0.10), station(side, 3.30, -2.33, -3.32, -0.04, 0.045, 0.045), station(side, 3.40, -2.40, -3.30, -0.04, 0.03, 0.03),
            ), UP)
            body.panelOf(w, 0.0, 1.0, 0.0, 0.78, wingPaint, nu = 4, nv = 6)
            body.panelOf(w, 0.0, 0.03, 0.78, 1.0, wingPaint, nu = 1, nv = 1)
            body.panelOf(w, 0.68, 1.0, 0.78, 1.0, wingPaint, nu = 2, nv = 1)
            parts += surface(PartKind.FLAP, w, 0.03, 0.68, 0.78, 1.0, moving, side)
            body.navLight(w.at(1.0, 0.5), side)

            // All-moving tailplanes with anhedral: together for pitch, apart for roll.
            val droop = Vec3(0.0, side * 0.23, -0.97)
            val st = Planform(listOf(
                station(side, 0.95, -4.60, -6.42, 0.10, 0.07), station(side, 2.55, -6.15, -6.92, 0.48, 0.03), station(side, 2.64, -6.26, -6.94, 0.50, 0.015),
            ), droop)
            parts += Part(PartKind.STAB, mesh { panelOf(st, 0.0, 1.0, 0.0, 1.0, wingPaint, nu = 4, nv = 6) }, Vec3(-5.9, side * 0.95, 0.10), Vec3.Y, side)

            // Speed brakes: the back of the upper fin's foot, opening outwards.
            // They lie along the wedge, not along the fuselage, or their front edges stand off it.
            parts += Part(PartKind.SPEED_BRAKE, mesh {
                fun half(x: Double) = 0.16 * (-4.20 - x) / 2.85
                val flank = listOf(-5.90 to -1.05, -7.00 to -1.05, -7.00 to -0.67, -5.90 to -0.67)
                val outer = flank.map { (x, z) -> Vec3(x, side * (half(x) + 0.022), z) }
                plate(outer, moving, Vec3(0.0, side, 0.0))
                plate(flank.map { (x, z) -> Vec3(x, side * (half(x) - 0.010), z) }, moving, Vec3(0.0, -side, 0.0))
                val inner = flank.map { (x, z) -> Vec3(x, side * (half(x) - 0.010), z) }
                for ((i, out) in listOf(Vec3(0.0, 0.0, -1.0), ModelKit.BACK, Vec3(0.0, 0.0, 1.0), ModelKit.BACK * -1.0).withIndex()) {
                    val j = (i + 1) % 4
                    plate(listOf(outer[i], outer[j], inner[j], inner[i]), moving, out)
                }
            }, Vec3(-5.90, side * 0.10, -0.86), Vec3(0.0, 0.0, side), side)
        }

        // Fins are plain wedges, thick and square at the back; the upper one's outer part turns.
        // The two halves meet with nothing between them (until 2026-12-23 sky showed through a 2 cm
        // slit), and both roots start inside the fuselage, which tapers away at the back.
        body.wedge(-0.48, -1.119, -3.98, -4.35, -7.05, 0.16, wingPaint)
        parts += Part(PartKind.RUDDER, mesh { wedge(-1.12, -1.92, -4.35, -4.82, -7.05, 0.16, wingPaint) }, Vec3(-6.0, 0.0, -1.12), UP)
        body.wedge(0.50, 1.12, -3.99, -4.36, -7.03, 0.16, wingPaint)
        body.jetPipe(spec.nozzles[0], 0.37, 0.55, glow, base = 0.47)
        parts += Part(PartKind.BODY, body.build())
        parts += Part(PartKind.NOZZLE_GLOW, glow.build())

        parts += ModelKit.gearLeg(spec, 0, 0.15, 0.22, ModelKit.pair(0.14), PartKind.NOSE_GEAR, Vec3.Y, Math.toRadians(95.0), 0.05)
        for (i in 1..2) parts += ModelKit.gearLeg(spec, i, 0.45, 0.0, emptyList(), PartKind.MAIN_GEAR, Vec3.Y, Math.toRadians(-50.0), 0.05)
        parts += Cockpits.build(spec, eye)
        parts += ModelKit.strobes(Vec3(-6.9, 0.0, -2.07))
        return ModelKit.finish(spec, parts, Markings.rocket(), listOf(spec.nozzles[0] to 0.6), listOf(Openings.pair(PartKind.NOSE_DOOR, 5.75, 4.72, 0.19, 0.0)))
    }

    /** A wedge-section fin from [z0] to [z1]: sharp at the front, 2 x [half] thick at the back. */
    private fun MeshBuilder.wedge(z0: Double, z1: Double, le0: Double, le1: Double, te: Double, half: Double, color: FloatArray) {
        val out = Vec3(0.0, 0.0, sign(z1 - z0))
        for (s in listOf(-1.0, 1.0)) plate(listOf(Vec3(le0, 0.0, z0), Vec3(te, s * half, z0), Vec3(te, s * half, z1), Vec3(le1, 0.0, z1)), color, Vec3(0.0, s, 0.0))
        plate(listOf(Vec3(te, -half, z0), Vec3(te, half, z0), Vec3(te, half, z1), Vec3(te, -half, z1)), color.shade(0.7f), ModelKit.BACK)
        plate(listOf(Vec3(le1, 0.0, z1), Vec3(te, half, z1), Vec3(te, -half, z1)), color, out)
        plate(listOf(Vec3(le0, 0.0, z0), Vec3(te, half, z0), Vec3(te, -half, z0)), color, out * -1.0)
    }
}
