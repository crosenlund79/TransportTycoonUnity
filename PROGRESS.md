# Prototype001 — Progress

Branch: `Prototype001`. Development started 2026-12-10 02:34 (local). Commission: `COMMISSION.md`.
Player-facing documentation (controls, time mapping, benchmark, build): `README.md`.

## Architecture (summary)
- `Assets/Scripts/Sim` (`TT.Sim` assembly): pure C# simulation, no MonoBehaviours. Fixed tick
  (30 ticks per game day). Tile map 128×128 with shared corner heights; TTD-style track pieces
  (2 straights + 4 quarter curves per tile); block signals on tile edges; A* path finding for rail
  (directed piece states) and road (tile + entry edge). Deterministic, binary save format.
- `Assets/Scripts/Game` (`TT.Game` assembly): Unity presentation — procedural meshes, rendering,
  camera, input/tools, UI Toolkit interface, audio synthesis, effects, benchmark.
- `Assets/Tests/EditMode`: headless acceptance tests driving the same APIs the UI uses.

## Phases
- [x] 0. Foundation (main branch)
- [x] 1. Simulation core: map, generation, construction rules, rail/road networks, signals,
      vehicles, orders, cargo, industries, towns, economy, save/load
- [x] 2. Headless acceptance tests (12 tests, all passing)
- [x] 3. Rendering: shaders, chunked terrain/water/structures, procedural models, instanced
      vehicles and signals, day/night with lit windows, lamps and headlights
- [x] 4. Camera rig, input, construction tools with previews/costs/catchment (verified with
      injected mouse input)
- [x] 5. UI: main/pause/settings menus, HUD, toolbar, inspectors, purchase/consist/orders,
      vehicle and station lists, finances/loan, minimap, notices, tooltips, guide, name signs
- [x] 6. Procedural audio + smoke/exhaust/loading/floating-money effects
- [x] 7. Benchmark scenario + runner + F3 overlay + Low/Medium/High presets
- [x] 8. Visual refinement from engine captures (relief, water, palette, night lights, UI)
- [x] 9. Windows build (`Builds/Prototype001/IronvaleTransport.exe`), benchmark measurements, report

## Current state
Playable end to end in the Editor and the Windows build. See the final report for verified
features, acceptance results and known issues.

## Benchmark (final build, i5-12600K / RTX 3070 Ti, 1920×1080 windowed, High, vSync off)
| Vehicles | 1× avg FPS | 1× 99th pct | 4× avg FPS | 4× 99th pct | sim ms/frame (4×) |
|---|---|---|---|---|---|
| 50 | 674 | 2.06 ms | 631 | 2.39 ms | 0.01 |
| 100 | 561 | 6.13 ms | 589 | 5.75 ms | 0.01 |
| 250 | 487 | 5.81 ms | 448 | 5.73 ms | 0.04 |
| 500 | 274 | 5.04 ms | 271 | 5.40 ms | 0.28 |

## Known issues
- Building from the Editor right after a Play Mode session can log a URP preprocessor error about
  the destroyed runtime pipeline-asset copy; a domain reload before building avoids it.

## Key decisions / assumptions
- 1 game day = 2 real seconds at 1× (8× = 0.25 s/day). Day/night visual cycle is decoupled
  from the calendar (one cycle per 90 game days) so it stays gradual.
- Cargo is only produced into stations that have a vehicle with orders to load that cargo there.
- "Visit without loading" = unload cargo accepted at the stop, take nothing on.
- Transfers give virtual feeder credit to the feeder vehicle's profit; company money is paid once,
  on final delivery.
- Graphics presets modify a runtime copy of the URP asset; the project asset is never changed.
- Benchmark: vehicles start in depots and are counted only once they have left; measurement
  begins after full deployment.
