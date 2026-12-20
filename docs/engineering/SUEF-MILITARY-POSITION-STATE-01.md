# MILITARY-POSITION-STATE-01 — Runtime position and carry

Base #1581 exact head b57dd971840dac51145b3fd08f723cf9e1856daa: 37/37 focused tests passed; all four CI workflows green (three expensive scopes skipped). Native quoted nautical clocks completed detached journeys at 2.808980 and 3.383265 turns.

Move the qualified physical position and frozen pending journey values into Runtime. A unit stores one position (tile or longitudinal river reach) and one pending journey, not parallel tile and river state. The historical tile and ground-carry properties are compatibility adapters; no invented bank tile. Damage, death, relocation, waiting-transport removal and carry transitions use the shared runtime values. The existing temporal and simultaneous tile adapters read canonical positions. WorldState groups occupancy by qualified position.

Native river quote tests now retain real qualified positions and pending journeys in detached immutable unit records between turns, verify preservation after damage, clearing on destruction and arrival, and preserve the launch identity. Native coastal tests verify explicit rejection of premature river publication. Existing published tile states and hash wire versions are unchanged; no migration of old saves is required by this increment.

Publication intentionally rejects river positions and river-target pending journeys until supply, detection, combat, replay serialization and map consumers can support them. No accepted river movement or river cargo accounting yet. Next integrate qualified aquatic supply positions and routes with the existing commercial aquatic graph, and migrate remaining consumers before enabling verified river publication. No additional military attributes or balancing coefficients. CI pending; no merge.
