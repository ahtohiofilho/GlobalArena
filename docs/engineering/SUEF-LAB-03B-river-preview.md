# LAB-03B — river edge visual comparison (2026-12-10)

Base #1042 / bbf5bf9aeb174caf94b3915cfb1f5b6ccd71c05b: 3 workflows / 4 jobs passed (R118 149033705070; hash Windows 149033705349, Ubuntu 149033705849; focused 149033705447, 378/378). New LAB-03A tests explicitly executed and passed. This is focused CI, not proof of bit-identical legacy outputs.

| Cutoff | G48 edges | G48 mouths | G48 sources | G48 confluences | G96 edges | G96 mouths | G96 sources | G96 confluences |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 500000 | 6533 | 1171 | 1914 | 743 | 35775 | 3754 | 6837 | 3083 |
| 1000000 | 3848 | 648 | 1035 | 387 | 24274 | 2537 | 4634 | 2097 |
| 2000000 | 1846 | 289 | 430 | 141 | 13271 | 1311 | 2342 | 1031 |
| 4000000 | 900 | 122 | 158 | 36 | 6196 | 530 | 894 | 364 |
| 8000000 | 466 | 60 | 69 | 9 | 3144 | 234 | 346 | 112 |

G48: 13001 raw edges, 537 retention components, 91 potential whole tiles, liquid/coastal 3882068040. G96: 57884 raw edges, 1045 components, 546 potential whole tiles, liquid/coastal 15514263700. No lakes/wetlands actually materialized. Seed 20261012 only. Counts refer to edges/sources/mouths, not independent named rivers.

## Diagnostic visual review

From this lab checkout:
```powershell
dotnet run --project GlobalArena.Benchmarks -c Release -- --suef-river-preview
```
Outputs artifacts/suef-lab03b (optional next argument overrides path). For each G48/G96, compare 4M, 8M and exploratory 16M cutoffs at identical focus tiles and radius 5. Two samples per resolution, median mouth among courses above 16M and midpoint of its strongest upstream branch above 16M. This selection is deterministic but biased toward large courses; samples may overlap if branch short, are not same locations across resolutions, and do not represent all waterways. If no mouth meets highest threshold, reports absence instead of fabricating a view. Up to 12 SVGs.

Blue strokes follow actual physical polygon edges with fixed width, no discharge-width or navigation semantics. SVG metadata carries edge ID, endpoints and flow for diagnostics only. Existing terrain polygons unchanged. Test compares actual IDs, endpoints, flow, exact shared polygon vertex coordinates, deterministic output, unchanged terrain, and empty high-cutoff overlay. No production UX proposal. No changes to hydrology algorithms, final cutoff, tactical rules, terrain, economy or CI workflows. No local compilation or visual export performed here; CI and manual review pending. No merges. Reassess density in local tile units, longer paths and regional independence before locking calibration. Maintain approved discrete tactical invariant; later river conditions may be discrete, no hidden raw-flow military penalties.
