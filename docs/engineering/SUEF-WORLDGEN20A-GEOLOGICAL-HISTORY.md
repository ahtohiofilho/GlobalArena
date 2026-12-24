# WORLDGEN-20A — Three-era geological history

Base #1808 82955b3: four green workflows, 47 focused tests. Local DiverseSummits 271828 review: increased contrast but rounded summit persisted; river still fell back to a stroke before the coast. Preserve DiverseSummits in the catalog, do not continue cosmetic point fixes. Operator proposed a chronological geological construction with old, intermediate and young relief, integrating volcanism and faults, then a general physical recomposition.

## Shared age operator

The new explicit GeologicalHistory model assigns the existing signed broad, medium and micro deformation events to three epochs using independent deterministic seed domains. No extra foci, tiles or geological passes. Age 0/1/2 is the count of subsequent abstract weathering intervals, not years. A radius R becomes min(pi,R sqrt(1+age)); amplitude A becomes A times the ratio of original/expanded spherical cap area, using sin²(R/2). This approximates spreading and attenuation, not conservation of geological volume. Both uplift and subsidence weather. Older relief is rounded, intermediate positive events blend rounded and sharp kernels, recent positive events use (1-r)(1-r²) with a nonzero one-sided apex derivative. Negative events remain smooth. Younger positive medium/micro foci also have an independently oriented fold axis and aspect from 1 to 2 (intermediate up to 1.5). Axis contraction stays within the support; age expansion is accounted for before the existing spatial index is built. Broad events are aged as well, without extra fold axes.

Each event's surviving contribution is summed in the same field evaluation; this is a linear-superposition approximation to three successive constructions and weathering, not a nonlinear erosion simulation of the entire evolving surface. All scales can occur in each era. Equal-probability era draw, sqrt growth and the shape blend are first-arm choices, not real-world constants. Do not impose three geographic masks or a quota of mountain types. Existing model arithmetic, seed draws, resolution and default remain unchanged.

## Integration sequence

20A: age-aware signed relief, sampled on the same continuous spherical geometry, then existing geography pipeline. Unit and indexed replay tests; matched G48 seeds 271828 and 65537 compare all three models and verify drainage, runoff balance and productive-area invariants. Report topographic contrast and cost; no numerical beauty quota. Existing Godot smoke remains the CurrentParent regression.
20B: apply the same chronology to existing volcanic foci (already age/heat/subsidence linked; explicit extinct state and surviving relief) and finite regional faults (age-dependent residual discontinuity, retain actual bank geometry). Reuse existing features, not a second volcanic/fault field. Do not change established heat/transport contracts arbitrarily.
20C: ensure finalized geological field precedes coherent climate, sea, drainage and conserved water preparation; avoid repeating the full worldgen for each age. Existing opt-in physical preparation still has its accepted downstream fault and volcanic handling in 20A, so this is not yet the complete chronology.
20D: address observed river fallback through a general treatment of physical wet boundaries and certified sections, not further per-mouth aesthetic patches; retain physical shoreline cutoff.
20E: targeted visual and computational acceptance, then close. Goal: adequate graphics, no physical absurdities, low runtime cost. Not extreme realism. No new lava simulation or tectonic time evolution.

No merge/default activation. CI pending.
