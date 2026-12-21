# WORLDGEN-14F — Scale-selective regional maturity

Base #1602 head 6641dd68b8c1e8b3294989c248fd955a93a6778c: all four workflows green, focused 20/20. In 14 matched center-field cases, the broad relaxation reduced the core median gradient in all 10 cases with core land edges; four had no core land edges. Largest low-relief patch grew in five cases and remained unchanged in nine. Every case lost coast edges at the fixed raw datum. G48 elliptical land flips 670/23042 and coast 2586→2437; island land flips 645/23042 and coast 4458→4184. Core medians fell from .052247→.033851 and .072030→.026698 respectively. The broad model changes the continental skeleton and does not yet justify full physical activation.

## Competing hypothesis

Reuse exactly the previous continuous regional envelopes, but attenuate only the shortest native detail band by 1−maturity. Keep regional, macro, local and curved arc-chain contributions intact (CurrentParent keeps radial/medium contributions and attenuates its micro band). No extra parent evaluation at each point; no new random draws. Default and disabled samplers keep previous arithmetic and accumulation order. This is selective smoothing, not sediment transport or a geological age simulation; even a fine band may create islands, so coastline preservation is not guaranteed.

Compare parent, broad relaxation and fine attenuation on the same 14 cases and fixed baseline datum. Use a common set of baseline land edges for gradient comparison, with land flips and coast measured separately. Report largest connected low-relief patch using one baseline cutoff, and parent/fine sampling duration. No artificial acceptance quota. The independent holdout remains untouched. Existing fault continuity contracts and morphology screening are selected; no full physical or viewer activation, no save or canonical geography change. No merge.

Next select a candidate only after comparing relief improvement versus coastline/land change; if insufficient, reconsider regional deformation rather than stacking layers automatically. Fault-wall integration remains a separate gate.
