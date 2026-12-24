package jetsim.render

import jetsim.physics.AirLaunch
import jetsim.physics.AircraftSpec
import jetsim.physics.Vec3
import jetsim.render.ModelKit.UP
import jetsim.render.ModelKit.blade
import jetsim.render.ModelKit.cap
import jetsim.render.ModelKit.duct
import jetsim.render.ModelKit.halfPanel
import jetsim.render.ModelKit.jetPipe
import jetsim.render.ModelKit.line
import jetsim.render.ModelKit.loft
import jetsim.render.ModelKit.mark
import jetsim.render.ModelKit.mesh
import jetsim.render.ModelKit.navLight
import jetsim.render.ModelKit.onWing
import jetsim.render.ModelKit.panelOf
import jetsim.render.ModelKit.patch
import jetsim.render.ModelKit.ringOf
import jetsim.render.ModelKit.surface
import jetsim.render.ModelKit.window
import kotlin.math.sign

/**
 * The three bombers. Outlines follow public three-view drawings of the B-1B, B-2 and B-52H
 * classes, measured to about 0.2 m.
 */
internal object ModelBombers {
    private val whitePaint = rgb(0.72f, 0.72f, 0.70f, 0.15f)
    private val hatch = rgb(0.24f, 0.25f, 0.27f, 0.12f)

    private fun station(side: Double, y: Double, le: Double, te: Double, z: Double, above: Double, below: Double = 0.75 * above, flap: Double = 0.2) =
        Planform.Station(Vec3(le, side * y, z), Vec3(te, side * y, z), above, below, flap)

    // ---- Swing-wing bomber -------------------------------------------------------------

    fun swingWing(spec: AircraftSpec): List<Part> {
        val skin = ModelKit.skin(0.40f, 0.42f, 0.44f)
        val wingPaint = skin.onWing()
        val dark = skin.shade(0.86f)
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()
        val glow = MeshBuilder()
        val eye = spec.cockpit

        val fus = Body(listOf(
            doubleArrayOf(22.0, 0.03, 0.03, 0.03, -0.09),
            doubleArrayOf(21.4, 0.28, 0.24, 0.24, -0.09),
            doubleArrayOf(20.6, 0.50, 0.43, 0.45, -0.10),
            doubleArrayOf(19.15, 0.78, 0.72, 0.75, -0.20),
            doubleArrayOf(17.7, 0.98, 1.02, 1.00, -0.30),
            doubleArrayOf(16.4, 1.14, 1.34, 1.08, -0.38),
            doubleArrayOf(14.7, 1.30, 1.88, 1.12, -0.42),
            doubleArrayOf(13.2, 1.44, 2.27, 1.17, -0.43),
            doubleArrayOf(11.8, 1.54, 2.31, 1.16, -0.44),
            doubleArrayOf(10.3, 1.62, 2.12, 1.15, -0.45),
            doubleArrayOf(8.8, 1.67, 1.88, 1.15, -0.45),
            doubleArrayOf(7.3, 1.70, 1.76, 1.15, -0.45),
            doubleArrayOf(3.0, 1.72, 1.57, 1.15, -0.45),
            doubleArrayOf(-3.0, 1.72, 1.60, 1.15, -0.45),
            doubleArrayOf(-8.0, 1.66, 1.62, 1.08, -0.48),
            doubleArrayOf(-11.7, 1.52, 1.46, 1.02, -0.54),
            doubleArrayOf(-14.7, 1.26, 1.32, 1.06, -0.62),
            doubleArrayOf(-17.7, 0.92, 1.13, 1.04, -0.70),
            doubleArrayOf(-20.0, 0.55, 0.80, 0.80, -0.75),
            doubleArrayOf(-21.6, 0.08, 0.12, 0.12, -0.75),
        ), power = 2.35)
        ModelKit.fuselage(parts, body, fus, eye.x - 1.2, skin) {
            // Two panes in front, two down each side.
            for ((a, b) in listOf(53.0 to 86.5, 93.5 to 127.0)) window(fus, 16.35, 14.95, a, b, seal = 0.06)
            window(fus, 15.95, 15.05, 33.0, 49.0, skew = 0.25, seal = 0.06)
            window(fus, 15.95, 15.05, 147.0, 131.0, skew = 0.25, seal = 0.06)
            window(fus, 14.90, 14.10, 33.0, 49.0, skew = 0.25, seal = 0.06)
            window(fus, 14.90, 14.10, 147.0, 131.0, skew = 0.25, seal = 0.06)
            // Escape hatches, the refuelling receptacle's guide marks, and the small nose vanes.
            for ((a, b) in listOf(66.0 to 84.0, 96.0 to 114.0)) patch(fus, 13.75, 13.74, a, b, hatch)
            patch(fus, 18.9, 18.8, 70.0, 110.0, whitePaint)
            patch(fus, 18.4, 18.3, 64.0, 116.0, whitePaint)
            patch(fus, 18.9, 17.4, 88.6, 91.4, whitePaint)
            patch(fus, 17.9, 17.45, 84.0, 96.0, hatch)
            for (s in listOf(-1.0, 1.0)) {
                val vane = Planform(listOf(
                    Planform.Station(Vec3(17.35, s * 0.90, 0.10), Vec3(16.20, s * 0.98, 0.10), 0.06),
                    Planform.Station(Vec3(16.55, s * 1.80, 0.52), Vec3(16.10, s * 1.80, 0.52), 0.02),
                ), Vec3(0.0, s * 0.42, -0.90).normalized())
                panelOf(vane, 0.0, 1.0, 0.0, 1.0, skin.shade(0.65f), 2, 4)
            }
        }
        // Raised avionics hatches behind the crew, and the spine running into the fin.
        for (a in listOf(74.0 to 86.0, 94.0 to 106.0)) body.patch(fus, 11.9, 10.7, a.first, a.second, dark)
        body.blade(Vec3(9.0, 0.0, fus.at(9.0).let { it[4] - it[2] } + 0.02), 0.7, 0.35, dark)

        for (side in listOf(-1.0, 1.0)) {
            // Fixed glove: the forward fuselage flares into it with no corner anywhere.
            val glove = Planform(listOf(
                station(side, 1.10, 13.0, -8.6, -0.30, 0.95, 0.55),
                station(side, 1.70, 10.4, -8.2, -0.28, 0.84, 0.52),
                station(side, 2.15, 7.6, -7.8, -0.27, 0.72, 0.50),
                station(side, 2.90, 4.6, -7.3, -0.25, 0.60, 0.48),
                station(side, 3.45, 3.2, -7.0, -0.24, 0.52, 0.46),
                station(side, 4.00, 1.8, -6.7, -0.23, 0.46, 0.42),
                station(side, 4.90, 0.5, -6.3, -0.22, 0.38, 0.36),
                station(side, 5.35, -0.2, -5.9, -0.21, 0.30, 0.28),
            ), UP, smooth = true)
            body.panelOf(glove, 0.0, 1.0, 0.0, 1.0, skin, nu = 14, nv = 9)

            val pivot = Vec3(-0.9, side * 3.3, -0.2)
            fun le(y: Double) = 0.40 - (y - 5.7) * 0.2715
            fun te(y: Double) = -4.90 - (y - 7.5) * 0.0973
            val w = Planform(listOf(
                station(side, 3.6, le(3.6) - 0.3, te(3.6), -0.20, 0.26, 0.20),
                station(side, 12.0, le(12.0), te(12.0), 0.16, 0.18, 0.14),
                station(side, 20.2, le(20.2), te(20.2), 0.66, 0.10, 0.08),
                station(side, 20.85, le(20.85) - 0.45, te(20.2) + 0.1, 0.69, 0.02, 0.02),
            ), UP)
            val f0 = w.uAt(6.6); val f1 = w.uAt(17.6); val tip = w.us[2]
            val fixed = mesh2 {
                panelOf(w, 0.0, 1.0, 0.0, 0.74, wingPaint, nu = 9, nv = 6)
                panelOf(w, 0.0, f0, 0.74, 1.0, wingPaint, nu = 1, nv = 2)
                panelOf(w, f1, 1.0, 0.74, 1.0, wingPaint, nu = 2, nv = 2)
                // The slat's back edge and the joints between its sections.
                line(w, f0, 0.15, tip, 0.17, 0.03, hatch)
                for (k in 1..5) line(w, f0 + (tip - f0) * k / 6, 0.01, f0 + (tip - f0) * k / 6, 0.16, 0.02, hatch)
                navLight(w.at(1.0, 0.4), side)
            }
            for (k in 0 until 3) parts += surface(PartKind.FLAP, w, f0 + (f1 - f0) * k / 3, f0 + (f1 - f0) * (k + 1) / 3, 0.74, 1.0, wingPaint.shade(0.94f), side, pivot)
            for (k in 0 until 2) parts += ModelKit.spoiler(fixed, w, w.uAt(8.0 + 4.2 * k), w.uAt(11.9 + 4.2 * k), 0.58, 0.72, wingPaint.shade(0.94f), side, pivot)
            parts += Part(PartKind.BODY, fixed.build(), side = side, swingPivot = pivot)

            // Two engines a side in a boxy nacelle under the glove, each with its own mouth.
            val yn = side * 3.68
            val nac = Body(listOf(
                doubleArrayOf(-0.9, 1.42, 0.92, 1.00, 0.82, yn),
                doubleArrayOf(-2.5, 1.50, 1.00, 1.16, 0.84, yn),
                doubleArrayOf(-6.0, 1.50, 1.05, 1.18, 0.88, yn),
                doubleArrayOf(-9.0, 1.48, 0.98, 1.12, 0.92, yn),
                doubleArrayOf(-10.9, 1.38, 0.78, 0.84, 0.96, yn),
            ), power = 3.4)
            body.loft(nac, skin, around = 24, capBack = dark)
            body.duct(ringOf(nac, -0.9, 24), 3.2, 0.07, dark, Vec3(0.0, 0.0, 0.1))
            body.box(Vec3(-2.2, yn, 0.82), Vec3(1.25, 0.05, 0.86), dark)
            for (n in spec.nozzles) if (n.y * side > 0) body.jetPipe(n, 0.52, 1.5, glow, base = 0.66)

            // Tailplanes level with the bullet on the fin.
            val st = Planform(listOf(
                station(side, 0.25, -13.6, -20.3, -3.15, 0.20, 0.18),
                station(side, 6.50, -20.65, -22.10, -3.15, 0.06, 0.05),
                station(side, 6.85, -21.15, -22.10, -3.15, 0.01, 0.01),
            ), UP)
            parts += Part(PartKind.STAB, mesh { panelOf(st, 0.0, 1.0, 0.0, 1.0, wingPaint, nu = 6, nv = 6) }, Vec3(-18.6, side * 0.4, -3.15), Vec3.Y, side)
        }

        val fin = Planform(listOf(
            Planform.Station(Vec3(-11.8, 0.0, -1.80), Vec3(-18.6, 0.0, -1.80), 0.26, 0.26),
            Planform.Station(Vec3(-17.9, 0.0, -6.70), Vec3(-20.65, 0.0, -6.90), 0.09, 0.09),
            Planform.Station(Vec3(-18.6, 0.0, -7.10), Vec3(-20.80, 0.0, -7.15), 0.02, 0.02),
        ), Vec3.Y)
        body.panelOf(fin, 0.0, 1.0, 0.0, 0.72, wingPaint, nu = 6, nv = 6)
        body.panelOf(fin, 0.0, 0.34, 0.72, 1.0, wingPaint, nu = 2, nv = 2)
        body.panelOf(fin, 0.95, 1.0, 0.72, 1.0, wingPaint, nu = 1, nv = 2)
        parts += surface(PartKind.RUDDER, fin, 0.34, 0.95, 0.72, 1.0, wingPaint.shade(0.94f), 0.0, upward = true)
        // The long dorsal fillet, and the bullet where fin and tailplane cross.
        val fillet = Planform(listOf(
            Planform.Station(Vec3(-3.0, 0.0, -1.95), Vec3(-16.0, 0.0, -1.80), 0.30, 0.30),
            Planform.Station(Vec3(-12.2, 0.0, -2.55), Vec3(-16.0, 0.0, -2.55), 0.18, 0.18),
        ), Vec3.Y)
        body.panelOf(fillet, 0.0, 1.0, 0.0, 1.0, skin, nu = 3, nv = 6)
        body.loft(Body(listOf(
            doubleArrayOf(-13.9, 0.03, 0.03, 0.03, -3.12), doubleArrayOf(-15.2, 0.24, 0.26, 0.26, -3.13),
            doubleArrayOf(-18.5, 0.32, 0.34, 0.34, -3.15), doubleArrayOf(-21.2, 0.22, 0.24, 0.24, -3.18), doubleArrayOf(-22.2, 0.03, 0.03, 0.03, -3.18),
        )), skin, around = 12)
        // Weapon bay doors and the nose gear's bay, ahead of the leg: it folds forwards.
        val noseX = spec.gear[0].position.x
        for (x in listOf(8.6, 4.0, -3.6)) patchBelow(body, fus, x, x - 0.05, 60.0)
        patchBelow(body, fus, 8.6, -3.6, 1.0)
        parts += Part(PartKind.BODY, body.build())
        parts += Part(PartKind.NOZZLE_GLOW, glow.build())

        parts += ModelKit.gearLeg(spec, 0, 0.55, 0.45, ModelKit.pair(0.32), PartKind.NOSE_GEAR, Vec3.Y, Math.toRadians(95.0), 0.12, brace = 1.1, light = true)
        for (i in 1..2) parts += ModelKit.gearLeg(spec, i, 0.6, 0.56, ModelKit.bogie(0.68, 0.36), PartKind.MAIN_GEAR, Vec3.Y, Math.toRadians(-95.0), 0.16, brace = 1.3)
        val bays = listOf(Openings.pair(PartKind.NOSE_DOOR, noseX + 3.2, noseX - 0.4, 0.48, -0.10)) +
            listOf(-1.0, 1.0).map { s -> Openings.single(PartKind.MAIN_DOOR, spec.gear[1].position.x + 1.5, spec.gear[1].position.x - 1.5, s * 0.75, s * 2.24, -0.10) }
        parts += Cockpits.build(spec, eye)
        parts += ModelKit.strobes(fin.at(1.0, 0.6), Vec3(2.0, 0.0, 0.72))
        return ModelKit.finish(spec, parts, Markings.swingWing(), spec.nozzles.map { it to 0.75 }, bays)
    }

    private fun mesh2(build: MeshBuilder.() -> Unit) = MeshBuilder().apply(build)

    /** A strip on [b]'s belly, [half] degrees either side of the bottom. */
    private fun patchBelow(m: MeshBuilder, b: Body, x0: Double, x1: Double, half: Double, color: FloatArray = hatch) = m.patch(b, x0, x1, 270.0 - half, 270.0 + half, color)

    // ---- Flying-wing bomber ------------------------------------------------------------

    fun flyingWing(spec: AircraftSpec): List<Part> {
        val skin = ModelKit.skin(0.27f, 0.285f, 0.31f)
        val wingPaint = skin.onWing()
        val border = rgb(0.315f, 0.32f, 0.33f, 0.18f)
        val moving = wingPaint.shade(0.92f)
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()
        val eye = spec.cockpit

        // Every edge runs parallel to one of the two leading edges, so the trailing edge is a
        // sawtooth: y, trailing edge, thickness above and below.
        fun le(y: Double) = 10.6 - 0.689 * y
        val mainX = spec.gear[1].position.x
        fun plan(side: Double) = Planform(listOf(
            listOf(0.0, -9.70, 0.50, 1.50), listOf(4.05, -6.90, 0.40, 1.34), listOf(7.10, -8.95, 0.32, 0.95),
            listOf(10.6, -6.30, 0.27, 0.50), listOf(13.4, -4.20, 0.24, 0.28), listOf(22.1, -10.10, 0.13, 0.13), listOf(26.1, -7.45, 0.01, 0.01),
        ).map { (y, te, above, below) ->
            val chord = le(y) - te
            station(side, y, le(y), te, 0.10 * y / 26.1, above, below, (1.35 / chord).coerceAtMost(0.25))
        }, UP)

        for (side in listOf(-1.0, 1.0)) {
            val w = plan(side)
            fun u(y: Double) = w.uAt(y)
            body.panelOf(w, 0.0, 1.0, 0.0, 0.8, wingPaint, nu = 14, nv = 9)
            // The strip behind the hinge line: fixed bits between the moving surfaces.
            val cuts = listOf(0.0 to PartKind.ELEVATOR, 1.7 to null, 7.35 to PartKind.ELEVON, 10.2 to PartKind.ELEVON, 13.0 to null, 13.85 to PartKind.ELEVON, 17.7 to PartKind.DRAG_RUDDER_UPPER, 21.8 to null, 26.1 to null)
            for (k in 0 until cuts.size - 1) {
                val a = u(cuts[k].first); val b = if (k == cuts.size - 2) 1.0 else u(cuts[k + 1].first)
                when (val kind = cuts[k].second) {
                    null -> body.panelOf(w, a, b, 0.8, 1.0, wingPaint, nu = 3, nv = 2)
                    PartKind.DRAG_RUDDER_UPPER -> {
                        // Split at the tip: they open like a beak to yaw, or both sides as a brake.
                        val (hp, ha) = w.hinge(a, b, 0.8)
                        parts += Part(PartKind.DRAG_RUDDER_UPPER, mesh { halfPanel(w, a + 0.002, b - 0.002, 0.804, 1.0, true, moving) }, hp, ha, side)
                        parts += Part(PartKind.DRAG_RUDDER_LOWER, mesh { halfPanel(w, a + 0.002, b - 0.002, 0.804, 1.0, false, moving) }, hp, ha, side)
                    }
                    else -> parts += surface(kind, w, a, b, 0.8, 1.0, moving, side)
                }
            }
            for (s in listOf(true, false)) for ((a, b) in listOf(0.004 to 0.10, 0.10 to 0.30, 0.30 to 0.51, 0.51 to 0.98)) {
                // The leading edge's own paint: a band the same width all the way out.
                fun v(uu: Double) = 0.75 / (w.at(uu, 0.0).x - w.at(uu, 1.0).x).coerceAtLeast(1.5)
                body.mark(w, a to 0.002, b to 0.002, b to v(b), a to v(a), border, s)
            }

            // Engines buried in the wing: humps with sawtooth mouths, and exhaust troughs behind.
            val hump = Body(listOf(
                doubleArrayOf(5.35, 1.32, 0.50, 0.25, -0.42, side * 4.05),
                doubleArrayOf(4.3, 1.42, 0.62, 0.30, -0.43, side * 4.05),
                doubleArrayOf(2.4, 1.46, 0.67, 0.30, -0.42, side * 4.05),
                doubleArrayOf(-0.5, 1.40, 0.60, 0.30, -0.38, side * 4.05),
                doubleArrayOf(-2.8, 1.25, 0.42, 0.30, -0.33, side * 4.05),
            ), power = 2.7)
            // It ends in the flat slot that the exhaust leaves by, over the trough.
            body.loft(hump, skin, around = 24, step = 0.8, capBack = ModelKit.intakeDark)
            body.duct(ringOf(hump, 5.35, 24), 2.2, 0.05, border, Vec3(0.0, 0.0, 0.2))
            for (k in 0 until 3) {
                // Teeth along the upper lip.
                val y0 = side * 4.05 - 1.05 + 0.70 * k; val z = -0.915
                body.tri(Vec3(5.33, y0, z + 0.03), Vec3(5.33, y0 + 0.70, z + 0.03), Vec3(5.80, y0 + 0.35, z + 0.10), skin)
                body.tri(Vec3(5.33, y0, z + 0.05), Vec3(5.80, y0 + 0.35, z + 0.12), Vec3(5.33, y0 + 0.70, z + 0.05), ModelKit.intakeDark)
            }
            val trough = rgb(0.13f, 0.12f, 0.12f, 0.35f)
            val back = rgb(0.24f, 0.22f, 0.21f, 0.30f)
            fun v(uu: Double, x: Double): Double { val a = w.at(uu, 0.0).x; val h = w.at(uu, 0.8).x; return 0.8 * (a - x) / (a - h) }
            body.mark(w, u(3.05) to v(u(3.05), -2.7), u(5.05) to v(u(5.05), -2.7), u(5.05) to v(u(5.05), -5.1), u(3.05) to v(u(3.05), -5.1), trough)
            body.mark(w, u(3.05) to v(u(3.05), -5.1), u(5.05) to v(u(5.05), -5.1), u(4.55) to 0.985, u(3.55) to 0.985, back)
            body.navLight(w.at(0.995, 0.3), side)
        }

        // The crew's hump on the centre of the wing.
        val cab = Body(listOf(
            doubleArrayOf(9.75, 0.10, 0.04, 0.2, -0.10), doubleArrayOf(8.95, 0.92, 0.40, 0.2, -0.10),
            doubleArrayOf(8.00, 1.28, 0.80, 0.2, -0.10), doubleArrayOf(7.05, 1.52, 1.14, 0.2, -0.10),
            doubleArrayOf(6.10, 1.70, 1.42, 0.2, -0.10), doubleArrayOf(4.90, 1.82, 1.54, 0.2, -0.10),
            doubleArrayOf(2.00, 1.86, 1.55, 0.2, -0.10), doubleArrayOf(-0.8, 1.76, 1.45, 0.2, -0.10),
            doubleArrayOf(-3.5, 1.45, 1.08, 0.2, -0.10), doubleArrayOf(-6.5, 0.90, 0.55, 0.2, -0.08), doubleArrayOf(-9.0, 0.15, 0.12, 0.1, -0.05),
        ), power = 2.3)
        ModelKit.fuselage(parts, body, cab, eye.x - 1.2, skin) {
            // Four big panes wrapping round the front, right down to the skin.
            for ((a, b) in listOf(54.0 to 87.5, 92.5 to 126.0)) window(cab, 8.55, 7.10, a, b, seal = 0.07)
            window(cab, 8.25, 6.85, 25.0, 50.5, skew = 0.10, seal = 0.07)
            window(cab, 8.25, 6.85, 155.0, 129.5, skew = 0.10, seal = 0.07)
        }
        for ((a, b) in listOf(70.0 to 84.0, 96.0 to 110.0)) body.patch(cab, 5.4, 4.4, a, b, border)
        body.patch(cab, 2.6, 1.5, 84.0, 96.0, hatch)
        parts += Part(PartKind.BODY, body.build())

        parts += ModelKit.gearLeg(spec, 0, 0.9, 0.48, ModelKit.pair(0.28), PartKind.NOSE_GEAR, Vec3.Y, Math.toRadians(-95.0), 0.14, brace = -1.0, light = true)
        for (i in 1..2) {
            val side = sign(spec.gear[i].position.y)
            parts += ModelKit.gearLeg(spec, i, 0.6, 0.55, ModelKit.bogie(0.70, 0.38), PartKind.MAIN_GEAR, Vec3.X, side * Math.toRadians(90.0), 0.17, brace = 1.1)
        }
        parts += Cockpits.build(spec, eye)
        parts += ModelKit.strobes(Vec3(1.0, 0.0, -1.68), Vec3(1.0, 0.0, 1.52))
        // The nose leg folds back (there is no room ahead of it), the main legs inwards.
        val bays = listOf(Openings.pair(PartKind.NOSE_DOOR, spec.gear[0].position.x + 0.35, spec.gear[0].position.x - 2.7, 0.52, 0.10)) +
            listOf(-1.0, 1.0).map { s -> Openings.single(PartKind.MAIN_DOOR, mainX + 1.9, mainX - 1.9, s * 7.0, s * 5.2, 0.0, 78.0) }
        return ModelKit.finish(spec, parts, Markings.flyingWing(), spec.nozzles.map { Vec3(-5.6, it.y, -0.3) to 0.8 }, bays)
    }

    // ---- Heavy bomber ------------------------------------------------------------------

    /** Half the width of the slot for the rocket plane's fin, whose own half is 0.16 m, metres. */
    private const val NOTCH_HALF = 0.32

    fun heavy(spec: AircraftSpec): List<Part> {
        val skin = ModelKit.skin(0.39f, 0.41f, 0.425f)
        val wingPaint = skin.onWing()
        val dark = skin.shade(0.84f)
        val moving = wingPaint.shade(0.94f)
        val parts = mutableListOf<Part>()
        val body = MeshBuilder()
        val eye = spec.cockpit

        val fus = Body(listOf(
            doubleArrayOf(24.3, 0.05, 0.05, 0.05, 0.05), doubleArrayOf(23.95, 0.42, 0.40, 0.40, 0.03),
            doubleArrayOf(23.4, 0.76, 0.72, 0.74, 0.00), doubleArrayOf(22.7, 1.10, 1.10, 1.12, -0.03),
            doubleArrayOf(22.2, 1.28, 1.32, 1.35, -0.06), doubleArrayOf(21.5, 1.44, 1.54, 1.60, -0.08),
            doubleArrayOf(20.8, 1.53, 1.78, 1.82, -0.09), doubleArrayOf(20.0, 1.58, 1.87, 2.02, -0.10),
            doubleArrayOf(18.0, 1.60, 1.90, 2.05, -0.10), doubleArrayOf(8.0, 1.60, 1.90, 2.02, -0.10),
            doubleArrayOf(0.0, 1.56, 1.86, 2.06, -0.10), doubleArrayOf(-4.5, 1.47, 1.76, 2.06, -0.10),
            doubleArrayOf(-10.7, 1.22, 1.66, 1.74, -0.14), doubleArrayOf(-14.5, 1.02, 1.50, 1.42, -0.30),
            doubleArrayOf(-18.3, 0.80, 1.28, 1.15, -0.50), doubleArrayOf(-22.1, 0.50, 1.02, 0.98, -0.68),
            doubleArrayOf(-23.5, 0.34, 0.60, 0.72, -0.62), doubleArrayOf(-24.2, 0.20, 0.34, 0.40, -0.56),
        ), power = 2.9)
        ModelKit.fuselage(parts, body, fus, eye.x - 1.2, skin) {
            // A shallow windscreen of four panes, small quarter lights, and two overhead windows a side.
            val rows = listOf(47.0 to 66.0, 68.5 to 88.5, 91.5 to 111.5, 114.0 to 133.0)
            for ((a, b) in rows) window(fus, 22.05, 21.10, a, b, seal = 0.06)
            for ((x0, x1) in listOf(21.75 to 21.05, 20.90 to 20.25)) {
                window(fus, x0, x1, 28.0, 43.5, seal = 0.06)
                window(fus, x0, x1, 136.5, 152.0, seal = 0.06)
            }
            for ((a, b) in listOf(66.0 to 84.0, 96.0 to 114.0)) window(fus, 20.75, 20.25, a, b, seal = 0.05)
            // Camera turrets under the chin, a black radome, side blisters.
            for (s in listOf(-1.0, 1.0)) {
                loft(Body(listOf(doubleArrayOf(22.95, 0.05, 0.05, 0.05, 1.05, s * 0.62), doubleArrayOf(22.6, 0.30, 0.28, 0.32, 1.12, s * 0.62), doubleArrayOf(21.8, 0.34, 0.30, 0.32, 1.38, s * 0.62), doubleArrayOf(20.9, 0.08, 0.1, 0.1, 1.55, s * 0.62))), dark, around = 12, step = 0.5)
                loft(Body(listOf(doubleArrayOf(21.0, 0.03, 0.05, 0.05, 0.35, s * 1.50), doubleArrayOf(20.4, 0.20, 0.20, 0.24, 0.35, s * 1.54), doubleArrayOf(19.7, 0.03, 0.05, 0.05, 0.35, s * 1.56))), dark, around = 10, step = 0.4)
            }
            blade(Vec3(20.0, 0.0, -1.96), 0.5, 0.25, dark)
        }
        for ((x, a) in listOf(17.6 to 78.0, 16.2 to 78.0, 8.0 to 84.0, 5.0 to 84.0)) body.patch(fus, x, x - 0.9, a, 180.0 - a, dark)
        for (x in listOf(14.5, 1.5, -13.0)) body.blade(Vec3(x, 0.0, fus.at(x).let { it[4] - it[2] } + 0.02), 0.6, 0.35, dark)
        for (x in listOf(6.6, -3.6)) patchBelow(body, fus, x, x - 0.05, 55.0)
        patchBelow(body, fus, 6.6, -3.6, 0.8)

        for (side in listOf(-1.0, 1.0)) {
            // A shoulder wing swept 35 degrees: 19.4 m of sweep over 26 m of span.
            val w = Planform(listOf(
                station(side, 1.20, 13.4, 3.7, -1.52, 0.58, 0.52),
                station(side, 6.00, 9.8, 1.1, -1.42, 0.44, 0.40),
                station(side, 14.0, 3.9, -3.05, -1.14, 0.29, 0.26),
                station(side, 27.4, -6.1, -9.95, -0.50, 0.12, 0.10),
                station(side, 28.2, -7.1, -10.25, -0.47, 0.02, 0.02),
            ), UP)
            fun u(y: Double) = w.uAt(y)
            body.panelOf(w, 0.0, 1.0, 0.0, 0.76, wingPaint, nu = 14, nv = 7)
            // Big flaps in two pieces, with a fixed section behind each engine pod.
            var from = 0.0
            for ((a, b) in listOf(2.2 to 9.3, 11.0 to 17.2)) {
                body.panelOf(w, from, u(a), 0.76, 1.0, wingPaint, nu = 2, nv = 2)
                val notch = AirLaunch.ON_BOMBER_DRAWING.y - NOTCH_HALF to AirLaunch.ON_BOMBER_DRAWING.y + NOTCH_HALF
                if (side > 0 && notch.first > a && notch.second < b) {
                    // A slot right through the inner right flap for the rocket plane's upper fin, as
                    // cut in the real carrier, with a plug for every other flight. All turn on one hinge.
                    val (pivot, axis) = w.hinge(u(a), u(b), 0.76)
                    for ((kind, ends) in listOf(PartKind.FLAP to (a to notch.first), PartKind.FLAP_PLUG to notch, PartKind.FLAP to (notch.second to b)))
                        parts += Part(kind, surface(kind, w, u(ends.first), u(ends.second), 0.76, 1.0, moving, side).mesh, pivot, axis, side)
                } else parts += surface(PartKind.FLAP, w, u(a), u(b), 0.76, 1.0, moving, side)
                from = u(b)
            }
            body.panelOf(w, from, 1.0, 0.76, 1.0, wingPaint, nu = 5, nv = 2)
            for ((a, b) in listOf(11.2 to 13.9, 14.1 to 16.8)) parts += ModelKit.spoiler(body, w, u(a), u(b), 0.58, 0.74, moving, side)
            body.navLight(w.at(1.0, 0.35), side)
            body.line(w, u(2.0), 0.13, u(27.0), 0.15, 0.05, hatch)
            // Walkway edges on the wing roots.
            for (v in listOf(0.24, 0.56)) body.line(w, u(1.9), v, u(8.6), v, 0.05, dark)

            // Two twin-engine pods a side on pylons that rake forward from the leading edge.
            for (n in spec.nozzles) {
                if (n.y * side < 0) continue
                val y = n.y; val x = n.x + 4.7
                for (dy in listOf(-0.74, 0.74)) {
                    val cowl = Body(listOf(
                        doubleArrayOf(x, 0.62, 0.62, 0.62, n.z, y + dy), doubleArrayOf(x - 0.25, 0.71, 0.71, 0.71, n.z, y + dy),
                        doubleArrayOf(x - 1.0, 0.76, 0.76, 0.76, n.z, y + dy), doubleArrayOf(x - 2.1, 0.72, 0.72, 0.72, n.z, y + dy),
                        doubleArrayOf(x - 2.5, 0.64, 0.64, 0.64, n.z, y + dy),
                    ))
                    body.loft(cowl, skin, around = 20, step = 0.7, capBack = ModelKit.fanFace)
                    body.duct(ringOf(cowl, x, 20), 1.0, 0.07, skin, fan = true)
                    val core = Body(listOf(
                        doubleArrayOf(x - 2.3, 0.50, 0.50, 0.50, n.z, y + dy), doubleArrayOf(x - 3.6, 0.44, 0.44, 0.44, n.z, y + dy), doubleArrayOf(x - 4.7, 0.30, 0.30, 0.30, n.z, y + dy),
                    ))
                    body.loft(core, ModelKit.metal, around = 16, step = 0.8, capBack = ModelKit.intakeDark)
                }
                // The fairing between the two cowls, and the pylon.
                body.box(Vec3(x - 1.5, y, n.z - 0.1), Vec3(0.95, 0.30, 0.42), skin)
                val lead = w.at(u(y), 0.0); val under = w.bottom(u(y), 0.25)
                val pylon = Planform(listOf(
                    Planform.Station(Vec3(x - 0.75, y, n.z - 0.35), Vec3(x - 4.5, y, n.z - 0.25), 0.18, 0.18),
                    Planform.Station(Vec3(lead.x + 0.35, y, under.z - 0.10), Vec3(lead.x - 3.6, y, under.z + 0.05), 0.14, 0.14),
                ), Vec3.Y)
                body.panelOf(pylon, 0.0, 1.0, 0.0, 1.0, dark, nu = 3, nv = 6)
            }
            // The fixed fuel tank near the tip.
            val ty = side * 23.4; val tx = w.at(u(23.4), 0.0).x
            body.loft(Body(listOf(
                doubleArrayOf(tx + 1.9, 0.02, 0.02, 0.02, 0.05, ty), doubleArrayOf(tx + 1.1, 0.30, 0.30, 0.30, 0.05, ty), doubleArrayOf(tx - 0.4, 0.42, 0.42, 0.42, 0.05, ty),
                doubleArrayOf(tx - 2.2, 0.38, 0.38, 0.38, 0.05, ty), doubleArrayOf(tx - 3.8, 0.04, 0.04, 0.04, 0.05, ty),
            )), skin, around = 14, step = 0.9)
            body.panelOf(Planform(Vec3(tx + 0.3, ty, -0.2), Vec3(tx - 2.2, ty, -0.2), Vec3(tx - 0.2, ty, -0.85), Vec3(tx - 2.4, ty, -0.85), 0.14, 0.14, Vec3.Y), 0.0, 1.0, 0.0, 1.0, dark, 1, 4)

            val st = Planform(listOf(
                station(side, 0.50, -12.1, -19.95, -0.55, 0.34, 0.30),
                station(side, 7.50, -18.05, -20.35, -0.55, 0.10, 0.08),
                station(side, 7.90, -18.7, -20.40, -0.55, 0.02, 0.02),
            ), UP)
            body.panelOf(st, 0.0, 1.0, 0.0, 0.82, wingPaint, nu = 5, nv = 6)
            body.panelOf(st, 0.0, 0.10, 0.82, 1.0, wingPaint, nu = 1, nv = 1)
            body.panelOf(st, 0.95, 1.0, 0.82, 1.0, wingPaint, nu = 1, nv = 1)
            parts += surface(PartKind.ELEVATOR, st, 0.10, 0.95, 0.82, 1.0, moving, side)
        }

        val fin = Planform(listOf(
            Planform.Station(Vec3(-11.5, 0.0, -1.55), Vec3(-19.45, 0.0, -1.55), 0.36, 0.36),
            Planform.Station(Vec3(-17.3, 0.0, -8.30), Vec3(-20.55, 0.0, -8.30), 0.13, 0.13),
            Planform.Station(Vec3(-17.9, 0.0, -8.65), Vec3(-20.65, 0.0, -8.65), 0.03, 0.03),
        ), Vec3.Y)
        body.panelOf(fin, 0.0, 1.0, 0.0, 0.86, wingPaint, nu = 6, nv = 6)
        body.panelOf(fin, 0.0, 0.05, 0.86, 1.0, wingPaint, nu = 1, nv = 1)
        body.panelOf(fin, 0.95, 1.0, 0.86, 1.0, wingPaint, nu = 1, nv = 1)
        parts += surface(PartKind.RUDDER, fin, 0.05, 0.95, 0.86, 1.0, moving, 0.0, upward = true)
        // Aerial fairings on the fin.
        for (s in listOf(-1.0, 1.0)) body.loft(Body(listOf(doubleArrayOf(-15.8, 0.02, 0.05, 0.05, -5.6, s * 0.16), doubleArrayOf(-16.6, 0.14, 0.18, 0.18, -5.6, s * 0.18), doubleArrayOf(-17.8, 0.02, 0.05, 0.05, -5.6, s * 0.12))), dark, around = 10, step = 0.6)
        body.cap(ringOf(fus, -24.2, 16).map { it + Vec3(-0.02, 0.0, 0.0) }, hatch, ModelKit.BACK)
        parts += Part(PartKind.BODY, body.build())

        // Four main trucks in tandem under the fuselage, outriggers near the wingtips.
        for (i in 0..3) {
            parts += ModelKit.gearLeg(spec, i, 1.5, 0.56, listOf(0.0 to -0.36, 0.0 to 0.36), if (i < 2) PartKind.NOSE_GEAR else PartKind.MAIN_GEAR, Vec3.Y, Math.toRadians(92.0), 0.16, brace = if (i < 2) 1.0 else -1.0, light = i < 2)
        }
        val bays = listOf(spec.gear[0] to PartKind.NOSE_DOOR, spec.gear[2] to PartKind.MAIN_DOOR).flatMap { (g, kind) ->
            // No wider than the hull, which narrows towards the tail.
            val wide = minOf(1.47, 0.88 * fus.at(g.position.x - 1.35)[1])
            listOf(-1.0, 1.0).map { s -> Openings.single(kind, g.position.x + 1.35, g.position.x - 1.35, s * 0.18, s * wide, 0.35) }
        } + listOf(-1.0, 1.0).map { s -> Opening(box(-4.45, -5.35, s * 22.2, s * 23.0), -0.80, ribs = false) }
        for (i in 4..5) parts += ModelKit.gearLeg(spec, i, -0.85, 0.40, listOf(0.0 to 0.0), PartKind.MAIN_GEAR, Vec3.X, sign(spec.gear[i].position.y) * Math.toRadians(-90.0), 0.09)
        // The rocket plane's pylon (see AirLaunch).
        val hang = AirLaunch.ON_BOMBER_DRAWING
        parts += Part(PartKind.PYLON, mesh {
            panelOf(Planform(listOf(
                Planform.Station(Vec3(9.9, hang.y, -1.40), Vec3(3.9, hang.y, -1.40), 0.24, 0.24),
                Planform.Station(Vec3(11.2, hang.y, -0.72), Vec3(4.6, hang.y, -0.72), 0.26, 0.26),
                Planform.Station(Vec3(10.6, hang.y, -0.56), Vec3(5.2, hang.y, -0.56), 0.16, 0.16),
            ), Vec3.Y), 0.0, 1.0, 0.0, 1.0, skin, nu = 4, nv = 8)
        })
        parts += Cockpits.build(spec, eye)
        parts += ModelKit.strobes(fin.at(1.0, 0.5), Vec3(0.0, 0.0, 1.98))
        return ModelKit.finish(spec, parts, Markings.heavy(), spec.nozzles.flatMap { n -> listOf(n + Vec3(0.0, -0.74, 0.0) to 0.6, n + Vec3(0.0, 0.74, 0.0) to 0.6) }, bays)
    }
}
