# R245F · Labor and newborn movement continuity

The R245E base was `8409aa621daabb5339a08b056c22cf8daa4e20fd`. This investigation followed the single-Move reproduction contract in [PR #964](https://github.com/ahtohiofilho/GlobalArena/pull/964).

## Diagnosis

Worker 1 received one Move from tile 178 to tile 184 along 178 → 253 → 255 → 257 → 184. The signed G18 world used seed 20261012, automatic births, the real persistent human/AI host, mixed freight and R245E continuous hydrology. Each of the four crossings took 1,400,000 micro-turns. The bounded live-efficiency profile supplied the following close evidence. Intervals use `tile @ start + duration` in micro-turns.

| Close | Worker 1's actual intervals | Closing crossing and remaining time | Worker 1 output | Newborn ← parent @ natal tile |
| --- | --- | --- | ---: | --- |
| 1 | Travel 178 @ 0 + 1,000,000 | 178 → 253, 400,000 | 0 | None |
| 2 | Travel 178 @ 0 + 400,000, 253 @ 400,000 + 600,000 | 253 → 255, 800,000 | 0 | 5 ← 4 @ 1966 |
| 3 | Travel 253 @ 0 + 800,000, 255 @ 800,000 + 200,000 | 255 → 257, 1,200,000 | 0 | None |
| 4 | Travel 255 @ 0 + 1,000,000 | 255 → 257, 200,000 | 0 | 6 ← 4 @ 1966 |
| 5 | Travel 255 @ 0 + 200,000, 257 @ 200,000 + 800,000 | 257 → 184, 600,000 | 0 | 7 ← 5 @ 1966 |
| 6 | Travel 257 @ 0 + 400,000, 257 @ 400,000 + 200,000, produce 184 @ 600,000 + 400,000 | None, Move complete | 13,238 | 8 ← 1 @ 184, 9 ← 6 @ 1965 |
| 7 | Produce 184 @ 0 + 1,000,000 | None | 64,272 | 10 ← 5 @ 1966 |

On the first close the opening crossing ledger and founder queue were empty. On each subsequent close the opening ledger and queue carried forward the previous close's state. The intermediate boundary at 400,000 on close 6 came from another worker's crossing and contributed no extra labor. Child 8 had an empty queue, no pending crossing and no close-6 activity. On close 7 it had its own full turn at tile 184 and produced 51,842 micro-goods. The per-worker diagnostic grouped producing slices by worker, tile, occupation, crop and mineral using opening output quotes and verified their sum against the market settlement. For example, worker 4 accounted for the world's entire 1,880,798 micro-goods on close 1.

The stopover freight was demand-side. At the founder's visible tile on closes 1–5, the participant's settled view recorded 2,235, 1,339, 750, 3,750 and 2,554 micro-goods of imports, with zero output and exports at those tiles. The early births belonged to the AI at tile 1966. The forecast on opening close 6 had travel at tile 257 and the productive suffix at tile 184. The City Workers row is scoped to the worker currently visible at the selected tile and summarizes the upcoming calendar as activity labels without each slice's tile. Its “Traveling → Producing” forecast can therefore be read as an activity at the selected stopover. The Production tab uses the separate closed local accounting view.

The operator launcher's unbounded mixed profile was also inspected against the same order through the persistent host. It had the same founder itinerary, zero founder output in closes 1–5, actual residual production of 136,318 micro-goods at tile 184 on close 6, and the first human birth at tile 184 after that close. The original operator destination and close were unavailable, so these findings establish the attribution in the tested trajectory, not the identity of the original observation.

The automatic lottery already excludes traveling slices and can admit a parent with eligible earlier non-travel presence. The single initial Move yielded no such presence before arrival. There was consequently no evidence for changing the scheduler, assigning a newborn a crossing, or modifying the birth lottery. The only executable change is the opt-in regression smoke.

## Repeat the regression

Build the Godot C# project and import its assets with Godot .NET 4.7.2. Run the smoke headless with the following flags in a clean shell. It uses the existing mixed opening and ordinary move/close entry points for seven closes. No workflow or graphical matrix was added.

```bash
dotnet build tools/GlobalArena.Godot -p:Optimize=false
"$GODOT_BIN" --headless --editor --path tools/GlobalArena.Godot --import
for flag in FINE_FIRST_INTERACTIVE_PREVIEW INTERACTIVE_ECONOMY_PREVIEW \
    QA_LOCAL_SITE_MARKERS CONSTRUCTION_PREVIEW PERSISTENT_ORDERS CROP_PREVIEW \
    LOCAL_ECONOMY_PREVIEW R235_PRODUCTIVE_PREVIEW R233E_AUTONOMOUS_AI \
    R238_MATURITY_PREVIEW R238_BALANCED_PREVIEW R239_AUTOMATIC_BIRTHS R239C_SMOKE \
    R240N31_CONTINUITY_AUDIT R240N33_CANONICAL_AUDIT R240N34_LIVE_AUDIT \
    R240C2_INVENTORY_AUDIT R244_MIXED_TRADE BOUNDED_TRADE_PREVIEW \
    R245A_RIVER_CONSTRUCTION_WIDTH R245C_CONTINUOUS_RIVER_RESISTANCE \
    R245E_INTEGRATED_AUDIT R245F_SINGLE_MOVE_AUDIT; do
    export "GA_NEXT_${flag}=1"
done
export GA_NEXT_R240B2_CANDIDATE=149760
"$GODOT_BIN" --headless --path tools/GlobalArena.Godot --rendering-method gl_compatibility
```

The close audit checks ordered contiguous labor for every opening worker, actual output reconciliation, participant imports versus exports, eligible natal presence, no newborn activity until admission, residual production and replay. The success marker is `GA_NEXT_R245F_PASS cycles=7 human_moves=1 labor=true residual=true birth=true mixed=true replay=true`.
