using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace FullEnvelope.Game
{
    public enum Act { Gear, Flaps, Brake, SpeedBrake, View, Drop, Menu }

    /// <summary>
    /// Everything the pilot does: tilting the phone, the throttle, buttons and touch stick on the screen,
    /// swinging the camera round, and on a computer the keyboard, mouse and gamepad.
    /// </summary>
    public sealed class Controls
    {
        private readonly App app;
        private Session session => app.session;
        private Settings settings => app.session.settings;

        public double throttle { get; private set; }
        public bool brakes { get; private set; } = true;
        public bool speedBrake { get; private set; }
        public double flaps { get; private set; }
        public bool firing => fireTouch != None || keyFire;
        public bool stickHeld => stickTouch != None;
        public Vector2 stickOrigin { get; private set; }
        public Vector2 stick { get; private set; }

        // Layout, pixels from the top left. unit is 1/24 of the screen's short side.
        public float unit { get; private set; } = 10f;
        public float margin { get; private set; }
        public float left { get; private set; }
        public float right { get; private set; }
        public Rect throttleBar { get; private set; }
        public readonly List<(Act act, Rect rect)> buttons = new List<(Act, Rect)>();

        private const int None = int.MinValue, MouseId = -100;
        private int throttleTouch = None, stickTouch = None, fireTouch = None, camera1 = None, camera2 = None, menuTouch = None;
        private Vector2 last1, last2, down1, lastTapAt;
        private float downTime, lastTap = -9f, pinchFrom = 1f;
        private double pinchZoom = 1;
        private bool keyFire;
        private Vector2 keys;
        private readonly Tilt tilt = new Tilt();
        /// <summary>Until when to show how the camera is moved.</summary>
        public float hintUntil { get; private set; } = 6f;

        public Controls(App app)
        {
            this.app = app;
            EnhancedTouchSupport.Enable();
            SetFor(session.sim.spec, session.sim.spec.starts[0]);
        }

        public bool TiltMissing => Application.isMobilePlatform && !settings.touchStick && !tilt.Available;
        public void CentreTilt() => tilt.Centre();

        public void SetFor(AircraftSpec spec, StartPoint start)
        {
            throttle = FlightSim.StartThrottle(spec, start);
            brakes = start == StartPoint.Runway;
            speedBrake = false;
            flaps = FlightSim.StartFlaps(spec, start);
            tilt.Centre();
        }

        public void SetForChallenge()
        {
            throttle = Challenge.StartThrottle;
            brakes = speedBrake = false;
            flaps = 0;
            tilt.Centre();
        }

        /// <summary>For taking pictures: the controls shown as the flight has them.</summary>
        public void Show(PilotInput i) { throttle = i.throttle; brakes = i.brakes; speedBrake = i.speedBrake; flaps = i.flaps; }

        public void Arrange()
        {
            float w = Screen.width, h = Screen.height;
            unit = Mathf.Min(w, h) / 24f;
            margin = unit * 0.8f;
            left = margin + Screen.safeArea.xMin;
            right = w - margin - (w - Screen.safeArea.xMax);
            throttleBar = Rect.MinMaxRect(left + unit * 0.3f, h * 0.30f, left + unit * 1.8f, h - margin - unit * 1.2f);
            buttons.Clear();
            float bw = unit * 3.7f, bh = unit * 1.7f, y = h * 0.22f;
            foreach (var a in new[] { Act.Gear, Act.Flaps, Act.Brake, Act.SpeedBrake, Act.View, Act.Drop })
            {
                buttons.Add((a, new Rect(right - bw, y, bw, bh)));
                y += bh + unit * 0.8f;
            }
            buttons.Add((Act.Menu, new Rect(right - bw, margin, bw, bh)));
        }

        /// <summary>FIRE: under the right thumb when tilting flies, and beside the throttle when that thumb has the stick.</summary>
        public Rect FireButton()
        {
            float w = unit * 4.4f;
            return new Rect(settings.touchStick ? throttleBar.xMax + unit * 1.4f : right - w, Screen.height * 0.72f, w, unit * 4f);
        }

        public bool InDogfight => session.challenge != null && session.challenge.kind == ChallengeKind.Dogfight;

        /// <summary>Controls this aircraft doesn't have: not drawn, and touches there move the camera.</summary>
        public bool Absent(Act a) => (a == Act.Flaps && !session.sim.spec.HasFlaps) || (a == Act.SpeedBrake && !session.sim.spec.HasSpeedBrake) || (a == Act.Drop && !session.now.canDrop);

        public void Read(float dt)
        {
            Arrange();
            foreach (var t in Touch.activeTouches)
            {
                var at = Flip(t.screenPosition);
                if (t.phase == UnityEngine.InputSystem.TouchPhase.Began) Down(t.touchId, at);
                else if (t.phase == UnityEngine.InputSystem.TouchPhase.Ended || t.phase == UnityEngine.InputSystem.TouchPhase.Canceled) Up(t.touchId);
                else Move(t.touchId, at);
            }
            var mouse = Mouse.current;
            if (mouse != null && !Application.isMobilePlatform)
            {
                var at = Flip(mouse.position.ReadValue());
                if (mouse.leftButton.wasPressedThisFrame) Down(MouseId, at);
                else if (mouse.leftButton.wasReleasedThisFrame) Up(MouseId);
                else if (mouse.leftButton.isPressed) Move(MouseId, at);
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f && !session.paused) { var a = app.rig.Adjust; app.rig.Adjust = new CamAdjust(a.yawDeg, a.pitchDeg, M.Clamp(a.zoom * Math.Pow(0.9, Mathf.Sign(wheel)), 0.35, 4.0)); app.rig.Keep(); }
            }
            if (camera1 != None && camera2 != None)
            {
                // Spreading the fingers brings the camera closer (or narrows the lens).
                var a = app.rig.Adjust;
                app.rig.Adjust = new CamAdjust(a.yawDeg, a.pitchDeg, M.Clamp(pinchZoom * pinchFrom / Mathf.Max(1f, (last1 - last2).magnitude), 0.35, 4.0));
            }
            tilt.Read(settings, dt);
            Vector2 fly = settings.touchStick ? stick : new Vector2((float)tilt.roll, (float)-tilt.pitch);
            double yaw = 0;
            Desk(dt, ref fly, ref yaw);
            // Pull is positive. The touch stick works like a real one: drag towards you to pull.
            session.input = new PilotInput
            {
                pitch = M.Clamp(-fly.y, -1, 1) * (settings.invertPitch ? -1 : 1), roll = M.Clamp(fly.x, -1, 1), yaw = yaw,
                throttle = throttle, brakes = brakes, speedBrake = speedBrake, flaps = flaps, fire = firing,
            };
        }

        private static Vector2 Flip(Vector2 p) => new Vector2(p.x, Screen.height - p.y);

        // ---- Keyboard and gamepad --------------------------------------------------------------

        private void Desk(float dt, ref Vector2 fly, ref double yaw)
        {
            keyFire = false;
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.escapeKey.wasPressedThisFrame) app.menu.Back();
                if (!session.paused)
                {
                    Vector2 want = Vector2.zero;
                    if (k.leftArrowKey.isPressed) want.x -= 1;
                    if (k.rightArrowKey.isPressed) want.x += 1;
                    if (k.upArrowKey.isPressed) want.y += 1;
                    if (k.downArrowKey.isPressed) want.y -= 1;
                    // A key is all or nothing; a stick takes a moment to get there.
                    keys = Vector2.MoveTowards(keys, want, dt * 3.5f);
                    if (k.aKey.isPressed) yaw -= 1;
                    if (k.dKey.isPressed) yaw += 1;
                    if (k.wKey.isPressed) throttle = M.Clamp01(throttle + dt * 0.5);
                    if (k.sKey.isPressed) throttle = M.Clamp01(throttle - dt * 0.5);
                    if (k.gKey.wasPressedThisFrame) Press(Act.Gear);
                    if (k.fKey.wasPressedThisFrame) Press(Act.Flaps);
                    if (k.bKey.wasPressedThisFrame) Press(Act.Brake);
                    if (k.xKey.wasPressedThisFrame) Press(Act.SpeedBrake);
                    if (k.vKey.wasPressedThisFrame) Press(Act.View);
                    if (k.rKey.wasPressedThisFrame) Press(Act.Drop);
                    keyFire = k.spaceKey.isPressed;
                    fly += keys;
                }
            }
            var g = Gamepad.current;
            if (g == null) return;
            if (g.startButton.wasPressedThisFrame) app.menu.Back();
            if (session.paused) return;
            var s = g.leftStick.ReadValue();
            fly += s * (0.45f + 0.55f * s.magnitude);
            yaw += g.rightShoulder.ReadValue() - g.leftShoulder.ReadValue();
            throttle = M.Clamp01(throttle + dt * 0.6 * (g.rightTrigger.ReadValue() - g.leftTrigger.ReadValue()));
            if (g.buttonWest.wasPressedThisFrame) Press(Act.Gear);
            if (g.buttonNorth.wasPressedThisFrame) Press(Act.View);
            if (g.buttonEast.wasPressedThisFrame) Press(Act.Brake);
            if (g.dpad.down.wasPressedThisFrame) Press(Act.Flaps);
            if (g.dpad.up.wasPressedThisFrame) Press(Act.SpeedBrake);
            if (g.dpad.right.wasPressedThisFrame) Press(Act.Drop);
            keyFire |= g.buttonSouth.isPressed;
        }

        public void Press(Act a)
        {
            if (Absent(a)) return;
            switch (a)
            {
                case Act.Gear: session.ToggleGear(); break;
                case Act.Flaps: flaps = flaps < 0.25 ? 0.5 : flaps < 0.75 ? 1.0 : 0.0; break;
                case Act.Brake: brakes = !brakes; break;
                case Act.SpeedBrake: speedBrake = !speedBrake; break;
                case Act.View:
                    app.rig.view = Settings.Next(app.rig.view);
                    hintUntil = Time.unscaledTime + 3.5f;
                    break;
                case Act.Drop:
                    // From the bomber's cockpit you go with the rocket plane, so its controls take over: engine off.
                    if (session.sim.spec.engineKind != EngineKind.Rocket) SetFor(AirLaunch.Rocket, StartPoint.Drop);
                    session.Drop();
                    break;
                case Act.Menu: app.menu.Open(); break;
            }
        }

        // ---- Fingers -----------------------------------------------------------------------------

        private static Rect Grow(Rect r, float x, float y) => Rect.MinMaxRect(r.xMin - x, r.yMin - y, r.xMax + x, r.yMax + y);

        private void Down(int id, Vector2 at)
        {
            if (session.paused) { if (menuTouch == None) { menuTouch = id; app.menu.Down(at); } return; }
            if (InDogfight && Grow(FireButton(), unit * 0.6f, unit * 0.6f).Contains(at)) { fireTouch = id; return; }
            if (Grow(throttleBar, unit * 2f, unit).Contains(at)) { throttleTouch = id; SetThrottle(at.y); return; }
            foreach (var (act, rect) in buttons)
                if (!Absent(act) && Grow(rect, unit * 0.5f, unit * 0.4f).Contains(at)) { Press(act); return; }
            if (settings.touchStick && at.x > Screen.width * 0.5f && stickTouch == None) { stickTouch = id; stickOrigin = at; stick = Vector2.zero; return; }
            // Anywhere else moves the camera.
            if (camera1 == None) { camera1 = id; last1 = down1 = at; downTime = Time.unscaledTime; }
            else if (camera2 == None) { camera2 = id; last2 = at; pinchFrom = Mathf.Max(1f, (last1 - last2).magnitude); pinchZoom = app.rig.Adjust.zoom; }
        }

        private void Move(int id, Vector2 at)
        {
            if (id == menuTouch) app.menu.Drag(at);
            if (id == camera1)
            {
                var d = at - last1;
                last1 = at;
                if (camera2 == None && d != Vector2.zero)
                {
                    // Drag the picture: right swings the camera round to the aircraft's left (or looks left), down raises it (or looks up).
                    var a = app.rig.Adjust;
                    double yaw = a.yawDeg - d.x / Screen.width * 220.0, pitch = a.pitchDeg + d.y / Screen.height * 120.0;
                    app.rig.Adjust = app.rig.view == CameraView.Cockpit
                        ? new CamAdjust(M.Clamp(yaw, -160, 160), M.Clamp(pitch, -60, 80), a.zoom)
                        : new CamAdjust(M.FloorMod(yaw + 180.0, 360.0) - 180.0, M.Clamp(pitch, -88, 66), a.zoom);
                }
            }
            if (id == camera2) last2 = at;
            if (id == throttleTouch) SetThrottle(at.y);
            if (id == stickTouch)
            {
                var d = (at - stickOrigin) / (unit * 4.5f);
                stick = new Vector2(Mathf.Clamp(d.x, -1, 1), Mathf.Clamp(-d.y, -1, 1));
            }
        }

        private void Up(int id)
        {
            if (id == menuTouch) { menuTouch = None; app.menu.Up(); }
            if (id == camera2) { camera2 = None; app.rig.Keep(); }
            if (id == camera1)
            {
                float now = Time.unscaledTime;
                if (camera2 == None && (last1 - down1).magnitude < unit * 0.6f && now - downTime < 0.3f)
                {
                    if (now - lastTap < 0.4f && (down1 - lastTapAt).magnitude < unit * 3) { app.rig.Adjust = CamAdjust.None; lastTap = -9f; }
                    else { lastTap = now; lastTapAt = down1; }
                }
                // Carry on with the finger that is left, from where it is now.
                camera1 = camera2; last1 = down1 = last2;
                camera2 = None;
                app.rig.Keep();
            }
            if (id == throttleTouch) throttleTouch = None;
            if (id == fireTouch) fireTouch = None;
            if (id == stickTouch) { stickTouch = None; stick = Vector2.zero; }
        }

        /// <summary>Lets go of everything: the menu opened, or the app went to the background.</summary>
        public void Release()
        {
            throttleTouch = stickTouch = fireTouch = camera1 = camera2 = None;
            stick = keys = Vector2.zero;
        }

        private void SetThrottle(float y) => throttle = M.Clamp01(1 - (y - throttleBar.yMin) / throttleBar.height);
    }

    /// <summary>
    /// Turns the phone's tilt into stick commands. Hold it in landscape like a steering wheel: turn it to
    /// roll, tip the top edge away to push the nose down, towards you to pull up. The centre is wherever
    /// the phone was when Centre was last called.
    /// </summary>
    public sealed class Tilt
    {
        public double roll { get; private set; }
        /// <summary>Pull is positive.</summary>
        public double pitch { get; private set; }
        public bool Available { get; private set; }
        private double neutral;
        private bool centre = true, begun;
        private Vector3 up;

        public void Centre() => centre = true;

        public void Read(Settings s, float dt)
        {
            Sensor sensor = GravitySensor.current;
            bool steady = sensor != null;
            sensor ??= Accelerometer.current;
            Available = sensor != null;
            if (sensor == null) { roll = pitch = 0; return; }
            if (!sensor.enabled) { InputSystem.EnableDevice(sensor); return; }
            // Unity gives the pull of gravity in the screen's axes; "up" is the other way.
            var v = -(steady ? ((GravitySensor)sensor).gravity.ReadValue() : ((Accelerometer)sensor).acceleration.ReadValue());
            if (v.sqrMagnitude < 0.01f) return;
            up = begun ? Vector3.Lerp(up, v, 1f - Mathf.Exp(-dt / (steady ? 0.03f : 0.12f))) : v;
            begun = true;
            double back = Math.Atan2(up.z, up.y);                                   // 0 upright, 90 degrees lying flat
            double wheel = Math.Atan2(-up.x, Math.Sqrt(up.y * up.y + up.z * up.z));   // + turned clockwise
            if (centre) { neutral = back; centre = false; }
            var full = s.TiltFullDeg;
            roll = Shape(wheel / M.Rad(full.roll));
            pitch = Shape(M.WrapPi(neutral - back) / M.Rad(full.pitch));
        }

        /// <summary>A small dead zone, then a gentle curve: fine control near the centre, full deflection at the end.</summary>
        public static double Shape(double v)
        {
            double a = Math.Abs(v);
            if (a < 0.04) return 0;
            double t = Math.Min((a - 0.04) / 0.96, 1.0);
            return Math.Sign(v) * t * (0.45 + 0.55 * t);
        }
    }
}
