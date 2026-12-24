using System;
using System.Collections.Generic;
using FullEnvelope.Sim;

namespace FullEnvelope.Game
{
    /// <summary>Camera views, in the order the VIEW button goes through them.</summary>
    public enum CameraView
    {
        /// <summary>Behind the aircraft, following it smoothly; drag to swing round it, pinch to zoom.</summary>
        Chase,
        /// <summary>Bolted to the aircraft: it stays where you put it, horizon and all.</summary>
        Locked,
        Cockpit,
        /// <summary>A camera left beside the flight path that watches the aircraft go by.</summary>
        FlyBy,
        Tower,
    }

    /// <summary>How the user has moved a view's camera from where it starts: swung round, tilted, zoomed.</summary>
    public readonly struct CamAdjust
    {
        public readonly double yawDeg, pitchDeg, zoom;
        public CamAdjust(double yawDeg, double pitchDeg, double zoom) { this.yawDeg = yawDeg; this.pitchDeg = pitchDeg; this.zoom = zoom; }
        public static readonly CamAdjust None = new CamAdjust(0, 0, 1);
    }

    /// <summary>Where the picture is taken from, in the simulation's axes.</summary>
    public readonly struct Shot
    {
        public readonly Vec3 eye, forward, up;
        public readonly double fovDeg, near;
        public Shot(Vec3 eye, Vec3 forward, Vec3 up, double fovDeg, double near) { this.eye = eye; this.forward = forward; this.up = up; this.fovDeg = fovDeg; this.near = near; }
        public Shot From(Vec3 e) => new Shot(e, forward, up, fovDeg, near);
    }

    public sealed class CameraRig
    {
        private const double Fov = 50.0, CockpitFov = 60.0, LookDown = 7.0, Distance = 30.8, Elevation = 13.1, PairLower = 25.0;

        public CameraView view = CameraView.Chase;
        private readonly Dictionary<CameraView, CamAdjust> adjusts = new Dictionary<CameraView, CamAdjust>();
        private Quat chase = Quat.Identity;
        private Vec3? flyBy;
        /// <summary>How far the outside camera has moved back to take in both aircraft of a wing drop, 0 to 1.</summary>
        private double pair;
        /// <summary>What the outside views look at, in the aircraft's axes: its middle, except for close-up pictures (Shots).</summary>
        public Vec3 aim = Vec3.Zero;
        /// <summary>How far the pilot's head has moved, in the aircraft's axes.</summary>
        public Vec3 Head { get; private set; }

        public CameraRig() { foreach (CameraView v in Enum.GetValues(typeof(CameraView))) adjusts[v] = Settings.Camera(v); }

        public CamAdjust Adjust { get => adjusts[view]; set => adjusts[view] = value; }
        public void Keep() => Settings.KeepCamera(view, Adjust);
        public void ForgetAll() { foreach (CameraView v in Enum.GetValues(typeof(CameraView))) { adjusts[v] = CamAdjust.None; Settings.ForgetCamera(v); } }

        public void Restart(FlightSim sim)
        {
            chase = sim.Attitude;
            flyBy = null;
            Head = Vec3.Zero;
            pair = sim.CanDrop ? 1.0 : 0.0;
        }

        public Shot Take(Telemetry t, AircraftSpec spec, double dt, bool paused)
        {
            var adj = Adjust;
            var mate = t.companion;
            pair += ((mate != null && mate.attached ? 1.0 : 0.0) - pair) * (1 - Math.Exp(-dt / 1.2));
            chase = chase.Nlerp(t.attitude, 1 - Math.Exp(-dt / 0.25));
            double size = M.Clamp(spec.lengthM / 19.0, 0.8, 2.6);
            Shot shot;
            switch (view)
            {
                case CameraView.Cockpit:
                {
                    double yaw = M.Rad(adj.yawDeg), pitch = M.Rad(adj.pitchDeg - LookDown);
                    MoveHead(t, dt, paused);
                    var dir = new Vec3(Math.Cos(pitch) * Math.Cos(yaw), Math.Cos(pitch) * Math.Sin(yaw), -Math.Sin(pitch));
                    var up = new Vec3(Math.Sin(pitch) * Math.Cos(yaw), Math.Sin(pitch) * Math.Sin(yaw), -Math.Cos(pitch));
                    // The near plane is close to the eye, and what is drawn has to be further out than it.
                    return new Shot(t.position + t.attitude.Rotate(spec.cockpit + Head), t.attitude.Rotate(dir), t.attitude.Rotate(up), M.Clamp(CockpitFov * adj.zoom, 25, 75), 0.15);
                }
                case CameraView.FlyBy:
                {
                    double speed = t.velocity.Length();
                    double away = flyBy == null ? 0 : (flyBy.Value - t.position).Length();
                    if (flyBy == null || away > 2.5 * Math.Max(speed * 4.0, 150.0) || ((flyBy.Value - t.position).Dot(t.velocity) < 0 && away > Math.Max(speed * 3.0, 200.0)))
                    {
                        // Somewhere ahead on the flight path, off to one side and a little above.
                        var heading = speed > 5 ? t.velocity.Normalized() : t.attitude.Rotate(Vec3.X);
                        var side = heading.Cross(Vec3.Z);
                        side = side.Length() < 0.1 ? Vec3.Y : side.Normalized();
                        flyBy = t.position + heading * Math.Min(Math.Max(speed * 4.0, 150.0), 2500.0) + side * ((25.0 * adj.zoom + 10.0) * size) + new Vec3(0, 0, -8.0 * size);
                    }
                    shot = Watch(flyBy.Value, t.position, 120.0, adj.zoom);
                    break;
                }
                case CameraView.Tower:
                    shot = Watch(new Vec3(1400.0, 130.0, -36.0), t.position, 300.0, adj.zoom);
                    break;
                default:
                {
                    // Round the aircraft in its own frame: smoothed for chase, rigid for locked.
                    var frame = view == CameraView.Chase ? chase : t.attitude;
                    double length = spec.lengthM;
                    var middle = t.position + frame.Rotate(aim);
                    double lower = 0;
                    if (mate != null && pair > 0.001)
                    {
                        // With the rocket plane under a bomber's wing, look at the two of them from
                        // below, where it can be seen; after the drop, move in on the rocket plane.
                        length += (Math.Max(mate.spec.lengthM, length) - length) * pair;
                        middle += (mate.position - t.position) * (0.5 * pair);
                        lower = PairLower * pair;
                    }
                    // Further back for a bigger aircraft, so it fills the screen about the same.
                    double dist = Distance * adj.zoom * M.Clamp(length / 19.0, 0.8, 2.6);
                    double yaw = M.Rad(adj.yawDeg), el = M.Rad(M.Clamp(Elevation - lower + adj.pitchDeg, -75, 80));
                    var eye = middle + frame.Rotate(new Vec3(-Math.Cos(el) * Math.Cos(yaw), Math.Cos(el) * Math.Sin(yaw), -Math.Sin(el)) * dist);
                    // Aim a little above the aircraft, so it sits below the middle of the picture.
                    var target = aim.Length() > 0 ? middle : middle + frame.Rotate(new Vec3(0, 0, -0.11 * dist));
                    shot = new Shot(eye, (target - eye).Normalized(), frame.Rotate(new Vec3(0, 0, -1)), Fov, M.Clamp(0.03 * dist, 0.1, 2.0));
                    break;
                }
            }
            // Never look from underground.
            double floor = Terrain.Height(shot.eye.y, shot.eye.x) + 1.5;
            return -shot.eye.z < floor ? shot.From(new Vec3(shot.eye.x, shot.eye.y, -floor)) : shot;
        }

        /// <summary>A fixed camera, which narrows its view as the aircraft gets further away, like a zoom lens.</summary>
        private static Shot Watch(Vec3 eye, Vec3 at, double wideUntil, double zoom)
        {
            var way = at - eye;
            double d = way.Length();
            double fov = M.Clamp(Fov * Math.Pow(wideUntil / Math.Max(d, wideUntil), 0.8), 1.5, Fov);
            return new Shot(eye, d > 1 ? way / d : Vec3.X, new Vec3(0, 0, -1), M.Clamp(fov * zoom, 1, 70), M.Clamp(0.01 * d, 1, 15));
        }

        /// <summary>
        /// The pilot's head sinks under g and leans out of a sideslip, on a soft neck; near the stall, on the
        /// ground at speed and with the speed brake out, everything shakes. A few millimetres, so the panel
        /// stays readable, but without it the cockpit looks nailed to the camera.
        /// </summary>
        private void MoveHead(Telemetry t, double dt, bool paused)
        {
            if (t.crashed) return;
            var rest = new Vec3(0, M.Clamp(t.betaDeg * 0.002, -0.015, 0.015), M.Clamp((t.loadFactor - 1) * 0.006, -0.015, 0.035));
            Head += (rest - Head) * (1 - Math.Exp(-dt / 0.18));
            if (paused) return;
            double rough = (t.stallWarning ? 0.5 : 0) + M.Clamp01(t.stall) + (t.onGround ? M.Clamp(t.groundKt / 160, 0, 0.8) : 0) + 0.35 * t.speedBrakePosition * M.Clamp01(t.equivalentKt / 400);
            double big = 0.0011 * Math.Min(rough, 1.6);
            Head += new Vec3(0, Math.Sin(t.timeS * 71.0) * Math.Sin(t.timeS * 13.0) * 0.6, Math.Sin(t.timeS * 93.0) * Math.Cos(t.timeS * 17.0)) * big;
        }
    }
}
