package jetsim.render

import jetsim.physics.AircraftSpec
import jetsim.physics.Quat
import jetsim.physics.Vec3
import kotlin.math.PI
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin

/**
 * How an aircraft's paint is drawn close up (see the skin part of Shaders.LIT_FS): the size
 * of its panels in metres, how far its wings sweep (metres back per metre out, so the panel
 * lines follow them), how shiny it is, how much its paint is weathered, and whether it
 * wears the fighter's two greys.
 */
class SkinStyle(val panelM: Float, val sweep: Float, val gloss: Float, val wear: Float, val twoGreys: Boolean = false)

/**
 * An aircraft's 3D model: its moving parts, its [skin], and the size of its exhaust flame
 * ([flameWidth] across, [flameLength] along, relative to the fighter's).
 */
class AircraftModel(
    val parts: List<Part>,
    val skin: SkinStyle,
    val flameWidth: Double = 1.0,
    val flameLength: Double = 1.0,
) {
    /** Every point of it is within this of its centre of gravity (metres). */
    val radius: Double by lazy {
        parts.maxOf { p -> (p.mesh.indices step 10).maxOfOrNull { i -> Vec3(p.mesh[i].toDouble(), p.mesh[i + 1].toDouble(), p.mesh[i + 2].toDouble()).length() } ?: 0.0 }
    }
}

object AircraftModels {
    /** The model for [spec], about its centre of gravity. */
    fun build(spec: AircraftSpec): AircraftModel {
        val m = onDrawing(spec.onDrawing())
        return AircraftModel(m.parts.map { it.movedBy(-spec.cgOnDrawing) }, m.skin, m.flameWidth, m.flameLength)
    }

    /**
     * How [spec] stands on level ground at sea level facing west: its centre of gravity's z, and
     * its attitude. From the wheels as drawn, with the legs at full length, not from the flight
     * model, whose springs give 0.12 to 0.26 m under the weight: the wheels would be in the ground.
     */
    fun stance(spec: AircraftSpec): Pair<Double, Quat> {
        val nose = spec.gear.maxBy { it.position.x }.position
        val main = spec.gear.minBy { it.position.x }.position
        val pitch = atan2(nose.z - main.z, nose.x - main.x)
        return main.x * sin(pitch) - main.z * cos(pitch) to Quat.fromEuler(0.0, pitch, -PI / 2)
    }

    /** [model] as one mesh whose parts don't move, for aircraft parked or passing: with its wheels down, or up. */
    fun solid(model: AircraftModel, wheels: Boolean): FloatArray {
        val out = MeshBuilder()
        for (p in model.parts) {
            if (p.kind in setOf(PartKind.NOZZLE_GLOW, PartKind.STROBES, PartKind.PYLON, PartKind.COCKPIT, PartKind.PROW)) continue
            if (!wheels && (p.kind == PartKind.NOSE_GEAR || p.kind == PartKind.MAIN_GEAR)) continue
            // With the wheels down the doors hang open; everything else is as it was built.
            val angle = if (wheels && (p.kind == PartKind.NOSE_DOOR || p.kind == PartKind.MAIN_DOOR)) p.travel else 0.0
            val turn = p.axis.normalized() * sin(angle / 2)
            val q = Quat(cos(angle / 2), turn.x, turn.y, turn.z)
            for (i in p.mesh.indices step 10) {
                fun v(at: Int) = Vec3(p.mesh[i + at].toDouble(), p.mesh[i + at + 1].toDouble(), p.mesh[i + at + 2].toDouble())
                out.vertex(p.pivot + q.rotate(v(0) - p.pivot), q.rotate(v(3)), p.mesh.copyOfRange(i + 6, i + 10))
            }
        }
        return out.build()
    }

    private fun Part.movedBy(d: Vec3): Part {
        for (i in mesh.indices step 10) {
            mesh[i] += d.x.toFloat()
            mesh[i + 1] += d.y.toFloat()
            mesh[i + 2] += d.z.toFloat()
        }
        return Part(kind, mesh, pivot + d, axis, side, leg, travel, swingPivot?.plus(d))
    }

    private fun onDrawing(spec: AircraftSpec): AircraftModel = when (spec.id) {
        "swb" -> AircraftModel(ModelBombers.swingWing(spec), SkinStyle(2.2f, 0.27f, 0.22f, 1.0f), flameWidth = 1.3, flameLength = 1.3)
        "fwb" -> AircraftModel(ModelBombers.flyingWing(spec), SkinStyle(3.4f, 0.69f, 0.26f, 0.8f))
        "m3r" -> AircraftModel(ModelHighSpeed.mach3(spec), SkinStyle(1.9f, 0.0f, 0.20f, 1.3f), flameWidth = 1.7, flameLength = 1.8)
        "m3b" -> AircraftModel(ModelMach3Bomber.build(spec), SkinStyle(2.6f, 0.0f, 0.26f, 0.45f), flameWidth = 1.35, flameLength = 1.7)
        "hb" -> AircraftModel(ModelBombers.heavy(spec), SkinStyle(2.4f, 0.74f, 0.18f, 1.2f))
        "rp" -> AircraftModel(ModelHighSpeed.rocket(spec), SkinStyle(1.0f, 0.62f, 0.24f, 1.1f), flameWidth = 1.1, flameLength = 2.2)
        else -> AircraftModel(ModelFighter.build(spec), SkinStyle(1.5f, 0.88f, 0.24f, 0.7f, twoGreys = true))
    }
}
