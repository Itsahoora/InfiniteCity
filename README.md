# INFINITE CITY

[![Build & Release Windows .exe](https://github.com/Itsahoora/InfiniteCity/actions/workflows/build-release.yml/badge.svg)](https://github.com/Itsahoora/InfiniteCity/actions/workflows/build-release.yml)

A procedurally generated, effectively infinite, explorable 3D city for Windows.
Built with **Godot 4.8 (.NET)**, **C# / .NET 10**, and **Forward+ (Vulkan)**.
Every piece of the world — roads, districts, buildings, bridges, props, sky — is
generated mathematically from a world seed at runtime. The project contains
**no external assets**: all meshes, materials and textures are code- and
shader-generated.

---

## 1. Project overview

Infinite City generates a coherent metropolitan grid as you explore:

- **Deterministic**: the same seed always produces the same world, on any chunk,
  in any order, on any thread.
- **Infinite**: chunk streaming (128 m chunks) with a floating-origin system
  keeps the world walkable/flyable without precision loss.
- **Alive**: day/night cycle, dynamic weather with wet reflective roads,
  traffic that obeys lights, thousands of shader-driven lit windows at night.

## 2. Features

**World generation**
- Warped-grid road network: irregularly spaced avenues + per-superblock
  stochastic street subdivision with staggered T-junctions
- Six districts (downtown, commercial, residential, industrial, park, water)
  with gradual transitions; downtown cores repeat ~every 1.6 km
- Building footprints: rectangular, L-, U-shapes, tower-on-podium, stepped
  setbacks, industrial sets; per-district palettes and height fields
- Rooftop details (stairwells, AC units, water tanks, antennas with red
  aviation beacons), storefront ground floors, balconies
- Sidewalks with curbs (walkable ramps), lane markings, crosswalks, stop lines
- Street furniture: lamps (real capped point-light pool at night), trees with
  wind sway, benches, hydrants, bus shelters, fountains, park paths
- Parked cars, deterministic per-lane placement
- Rivers/lakes with carved riverbeds; roads over water become bridges with
  decks, railings and pillars — seamless across chunk borders
- Traffic lights (poles + live state dots), emissive street lamps, 16-bit
  per-building facade seeds

**Simulation**
- 60 TPS fixed-step simulation: lane-based traffic (following distance,
  traffic-light phases, bezier turn arcs), day/night (24-min cycle),
  weather (clear/rain/auto with wetness accumulation)

**Rendering**
- Shader-driven facades: window grids in local box space (never clipped at
  corners), deterministic interior lighting, distance-faded to a stable
  average so the night skyline glows without shimmer
- Procedural sky: gradient, sun disc/glow, moon, stars, drifting fbm clouds
- Rain particles, puddle + roughness changes, fog/aerial perspective, ACES
  tonemapping, glow, SSAO, cascaded shadows
- Three LOD levels: full detail + collision (near), reduced props (mid),
  merged impostor chunks with baked window-glow (far ring)

**Application**
- Main menu with animated procedural background, seed entry, recent worlds
- Non-blocking loading screen with real progress
- Pause menu: resume, settings, teleport-to-coordinates, regenerate world,
  world info, quit
- Settings (persisted as JSON in `user://`): seed, view distance, presets
  (Low/Medium/High/Ultra, overridable), MSAA/TAA/FXAA, shadows, SSAO, glow,
  render scale, vsync, FPS cap, fullscreen, time of day, traffic density,
  weather mode + intensity, mouse sensitivity/FOV/invert-Y/fly speed
- F3 performance overlay: FPS/avg/1% low, frame-time graph, draw calls,
  primitives, streaming stats, RAM/VRAM (marked `n/a` when unavailable),
  world info, measured sim TPS
- F12 screenshots (timestamped PNG in `user://screenshots`), F11 UI toggle,
  F1 help

## 3. Architecture

```
src/
  GameApp.cs                  root orchestrator + state machine + input
  Core/      AppSettings.cs   persisted settings, graphics presets
             InputActions.cs  programmatic input map registration
  MathX/     Hash64.cs        SplitMix64 hashing (never GetHashCode())
             Rng.cs           deterministic seeded random streams
             MathUtil.cs
  Gen/       WorldMaps.cs     noise fields: water, districts, density, height
             WorldStructure.cs avenue/street/block pure-function API
             District.cs      district parameter tables
             ChunkGen.cs      the 13-stage pipeline (pure, thread-safe)
             BlockGen.cs      blocks: slabs, lots, buildings, parks, furniture
             BuildingGen.cs   footprints, box compositions, roof details
             PropGen.cs       parked cars, traffic-light poles
             MeshBuilder.cs   mesh accumulator (self-calibrated winding)
             ChunkResult.cs   immutable generation results
  Stream/    ChunkScheduler.cs priority queue, workers, cancellation, stats
             ChunkStreamer.cs  main-thread integration, LODs, collision
                               budget, lamp-light pool, floating origin
  Render/    MaterialLib.cs    shared materials + global shader parameters
             MeshFactory.cs    MeshData->ArrayMesh, MultiMesh, asset meshes
  Sim/       DayNightCycle.cs  sun/moon, sky uniforms, fog/ambient
             WeatherSystem.cs  rain state machine + particles + wetness
             TrafficSystem.cs  vehicles, lights, rendering
  Player/    PlayerController.cs walking + free flight
  UI/        UiTheme.cs MainMenu.cs LoadingScreen.cs Hud.cs PauseMenu.cs
             SettingsPanel.cs PerfOverlay.cs ScreenshotUtil.cs
  Tests/     SelfTest.cs     20-check automated suite (`--selftest`)
shaders/    12 .gdshader files (sky, building, surfaces, water, ...)
```

Key decisions:

- **Generation is pure C#**: `ChunkGen.Generate()` touches no SceneTree
  objects. Workers only compute doubles/integers and fill plain arrays;
  integration happens on the main thread inside a time budget (2.5 ms while
  playing, 12 ms while loading).
- **Global coordinates rule**: every feature derives from `(seed, integer grid
  indices)`. Avenue lines are pure functions of their index; streets are pure
  functions of `(strip, row)`; lots hash their quantized min corner. Neighbors
  that generate in any order agree by construction.
- **Two ownership regimes**: *surface* geometry (roads, slabs, curbs,
  intersections) is emitted by every overlapping chunk clipped to its rect —
  no duplication, no gaps; *point* props (buildings, lamps, trees, cars,
  pillars) belong to the chunk containing their position.
- **Meshes are chunk-local**: `MeshData` subtracts the chunk origin at
  emission (in double precision), so rendered coordinates stay small and
  floats stay precise; node placement subtracts the floating origin.
- **One material per category, variation via MultiMesh instance data**:
  buildings are unit-cube instances scaled per building, with facade tint in
  `COLOR` and window parameters in `INSTANCE_CUSTOM`. Windows are computed in
  shader, so they never cost geometry and stay consistent across distance.

## 4. Generation pipeline (per chunk)

1. Chunk coords → global bounds (doubles)
2. Terrain grid: water depth + district color sampling (bilinear)
3. Enumerate overlapping superblocks (pure functions)
4. Road segments + owned crossings from superblock structure
5. Road pieces clipped against crossing rectangles
6. Blocks from road-edge lists; sidewalk slabs + curb ramps
7. Lots: recursive irregular subdivision
8. Buildings: footprint composition → boxes + roof details
9. Sidewalk/park furniture, street trees, lamps
10. Lane markings, crosswalks, stop lines
11. Bridges where pieces cross water (deck, railings, global-lattice pillars)
12. Water surface grid; impostor merge for far chunks
13. Immutable `ChunkResult` (with content hash for determinism tests)
14. Main-thread integration within the frame budget

## 5. Technology stack

| Component | Version |
|---|---|
| Engine | Godot 4.8 stable (.NET) |
| Language | C# 12 |
| Runtime | .NET 10 (`net10.0`) |
| Renderer | Forward+ (Vulkan) |
| SDK | Godot.NET.Sdk 4.8.0 |
| Platform | Windows 10/11 x64, 1080p target |

## 6. Requirements

- **To play the export**: Windows 10/11 64-bit with a Vulkan 1.0-capable GPU
  (NVIDIA GTX/RTX, AMD GCN+, Intel Arc/ Skylake+). No .NET install needed —
  the runtime ships with the game.
- **To develop**: Godot 4.8 .NET editor + .NET 10 SDK + (for exports) the
  4.8.stable.mono export templates.

## 7. Installation (playing the exported build)

Download the latest build from the [Releases](../../releases) page (every push
to this repository automatically builds and publishes a new release):

1. Unzip `InfiniteCity_Windows_x64.zip` (both the `.exe` and the
   `data_InfiniteCity_windows_x86_64` folder must stay together).
   The bare `InfiniteCity.exe` is also attached to each release, but it needs
   that data folder next to it to run.
2. Run `InfiniteCity.exe`.
3. Type a seed (or leave empty), press **EXPLORE**.

Screenshots land in `%AppData%\Godot\app_userdata\Infinite City\screenshots`,
settings in the same `Infinite City` folder.

## 8. Development setup

```
# 1. Install .NET 10 SDK
winget install Microsoft.DotNet.SDK.10          # Windows
# 2. Install Godot 4.8 .NET and launch the editor on this folder
godot --path . -e
```

## 9. Build

```
dotnet build InfiniteCity.csproj
```

## 10. Run

```
# from source (editor binary)
godot --path . scenes/Main.tscn
# automated test suite (20 checks, exit code 0 = pass)
godot --headless --path . -- --selftest
# runtime smoke test: boots, generates a world, plays 2400 frames, exits
godot --headless --path . --quit-after 2400 -- --autostart
```

## 11. Windows export

```
godot --headless --path . --export-release "Windows Desktop" export/windows/InfiniteCity.exe
```
Output: `export/windows/InfiniteCity.exe` +
`export/windows/data_InfiniteCity_windows_x86_64/` (self-contained .NET 10
runtime, ~184 MB total).

### Automatic builds & releases (GitHub Actions)

`.github/workflows/build-release.yml` runs on **every push** (and can be
triggered manually via `workflow_dispatch`):

1. Installs .NET 10 SDK and Godot 4.8-stable .NET editor + export templates
   (cached between runs).
2. Builds the C# assembly and runs the 20-check `--selftest` suite.
3. Exports the `Windows Desktop` preset to `InfiniteCity.exe`.
4. Verifies the PE32+ x86-64 header, packages `InfiniteCity_Windows_x64.zip`
   (`.exe` + required data folder), and publishes a new GitHub Release with
   both files attached.
   - Tagged pushes matching `v*` use the tag name; other pushes get a unique
     `build-<run_number>` tag.

## 12. Controls

| Key | Action |
|---|---|
| WASD | Move |
| Mouse | Look |
| Space | Jump (walk) / ascend (fly) |
| Ctrl | Crouch (walk) / descend (fly) |
| Shift | Sprint / fly boost |
| F | Switch walk <-> fly |
| Mouse wheel | Flight speed |
| Esc | Pause menu |
| F1 | Help card |
| F3 | Performance overlay |
| F11 | Hide/show UI |
| F12 | Screenshot |

## 13. Graphics presets

| | Low | Medium | High | Ultra |
|---|---|---|---|---|
| View distance (chunks) | 3 | 4 | 5 | 7 |
| Shadows | Low (160 m) | Medium | High (400 m) | High |
| MSAA | Off | 2x | 4x | 8x |
| TAA | off | on | on | on |
| SSAO | off | on | on | on |
| Render scale | 70% | 85% | 100% | 100% |
| Traffic | 20 | 40 | 50 | 80 |

Every control remains individually adjustable after choosing a preset
(the preset then flips to "Custom").

## 14. Performance

Measured on the CI sandbox (2 CPU cores, no GPU — generation only):

- **Chunk generation: 2.8 ms/chunk** average (single-threaded; 2 background workers)
- **Main-thread mesh integration: 0.62 ms/chunk** (budget: 2.5 ms/frame)
- **225 chunks generated + integrated in 0.8 s** during the world-load phase
  (radius 5 view distance), including impostor ring

Frame-rate/GPU numbers were not measurable in this environment (headless
sandbox, no GPU). The frame-budgeted integration and capped light pool are
designed for the 144 FPS @ 1080p / RTX 3060 target; the F3 overlay reports
the real numbers on target hardware. If frame pacing slips, lower the view
distance first (biggest single lever), then shadows/SSAO.

## 15. Troubleshooting

- **"Cannot instantiate C# script"** when running from source: make sure
  `dotnet build` succeeded and `project/assembly_name="InfiniteCity"` is
  present in `project.godot`, then re-run.
- **Black window / crash on old Intel iGPU**: Forward+ requires Vulkan;
  update drivers or lower render scale to 70%.
- **Low FPS**: preset Medium, then reduce view distance; check F3 overlay —
  `gen avg` tells you if generation (CPU) is the limit, `draw calls` if it's
  the GPU.
- **Stutter when flying fast**: raise the FPS cap only if generation keeps up
  (watch the overlay's `queued` count staying near 0).
- **Screenshot fails**: check disk space/permissions for
  `%AppData%\Godot\app_userdata\Infinite City\screenshots`.

## 16. Known limitations

- Ground under the city is intentionally flat (rivers are carved into it) so
  that roads, sidewalks and bridges stay perfectly continuous; no hills.
- Traffic uses avenue lanes only (streets are prop-only); turning vehicles
  follow a simple bezier arc; no pedestrians.
- Rain particles are camera-following streaks; no splashes, no audio.
- Balconies are facade shading, not geometry. Parked cars don't animate.
- Traffic-light dots render near the player (within ~260 m) only.
- Streaming regenerates a far chunk when it re-enters the full-detail radius
  (a ~3 ms pop-in at the edge of the far ring, normally fog-hidden).
- Float precision of generated meshes is exact to roughly ±500 km from the
  origin; beyond that (only reachable via long teleport+flight), vertices can
  wobble slightly.
- Releases are built automatically on Ubuntu runners using the Godot 4.8 .NET
  headless editor and Windows export templates; the resulting `.exe` is checked
  to be a PE32+ x86-64 executable with the bundled .NET runtime.
