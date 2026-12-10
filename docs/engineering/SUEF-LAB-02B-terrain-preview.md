# LAB-02B — visual terrain reference (2026-12-10)

LAB-02A #1038, SHA 39f1c1d608df7cf34739c3e1f4124c1176124720: all three workflows / four jobs passed (R118 148949488354; state hash 148949488923 Ubuntu, 148949488950 Windows; focused 148949489616, 378/378). Seed 20261012, same-seed G12 replay passed. G48: 23042 tiles, 8064 land, 6367 coastal edges, 505 firm sea ice, generation 3634 ms; G96: 92162 tiles, 32256 land, 13391 coastal edges, 2031 firm sea ice, generation 11895 ms. Single CI timings, not production benchmarks.

| Terrain | G48 median / max component | G96 median / max component |
|---|---:|---:|
| Desert | 6 / 228 | 12 / 911 |
| Steppe | 5 / 126 | 14 / 492 |
| Prairie | 7 / 68 | 17 / 267 |
| Forest | 5 / 119 | 16 / 480 |
| Hills | 6 / 348 | 22 / 1414 |
| Mountains | 5 / 66 | 8 / 259 |

Existing angular fields grow in local tile extent as physical resolution increases. One seed is insufficient to set targets; prioritize visual review before changing scale or taxonomy.

## Local read-only preview
From a checkout of LAB-02B:
```powershell
dotnet run --project GlobalArena.Benchmarks -c Release -- --suef-terrain-preview
```
Writes SVGs under artifacts/suef-lab02b (optional next argument sets output directory). G48 and G96, three samples each: coast, forest, hills, selected by median matching canonical ordinal; not same geographic location or a statistical sample. Radius 5 graph steps, actual spherical polygon corners, orthographic projection centered on focus; equal graph radius, fitted extents, not equal angular scale. Existing provisional categories and sea-ice surface only. No region overlay, hydrology, infrastructure, units, interaction or Godot changes; not a production viewer. Test checks small radius-1 SVG determinism, tile IDs, metadata and polygon vertex count. CLI compiles through solution build but actual six exports need local execution/review. No generator, economy, persistence or CI workflow modifications. Do not canonize palette or sampling radius. CI pending; no merge.
