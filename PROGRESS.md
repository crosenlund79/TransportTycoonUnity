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
- [ ] 9. Final build, benchmark measurements, report (in progress)

## Current state
Playable end to end in the Editor and the Windows build. See the final report for verified
features, acceptance results and known issues.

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
