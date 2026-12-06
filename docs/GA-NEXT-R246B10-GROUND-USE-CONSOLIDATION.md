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

## Revised hypothesis — R246B10A

Original head 41eb7a3 passed all three workflows. User rejected reducing the established cost as the primary model and proposed an additional virgin penalty. User further requested identical inertia for consolidation and rewilding (resselvagificação). Replace the cumulative-only discount candidate rather than preserve redundant alternatives. Scope remains detached ground/transverse only; ports undecided, no longitudinal river or open-sea consolidation, ice eligibility open.

C = Cbase + Cbase * v * p + Scongestion. Cbase retains the existing capital-adjusted free-flow rate. v is the explicit experimental initial penalty, p the residual virgin share, 0 <= p <= 1. Fully virgin starts at p=1; fully consolidated p=0 preserves the previous base. Scongestion stays derived from the unchanged base, capacity and capital. No multiplication of congestion by virgin resistance, no capacity change or fictitious capital.

p* = K/(K+V), p_next = p + (p* - p)/d. K is existing natural cargo reference, V actual audited shared cargo from preceding close, d one explicit relaxation denominator for both directions (2 is illustrative). Reuse existing deterministic relaxation helper with ceil magnitude of step and nearest-millionth target. No binary use gate, separate decay coefficient, cumulative unbounded ledger, or indefinite consolidation. No traffic restores virgin resistance; heavy traffic tends toward consolidation. Finite recurring load has nonzero equilibrium (at V=K, p*=0.5); hence the user's exact half-per-use sequence is the limiting heavy-use case, not the result for every positive traversal. Equal gaps to opposing targets close at equal speed. This choice is a candidate, not a validated calibration; compare with the simple binary guardrail if warranted.

Only arithmetic and tests in this revision: no canonical history, no market activation or extra workflows. Check monetary overflow, symmetric relaxation, volume monotonicity, zero penalty and additive interaction with congestion. The natural K normalization and penalty relative to current capital-adjusted base are provisional design choices. Later integration needs sparse bounded state (virgin default), decay of previously used but idle keys, and same-close freeze/replay. No forced river route. CI pending after revision, no merge.

## R246B10B — Approved asymmetric aggregate inertia

User approved recovery (resselvagificação) inertia twice that of consolidation. This state abstracts the aggregate benefit of route use: physical passage/vegetation/terrain effects, accumulated knowledge of the route, familiarity, habit, logistics experience and reduced operational uncertainty; recovery represents loss of that aggregate benefit, not just biological succession. No separate psychological variables, memory ledgers, cultural or actor-specific modifiers. Supersedes R246B10A symmetric assumption, retaining the same equilibrium and additive virgin penalty. d_eff = d when target <= current, 2*d when target > current. With illustrative d=2, 50% of gap closes during consolidation and 25% during recovery; 2x is a denominator ratio, not an exact continuous-time half-life ratio. Recovery can occur at low positive cargo if equilibrium rises. No separate calibrated decay coefficient, binary gate, or additional persisted field. Guard representable denominator and use existing fixed-point inward relaxation. Absolute d, initial penalty and natural K normalization remain experimental. Physical ground/transverse only in this increment, no default activation or history. User has not selected port/ice scope. CI previous revision 2 workflows successful, focused in progress at time of inspection; new revision requires its own gate. No merge.
