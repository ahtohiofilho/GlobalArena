# R243O — Same-world visual comparison of A, B.1 and B.2

Certified base #933 HEAD 7dba2641: 4/4 workflows passed; focused job 145555160248, 344/344 tests. Three G18 seeds, same local runoff:

| Seed | A canonical | B.1 canonical | B.2 canonical | B.2 components | B.2 potential whole tiles |
|---|---:|---:|---:|---:|---:|
| 20261012 | 508 | 597 | 597 | 110 | 6 |
| 20261013 | 489 | 599 | 603 | 104 | 15 |
| 20261014 | 620 | 671 | 671 | 125 | 11 |

B.2 preserves eventual coastal runoff, not proof of physical lake extent. Connected equal-level component is a proxy, not full nested depression hierarchy. Prior R243N xUnit2031 correction affects only assertion syntax.

Opt-in GA_NEXT_R243O_COMPARE_HYDROLOGY=1 reuses the signed globe overlay and manual button. All three use same geography, seed, flow minimum 500000, uniform blue width/color, no navigation or thermal classification. A starts first, NEXT MODEL / OFF cycles B.1, B.2, OFF, A. Only B.2 has amber inset potential whole-tile markers, not actual lakes. All flows are derived by kernel, no renderer-generated drainage. Compare at identical camera position, inspect outlets, connected corridors and marked potential tiles. No classification, direction costs, world state, economy, AI or waterfilling changes. Legacy R243F/L diagnostic launch remains unchanged.

Windows: close prior preview. Use isolated GlobalArena-R243F-QA worktree, fetch before checkout. Run existing GA-Next-R243L-Abrir-Visual.ps1 -CompareHydrology; same balanced automatic-birth profile and environment cleanup. Press M for globe, take A screenshot, click NEXT MODEL / OFF once, take B.1 screenshot, click once, take B.2 screenshot without moving camera. Optional inspect a representative basin/foz at the same zoom for each model. Do not require repeated economic turns or prior UI retests. Expected reference 508/597/597 blue reaches and 6 amber tiles in B.2. Existing CI workflows unchanged; no new workflow or scenario. New opt-in rendering still requires actual manual acceptance; no local Windows compile, no merge. Thermal consistency, coastal gradient, navigation and directional cost remain open. No actual lake creation or authoritative transport deployment.
