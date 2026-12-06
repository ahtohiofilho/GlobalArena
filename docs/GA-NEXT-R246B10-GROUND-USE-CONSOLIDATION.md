# R246B10 — Ground use consolidation candidate

## Gate evidence from R246B9 (#978)
Both workflows passed; focused 357/357 tests. Actual telemetry, run 47650433337 job 146084985551. Four real closes each arm with same initial commands. All rows replay=true; production identical between arms: 4257217 in first close and 4643044 thereafter. No longitudinal river or river bank cargo observed. Do not force routes to manufacture positive evidence.

| Cycle | Arm | Physical freight scaled | Civilization credits scaled | Ground traversal cargo | Coast traversal cargo | Next max surcharge half-micro | Changed load keys |
|---|---|---:|---:|---:|---:|---:|---:|
| 1 | both | 2914192347150000 | 78714642146080000 | 72317400 | 14463480 | 427358 | 50 |
| 2 | active | 3383757309625000 | 85448182607325000 | 82562550 | 15726200 | 597304 | 80 |
| 2 | control | 3200914838890000 | 85642574131910000 | 79547080 | 15909416 | 946148 | 50 |
| 3 | active | 3674177381700000 | 85137116663940000 | 53987220 | 11568690 | 552831 | 84 |
| 3 | control | 3200914838890000 | 85642574131910000 | 79547080 | 15909416 | 1335241 | 0 |
| 4 | active | 3833975608405000 | 84964623239875000 | 57199470 | 11439894 | 528620 | 51 |
| 4 | control | 3200914838890000 | 85642574131910000 | 79547080 | 15909416 | 1627060 | 0 |

Turn 4: +19.78% freight, -0.79% credits, -28.09% ground traversal cargo. Largest applied-mode candidate surcharge declines after turn 2, while the non-applied control's candidate rises. Changed resource loads remain nonzero; no proof of convergence, no calibrated long-horizon claim. Keep current congestion references as experimental, no retuning on this one scenario.

## Separate use-consolidation hypothesis
Per R246 design: no open-sea or longitudinal river consolidation, no new depth/hull function. Start with physical ground and transverse crossings, port consolidation undecided (both types treated alike). Ice-specific eligibility must be examined before persistence. Congestion represents temporary traffic pressure; consolidation removes a part of virgin resistance through cumulative actual audited use. It cannot create monetary capital, titles, change capacity, or imply a bridge. Use the existing shared physical key and cargo unit, never participant geometry or candidate routes. If use history is ever persisted, update after each closed cycle; no same-close repricing, no duplicate direction/commodity counts. No assumed decay or reset. Cumulative use is a provisional hypothesis, not an accepted balance mechanic.

Detached candidate C(U)=Cvirgin*(1-v*U/(K+U)); v is the removable fraction of the existing free-flow cost (explicit experimental parameter, 0 <= v < 1); U cumulative actual cargo; K existing natural reference cargo provisionally reused to normalize exposure. C(0)=Cvirgin; marginal benefit decreases continuously. No new absolute cost floor; remaining nonremovable cost is a decomposition of existing reference, not a special modal limit. Compare whether this overlaps capital excessively; do not select numerical v or additional time constant. Capital still controls funded construction, cost, capacity. The four comparison arms are base, consolidation only, congestion only, both; test actual loads and investment response before activation. This increment only introduces pure arithmetic and unit checks, no live pricing, history state or extra workflow. No merge. CI pending.
