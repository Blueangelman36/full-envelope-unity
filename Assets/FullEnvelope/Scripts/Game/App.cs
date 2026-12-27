using System;
using System.Collections.Generic;
using FullEnvelope.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace FullEnvelope.Game
{
    /// <summary>The one component in the scene: makes everything else, and steps it every frame.</summary>
    public sealed class App : MonoBehaviour
    {
        public Session session { get; private set; }
        public CameraRig rig { get; private set; }
        public Stage stage { get; private set; }
        public Controls controls { get; private set; }
        public Hud hud { get; private set; }
        public Menu menu { get; private set; }
        public Sound sound { get; private set; }
        public UpdateStatus update = UpdateStatus.Of(UpdateState.Off);

        /// <summary>Set by the picture-taker, which steps the flight itself.</summary>
        public static bool Posed;

        private VisualElement screen;
        private Brush brush;
        public Sights sights { get; private set; }
        private bool crashShown, announced;
        private float finishedAt = -1f, rateFrom;
        /// <summary>The achievements earned so far, on any flight, and those that this flight added.</summary>
        public readonly HashSet<Achievement> won = new HashSet<Achievement>();
        public readonly List<Achievement> wonNow = new List<Achievement>();
        private readonly Achievements achievements = new Achievements();
        /// <summary>Flown by a script: nothing it does goes into the player's records.</summary>
        private bool scripted;
        private int rateFrames;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = Application.isMobilePlatform ? 0 : 1;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            var kit = RenderKit.Get;
            Posed = false;
            session = new Session(Settings.Load());
            rig = new CameraRig();
            rig.Restart(session.sim);
            stage = new Stage(kit, transform);
            controls = new Controls(this);
            hud = new Hud(this);
            menu = new Menu(this);
            sound = new Sound(this, stage.camera.gameObject, transform);
            session.Restarted += () => { rig.Restart(session.sim); stage.Restart(); crashShown = false; finishedAt = -1f; sound.Restart(); achievements.Restart(); wonNow.Clear(); hud.Restart(); };
            session.ChangedSeats += () => { stage.ChangeSeats(); sound.Dropped(); };

            brush = new Brush(kit.font);
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = kit.panel;
            screen = new VisualElement { pickingMode = PickingMode.Ignore };
            screen.StretchToParentSize();
            screen.generateVisualContent += c =>
            {
                if (sights == null || Shots.Bare) return;
                brush.Begin(c);
                // The menu needs the whole screen; the instruments behind it would only clutter it.
                if (session.paused) menu.Draw(brush); else hud.Draw(brush, sights);
            };
            document.rootVisualElement.Add(screen);
            scripted = Shots.Asked(this) || Tryout.Asked(this);
            if (scripted) return;
            foreach (var a in Achievements.All) if (Settings.Has(a)) won.Add(a);
            if (session.settings.checkForUpdates) CheckForUpdates();
        }

        public void CheckForUpdates() => StartCoroutine(UpdateCheck.Check(u =>
        {
            update = u;
            if (u.state != UpdateState.Available || announced) return;
            announced = true;
            hud.banner = u.name + " is out · MENU to download it";
            hud.bannerUntil = Time.unscaledTime + 8f;
        }));

        private void Update()
        {
            if (Posed) return;
            controls.Read(Time.unscaledDeltaTime);
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);
            Frame(dt);
            AfterFlight();
            sound.Update(dt);
            rateFrames++;
            float now = Time.unscaledTime;
            if (now - rateFrom > 0.5f) { hud.frameRate = rateFrames / (now - rateFrom); rateFrames = 0; rateFrom = now; }
        }

        /// <summary>The menu comes up by itself after a crash, and a moment after a challenge is finished.</summary>
        private void AfterFlight()
        {
            if (!session.paused) foreach (var a in achievements.Watch(session.now, session.sim.spec, session.challenge)) Earn(a);
            if (session.now.crashed && !crashShown) { crashShown = true; menu.Open(); }
            var c = session.challenge;
            if (c == null || !c.finished) return;
            if (finishedAt < 0) { finishedAt = Time.unscaledTime; menu.result = Record(c); }
            else if (finishedAt < float.MaxValue && Time.unscaledTime - finishedAt > 2.5f)
            {
                finishedAt = float.MaxValue;
                if (!session.paused) menu.Open();
            }
        }

        /// <summary>The first time an achievement is earned: says so and keeps it.</summary>
        public void Earn(Achievement a)
        {
            if (!won.Add(a)) return;
            wonNow.Add(a);
            hud.Earned(a);
            // The end of a challenge has a sound of its own.
            if (session.challenge == null || !session.challenge.finished) sound.Earned();
            if (!scripted) Settings.Keep(a);
        }

        /// <summary>Keeps the time if it is the best so far; what to say about it.</summary>
        private string Record(ChallengeState c)
        {
            // To a tenth, as it is shown, so that a "new best" is never the same figure.
            double time = Math.Round(c.clockS * 10.0) / 10.0;
            var best = Settings.Best(c.kind);
            bool better = best == null || time < best;
            if (better && !scripted) Settings.KeepBest(c.kind, time);
            return Challenge.Label(c.kind).ToUpperInvariant() + ": " + Hud.Clock(time) + (best == null ? "" : better ? " · A NEW BEST" : " · BEST " + Hud.Clock(best.Value));
        }

        /// <summary>For taking pictures: opens the menu at a page, or closes it.</summary>
        public void Menu(string page)
        {
            if (page == null) session.paused = false;
            else menu.Open((Page)Enum.Parse(typeof(Page), page));
        }

        public void Frame(double dt)
        {
            session.Step(dt);
            stage.Draw(session, rig, dt);
            sights = new Sights(stage.shot, (double)Screen.width / Screen.height, session.now, session.sim.spec, rig.view == CameraView.Cockpit, rig.Head, session.others, session.challenge);
            screen.MarkDirtyRepaint();
        }

        private void OnApplicationPause(bool away)
        {
            // A phone call shouldn't fly the aircraft into the ground. The scripted flight goes on without the window in front.
            if (away && session != null && !Posed && GetComponent<Tryout>() == null) { if (!session.paused) menu.Open(); PlayerPrefs.Save(); }
        }
    }
}
