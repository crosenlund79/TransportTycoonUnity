# Prototype001 — Progress

Branch: `Prototype001`. Development started 2026-12-10 02:34 (local). Commission: `COMMISSION.md`.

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
- [x] 2. Headless acceptance tests (11 tests, all passing)
- [ ] 3. Rendering: shader, terrain, structures, vehicles, day/night
- [ ] 4. Camera, input, construction tools with previews
- [ ] 5. UI: menus, toolbar, inspectors, vehicle purchase/consist/orders, finances, minimap, notices
- [ ] 6. Audio + visual effects
- [ ] 7. Benchmark scenario + F3 overlay + graphics settings
- [ ] 8. Visual refinement pass from engine captures
- [ ] 9. Windows build, measurements, final report

## Current state
Simulation and tests complete; no presentation yet.

## Key decisions / assumptions
- 1 game day = 2 real seconds at 1× (8× = 0.25 s/day). Day/night visual cycle is decoupled
  from the calendar (one cycle per 120 game days) so it stays gradual.
- Cargo is only produced into stations that have a vehicle with orders to load that cargo there.
- "Visit without loading" = unload cargo accepted at the stop, take nothing on.
- Transfers give virtual feeder credit to the feeder vehicle's profit; company money is paid once,
  on final delivery.
