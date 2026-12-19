# WORLDGEN-SPARSE-RIVERS-01 — Selective strategic river network

Base #1562 exact head 80a50c7c90b8613df209932f5ff3dd788cf31313: all four workflows green, 9/9 focused tests and Godot smoke (depth/hash skipped). User visually approved corrected inland-lake behavior but reported excessive canonical river density, like a metro network. Objective: retain major river systems and medium rivers relevant to early regional contact and later logistics, without representing every natural stream as a strategic obstacle or navigable link.

## Single-variable comparison

Opt-in DenseMicroReliefSparseRivers uses the exact connected-ocean physical source and existing equilibrium, runoff, effective moisture and appearance. Double the three canonical selection references at G48, keeping their established 1:2:4 ratio.

| Criterion | ConnectedOcean | SparseRivers |
| --- | ---: | ---: |
| Local reach | 4 M | 8 M |
| Tributary mouth / lake inlet with proven canonical ocean connection | 8 M | 16 M |
| Principal ocean mouth / lake inlet without proven canonical ocean connection | 16 M | 32 M |

The existing resolution scaling and downstream-connected-lake proof remain unchanged. Same-lake returns use the new local materialization threshold as before. No quotas, no changes to raw flows, lake area, rainfall, evaporation, terrain, shader, or river width. Smaller unmaterialized streams remain in physical hydrology and soil moisture, but are no longer canonical logistics or crossing resources. Canonical identity reflects the new thresholds through the existing signature. Do not hide canonical rivers only in the renderer. No separate age-based network or new navigation eligibility rule. Existing mode remains available as control.

## Validation

Four G48 seeds compare the canonical mask against the same physical source at 4/8/16M. Assert exact equality of residual edges, lake geometry, balances, effective moisture and final terrain; verify conservation, higher thresholds, strict reduction and subset, and log reaches, ocean mouths, lake mouths, branching junctions and connected lakes. Seed 123456789 exercises actual game opening, full review projection and one turn. Godot relief-player smoke checks viewer regression; no new-mode visual approval inferred from CI. Local comparison is the next decision gate. Do not escalate to 12/24/48M or add graphic smoothing until results are evaluated. Finite hydraulic expansion remains a separate experimental branch of the physical roadmap, not activated in this change. No merge.
