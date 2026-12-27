using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;

namespace FullEnvelope.Game
{
    public enum Page { Main, Settings, Aircraft, Challenges, Environment, Achievements }

    /// <summary>The pause menu and its pages: a list of buttons to tap and bars to drag, in two columns.</summary>
    public sealed class Menu
    {
        private sealed class Entry
        {
            public string label = "";
            public bool highlight;
            /// <summary>For a bar: how full it is, 0 to 1, and what setting it does.</summary>
            public double? share;
            public Action<double> slide;
            public Action tap;
            public Rect rect;
        }

        private readonly App app;
        private Session session => app.session;
        private Settings settings => app.session.settings;
        private List<Entry> entries = new List<Entry>();
        private Entry held;
        private float unit;
        public Page page = Page.Main;
        /// <summary>How the last challenge went, for the title.</summary>
        public string result = "";

        public Menu(App app) { this.app = app; }

        public void Open(Page at = Page.Main)
        {
            page = at;
            app.controls.Release();
            session.paused = true;
        }

        /// <summary>Back opens the menu; from a page it goes up one; from the menu it leaves the app (on a computer, it goes on flying).</summary>
        public void Back()
        {
            if (!session.paused) Open();
            else if (page == Page.Environment) page = Page.Settings;
            else if (page != Page.Main) page = Page.Main;
            else if (Application.isMobilePlatform) Application.Quit();
            else if (!session.now.crashed) session.paused = false;
        }

        /// <summary>Where the button with these words, or whose words begin so, was last drawn; null if there is none.</summary>
        public Rect? Find(string label)
        {
            foreach (var e in entries) if (e.label == label) return e.rect;
            foreach (var e in entries) if (e.label.StartsWith(label)) return e.rect;
            return null;
        }

        // ---- Fingers -------------------------------------------------------------------------------

        public void Down(Vector2 at)
        {
            foreach (var e in entries)
            {
                if (!e.rect.Contains(at)) continue;
                if (e.tap == null && e.slide == null) return;
                app.sound.Tap();
                if (e.slide == null) e.tap?.Invoke(); else { held = e; Drag(at); }
                return;
            }
        }

        public void Drag(Vector2 at)
        {
            if (held == null) return;
            float inset = held.rect.height * 0.3f;
            held.slide(M.Clamp01((at.x - held.rect.xMin - inset) / (held.rect.width - 2 * inset)));
        }

        public void Up()
        {
            if (held == null) return;
            held = null;
            // Saved when the finger lifts, not at every step.
            settings.Save();
        }

        // ---- What is on each page --------------------------------------------------------------------

        private static Entry Tap(string label, Action tap, bool highlight = false) => new Entry { label = label, tap = tap, highlight = highlight };
        private Entry Set(string label, Action change) => Tap(label, () => { change(); settings.Save(); });
        private static string OnOff(string s, bool on) => s + (on ? ": on" : ": off");

        private void Fly(Action begin)
        {
            begin();
            session.paused = false;
            page = Page.Main;
        }

        private void Leave()
        {
            var spec = Aircraft.ById(settings.aircraft);
            Fly(() => { app.controls.SetFor(spec, spec.starts[0]); session.Select(spec.id); });
        }

        private List<Entry> Entries()
        {
            var e = new List<Entry>();
            var s = settings;
            var t = session.now;
            var spec = session.sim.spec;
            switch (page)
            {
                case Page.Main:
                {
                    if (!t.crashed) e.Add(Tap("Resume", () => session.paused = false));
                    bool tilts = Application.isMobilePlatform;
                    if (session.challenge != null)
                    {
                        var kind = session.challenge.kind;
                        e.Add(Tap("Start it again", () => Begin(kind)));
                        e.Add(Tap("Leave the challenge", Leave));
                        if (tilts) e.Add(Tap("Centre the tilt here", app.controls.CentreTilt));
                        e.Add(Tap("Settings", () => page = Page.Settings));
                        break;
                    }
                    foreach (var start in spec.starts) e.Add(Tap(spec.StartLabel(start), () => Fly(() => { app.controls.SetFor(spec, start); session.Reset(start); })));
                    e.Add(Tap("Aircraft: " + spec.name, () => page = Page.Aircraft));
                    e.Add(Tap("Challenges", () => page = Page.Challenges));
                    e.Add(Tap(Hud.F("Achievements: {0} of {1}", app.won.Count, Achievements.All.Length), () => page = Page.Achievements));
                    e.Add(Set("Other aircraft: " + Settings.Label(s.traffic), () => s.traffic = Settings.Next(s.traffic)));
                    if (tilts) e.Add(Tap("Centre the tilt here", app.controls.CentreTilt));
                    e.Add(Tap("Settings", () => page = Page.Settings));
                    if (app.update.state == UpdateState.Available) e.Add(Tap("Download " + app.update.name, () => Application.OpenURL(app.update.url), true));
                    if (!tilts) e.Add(Tap("Quit", Application.Quit));
                    break;
                }
                case Page.Aircraft:
                    foreach (var a in Aircraft.All)
                        e.Add(Tap(a.name, () =>
                        {
                            if (a.id == session.sim.spec.id) { page = Page.Main; return; }
                            s.aircraft = a.id;
                            s.Save();
                            Fly(() => { app.controls.SetFor(a, a.starts[0]); session.Select(a.id); });
                        }, a.id == spec.id));
                    e.Add(Tap("Back", () => page = Page.Main));
                    break;
                case Page.Challenges:
                    foreach (ChallengeKind k in Enum.GetValues(typeof(ChallengeKind)))
                    {
                        var best = Settings.Best(k);
                        e.Add(Tap(Challenge.Label(k) + (best == null ? "" : " · best " + Hud.Clock(best.Value)), () => Begin(k)));
                    }
                    e.Add(Tap("Back", () => page = Page.Main));
                    break;
                case Page.Achievements:
                    // Nothing to tap: gold ones are earned.
                    foreach (var a in Achievements.All) e.Add(Tap(Achievements.Label(a) + " · " + Achievements.How(a, s.Metric), null, app.won.Contains(a)));
                    e.Add(Tap("Back", () => page = Page.Main));
                    break;
                case Page.Environment: Environment(e); break;
                default:
                {
                    int kind = WeatherKinds.Of(s.weather);
                    e.Add(Tap("Environment: " + (kind < 0 ? "your own weather" : WeatherKinds.All[kind].label) + ", " + Hour(s.hour), () => page = Page.Environment));
                    e.Add(Set(s.touchStick ? "Controls: touch stick" : "Controls: tilt", () => s.touchStick = !s.touchStick));
                    e.Add(Set(s.invertPitch ? "Pitch: inverted" : "Pitch: normal", () => s.invertPitch = !s.invertPitch));
                    e.Add(Set("Tilt sensitivity: " + Settings.Label(s.tilt), () => s.tilt = Settings.Next(s.tilt)));
                    e.Add(Set("Graphics: " + Settings.Label(s.graphics), () => s.graphics = Settings.Next(s.graphics)));
                    e.Add(Set("Sound: " + Settings.Label(s.sound), () => s.sound = Settings.Next(s.sound)));
                    e.Add(Set("Units: " + Settings.Label(s.units), () => s.units = Settings.Next(s.units)));
                    e.Add(Set(OnOff("Airport marker", s.showAirport), () => s.showAirport = !s.showAirport));
                    e.Add(Set(OnOff("Flight symbols outside", s.outsideSymbols), () => s.outsideSymbols = !s.outsideSymbols));
                    e.Add(Set(s.showFrameRate ? "Frame rate: shown" : "Frame rate: hidden", () => s.showFrameRate = !s.showFrameRate));
                    e.Add(Set(OnOff("Update check at start", s.checkForUpdates), () =>
                    {
                        s.checkForUpdates = !s.checkForUpdates;
                        if (s.checkForUpdates) app.CheckForUpdates();
                        else if (app.update.state != UpdateState.Available) app.update = UpdateStatus.Of(UpdateState.Off);
                    }));
                    e.Add(Tap("Check for updates now", app.CheckForUpdates));
                    e.Add(Tap("Reset all camera views", app.rig.ForgetAll));
                    e.Add(Tap("Back", () => page = Page.Main));
                    break;
                }
            }
            return e;
        }

        /// <summary>Both challenges begin in the air, in the fighter; the aircraft chosen in the menu is kept for afterwards.</summary>
        private void Begin(ChallengeKind k) => Fly(() => { app.controls.SetForChallenge(); session.Start(k); });

        private void Environment(List<Entry> e)
        {
            var s = settings;
            var w = s.weather;
            bool metric = s.Metric;
            void Bar(string label, double value, double from, double to, double step, Action<double> set) => e.Add(new Entry
            {
                label = label, share = M.Clamp01((value - from) / (to - from)), slide = k => set(from + Math.Round(k * (to - from) / step) * step),
            });
            string Words(double v, params string[] names) => v <= 0 ? "none" : names[Math.Min((int)(v * names.Length), names.Length - 1)];
            int kind = WeatherKinds.Of(w);
            string height = metric ? Hud.F("{0:#,0} m", Math.Round(w.baseM / 50) * 50) : Hud.F("{0:#,0} ft", Math.Round(w.baseM / Hud.MPerFt / 100) * 100);
            string wind = w.windKt < 0.5 ? "calm" : metric ? Hud.F("{0:0} km/h", w.windKt * Hud.KmhPerKt) : Hud.F("{0:0} kt", w.windKt);
            e.Add(Set("Weather: " + (kind < 0 ? "your own" : WeatherKinds.All[kind].label), () => s.weather = WeatherKinds.All[(kind + 1) % WeatherKinds.All.Length].weather));
            Bar("Time of day: " + Hour(s.hour), s.hour, SkyLight.First, SkyLight.Last, 0.5, v => s.hour = v);
            Bar(Hud.F("Cloud cover: {0:0}%", w.cover * 100), w.cover, 0, 1, 0.05, v => s.weather = s.weather.Covered(v));
            Bar("Cloud height: " + height, w.baseM, Settings.MinBaseM, Settings.MaxBaseM, metric ? 100 : 500 * Hud.MPerFt, v => s.weather = s.weather.With(baseM: Math.Min(v, Settings.MaxBaseM)));
            Bar("Rain: " + Words(w.rain, "light", "moderate", "heavy"), w.rain, 0, 1, 0.1, v => s.weather = s.weather.Raining(v));
            e.Add(Set(OnOff("Thunderstorms", w.thunder), () => s.weather = w.Thundering(!w.thunder)));
            Bar("Wind speed: " + wind, w.windKt, 0, Settings.MaxWindKt, 1, v => s.weather = s.weather.With(windKt: v));
            Bar("Wind from: " + Compass(w.windFromDeg), w.windFromDeg, 0, 350, 10, v => s.weather = s.weather.With(windFromDeg: v));
            Bar("Turbulence: " + Words(w.turbulence, "light", "light to moderate", "moderate", "severe"), w.turbulence, 0, 1, 0.05, v => s.weather = s.weather.With(turbulence: v));
            e.Add(Tap("Back", () => page = Page.Settings));
        }

        private static string Hour(double h) => Hud.F("{0}:{1:00}", (int)h, Math.Round((h % 1) * 60));

        /// <summary>330 as "330° NW": north is 360 in aviation, never 000.</summary>
        private static string Compass(double deg)
        {
            string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int d = M.FloorMod((int)Math.Round(deg), 360);
            return Hud.F("{0:000}° {1}", d == 0 ? 360 : d, names[(int)Math.Round(d / 45.0) % 8]);
        }

        /// <summary>What the wind means for a take-off or landing: the runway points due north.</summary>
        private string RunwayWind(Weather w)
        {
            if (w.windKt < 0.5) return "No wind on the runway. The weather changes at once, and this flight carries on in it.";
            var (ahead, right) = w.OnRunway();
            string Kt(double v) => settings.Metric ? Hud.F("{0:0} km/h", Math.Abs(v) * Hud.KmhPerKt) : Hud.F("{0:0} kt", Math.Abs(v));
            string along = Math.Abs(ahead) < 0.5 ? "no headwind" : (ahead > 0 ? "headwind " : "tailwind ") + Kt(ahead);
            string across = Math.Abs(right) < 0.5 ? "no crosswind" : "crosswind " + Kt(right) + " from the " + (right > 0 ? "right" : "left");
            return "On the runway: " + along + ", " + across + ". The wind is stronger higher up.";
        }

        private string UpdateText()
        {
            var u = app.update;
            switch (u.state)
            {
                case UpdateState.Checking: return "Checking for a newer version…";
                case UpdateState.Off: return "The update check is off (Settings).";
                case UpdateState.UpToDate: return "This is the newest version.";
                case UpdateState.Available: return u.name + " is out: tap Download, then open the file to install it.";
                default: return u.reason;
            }
        }

        // ---- Drawing -----------------------------------------------------------------------------------

        public void Draw(Brush b)
        {
            unit = app.controls.unit;
            float width = Screen.width, height = Screen.height, margin = app.controls.margin, text = unit * 0.85f;
            var t = session.now;
            var challenge = session.challenge;
            var spec = session.sim.spec;
            b.width = unit * 0.06f;
            b.Box(new Rect(0, 0, width, height), Hud.Rgb(8, 14, 24, 176));
            bool done = challenge != null && challenge.finished;
            string title = page != Page.Main ? page.ToString().ToUpperInvariant() : done ? result
                : t.crashed && challenge != null && challenge.yours <= 0 ? "SHOT DOWN" : t.crashed ? "CRASHED: " + t.crashReason : "PAUSED";
            b.Text(title, width / 2, margin + unit * 1.6f, text * 1.3f, page != Page.Main ? Hud.White : done ? Hud.Gold : t.crashed ? Hud.Red : Hud.White);

            var fresh = Entries();
            if (held != null)
            {
                // The bar under the finger is a new one every frame, with the same place on the page.
                int i = entries.IndexOf(held);
                if (i >= 0 && i < fresh.Count) held = fresh[i];
            }
            entries = fresh;
            float colW = Mathf.Min(width * 0.42f, unit * 26f), gap = unit * 0.35f;
            int rows = (entries.Count + 1) / 2;
            // As tall as the screen allows, up to a comfortable thumb's height; the last three lines of text need 3.6 units under them.
            float rowH = Mathf.Min(unit * 2.7f, (height - margin * 2 - unit * 6.6f) / rows - gap);
            float left = (width - (colW * 2 + gap)) / 2, top = margin + unit * 3f;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var r = e.rect = new Rect(left + i / rows * (colW + gap), top + i % rows * (rowH + gap), colW, rowH);
                b.Plate(r, unit * 0.4f, e.highlight ? Hud.Rgb(90, 64, 10, 190) : Hud.Rgb(30, 42, 54, 178));
                if (e.share != null)
                {
                    // The filled part, and a grip at its end: this one is dragged, not tapped.
                    float inset = rowH * 0.3f, end = r.xMin + inset + (r.width - 2 * inset) * (float)e.share.Value;
                    b.Plate(Rect.MinMaxRect(r.xMin, r.yMin, end, r.yMax), unit * 0.4f, Hud.Rgb(62, 90, 108, 190));
                    // In two halves, clear of the words between them.
                    b.Box(Rect.MinMaxRect(end - unit * 0.12f, r.yMin, end + unit * 0.12f, r.yMin + rowH * 0.22f), Hud.White);
                    b.Box(Rect.MinMaxRect(end - unit * 0.12f, r.yMax - rowH * 0.22f, end + unit * 0.12f, r.yMax), Hud.White);
                }
                b.ink = e.highlight ? Hud.Amber : Hud.Rgb(226, 232, 236, 110);
                b.PlateEdge(r, unit * 0.4f);
                float size = Mathf.Min(text * 0.95f, text * 0.95f * (colW - unit) / Mathf.Max(b.Measure(e.label, text * 0.95f), 1f));
                b.Text(e.label, r.center.x, r.center.y + size * 0.35f, size, e.highlight ? Hud.Amber : Hud.White);
            }
            b.ink = Hud.White;

            string note = page == Page.Challenges ? "Both are flown in the F-22, in still, fair weather. Your best times are kept on this device."
                : page == Page.Environment ? (challenge != null ? "The challenges are always flown in still, fair weather; this is for your other flights." : RunwayWind(settings.weather))
                : page == Page.Settings ? "Lower graphics draw fewer trees, softer clouds and a smaller picture; the HUD stays sharp."
                : page == Page.Achievements ? "The gold ones are yours. A speed or height has to be passed on the way up; starting beyond it doesn't count."
                : page == Page.Aircraft ? spec.name + ": " + spec.description
                : challenge != null ? Challenge.How(challenge.kind)
                : Application.isMobilePlatform ? "Tilt to fly · drag the picture to move the camera · Back again to quit."
                : "Arrows fly · W S throttle · A D rudder · G gear · F flaps · B brake · X speed brake · V view · Space fire · Esc menu";
            void Small(string s, float y, Color32 c)
            {
                float size = text * 0.7f, wide = b.Measure(s, size);
                b.Text(s, width / 2, y, wide > width - 2 * margin ? size * (width - 2 * margin) / wide : size, c);
            }
            // What the flight just ended earned, which the notices may not have had time to say.
            bool news = page == Page.Main && app.wonNow.Count > 0 && (done || t.crashed);
            if (news) note = (app.wonNow.Count == 1 ? "New achievement: " : "New achievements: ") + string.Join(", ", app.wonNow.ConvertAll(Achievements.Label));
            Small(note, Mathf.Min(top + rows * (rowH + gap) + unit, height - margin - unit * 2.4f), news ? Hud.Gold : Hud.White);
            Small(UpdateText(), height - margin - unit * 1.1f, app.update.state == UpdateState.Available ? Hud.Amber : Hud.Caption);
            Small(spec.name + " · version " + Application.version, height - margin, Hud.Caption);
        }
    }
}
