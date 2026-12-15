# REC-PE1 — Provincial economic territorial expansion

Base: PR #1361, `b0052781166f479a71cd101b80b7e28825f3975f`, homologated.

Introduce the first live province-local expansion admission compatible with the current territorial-production model. A trusted host supplies exactly one known adjacent physical move for a resident of one enabled province. No candidate discovery, civilization-wide strategic search, settlement entity, province treasury, automatic investment or new price law is added.

The candidate is reviewed with the existing matched native colonization comparison on a bounded one-to-four-close horizon. That comparison already reuses the authoritative multi-owner market, physical travel/logistics, maintenance, nutrition and current territorial-production provider. Expansion is submitted only when the worker arrives within the horizon and both cumulative owner operating result and closing cash improve strictly above an explicit nonnegative margin. Rejection performs the ordinary no-move close. A submitted first close must hash-match the expansion branch of the detached native comparison.

Province scope remains owner + the worker's current strategic presentation region. The target must be a physical tile incident to that province's existing board; cross-province/civilization-wide expansion remains a separate strategic layer. The board check is management scope, not territorial title, and does not create new ownership or reveal geography.

Computational containment is explicit: one caller-supplied candidate, no global search, at most eight detached native closes (stay/expand across four turns), then one authoritative close. This is a functional integration gate, not the final low-cost AI planner. A later increment may add cheap territorial-production screening and provincial investment bundles before invoking any native comparator.

CI plan: run `GlobalArena.Tests.SuefProvincialEconomicExpansionTests` plus the existing `GlobalArena.Tests.SuefMatchedColonizationTests`; skip Godot, depth and state-hash suites because this increment changes no viewer, geography, serialization or canonical hash law. Do not merge from this PR.
