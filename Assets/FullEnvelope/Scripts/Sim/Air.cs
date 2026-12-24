using System;
using static System.Math;

namespace FullEnvelope.Sim
{
    /// <summary>
    /// U.S. Standard Atmosphere 1976, from below sea level to 84 km. It covers the whole envelope
    /// the aircraft fly in, including the temperature rise above 20 km that two-layer models leave out.
    /// </summary>
    public static class Atmosphere
    {
        public const double R = 287.05287;          // J/(kg K), dry air
        public const double G0 = 9.80665;           // m/s^2
        public const double Gamma = 1.4;
        public const double EarthRadius = 6356766.0;
        public const double SeaLevelTemperature = 288.15;
        public const double SeaLevelPressure = 101325.0;
        public const double SeaLevelDensity = 1.225;
        public static readonly double SeaLevelSound = Sqrt(Gamma * R * 288.15);
        private const double Top = 84000.0;

        public readonly struct State
        {
            public readonly double temperature, pressure, density, speedOfSound;
            public State(double t, double p, double rho, double a) { temperature = t; pressure = p; density = rho; speedOfSound = a; }
        }

        // Geopotential base altitude (m), base temperature (K), lapse rate (K/m), base pressure (Pa).
        private static readonly double[] Hb = { 0.0, 11000.0, 20000.0, 32000.0, 47000.0, 51000.0, 71000.0 };
        private static readonly double[] Tb = { 288.15, 216.65, 216.65, 228.65, 270.65, 270.65, 214.65 };
        private static readonly double[] Lb = { -0.0065, 0.0, 0.001, 0.0028, 0.0, -0.0028, -0.002 };
        private static readonly double[] Pb = { 101325.0, 22632.06, 5474.889, 868.0187, 110.9063, 66.93887, 3.956420 };

        /// <summary>
        /// Conditions at a geometric altitude in metres. Above the standard's 84 km top, the
        /// temperature is held and pressure and density keep falling with a 5.5 km scale height,
        /// close enough for a rocket plane coasting to 100 km.
        /// </summary>
        public static State At(double altitudeM)
        {
            if (altitudeM > Top)
            {
                var top = At(Top);
                double f = Exp(-(altitudeM - Top) / 5500.0);
                return new State(top.temperature, top.pressure * f, top.density * f, top.speedOfSound);
            }
            double z = Max(altitudeM, -2000.0);
            double h = EarthRadius * z / (EarthRadius + z);
            int i = Hb.Length - 1;
            while (i > 0 && h < Hb[i]) i--;
            double t = Tb[i] + Lb[i] * (h - Hb[i]);
            double p = Lb[i] == 0.0 ? Pb[i] * Exp(-G0 * (h - Hb[i]) / (R * Tb[i])) : Pb[i] * Pow(Tb[i] / t, G0 / (R * Lb[i]));
            return new State(t, p, p / (R * t), Sqrt(Gamma * R * t));
        }

        /// <summary>
        /// What gravity comes to (m/s^2) at a height for something going round the Earth at
        /// <paramref name="horizontalMs"/>: weaker with height, and less still because the ground
        /// curves away beneath it. Nothing at a bomber's speed; 1.5% at Mach 3, 6% at Mach 6.
        /// </summary>
        public static double Gravity(double altitudeM, double horizontalMs)
        {
            double r = EarthRadius + altitudeM;
            return G0 * (EarthRadius / r) * (EarthRadius / r) - horizontalMs * horizontalMs / r;
        }

        /// <summary>
        /// Calibrated airspeed (m/s) from Mach and static pressure: what the airspeed indicator
        /// reads. Uses the Rayleigh pitot formula above Mach 1, where a shock stands in front of the probe.
        /// </summary>
        public static double CalibratedAirspeed(double mach, double staticPressure)
        {
            if (mach <= 0.0) return 0.0;
            double m2 = mach * mach;
            double totalOverStatic = mach < 1.0 ? Pow(1 + 0.2 * m2, 3.5) : 166.92158 * Pow(mach, 7) / Pow(7 * m2 - 1, 2.5);
            double qc = staticPressure * (totalOverStatic - 1);
            return SeaLevelSound * Sqrt(5 * (Pow(qc / SeaLevelPressure + 1, 2.0 / 7.0) - 1));
        }
    }

    /// <summary>The weather as set on the Environment page. Immutable: a change makes a new one.</summary>
    public sealed class Weather
    {
        /// <summary>How much of the sky is cloud, 0 to 1: heaped clouds up to about a half, then a layer as well.</summary>
        public readonly double cover;
        /// <summary>The clouds' base above sea level, which is the runway's height.</summary>
        public readonly double baseM;
        /// <summary>0 none to 1 heavy.</summary>
        public readonly double rain;
        public readonly bool thunder;
        /// <summary>The wind at the runway, 10 m up; it is stronger higher up (<see cref="Air.Profile"/>).</summary>
        public readonly double windKt;
        /// <summary>Where it blows from, true.</summary>
        public readonly double windFromDeg;
        /// <summary>0 smooth, about 0.25 light, 0.5 moderate, 0.75 and up severe.</summary>
        public readonly double turbulence;

        public const double RainCover = 0.7;
        /// <summary>For the challenges: the same for every try, so that best times can be compared.</summary>
        public static readonly Weather Still = new Weather();

        public Weather(double cover = 0.3, double baseM = 2000.0, double rain = 0.0, bool thunder = false, double windKt = 0.0, double windFromDeg = 330.0, double turbulence = 0.0)
        {
            this.cover = cover; this.baseM = baseM; this.rain = rain; this.thunder = thunder;
            this.windKt = windKt; this.windFromDeg = windFromDeg; this.turbulence = turbulence;
        }

        /// <summary>How far the layer of cloud over the heaped ones is closed, 0 (there is none) to 1.</summary>
        public double Layer => M.Clamp01((cover - 0.5) / 0.5);

        public Weather With(double? cover = null, double? baseM = null, double? rain = null, bool? thunder = null, double? windKt = null, double? windFromDeg = null, double? turbulence = null) =>
            new Weather(cover ?? this.cover, baseM ?? this.baseM, rain ?? this.rain, thunder ?? this.thunder, windKt ?? this.windKt, windFromDeg ?? this.windFromDeg, turbulence ?? this.turbulence);

        /// <summary>Rain and thunder need cloud to come from, so asking for them brings it, and a clear sky ends them.</summary>
        public Weather Covered(double c) => With(cover: c, rain: c < RainCover ? 0.0 : rain, thunder: thunder && c >= RainCover);
        public Weather Raining(double r) => With(rain: r, cover: r > 0 ? Max(cover, RainCover) : cover);
        public Weather Thundering(bool on) => With(thunder: on, cover: on ? Max(cover, RainCover) : cover);

        /// <summary>The wind along and across a runway heading, knots: positive from ahead, and from the right.</summary>
        public (double ahead, double right) OnRunway(double headingDeg = 0.0)
        {
            double a = M.Rad(windFromDeg - headingDeg);
            return (windKt * Cos(a), windKt * Sin(a));
        }

        public bool Same(Weather o) => cover == o.cover && baseM == o.baseM && rain == o.rain && thunder == o.thunder && windKt == o.windKt && windFromDeg == o.windFromDeg && turbulence == o.turbulence;
    }

    /// <summary>Ready-made weather. The app saves the figures, not the name, so these can be changed.</summary>
    public static class WeatherKinds
    {
        public static readonly (string label, Weather weather)[] All =
        {
            ("Clear", new Weather(cover: 0.0, windKt: 4.0)),
            ("Fair", new Weather(windKt: 8.0, turbulence: 0.1)),
            ("Cloudy", new Weather(cover: 0.8, baseM: 1400.0, windKt: 13.0, windFromDeg: 310.0, turbulence: 0.2)),
            ("Rain", new Weather(cover: 1.0, baseM: 760.0, rain: 0.5, windKt: 16.0, windFromDeg: 30.0, turbulence: 0.3)),
            ("Thunderstorm", new Weather(cover: 0.85, baseM: 1100.0, rain: 0.9, thunder: true, windKt: 22.0, windFromDeg: 320.0, turbulence: 0.5)),
        };
        public static Weather Fair => All[1].weather;
        public static Weather Storm => All[4].weather;
        /// <summary>Which of these it is, or -1 when it has been adjusted.</summary>
        public static int Of(Weather w) => Array.FindIndex(All, k => k.weather.Same(w));
    }

    /// <summary>Where the storm clouds are: the renderer builds its towers here, and here the air is roughest.</summary>
    public static class Storms
    {
        /// <summary>The clouds repeat every this many metres, both ways.</summary>
        public const double TileM = 32000.0;
        /// <summary>How far a storm's cloud reaches above its base.</summary>
        public const double HeightM = 8500.0;

        /// <summary>North, east and radius in each tile. Clear of the runway and its approach, until the wind moves them there.</summary>
        public static readonly Vec3[] All = { new Vec3(7500, 9800, 3000), new Vec3(17500, 22000, 3400), new Vec3(27000, 8800, 2700), new Vec3(3500, 23000, 2500) };

        private static double Off(double a) => a - Floor(a / TileM + 0.5) * TileM;

        /// <summary>How near the heart of the nearest storm p is, 1 at the middle, falling to 0 outside; drift is how far they have moved.</summary>
        public static double Nearness(Vec3 p, Vec3 drift)
        {
            double most = 0;
            foreach (var s in All)
            {
                double d = M.Hypot(Off(p.x - drift.x - s.x), Off(p.y - drift.y - s.y)) / s.z;
                most = Max(most, Exp(-d * d));
            }
            return most;
        }
    }

    /// <summary>
    /// The moving air round one aircraft: the steady wind, storm draughts, and turbulence.
    ///
    /// The wind grows with height near the ground as in the US military's flying-qualities
    /// specification (MIL-F-8785C), and so does the turbulence, which is its Dryden model: random
    /// gusts along, across and up through the aircraft, each filtered so that it changes over a
    /// distance, not a time. Flying faster through the same air is bumpier.
    ///
    /// The random numbers are the same every flight, so tests can be repeated.
    /// </summary>
    public sealed class Air
    {
        private const double Kt = 0.514444;
        private const double Ft = 0.3048;
        /// <summary>Roughness of open country, 0.15 ft: the specification's figure for take-off and landing.</summary>
        private const double RoughnessM = 0.15 * Ft;
        /// <summary>The wind settles into its new speed at this rate when the setting is changed in flight, m/s each second.</summary>
        private const double Change = 1.5;
        /// <summary>Up to here the specification's logarithm holds: 1,000 ft.</summary>
        private const double SurfaceLayerM = 304.8;
        private static readonly double Sqrt3 = Sqrt(3.0);

        /// <summary>How much stronger the wind is at a height above the ground than at 10 m.</summary>
        public static double Profile(double heightM)
        {
            double low = Log(M.Clamp(heightM, 0.5, SurfaceLayerM) / RoughnessM) / Log(10.0 / RoughnessM);
            if (heightM <= SurfaceLayerM) return low;
            // On up to the jet stream's height, then away to nothing at the edge of space.
            double up = low + (2.6 - low) * M.Clamp((heightM - SurfaceLayerM) / 9000.0, 0.0, 1.0);
            return up * (1 - M.Smooth(12000.0, 32000.0, heightM));
        }

        private Weather weather = Weather.Still;
        /// <summary>Set before the first step it is there at once; later the wind takes some seconds to change.</summary>
        public Weather Weather
        {
            get => weather;
            set { weather = value; if (!begun) surface = Wanted(); }
        }
        private bool begun;
        /// <summary>The wind at 10 m now, metres a second towards north and east.</summary>
        private Vec3 surface;
        /// <summary>How far the clouds have blown since the app started, metres north and east.</summary>
        public Vec3 Drift { get; private set; }

        /// <summary>The gusts on the aircraft now, in its own axes, and how they turn it (radians a second).</summary>
        public Vec3 Gust { get; private set; }
        public Vec3 GustTurn { get; private set; }
        /// <summary>The part of the gust along the flight that an airspeed needle has time to follow.</summary>
        public double GustShown { get; private set; }

        private readonly JavaRandom random = new JavaRandom(8785);
        private double u, v0, v1, w0, w1, p, vLag, wLag;

        private Vec3 Wanted() => new Vec3(-Cos(M.Rad(weather.windFromDeg)), -Sin(M.Rad(weather.windFromDeg)), 0.0) * (weather.windKt * Kt);

        /// <summary>A new flight: the wind is as set at once, and the gusts begin from nothing.</summary>
        public void Reset()
        {
            surface = Wanted();
            random.SetSeed(8785);
            u = v0 = v1 = w0 = w1 = p = vLag = wLag = 0.0;
            Gust = Vec3.Zero; GustTurn = Vec3.Zero; GustShown = 0.0;
        }

        /// <summary>The same air as another aircraft's, for the rocket plane as it leaves the bomber.</summary>
        public void Follow(Air o)
        {
            weather = o.weather;
            begun = true;
            surface = o.surface;
            Drift = o.Drift;
        }

        /// <summary>The air's own movement at a place and height above the ground: the wind, and a storm's draughts. World axes.</summary>
        public Vec3 Wind(Vec3 position, double heightM)
        {
            double storm = weather.thunder ? Storms.Nearness(position, Drift) : 0.0;
            if (surface == Vec3.Zero && storm < 0.01) return Vec3.Zero;
            // It turns to the right with height, as it does north of the equator: 20 degrees in the first 1,000 m.
            double turn = M.Rad(20.0 * M.Clamp(heightM / 1000.0, 0.0, 1.0));
            double k = Profile(heightM);
            var w = new Vec3(surface.x * Cos(turn) - surface.y * Sin(turn), surface.x * Sin(turn) + surface.y * Cos(turn), 0.0) * k;
            if (storm < 0.01) return w;
            // Up inside the cloud, over 3,000 ft a minute; down in the rain under it, but not into the ground.
            double low = M.Smooth(weather.baseM - 300, weather.baseM + 600, -position.z);
            double inside = low * (1 - M.Smooth(weather.baseM + 5000, weather.baseM + Storms.HeightM, -position.z));
            double under = (1 - low) * M.Clamp(heightM / 400, 0.0, 1.0);
            return w + new Vec3(0.0, 0.0, storm * (-17.0 * inside + 7.0 * under));
        }

        private double Noise(double from, double dt, double lag, double strength)
        {
            double k = Min(dt / lag, 0.5);
            return from - from * k + strength * Sqrt(2 * k) * random.NextGaussian();
        }

        private double Across(ref double a, ref double b, double dt, double lag, double strength)
        {
            a = Noise(a, dt, lag, strength / Sqrt(2.0));
            b += (a - b) * Min(dt / lag, 0.5);
            return Sqrt3 * a + (1 - Sqrt3) * b;
        }

        /// <summary>One step of dt seconds, flying at an airspeed in an aircraft of a given span.</summary>
        public void Step(double dt, Vec3 position, double heightM, double airspeed, double spanM)
        {
            begun = true;
            var want = Wanted();
            if (want != surface)
            {
                var d = want - surface;
                surface = d.Length() <= Change * dt ? want : surface + d * (Change * dt / d.Length());
            }
            Drift += surface * (Profile(Max(weather.baseM, 300.0)) * dt);

            double storm = weather.thunder ? Storms.Nearness(position, Drift) : 0.0;
            // Rough air is mostly low down or round a storm: smooth by 20 km, whatever is asked for.
            double high = 1 - 0.65 * M.Smooth(3000.0, 10000.0, -position.z);
            double amount = (weather.turbulence * high + 0.45 * storm) * (1 - M.Smooth(12000.0, 20000.0, -position.z));
            if (amount <= 0.0)
            {
                if (Gust != Vec3.Zero) { Gust = Vec3.Zero; GustTurn = Vec3.Zero; GustShown = 0.0; }
                return;
            }
            // The specification works in feet: below 1,000 the gusts' size and strength go with
            // height, above 2,000 they are the same everywhere, and in between they are blended.
            double h = Max(heightM / Ft, 10.0);
            double hLow = Min(h, 1000.0);
            double near = 0.177 + 0.000823 * hLow;
            double t = M.Clamp((h - 1000) / 1000, 0.0, 1.0);
            double lw = M.Mix(hLow, 1750.0, t) * Ft;
            double lu = M.Mix(hLow / Pow(near, 1.2), 1750.0, t) * Ft;
            // Severe is a 45-knot wind's turbulence near the ground, and about 20 ft/s up high.
            double swLow = 0.1 * amount * 60 * Kt;
            double sw = M.Mix(swLow, amount * 7.0, t);
            double su = M.Mix(swLow / Pow(near, 0.4), amount * 7.0, t);

            double speed = Max(airspeed, 15.0);
            u = Noise(u, dt, lu / speed, su);
            double v = Across(ref v0, ref v1, dt, lu / speed, su);
            double w = Across(ref w0, ref w1, dt, lw / speed, sw);
            // A gust wider than the wing only lifts it; a smaller one rolls it. The same for the nose and tail.
            double lag = 4 * spanM / (PI * speed);
            p = Noise(p, dt, lag, sw * Sqrt(0.8 * Pow(PI * lw / (4 * spanM), 1.0 / 3) * PI * PI / (8 * spanM * lw)));
            double k = Min(dt / lag, 1.0);
            vLag += (v - vLag) * k;
            wLag += (w - wLag) * k;
            Gust = new Vec3(u, v, w);
            // Air pushed down at the nose before the tail turns the nose down, which is a negative pitch rate.
            GustTurn = new Vec3(p, -(w - wLag) / (lag * speed), (v - vLag) / (lag * speed));
            GustShown += (u - GustShown) * dt / 0.7;
        }
    }
}
