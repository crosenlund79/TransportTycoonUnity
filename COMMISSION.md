\# Transport Tycoon — Prototype 001



\## 1. Commission



Repository: https://github.com/crosenlund79/TransportTycoonUnity



Develop a complete, playable single-player 3D transport management game inspired by Transport Tycoon Deluxe, using the established Unity project foundation.



The player establishes a transport company, constructs infrastructure, purchases vehicles, establishes transportation routes, connects industries and towns, and earns money by efficiently transporting passengers and goods.



This is an independent, single-commission development experiment. Deliver the strongest cohesive prototype you can without requiring intermediate design decisions or manual implementation assistance.



Use the existing project foundation and development tooling, including the Unity CLI and live Editor integration.



Do not inspect, access or reuse code from TransportTycoonGodot or any other existing game project.



\## 2. Architectural and creative freedom



You have complete freedom over:



\- Programming language.

\- Software architecture and design patterns.

\- Simulation architecture and update frequencies.

\- Data structures and algorithms.

\- Pathfinding implementation.

\- Threading, caching and optimization.

\- Rendering techniques.

\- Model generation and animation.

\- Artistic direction.

\- Interface layout.

\- Engine-specific technologies and appropriate built-in functionality.



Choose the architecture you consider most suitable for this game and its future expansion.



Avoid unnecessary overengineering, but also avoid obvious architectural limitations that would prevent substantially larger transport networks.



The following requirements describe expected functionality, not implementation methods.



\## 3. World



Create a procedurally generated, seeded world with a 128 × 128 tile logical map.



The default playable map must contain:



\- Four towns of varying sizes.

\- Two forests.

\- Two coal mines.

\- Two iron ore mines.

\- One sawmill.

\- One steel mill.

\- One goods factory.

\- One power station.

\- One river.

\- Hills, plains, woodland and open countryside.

\- Existing roads within and between some towns.



Ensure industrial locations create interesting transportation distances and infrastructure challenges.



The world must be visually coherent, with recognizable buildings, vegetation, industries, vehicles and terrain features.



Use a 3D isometric-inspired presentation. Artistic style is unrestricted, but prioritize readability, detail, atmosphere and visual cohesion.



Do not recreate the original game's copyrighted graphics or audio.



\## 4. Camera and presentation



Implement:



\- Mouse-wheel zoom.

\- Keyboard and mouse camera movement.

\- Camera rotation.

\- Close-up inspection of individual vehicles.

\- A sufficiently distant strategic overview of the transport network.

\- Minimap with camera navigation.

\- Vehicle-following camera mode.

\- Readable selection and construction indicators.



Include a gradual day/night cycle with appropriate lighting, building illumination and vehicle headlights.



The world must remain readable and playable at night.



\## 5. Infrastructure construction



The player must be able to construct and remove:



\- Roads.

\- Railway tracks.

\- Railway stations.

\- Bus stops.

\- Truck loading stations.

\- Road vehicle depots.

\- Railway depots.

\- Railway signals.

\- Road and railway bridges.



Support straight and curved track sections, junctions, parallel tracks and connections between existing track sections.



Construction must provide:



\- Clear placement previews.

\- Valid and invalid placement indicators.

\- Construction cost before commitment.

\- Click-and-drag construction for extended sections where appropriate.

\- Meaningful construction restrictions.

\- Prevention of unaffordable construction.

\- Demolition costs.



Infrastructure must respect terrain and existing buildings.



Limited automatic terrain adaptation is permitted. A complete terrain terraforming system is outside scope.



\## 6. Railway transportation



Provide two locomotive types with different purchase prices, speeds and running costs.



Provide the following wagon types:



\- Passenger carriage.

\- Coal wagon.

\- Iron ore wagon.

\- Timber wagon.

\- Steel wagon.

\- Goods wagon.



The player must be able to configure train consists by purchasing a locomotive and adding or removing wagons.



Trains must:



\- Navigate connected railway networks.

\- Follow player-defined station orders.

\- Stop at stations.

\- Load and unload compatible cargo.

\- Respect locomotive and consist characteristics.

\- Visually follow track curves.

\- Reverse direction at terminal stations when required.

\- Return to a compatible depot.

\- Display understandable status information.



Support multiple trains operating on shared railway infrastructure.



\### Railway signalling



Implement functional block signalling, including:



\- Occupied-block protection.

\- Red and green signal states.

\- Directional signals.

\- Trains waiting safely at occupied sections.

\- Junction conflict prevention.

\- Passing loops.

\- Double-track operation.



Trains must not collide during normal correctly signalled operation.



Incorrectly designed networks may cause congestion or deadlocks, but the game must clearly communicate why a train is waiting.



Advanced path signalling and complete automatic deadlock resolution are outside scope.



\## 7. Road transportation



Provide:



\- One bus.

\- One light truck.

\- One heavy truck.



Trucks must support appropriate cargo configurations.



Road vehicles must:



\- Navigate connected roads.

\- Follow assigned routes.

\- Stop at compatible stations.

\- Load and unload cargo.

\- Respect intersections and other vehicles.

\- Queue when necessary.

\- Return to depots.

\- Display movement, wheels and appropriate vehicle animations.



Multiple vehicles must be able to share roads without routinely becoming stuck or overlapping.



Implement reasonable vehicle spacing and congestion behaviour.



\## 8. Industries and production chains



Implement six cargo types:



\- Passengers.

\- Coal.

\- Iron ore.

\- Timber.

\- Steel.

\- Goods.



Implement these functional production chains:



\- Forest → Timber → Sawmill → Goods.

\- Coal mine → Coal → Power station.

\- Coal mine + Iron ore mine → Steel mill → Steel.

\- Steel mill → Steel → Goods factory → Goods.

\- Goods factory or sawmill → Goods → Towns.

\- Town → Passengers → Other towns.



Industries must have:



\- Production rates.

\- Input inventories where applicable.

\- Output inventories.

\- Cargo awaiting collection.

\- Production statistics.

\- Visible operating status.



Production must depend on required resources. Industries must not create output requiring unavailable inputs.



Cargo must physically enter the transportation network through vehicles. Do not simulate successful deliveries without transportation.



Cargo should accumulate when transportation capacity is insufficient.



Prevent unlimited stockpile growth through configurable storage limits.



\## 9. Towns



Towns generate passengers and accept finished goods.



Each town must display:



\- Name.

\- Population.

\- Passenger availability.

\- Goods received.

\- Transportation activity.



Implement lightweight town growth influenced by successful passenger and goods services.



Growing towns should visibly expand where suitable space is available.



Individual simulated pedestrians and detailed residential economic simulation are outside scope.



\## 10. Stations and cargo handling



Stations must have clearly communicated cargo acceptance and collection areas.



Display:



\- Waiting cargo by type.

\- Recent deliveries.

\- Vehicles serving the station.

\- Available cargo connections.



Vehicles must load only compatible cargo.



Support cargo transfer between vehicles through shared or associated station facilities.



For example, a truck must be able to transport timber to a railway station, where a train collects it for delivery to a sawmill.



Transferred cargo generates final delivery revenue only once it reaches a valid accepting destination. Prevent duplicate payments.



Advanced automatic passenger destination assignment is outside scope.



\## 11. Routes and vehicle orders



Implement a reusable vehicle-order system.



The player must be able to:



\- Add destinations.

\- Remove destinations.

\- Reorder destinations.

\- Start and stop vehicles.

\- Duplicate vehicle orders.

\- Send vehicles to depots.

\- Configure loading instructions.



Required loading instructions:



\- Normal loading.

\- Wait for full load.

\- Unload.

\- Transfer.

\- Visit without loading.



Routes must repeat automatically.



Invalid or unreachable destinations must produce a clear warning instead of silently failing.



Include an overview of all vehicles, their routes, current activity and profitability.



\## 12. Economy



The player starts with 500,000 currency units and no company-owned infrastructure or vehicles.



Implement:



\- Construction expenses.

\- Vehicle purchase expenses.

\- Vehicle running costs.

\- Infrastructure maintenance costs.

\- Cargo delivery revenue.

\- Distance-based delivery payments.

\- Delivery-time influence on revenue.

\- Company loans.

\- Loan interest.

\- Monthly financial reporting.

\- Vehicle profitability.

\- Company balance and net worth.



The starting company must have sufficient funds to establish a viable initial transport network.



Prices and economic balancing are yours to determine, but the player must be able to create both profitable and unprofitable services through their decisions.



There must be no artificial income unrelated to actual company activity.



No inflation, taxation, shareholders, stock market or competing companies in this prototype.



\## 13. Time and simulation



Start in the year 1950.



Implement:



\- Pause.

\- Normal simulation speed.

\- 2× speed.

\- 4× speed.

\- 8× speed.

\- Visible calendar date.

\- Monthly economic processing.

\- Annual financial summaries.



While paused, allow camera navigation, inspection and infrastructure planning or construction.



The transport network must continue functioning correctly at accelerated simulation speeds.



Choose an appropriate relationship between real time and simulation time. Document it.



\## 14. User interface



Provide a coherent and visually attractive management interface, including:



\- Main menu.

\- New game with seed selection.

\- Continue game.

\- Construction toolbar.

\- Vehicle purchasing interface.

\- Train consist editor.

\- Station inspection.

\- Industry inspection.

\- Town inspection.

\- Route editor.

\- Vehicle list.

\- Financial overview.

\- Minimap.

\- Notifications.

\- Pause and settings menus.

\- Contextual tooltips.



The player must be able to understand why construction, vehicle movement, production or cargo delivery is failing.



Avoid debug-style interfaces as the primary player experience.



Include concise in-game guidance explaining how to establish the first profitable transportation route.



\## 15. Audio and visual feedback



Generate appropriate original audio and visual assets.



Include:



\- Locomotive engines.

\- Truck and bus engines.

\- Train horns.

\- Wheel and rail movement sounds.

\- Industrial machinery.

\- Construction and demolition sounds.

\- Interface feedback.

\- Environmental ambience.

\- Vehicle exhaust and smoke.

\- Industrial smoke.

\- Headlights and building illumination.

\- Visual loading and unloading feedback.



Use positional audio where appropriate.



Prevent excessive repetition or uncontrolled audio layering when many vehicles are operating.



No external asset packs, copyrighted game assets, paid services or generative asset APIs.



Use locally available procedural generation tools and libraries as appropriate.



\## 16. Saving and loading



Implement one manual save slot and one autosave slot.



Saving and loading must preserve:



\- World and terrain.

\- Town development.

\- Constructed infrastructure.

\- Vehicles and consists.

\- Vehicle locations.

\- Orders and routes.

\- Cargo inventories.

\- Industry state.

\- Company finances.

\- Current date and simulation state.



A loaded transport network must resume functioning without requiring the player to recreate routes or infrastructure.



\## 17. Graphics and performance



Provide Low, Medium and High graphics presets.



Include configurable:



\- Resolution.

\- Fullscreen/windowed mode.

\- Master audio volume.

\- Effects volume.

\- Graphics quality.



Include an F3 performance overlay showing at least:



\- FPS.

\- Frame time.

\- Active vehicle count.

\- Simulation processing time.



Include a separate benchmark scenario accessible from the main menu.



The benchmark must support 50, 100, 250 and 500 simultaneously active vehicles, approximately 40% trains and 60% road vehicles, moving through shared transportation networks.



Do not substitute stationary models for active simulated vehicles.



Report actual measured performance at supported vehicle counts. If a target is impractical, document the limitation rather than concealing it.



The final build must allow the owner to reproduce the benchmark on their own hardware.



Document benchmark conditions, including hardware, resolution, graphics preset, active vehicle counts and measurement method.



\## 18. Acceptance scenarios



Before delivering, verify the following scenarios:



1\. Construct a road network, purchase a bus and operate a profitable passenger route.

2\. Transport coal from a mine to a power station by train.

3\. Operate two trains on shared track using signals and a passing loop.

4\. Transport timber by truck, transfer it to a train and deliver it to a sawmill.

5\. Supply a steel mill with coal and iron ore.

6\. Deliver produced goods to a town.

7\. Demonstrate visible town growth.

8\. Save an operating transportation network, reload it and verify continued operation.

9\. Verify accelerated simulation speeds.

10\. Execute the standardized vehicle benchmark scenarios.



Use automated or programmatic verification wherever practical.



Inspect actual rendered screenshots and independently refine obvious visual shortcomings, interface problems and usability issues.



Capture screenshots exclusively through game or engine rendering tools. Never capture the general desktop or unrelated applications.



Do not consider the first functional implementation visually finished. Perform an autonomous visual refinement pass.



\## 19. Explicitly outside scope



Do not implement:



\- Multiplayer.

\- Competing AI transport companies.

\- Aircraft.

\- Ships.

\- Canals.

\- Tunnels.

\- Advanced terrain terraforming.

\- Technology research.

\- Historical vehicle progression.

\- Vehicle breakdowns.

\- Random disasters.

\- Detailed individual passenger simulation.

\- Modding infrastructure.

\- Campaigns.

\- Online services.

\- Monetization.



There is no mandatory victory condition. This is a sandbox transportation management game.



\## 20. Development and crash recovery



Work on a dedicated Prototype001 branch.



Maintain incremental Git commits and a concise PROGRESS.md containing completed work, remaining requirements and current implementation state.



Save and commit completed implementation phases throughout development.



Ensure interrupted work can resume without repeating completed phases.



Resolve technical problems independently using the established development environment.



Do not request intermediate creative approval. Make reasonable independent design decisions, document important assumptions and continue.



\## 21. Delivery



Deliver the complete source code and a playable Windows x64 build through the established local Unity Editor build workflow.



Place the finished build in:



C:/git/TransportTycoonUnity/Builds/Prototype001/



Push the completed development branch and provide the exact executable location.



Provide a final implementation report containing:



\- Executable or artifact location.

\- Controls.

\- Representative screenshots.

\- Implemented feature checklist.

\- Acceptance scenario results.

\- Known bugs and limitations.

\- Architecture overview and reasoning.

\- Performance measurements.

\- Total development time, excluding foundation setup.

\- Token consumption, if available.

\- Any manual intervention required.

\- Assessment of future scalability.



Mark every acceptance scenario as passed, partially passed, failed or not tested. Distinguish automated verification from manual playtesting.



Do not claim unverified functionality.



The final result should feel like a small but genuine transport management game, not a collection of disconnected technical demonstrations.



Prioritize functionality, gameplay quality, visual presentation, performance and maintainability.



Proceed autonomously.

