# R240B.3 — Candidate valuation boundary

## Dynamic evidence (PR #867, 4/4 workflows passed)

Two actual native games, 29 closes each, original 75/20/5 worker-demand composition, legacy credit-only treasury, dynamic production and AI decisions. With the $1 missing-quote sensitivity:

| Worker demand | Red positive closes | Blue positive closes | Red cumulative operating result | Blue cumulative operating result |
| --- | ---: | ---: | ---: | ---: |
| 149760 micro | 29/29 | 29/29 | 107.464390070856 | 47.701579577015 |
| 299520 micro | 27/29 | 27/29 | 139.282553310998 | 31.352253987559 |

The larger candidate is negative in the first two closes in both civilizations. The smaller candidate is positive in both on all sampled closes, including the initial zero-cash opening. Both runs report zero physical freight, reconstructed from the sum of seller gross less existing total net credits, across all 29 closes; no human trade routes and no AI productive/logistic investments. AI movement remains active. These are not live net-debit trajectories, investment optimality evidence or multi-seed robustness guarantees.

Recommend 149760 as provisional experimental worker-demand baseline, not a final calibration or normal gameplay default. The commercial primitive target is consistent with these particular runs; the later stages remain unvalidated.

## Candidate missing-price rule

The universal market law is p(Q)=sqrt(D/Q), normalized at p(D)=1; Q=0 has no finite observed price. The proposed recurring burden uses current audited local commodity price when present, including an actual observed zero if permitted by the market. If no observation exists, use the existing universal normalization of one money unit per whole good solely as a reference valuation for the full generated demand at that location. Never publish this reference as an observed price, use it to create a delivery, replace market price history, or represent fictitious output. This is an explicit accounting convention, NOT a mathematical evaluation of p(0). No new coefficient or commodity-specific price is introduced.

Open risk: an absent-quote reference below a previous high scarcity price can create a discontinuity and perverse incentives (including stopping the last production of a commodity); a prior local quote is a plausible alternative, but can be stale and cannot handle never-produced commodities by itself. Global commodity quotes can misrepresent local accessibility. Neither alternative nor the reference-only rule is approved as authoritative. Validate discontinuity, marginal incentives, zero production, spatial accessibility, and future asset-loss outcomes before adoption; no immunity, subsidy, or automatic grant.

## Arithmetic boundary (pure candidate, no runtime integration)

For already net credited income I and available opening/post-funding cash B, sum full demand quantities times the appropriate local observed or reference price into C, in the existing exact scaled-money domain. Operating result R=I-C. Projected remaining cash max(0,B+R), uncovered max(0,-B-R). Reconcile B+R=remaining-uncovered. Freight and other existing credited net costs are not deducted twice. No uncovered pressure is yet assigned to an asset or recorded as debt.

The isolated helper and unit tests do not mutate state, journal, price history, actual treasury, demographic rules or market inputs. No source hook, UI, new default profile, or merge. Focused CI must exercise the new test class. Before implementation of net settlement, explicitly approve a missing-price policy and retain exact per-asset demand provenance (including existing rounding); conversion to physical loss is separate. The recommendation and test parameters are assistant-proposed, not newly ratified user decisions.
