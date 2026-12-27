# Never Exceed

A flight simulator about flying high-performance jets through their whole flight envelope: from a standstill on
the runway to beyond Mach 3, and from the ground to the edge of space. The name is the red line on an airspeed dial: the speed never to exceed.

It is [Full Envelope](https://github.com/Blueangelman36/full-envelope), an Android app written straight on OpenGL ES, rebuilt in
**Unity 6** for better graphics. It flies exactly the same; it looks different. Up to version 0.1.3 it was called Full Envelope too, and this
repository and the code still use that name.

![The F-22 above the clouds](docs/clouds.jpg)

| | |
|---|---|
| ![Low over the fields](docs/low.jpg) | ![The mountains](docs/mountains.jpg) |
| ![Evening at height](docs/evening.jpg) | ![In the F-22's cockpit](docs/cockpit.jpg) |
| ![The F-22](docs/fighter.jpg) | ![The B-52](docs/bomber.jpg) |
| ![The B-1B on the runway](docs/runway.jpg) | |

*Pictures taken by the app itself, on a Windows laptop, at the High setting.*

**Status: fourth version** (2026-12-27): the new name, achievements, the aircraft called by their real names, and no more space agency's markings on two of them. The third brought sound and a new cockpit for the
stealth fighter; the second new aircraft models, more natural ground, and the mountain run fixed. This one has been checked on Windows only, and its sound by measurement, not by ear: see [What is not verified](#what-is-not-verified).

## What is new compared with the original

| | Original | Here |
|---|---|---|
| Sky and haze | Colours blended by hand for six times of day | Light followed through air, dust and ozone, for any height and time: blue hills, red dusk and the thin blue line from the edge of space come out by themselves |
| Clouds | Flat pictures that face you | Clouds with real depth, lit from the side the sun is on. You can fly round, into and out of them |
| Trees | Painted on the ground | Real trees near by (within 1.8 km at High) that cast shadows, where the ground is painted as wood or hedge |
| Shadows | The aircraft's own | Everything's: aircraft, trees, buildings, clouds |
| Aircraft | 10,000 to 32,000 triangles each | Built again at 50,000 to 105,000: rounder, with real wheel bays, doors, intakes, nozzles and crew, bevelled panel joints, and metal and glass that reflect the sky. A lighter copy of each is drawn far off, and on Low |
| Ground | Grid down to 8 m | Grid down to 4 m; fields of uneven shape with crop rows, tramlines and margins; wet tarmac in rain |
| Picture | | Bloom, film-like tones, and an exposure that adapts when you fly out of a cloud |
| Sound | None | Engines, afterburner, wind, wheels, gun, rain and thunder, the cockpit's warnings, and a sonic boom when you are passed faster than sound |
| Achievements | None | Twelve, for speed, height, landings, the drop and the challenges |
| Where it runs | Android | Android, and Windows with a keyboard, mouse or gamepad |

What the original still does better: it is tiny (0.3 MB), and it asks far less of a phone.

## Install it (easiest way)

**On an Android phone** (Android 8 or newer, 64-bit):

1. On the phone, open the [Releases page](https://github.com/Blueangelman36/full-envelope-unity/releases) in the browser.
2. Under the newest build, tap the file that ends in `.apk`, then open it from the downloads.
3. The phone asks whether the browser may install apps: allow it, go back, and tap **Install**.

This is a different app
from the original Full Envelope; you can have both, and neither touches the other's settings.

## Build it yourself

You need a Windows PC, about 20 GB of space, and [Git](https://git-scm.com). All commands go into **PowerShell**.

### Get the project and Unity

1. In PowerShell:
   ```powershell
   git clone https://github.com/Blueangelman36/full-envelope-unity.git C:\Projects\plane-app-unity
   ```
2. Install [Unity Hub](https://unity.com/download), open it, and sign in with a free Unity account (Personal licence).
3. In **Unity Hub**: **Installs → Install Editor**, and pick **6000.0.85f2** (Unity 6, long-term support; it may be under *Archive*).
   Tick **Android Build Support** with both items under it, **OpenJDK** and **Android SDK & NDK Tools**.

### Run it on Windows

1. In PowerShell (the first time takes several minutes):
   ```powershell
   powershell -ExecutionPolicy Bypass -File C:\Projects\plane-app-unity\tools\build.ps1 -For Windows
   ```
2. Then:
   ```powershell
   C:\Projects\plane-app-unity\Build\Windows\NeverExceed.exe
   ```

### Build the Android app

1. The Android parts must be in **6000.0.85f2** itself, not in another version of Unity. If they are missing: **Unity Hub → Installs →** the gear on
   6000.0.85f2 **→ Add modules**, and tick the three named above.
2. Once, ever, make the key the app is signed with. It asks you to choose a password, and puts the key in your Documents
   folder, never in the project. Back up both: without them no installed copy can ever be updated.
   ```powershell
   powershell -ExecutionPolicy Bypass -File C:\Projects\plane-app-unity\tools\make-signing-key.ps1
   ```
3. Build. It asks for that password, then takes about 10 minutes and shows how long it has been at it:
   ```powershell
   powershell -ExecutionPolicy Bypass -File C:\Projects\plane-app-unity\tools\build.ps1 -For Android
   ```
   The app is then at `Build\Android\never-exceed.apk`. Add `-Publish` to also put it on the Releases page (the repository's owner only).

## How to fly

Hold the phone in landscape **like a steering wheel**: turn it to roll, tip the top edge away to lower the nose, towards you to raise it.
However you hold it when a flight starts counts as the centre. Prefer thumbs? **MENU → Settings → Controls** gives you a touch stick on the right half of the screen.

| | Phone | Windows keyboard | Gamepad |
|---|---|---|---|
| Pitch and roll | tilt, or touch stick | arrow keys (down pulls up) | left stick |
| Rudder | by itself | A, D | shoulder buttons |
| Throttle | slider on the left | W, S, or the slider | triggers |
| Gear, flaps | **GEAR**, **FLAPS** | G, F | X, d-pad down |
| Wheel brakes, speed brake | **BRAKE**, **SPD BRK** | B, X | B, d-pad up |
| Change camera | the button named after the view | V | Y |
| Move the camera | drag; pinch to zoom; double-tap resets | drag; wheel; double-click | |
| Drop the X-15 | **DROP** | R | d-pad right |
| Fire (dogfight) | **FIRE** | Space | A |
| Menu | **MENU** or Back | Esc | Start |

- **Take off**: release the **BRAKE**, throttle to the top (orange is afterburner), and at about 155 knots in the fighter raise the nose
  about 10°. Then **GEAR** and **FLAPS** up.
- **Land**: **MENU → Final approach** practises just that. Gear and flaps down, about 150 knots, aim for the near end of the
  runway, ease the nose up just before touchdown, throttle to idle, **BRAKE**.
- **Find the airport**: everything in light blue is about the airport. The arrow at the top says which way to turn, the number how far it is.
- The controls won't let you pull past the aircraft's g limit or its stall.
- **Sound**: **MENU → Settings → Sound** goes from full to medium, quiet and off.

**The aircraft** (MENU → Aircraft): the F-22 Raptor, a stealth fighter; the B-1B Lancer, a bomber whose wings sweep; the B-2 Spirit, a flying
wing; the SR-71 Blackbird, a Mach 3 reconnaissance jet; the XB-70 Valkyrie, a Mach 3 bomber with folding wingtips; the B-52H Stratofortress; and the X-15, a
rocket plane that drops from under the B-52's wing.
**Challenges**: a mountain course through 16 rings, and a dogfight against three opponents. **Environment**: the time of day,
cloud, rain, thunderstorms, wind and turbulence.

**Achievements** (MENU → Achievements): twelve, kept on the device. The page shows how to earn each, and yours in gold.

| | |
|---|---|
| Sound barrier, Three times sound, Hypersonic | pass Mach 1, 3 and 5 |
| Dark sky, Astronaut wings | climb past 70,000 ft, and past 50 miles (264,000 ft) |
| Back on the ground, Soft touch | land on the runway and stop; the same, touching down at under 150 ft/min |
| No engine, no problem | land the X-15 and stop |
| Let go | drop the X-15 from the B-52 |
| Through the mountains, Every ring | finish the mountain run; finish it without missing a ring |
| Three down | win the dogfight |

A speed or height counts when you pass it on the way up. Some flights start beyond one already, and that alone earns nothing.

The [original's README](https://github.com/Blueangelman36/full-envelope#how-to-fly) describes each aircraft, start point and
challenge in full, and all of it holds here.

## How it works (simple breakdown)

- **Physics** (`Assets/FullEnvelope/Scripts/Sim`): the original's flight model, ported line by line to C#: a rigid body
  stepped 240 times a second, the 1976 standard atmosphere, lift and drag that change with Mach number, engines,
  sprung landing gear, wind and turbulence. No Unity in it, so it is tested by itself.
- **Pictures** (`Scripts/Game`, `Shaders`): Unity's Universal Render Pipeline with shaders of its own for ground, sky, clouds, trees and aircraft. The
  only things loaded are the models and a block of noise; every colour and pattern is computed.
- **Sound** (`Voices.cs`, `Sound.cs`): there are no recordings. All 32 sounds are computed in the first seconds after the app opens, then mixed by what the
  aircraft does: throttle, airspeed, height, load, wheels. From outside, sound takes its time to reach you, and its pitch falls as the aircraft passes.
- **Models** (`Resources/Models`): built by the code in `tools/models`, part by part, so flaps, gear and wings move. They started as the original's, whose
  measurements they keep. While building them it looks at each from 60 sides, with the wheels up, down and the controls moved, and refuses one with a gap in its skin.
- **Updates**: when it opens, the app reads this repository's public Releases list and says if there is a newer build. That is the
  only thing it uses the internet for, and Settings can turn it off.
- **Cost**: $0. Unity Personal is free for a hobby project (its terms set an income limit).

[AGENTS.md](AGENTS.md) has the details for changing it.

## What the tests check

`tools\test.ps1` runs all of it on this computer:

- **The simulation by itself** (137 checks, about 2 seconds, also on GitHub at every push): recorded flights from the original must come out within
  5 cm after 36 seconds, ground heights, traffic and challenges must match the original's, and the aircraft must take off, reach their speeds,
  pull to their g limits and no further, fly hands off, and land the way they should. Achievements must come for what was flown, once, and not for a crash, a hop or a flight
  that starts beyond the mark.
- **The same inside Unity**, plus: every aircraft has its model and a lighter copy with the same parts, the update check decides correctly, an achievement is kept, and every sound
  is clean: loud enough, never distorted, and without a click where a loop joins.
- **The real app, flown by a script** (`NeverExceed.exe -try`, about a minute): takes off with the keyboard, rolls, uses the mouse on buttons,
  throttle and menus, changes settings, flies all seven aircraft, starts and leaves the dogfight,
  goes through the mountain run's rings to the end, checking that the marker moves on to the next one each time, and drops the X-15, checking what both earn. It measures what would come out of the speaker (and
  stays silent itself): louder with the throttle, silent when paused, the shaker at the stall, a boom after a supersonic pass, a thump at touchdown.

Pictures are checked by eye: `NeverExceed.exe -shots tools\shots.txt -out Shots` takes a set.

## What is not verified

- **Nobody has listened to the sound yet.** It was made and checked by measuring it. How it sounds, on a phone's small speaker above all, is for ears to judge.
- **This version hasn't been flown on a phone.** The first one was, by the owner: it worked and was smooth. The models since then have several times the triangles;
  on a laptop with a GeForce GTX 1650 Ti a frame takes 5 to 6 ms at High, about 4 at Medium and 3 to 5 at Low. The stealth fighter's new cockpit is the slowest
  view, 7 ms at High.
- **Phones of other makes and sizes**, their notches among them, are untried.
- **Winning the dogfight and landing the X-15** earn their achievements in the simulation's checks; nobody has done either in the app itself to see.
- **Gamepads** are written for but none was plugged in.
- The aircraft are built from public figures for their class. They fly plausibly; they are not data from any manufacturer. Names and markings say which
  aircraft is meant: nobody who makes or flies the real ones made, approved or endorses this.

## Troubleshooting

| Problem | What to do |
|---|---|
| It stutters | **MENU → Settings → Graphics**: Medium, then Low. **Frame rate: shown** tells you what it does. |
| The phone says the app wasn't installed | An older copy signed with another key is there. Uninstall that first (its settings go with it). It doesn't clash with the original Full Envelope: they are two apps. |
| No sound | **MENU → Settings → Sound**, then the phone's *media* volume (not the ringer's). |
| "No tilt sensor" | Switch to the touch stick in Settings. |
| Unity says the project is already open | Close the editor before running anything in `tools`. |
| `Unity's Android modules aren't installed yet` | [Build the Android app](#build-the-android-app), step 1. |
| A script "cannot be loaded because running scripts is disabled" | Start it as shown, with `powershell -ExecutionPolicy Bypass -File`. |

## Licence

[MIT](LICENSE), like the original. Unity itself is not included and has its own terms.
