# LAB-03A — physical edge drainage (2026-12-10)

Base #1041 / 89866e30953bd59f64c47e69a0bba02551bd7788: three workflows, four jobs green (R118 149021873701; hash Ubuntu 149021873483, Windows 149021873984; focused 149021873613, 382/382).

| Fine | Land | Mountains before | After | Isolated | 1–2 mountain neighbors | >=3 | Adjacent to highland |
|---|---:|---:|---:|---:|---:|---:|---:|
| G48 | 8064 | 1926 | 438 | 25 | 198 | 215 | 348 |
| G96 | 32256 | 1012 | 199 | 24 | 91 | 84 | 182 |

Mountain concentration improved; density still differs by resolution. Continue hydrological investigation with this working reference; no final local-scale calibration or revised visual approval implied.

## Implementation
Reuse the existing boundary runoff distribution, minimax spill drainage and B.2 basin outlet-tree algorithms. Extract internal raw-field entry points in the three existing Foundation classes; their public signed identity wrappers and arithmetic remain unchanged. The lab adapter constructs fine-only elevation/land-water/thermal liquid runoff fields directly from the same immutable physical terrain candidate; no coarse incidence, strategic world generation, mineral signature or extra cell drainage computation required. R243Q is reused as a historical comparison profile, not a new thermal calibration. Geological water (including frozen sea) remains terminal. Runoff is a proxy, not measured discharge. B.2 potential whole tiles do not establish lakes, wetland or storage.

The materialization API selects canonical physical edge IDs by an explicit positive flow cutoff, without changing terrain or geometry. Runoff continues along the full drainage network, even below the cutoff. Tests on G48/G96 seed 20261012 check runoff conservation, actual two-land-bank edge endpoints, nonincreasing spill levels, nondecreasing downstream flow and continuity of selected courses to mixed land/water coastal vertices. Report selected edges, sources, mouths and confluences for historical 500000 cutoff and multiples 1M/2M/4M/8M; none selected as final. Small G12 replay tests edge and cutoff determinism. The existing B.2 cycle/imbalance guard remains intact. All basins spilling to coast is a model assumption, not a proof that natural closed basins never occur. Need evidence across seeds and visual inspection before selecting materialization or improving depressions.

## Boundaries
No navigability, river crossing classes, bridge/port, military, economic or Godot changes. No raw flow penalties in tactical rules. Existing public hydrology implementation has been mechanically refactored on the lab branch, so compatibility/regression checks matter; not locally compiled or proven bit-identical by a separate before/after comparison. No production activation or merges, no workflow changes. Integrated economic baseline still due before LAB-08. Next gate: CI evidence, then visual edge overlay/cutoff calibration and discrete river conditions, preserving the tactical invariant.
