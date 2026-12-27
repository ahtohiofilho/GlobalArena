# VISUAL-UNIT-01 — Civilian sprite foundation

## Engineering baseline
PR #1938 exact head abae19066e98dd7f7a6e83442fc3363ebfd6f68b has four successful workflows. Actual G48 runtime 52158503778 contains both UX-02 and UX-03 witnesses; focused kernel workflow 52158503789 reports 8/8 tests. Depth and state-hash expensive runs explicitly skipped. Integrated G96 and operator visual review are still open.

## Roadmap revision
Following operator acceptance of the new sequencing: pause further panel expansion after minimum interaction; develop representative 2D unit assets and inexpensive 3D infrastructure together with their map integration; resume contextual UI once these visual anchors can inform actual decisions. Expand the catalog only after representative art, scale, legibility and cost are approved. Keep national/global UI and competition rules separate; no change to simulation.

## First slice
- Four original static, transparent 48x64 illustrations in a single 192x64 SVG atlas: general worker, farmer, woodcutter, miner. These are visual study candidates, not final art or a production catalog. Commodity mapping is restricted to actual accepted producing workers; unclassified activities use the general figure.
- Reuse the existing relief SubViewport, camera and resident surface anchors. Use native depth-tested fixed-Y billboards with alpha cut and no shadows. No physics bodies, animation, additional rendering pass or per-frame allocation/rebuild of worker nodes on unchanged source/turn/resident window.
- One pooled representative per own occupied resident tile, using lowest worker ID for deterministic representation; a small count shows multiplicity. The old flat/strategic/review markers and canonical terrain picking remain. Selection is currently tile-based, at the foot marker, not a per-pixel sprite silhouette hit test. No extra information from hidden tiles; review shows its existing diagnostic presentation, not the sprites.
- Start with figure height 0.62 local relief units. This is a reversible trial scale, not a physical worker height law. No military unit activation; soldier art and industrial/other occupational sprites are deferred.
- Actual focused runtime checks atlas dimensions, resident scope, role/position/depth properties, unchanged-frame reuse and accepted movement; captures civilian-opening.png for visual inspection. Existing UX movement witness remains. These are engineering witnesses, not evidence of artistic quality, alpha coverage, visual occlusion in all geometries, GPU budget or integrated G96 performance. Test execution pending at publication.

## Next slice
Review the actual scene before freezing art or proportions; extend the same visual grammar to representative low-poly infrastructure, using existing canonical assets/anchors and shared materials. Compare silhouettes, surface fit and coexistence with units. Only then refine contextual commands and presentation. Preserve cheaper focused CI, full regression scopes and manual inspection launcher.
