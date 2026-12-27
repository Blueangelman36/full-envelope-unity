using System;
using System.Globalization;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    /// <summary>How much the phone draws.</summary>
    public enum GraphicsLevel { High, Medium, Low }
    public enum Units { Imperial, Metric }
    public enum SoundLevel { Full, Medium, Quiet, Off }
    /// <summary>How far the phone must be tilted for full stick: smaller angles are more sensitive.</summary>
    public enum TiltSensitivity { Low, Normal, High }

    /// <summary>Everything the user sets on the Settings page, kept between launches (in PlayerPrefs).</summary>
    public sealed class Settings
    {
        public const double MaxWindKt = 40.0, MinBaseM = 300.0, MaxBaseM = 4600.0;

        public bool touchStick, invertPitch, showFrameRate, outsideSymbols;
        public bool showAirport = true, checkForUpdates = true;
        public TiltSensitivity tilt = TiltSensitivity.Normal;
        public GraphicsLevel graphics = GraphicsLevel.High;
        /// <summary>The time the flight is at, in hours: 13.5 is half past one. It stands still while you fly.</summary>
        public double hour = SkyLight.Midday;
        public Weather weather = WeatherKinds.Fair;
        public Units units = Units.Imperial;
        public SoundLevel sound = SoundLevel.Full;
        public TrafficMode traffic = TrafficMode.Off;
        /// <summary>The aircraft flown last; an unknown id means the fighter.</summary>
        public string aircraft = "asf";

        public bool Metric => units == Units.Metric;

        public static string Label(GraphicsLevel g) => g == GraphicsLevel.High ? "High" : g == GraphicsLevel.Medium ? "Medium" : "Low (faster)";
        public static string Label(SoundLevel s) => s.ToString().ToLowerInvariant();
        public static string Label(Units u) => u == Units.Imperial ? "knots, feet" : "km/h, metres";
        public static string Label(TiltSensitivity t) => t.ToString().ToLowerInvariant();
        public static string Label(TrafficMode t) => t == TrafficMode.Off ? "off" : t == TrafficMode.Airport ? "near the airport" : "all around you";
        public (double roll, double pitch) TiltFullDeg => tilt == TiltSensitivity.Low ? (45.0, 32.0) : tilt == TiltSensitivity.Normal ? (35.0, 25.0) : (26.0, 19.0);

        public static T Next<T>(T v) where T : Enum
        {
            var all = (T[])Enum.GetValues(typeof(T));
            return all[(Array.IndexOf(all, v) + 1) % all.Length];
        }

        private static void Put(string k, bool v) => PlayerPrefs.SetInt(k, v ? 1 : 0);
        private static bool Get(string k, bool v) => PlayerPrefs.GetInt(k, v ? 1 : 0) != 0;
        private static double Get(string k, double v, double lo, double hi) => M.Clamp(Math.Round(PlayerPrefs.GetFloat(k, (float)v) * 1000.0) / 1000.0, lo, hi);
        private static T Get<T>(string k, T v) where T : struct, Enum => Enum.TryParse(PlayerPrefs.GetString(k, ""), out T o) && Enum.IsDefined(typeof(T), o) ? o : v;

        public void Save()
        {
            Put("touchStick", touchStick); Put("invertPitch", invertPitch); Put("showFrameRate", showFrameRate);
            Put("outsideSymbols", outsideSymbols); Put("showAirport", showAirport); Put("checkForUpdates", checkForUpdates);
            PlayerPrefs.SetString("tilt", tilt.ToString()); PlayerPrefs.SetString("graphics", graphics.ToString());
            PlayerPrefs.SetString("units", units.ToString()); PlayerPrefs.SetString("sound", sound.ToString()); PlayerPrefs.SetString("traffic", traffic.ToString()); PlayerPrefs.SetString("aircraft", aircraft);
            PlayerPrefs.SetFloat("hour", (float)hour);
            PlayerPrefs.SetFloat("weather.cover", (float)weather.cover); PlayerPrefs.SetFloat("weather.baseM", (float)weather.baseM);
            PlayerPrefs.SetFloat("weather.rain", (float)weather.rain); Put("weather.thunder", weather.thunder);
            PlayerPrefs.SetFloat("weather.windKt", (float)weather.windKt); PlayerPrefs.SetFloat("weather.windFromDeg", (float)weather.windFromDeg);
            PlayerPrefs.SetFloat("weather.turbulence", (float)weather.turbulence);
            PlayerPrefs.Save();
        }

        public static Settings Load()
        {
            // A phone has a fraction of a computer's power: start in the middle.
            var d = new Settings { graphics = Application.isMobilePlatform ? GraphicsLevel.Medium : GraphicsLevel.High };
            var w = d.weather;
            return new Settings
            {
                touchStick = Get("touchStick", d.touchStick), invertPitch = Get("invertPitch", d.invertPitch), showFrameRate = Get("showFrameRate", d.showFrameRate),
                outsideSymbols = Get("outsideSymbols", d.outsideSymbols), showAirport = Get("showAirport", d.showAirport), checkForUpdates = Get("checkForUpdates", d.checkForUpdates),
                tilt = Get("tilt", d.tilt), graphics = Get("graphics", d.graphics), units = Get("units", d.units), sound = Get("sound", d.sound), traffic = Get("traffic", d.traffic),
                aircraft = PlayerPrefs.GetString("aircraft", d.aircraft), hour = Get("hour", d.hour, SkyLight.First, SkyLight.Last),
                weather = new Weather(Get("weather.cover", w.cover, 0, 1), Get("weather.baseM", w.baseM, MinBaseM, MaxBaseM), Get("weather.rain", w.rain, 0, 1), Get("weather.thunder", w.thunder),
                    Get("weather.windKt", w.windKt, 0, MaxWindKt), Get("weather.windFromDeg", w.windFromDeg, 0, 360), Get("weather.turbulence", w.turbulence, 0, 1)),
            };
        }

        // ---- Best times, achievements and camera places ------------------------------------------------------

        /// <summary>The best time for a challenge, seconds; null when it has not been finished.</summary>
        public static double? Best(ChallengeKind k)
        {
            float v = PlayerPrefs.GetFloat("best." + k, 0f);
            return v > 0 ? Math.Round(v * 10.0) / 10.0 : (double?)null;
        }

        public static void KeepBest(ChallengeKind k, double seconds) { PlayerPrefs.SetFloat("best." + k, (float)seconds); PlayerPrefs.Save(); }

        public static bool Has(Achievement a) => PlayerPrefs.GetInt("won." + a, 0) != 0;
        public static void Keep(Achievement a) { PlayerPrefs.SetInt("won." + a, 1); PlayerPrefs.Save(); }

        public static CamAdjust Camera(CameraView v)
        {
            var p = PlayerPrefs.GetString("cam." + v, "").Split(',');
            var n = new double[3];
            if (p.Length != 3) return CamAdjust.None;
            for (int i = 0; i < 3; i++) if (!double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])) return CamAdjust.None;
            return new CamAdjust(n[0], n[1], M.Clamp(n[2], 0.35, 4.0));
        }

        public static void KeepCamera(CameraView v, CamAdjust a) =>
            PlayerPrefs.SetString("cam." + v, string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R}", a.yawDeg, a.pitchDeg, a.zoom));

        public static void ForgetCamera(CameraView v) => PlayerPrefs.DeleteKey("cam." + v);
    }
}
