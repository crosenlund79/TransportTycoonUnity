# Ironvale Transport — Prototype 001

A single-player 3D transport management game prototype (Unity 6.3, URP). Build roads and railways,
buy buses, trucks and trains, connect industries and towns, and run a profitable transport company
from 1950. All graphics are generated procedurally at runtime and all sounds are synthesised in
code; the project contains no imported art or audio.

## Running

- Windows build: `Builds/Prototype001/IronvaleTransport.exe` (not in git; build it as described below).
- Editor: open `Assets/Scenes/Main.unity` and press Play.

## Controls

| Action | Input |
|---|---|
| Pan | W A S D / arrow keys, or right-mouse drag |
| Zoom (towards cursor) | Mouse wheel, Page Up / Page Down, + / − |
| Rotate | Q / E, or middle-mouse drag (vertical drag also zooms) |
| Strategic overview | Home (toggle) |
| Navigate | Click or drag on the minimap |
| Inspect | Click a vehicle, station, depot, industry or town building |
| Follow a vehicle | "Follow" in the vehicle window (moving the camera stops following) |
| Build | Tool buttons on the left; click or drag on the map; R rotates; right-click cancels a drag |
| Cancel tool / close window / pause menu | Esc |
| Pause / speeds | Space, 1 = 1×, 2 = 2×, 3 = 4×, 4 = 8× |
| Guide | F1 |
| Performance overlay | F3 (FPS, frame time, active vehicles, simulation time) |

## Time

The simulation advances in fixed ticks: 30 ticks per game day. At 1× one game day lasts 2 real
seconds (a month ≈ 1 minute, a year ≈ 12 minutes). 2×, 4× and 8× divide that accordingly
(8×: a day in 0.25 s, a year in ~90 s). Construction and all windows work while paused. The
day/night cycle is visual only and lasts 90 game days (3 minutes at 1×) so that it stays gradual.
Monthly processing (running costs, maintenance, interest, statistics, town growth) happens on the
1st of each month, annual processing (vehicle profit years, yearly report) on 1 January. The game
autosaves every three months.

## Saves

One manual slot (Menu → Save game) and one autosave slot, stored in
`%USERPROFILE%/AppData/LocalLow/Prototype001/Ironvale Transport/` (`manual.ttsave`, `autosave.ttsave`).

## Benchmark

From the main menu choose 50, 100, 250 or 500 vehicles, or run from the command line:

```
IronvaleTransport.exe -benchmark 250 -benchmark-out C:/temp/bench250.txt -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

The benchmark world has four concentric, signalled, one-way rail loops (each with four stations
and four depots) around a road grid with bus stops and truck bays. 40% of the vehicles are trains
(locomotive + two wagons), 60% buses and trucks; every vehicle has real orders on the shared
networks. Protocol: deploy at 8× until every vehicle has left its depot, then measure 30 s at 1×
and 30 s at 4× with a fixed overview camera. The report (frame-time average, median, 99th
percentile, worst frame, simulation cost per frame, number of vehicles moving) is shown on screen
and written to the `-benchmark-out` path (or `benchmark_N.txt` in the save folder).

## Building

With the Editor open (see `CLAUDE.md`), run a `BuildPipeline.BuildPlayer` entry point for
`StandaloneWindows64` with scene `Assets/Scenes/Main.unity` and output
`Builds/Prototype001/IronvaleTransport.exe`. Generated assets (materials, UI panel settings,
post-processing profile, Main scene) can be recreated with the menu item
*Transport Tycoon → Rebuild Generated Assets* (`ProjectSetup.Run`).

## Tests

`unity command test run --mode editor --filter-type assembly --filter TT.Tests.EditMode` runs the
headless acceptance tests (bus route, coal train, passing loop with signals, truck→train transfer,
steel mill supply, goods to town, town growth, save/load, determinism, map generation,
construction rules, benchmark deployment).

## Architecture

- `Assets/Scripts/Sim` (`TT.Sim`): pure C# simulation, independent of rendering. Tile map with
  shared corner heights, track pieces (2 straights + 4 curves per tile), block signals on tile
  edges, A* routing for rail and road, vehicles, orders, cargo packets, industries, towns, economy,
  map generator, binary save format, benchmark and test scenarios.
- `Assets/Scripts/Game` (`TT.Game`): presentation. Chunked procedural meshes for terrain and
  structures (`WorldView`), procedural model library (`Models`), GPU-instanced vehicles and signals
  (`VehicleViews`, `SignalViews`), custom URP shaders (`Assets/Shaders`), day/night (`DayNight`),
  camera (`CameraRig`), construction/selection tools (`Tools`), UI Toolkit interface (`UI/`),
  synthesised audio (`AudioSystem`), particles and floating text (`Effects`), settings and
  benchmark runner.
- `Assets/Tests/EditMode`: acceptance tests that drive the same APIs the UI uses.
