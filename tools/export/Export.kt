// Exports from the original Full Envelope (Kotlin) what this project takes from it as data, for its
// tests (the 3D models are made by tools/models):
//
//   golden/flights.txt  flights flown by the original flight model, for the parity tests
//   golden/world.txt    terrain heights, random numbers, traffic and challenges, likewise
//
// It is compiled against the original's sources, so nothing here is copied by hand.
// Run it with tools/export/export.ps1.

import jetsim.physics.*
import java.io.File
import kotlin.math.cos
import kotlin.math.sin

private fun n(vararg v: Double) = v.joinToString(" ")
private fun n(v: Vec3) = n(v.x, v.y, v.z)

/** A stick that never rests, so every part of the flight model is used. The same formula is in Tests/Sim/Parity.cs. */
private fun script(t: Double, start: StartPoint, spec: AircraftSpec, base: Double): PilotInput {
    if (start == StartPoint.RUNWAY) return PilotInput(
        throttle = if (t < 2) 0.0 else 1.0, brakes = t < 3,
        pitch = if (t > 22) 0.35 else 0.0, roll = 0.05 * sin(t), flaps = 0.5,
    )
    return PilotInput(
        pitch = 0.25 * sin(0.7 * t), roll = 0.3 * sin(0.45 * t + 1.0), yaw = 0.2 * sin(0.9 * t),
        throttle = if (t > 12 && t < 24) 1.0 else base, speedBrake = t > 26 && t < 32,
        flaps = if (start == StartPoint.APPROACH) 1.0 else 0.0,
    )
}

private fun flights(f: File) {
    val out = StringBuilder()
    var count = 0
    for (spec in Aircraft.all) for (start in spec.starts) for (kind in listOf(null, WeatherKind.STORM)) {
        val s = FlightSim(spec)
        s.air.weather = kind?.weather ?: Weather.STILL
        s.reset(start)
        val base = s.input.throttle
        out.append("flight ${spec.id} $start ${kind ?: "STILL"}\n")
        count++
        for (i in 0..(36 * 240)) {
            val t = i / 240.0
            if (i % 480 == 0) {
                val m = s.telemetry()
                out.append(n(t)).append(' ').append(n(m.position)).append(' ').append(n(m.velocity)).append(' ')
                    .append(n(m.attitude.w, m.attitude.x, m.attitude.y, m.attitude.z)).append(' ').append(n(s.omega)).append(' ')
                    .append(n(m.fuelKg, m.mach, m.calibratedKt, m.loadFactor, m.thrustN, m.gearPosition, m.flapPosition, m.wingSweep, m.elevatorRad, m.aileronRad, m.rudderRad))
                    .append(' ').append(if (m.crashed) 1 else 0).append('\n')
            }
            if (i == 5 * 240 && start != StartPoint.RUNWAY && start != StartPoint.MATED) s.toggleGear()
            if (i == 8 * 240 && start == StartPoint.MATED && spec.engineKind == EngineKind.ROCKET) s.drop()
            s.setInput(script(t, start, spec, base))
            s.step()
        }
    }
    f.parentFile.mkdirs()
    f.writeText(out.toString())
    println("flights: $count")
}

private fun world(f: File) {
    val out = StringBuilder()
    var k = 0
    for (e in -60000..80000 step 7300) for (north in -60000..100000 step 8100) for (s in listOf(0.0, 64.0)) {
        val x = e + 0.37 * k; val y = north - 0.21 * k
        k++
        out.append("height ").append(n(x, y, s, Terrain.height(x, y, s))).append('\n')
    }
    val r = java.util.Random(8785)
    repeat(200) { out.append("gauss ").append(n(r.nextGaussian())).append('\n') }
    val kr = kotlin.random.Random(7)
    repeat(200) { out.append("kotlin ").append(n(kr.nextDouble())).append(' ').append(if (kr.nextBoolean()) 1 else 0).append(' ').append(kr.nextInt(9, 15)).append(' ').append(n(kr.nextDouble(-0.8, 0.8))).append('\n') }
    for (mode in listOf(TrafficMode.AIRPORT, TrafficMode.AROUND)) {
        val t = Traffic(mode)
        var you = Vec3(0.0, 0.0, -2000.0)
        val v = Vec3(180.0, 40.0, 0.0)
        for (i in 0..(60 * 60)) {
            t.step(1 / 60.0, you, v)
            you += v * (1 / 60.0)
            if (i % 600 == 0) for ((j, o) in t.snapshot().withIndex()) out.append("traffic $mode $i $j ${o.spec.id} ").append(n(o.position)).append(' ').append(n(o.velocity)).append('\n')
        }
    }
    for (kind in ChallengeKind.entries) {
        val s = FlightSim(Aircraft.stealthFighter)
        val w = World()
        w.start(kind, s)
        for (i in 0..(40 * 60)) {
            val t = i / 60.0
            s.setInput(PilotInput(throttle = 0.84, roll = 0.2 * sin(0.3 * t), pitch = 0.1 * cos(0.4 * t), fire = t > 5))
            s.advance(1 / 60.0)
            w.step(s, TrafficMode.OFF)
            if (i % 240 == 0) {
                val c = w.challenge!!.state()
                out.append("challenge $kind $i ").append(n(c.clockS)).append(" ${c.next} ${c.missed} ${c.tracers.size} ").append(n(c.theirs, c.yours)).append(' ').append(n(c.opponent?.position ?: Vec3.ZERO)).append(' ').append(n(s.position)).append('\n')
            }
        }
    }
    f.writeText(out.toString())
}

fun main(args: Array<String>) {
    flights(File(args[0], "flights.txt"))
    world(File(args[0], "world.txt"))
}
