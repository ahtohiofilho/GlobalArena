# LAB-03I — Integrated hydrology review candidate (2026-12-10)

Base #1050 / f993d6dd8b58d83d29626281897a753d4a112124: policy-benchmark green, job 149166622376, 109/109 selected tests, xUnit 41.9794s, approximately 88.74s between first and last log timestamps. Prior #1049 focused job 15m51s. Approximately 90.6% lower wall time in this comparison; no assertion removed. Only the focused workflow ran on the CI-policy-only PR; other workflows remain unchanged. Integration/full gate remains mandatory before activation.

## Provisional visual reference

Use LAB-03E geometry profile (500000 base loss, existing 50000 minimum depth) and LAB-03H runoff-unit loss coefficient 500000 for review only. Distinct parameters, not a physically calibrated common unit. All four existing intermediate geometry cases had zero unmet demand at this coefficient:

| Fine / seed | Lake tiles (open/frozen) | Applied loss / original terrestrial runoff |
|---|---:|---:|
| G48 / 20261012 | 19/0 | 0.24% |
| G96 / 20261012 | 100/4 | 0.32% |
| G48 / 20261013 | 40/0 | 0.59% |
| G96 / 20261013 | 163/0 | 0.60% |

Larger footprints and higher loss requests did produce deficits in some other LAB-03H scenarios. Zero unmet demand on the selected cases is evidence of supply feasibility under the current allocation, not proof of water-level equilibrium. Frozen water, wetlands and original sea remain excluded from added loss. Original terrestrial runoff mask remains the source. No dynamic geometry feedback, evaporation calibration or lake mixing claim.

## Integrated review

One detached candidate combines the refined discrete terrain changes and conservative residual B.2 flow. Classify each original drainage edge by proposed lake banks and endpoint contacts. Only edges with two terrestrial banks (including wetlands) can appear as rivers, using residual rather than original flow for cutoff. Shore and submerged edges remain in the internal accounting graph, not the visible river mask. A river may enter/leave the proposed water at a corner; both-contact does not establish distinct lakes or real hydraulic connectivity. No modification to direction, flow routing, gameplay or source fields.

Reuse the actual LAB-02B/LAB-03B spherical SVG projection. Replace the proposed tiles' discrete terrain/surface/fill and suppress incompatible or below-cutoff lines; keep existing polygon boundaries and river line endpoints unchanged. SVG remains diagnostic (existing palette, uniform width); not final Godot art or tactical rules. Log compressed recoverable SVG for the largest proposed lake in each of the four fixtures, radius four, at the normalized review cutoff.

## Resolution sensitivity

Original flow is summed per tile. Compare existing raw cutoffs 2M, 4M and 8M against tile-count-scaled cutoffs using G48 as a comparison denominator, not a production reference. G96 therefore uses about four times the raw cutoff. This is a normalization hypothesis, not exact spherical area or a guarantee of equal river density. Do not canonize a cutoff from count alone. Use visual review to choose whether this representation is useful. No new terrain type or continuous tactical modifier.

Gate: exact original geometry identity, conserved runoff, changed-terrain map and edge bank/contact correctness, cutoff counts, deterministic SVG, unchanged polygon geometry, exact rendered river IDs/coordinates and residual flow metadata. Reuse four existing intermediate fixtures. No local compilation or visual review performed; CI pending. No merge, production, Godot, economic, military or workflow changes. Integrated economic baseline remains due before LAB-08. Consolidate remaining design decisions after reviewing actual previews rather than opening separate PRs for every calibration substep.
