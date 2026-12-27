# For agents and developers

Never Exceed: Full Envelope rebuilt in Unity, the same flight simulation as
[full-envelope](https://github.com/Blueangelman36/full-envelope) (Kotlin, OpenGL ES), ported to C#, with new
graphics. The README is for the person who flies it; this file is for whoever changes it.

## Rules

- **The simulation is a port, not a rewrite.** `Scripts/Sim` follows the original file by file and is held to it by
  `Tests/Sim/Parity.cs`: recorded flights from the original must end within 5 cm after
  36 seconds (when ported they were within 0.0001 mm). If you want to
  change how something flies, change the original first, record again (`tools/export`), then port it. If you change it only here, say so in the README.
- `Scripts/Sim` uses no Unity at all (its asmdef forbids it), so its checks run anywhere in two seconds. Keep it so.
- **C# 9** everywhere: that is what Unity compiles.
- **Unity 6000.0** (long-term support), as `ProjectVersion.txt` says. It can't go back to an older version by editing that file: assets saved by a newer one don't
  build. Delete `Made/` and `UniversalRenderPipelineGlobalSettings.asset` and run the setup, which makes them again.
- Never rename aircraft ids (`asf`, `swb`, `fwb`, `m3r`, `m3b`, `hb`, `rp`), `ChallengeKind`, `TrafficMode`, `Achievement` or the
  keys in `Settings.cs`: they are saved on people's phones.
- Never change the application id in `ProjectSetup.cs`. A phone would take the next version for another app.
- The game was renamed from Full Envelope after build 3. Only what people see changed: the application id, the namespaces, the folders, the signing key's
  file and the repository keep the old name on purpose. `productName` is also where Windows keeps the settings, so changing it again resets them there.
- The repository is public. No keys, passwords or personal details, in files or in commits.
- **Content**: original art and code. The aircraft are called by their real names (the owner's decision, 2026-12-27; before that they were described by class,
  as comments and file names still do). Real Air Force markings on the models are wanted, but never NASA's name or logo (the owner's decision, 2026-12-27); no agency logos
  on the icon, in menus or on releases. It should look like a simulator, not a game: muted colours, green only on the head-up display.
- Challenges are flown in `Weather.Still`, or best times would mean nothing.
- The README says what is **not** verified. Keep that list true.

## Where things are

| Folder | What |
|---|---|
| `Assets/FullEnvelope/Scripts/Sim` | Flight model, atmosphere, weather, terrain heights, traffic, challenges |
| `Assets/FullEnvelope/Scripts/Game` | Everything Unity: `App` (start here), `Session`, `Stage` (draws a frame), `CameraRig`, `Controls`, `Hud`, `Menu`, `Sound` (plays) and `Voices` (makes the samples) |
| `Assets/FullEnvelope/Shaders` | `Core.hlsl` is shared by all of them |
| `Assets/FullEnvelope/Editor` | `ProjectSetup` makes every asset in `Made/`, the scene and the player settings; `Builds` |
| `Assets/FullEnvelope/Made` | Made by `ProjectSetup`. Don't edit by hand: change the script and run it (menu: Never Exceed, Set up the project) |
| `Assets/FullEnvelope/Resources/Models` | The aircraft and buildings, made by `tools/models` (layout in its `Export.kt`, read by `ModelFile.cs`). `<id>-far` is the same aircraft with fewer triangles. Don't edit by hand |
| `tools/models` | The Kotlin that builds the models, over the original's classes at a fixed commit. `ModelKit.kt` has what they share, `Carve.kt` cuts the openings, `OpenEdges.kt` refuses gaps. `CockpitFighter.kt` is the stealth fighter's cockpit |
| `tools/export` | Records the original's flights for `Golden` |
| `Assets/FullEnvelope/Tests` | `Sim` runs with and without Unity; `Golden` holds the recorded flights |

## How it draws, in short

- **Axes.** The simulation: x north or forward, y east or right, z down. Unity: x east, y up, z north. `Axes.cs`
  converts. One is right-handed and one left-handed: turns change sign.
- **The camera stays at the origin** and everything is placed from it every frame, from doubles. That is why nothing
  shakes 500 km out. A script that expects world positions in `transform.position` will be wrong.
- **Aircraft** (`AircraftView.cs`): one mesh a part, swapped for the far copy by distance (`FineWithin`, set for each graphics level in `Stage.Quality`). Both copies must have
  the same parts in the same order. A vertex colour's alpha is its gloss: 0 a lamp, 0.25 to 0.35 painted skin with panel joints, above 0.9 glass.
- **The ground** (`Ground.cs`, `Terrain.shader`): nested grids; heights are computed in the vertex shader by
  `TerrainHeight.hlsl`, which must give what `Terrain.cs` gives, because the wheels stand on the latter.
- **`Woods.cs` follows `GroundColour.hlsl`**: real trees stand where the shader paints woods. Change both.
- **Sky** (`SkyLight.cs`, `AirTables.shader`): the air's scattering worked out into small tables, then read by
  everything that fades with distance. `SkyLight.Through` repeats `Scatter.hlsl` on the CPU for the sun's colour.
- **Clouds** (`CloudField.cs`, `CloudsFeature.cs`, `Clouds.shader`): a map of a 32 km square, given depth by marching through it.
  Storms stand where the simulation's updraughts are (`Storms.All`).
- **The stealth fighter's cockpit** is in two places that must agree: the solid things in `CockpitFighter.kt`, and what is alive on its screens (and the stick
  and throttles, which move) in the `asf` plan in `Instruments.cs`. Its shading is baked in, and pieces the pilot can't see are left out, so a view from
  another place in it shows holes.
- **Sound**: `Voices.cs` computes every sound and uses no Unity; no recordings, please. `Sound.Update` calls `Play(name, loud, pitch, pan)` each frame for
  everything that should be heard; what isn't asked for fades out. Warnings are the ones the HUD shows (`Hud.WarningsNow`).
- **Achievements** (`Achievements.cs` in `Sim`) only watch the flight; `App.Earn` tells of them and keeps them. A flight flown by a script
  (`-try`, `-shots`) keeps none, and no best times either. They are not in the original.
- Colours carried over from the original were chosen on screen and go through `Paint()` in shaders.

## Checking a change

```powershell
powershell -ExecutionPolicy Bypass -File tools\test.ps1
```

runs everything: the simulation alone, then inside Unity, then the Windows build flown by a script (`Tryout.cs`, `-try`). Build first,
or that last part tests an old copy. It listens to itself (`Ear` in `Tryout.cs`) but plays nothing aloud. The project must not be open in the editor meanwhile.
GitHub runs only the first half, since Unity's free licence can't be used there.

For anything that shows, build for Windows (`tools\build.ps1`) and **look at it**:

```powershell
.\Build\Windows\NeverExceed.exe -shots tools\shots.txt -out Shots -screen-width 1600 -screen-height 740
```

takes the pictures listed in `tools/shots.txt` (what the words mean: `Shots.cs`) and writes frame times in its log.
A Windows PC is not a phone: frame times there only compare one change with another.

### Changing an aircraft's shape

```powershell
powershell -ExecutionPolicy Bypass -File tools\models\models.ps1 -Source C:\path\to\full-envelope
```

builds every model in about 30 seconds (it needs Android Studio, and only reads the original's clone). It prints how much of each aircraft shows
the inside of its skin, and fails above 0.08 %; what is left below that is the thin rims seen edge on. That check finds holes, not things
that stick out through the skin, so look too: in a list for `-shots`, `aim=x,y,z` turns the camera round a point of
the aircraft, without instruments, and `zoom=.06` goes right up to it.

## Shipping

`tools\build.ps1 -For Android -Publish`, on the owner's PC, with the owner's key and password. Raise `Number` in
`ProjectSetup.cs` first and run the setup: it is the version code, the last figure of the version, and the release's tag
(`build-<number>`), which the app's update check compares. Never publish a debug-signed or unsigned build.
