# R240D.0 — Missing-price boundary before financial settlement

Base #871, head d64b52d: six workflows and nine jobs successful. The installed and worker demand provenance gates remain unchanged. This is a diagnostic/design gate; not a policy approval.

## Exact counterexample to the current reference-only candidate

Consider one owner, one local commodity, fixed demand D=1 whole unit, no freight or tax changes, and all output sold locally at p=sqrt(D/Q). Under R240B.3 the full demand is charged at the observed quote when present; if absent, the proposed diagnostic reference is 1. The following values are exact in whole units.

| Delivered Q | Observed quote | Sales | Full demand burden | Operating result |
| --- | --- | --- | --- | --- |
| 0 | absent | 0 | 1 (reference only) | -1 |
| 1/4 | 2 | 1/2 | 2 | -3/2 |
| 1 | 1 | 1 | 1 | 0 |
| 4 | 1/2 | 2 | 1/2 | 3/2 |

In this isolated case, stopping the last scarce production increases the candidate result by 1/2 despite the lost sales. This is a mathematical counterexample to a universal no-perverse-incentive claim, not proof of actual AI or market allocator behavior. The exact unit tests characterize the first two rows using the existing candidate evaluator. In general for positive Q, R=(Q-D)*sqrt(D/Q) and R tends to negative infinity as Q approaches zero; a finite missing-only convention cannot be continuous with this unbounded expression over a continuous domain. The real engine uses discrete quantities; characterize its lowest positive delivered quantity separately before adopting a rule.

## Decision candidates (not authorized)

- Reference-only: retains universal normalization and no history dependency, but creates the documented discontinuity.
- Previous observed local quote with reference fallback: can avoid an immediate burden drop after disappearance, but introduces stale quotes, path dependence, and a fallback for never-produced commodities. No quote may be borrowed silently from a spatially inaccessible market.
- Finite scarcity treatment applied consistently to both scarce and absent markets: potentially avoids the discontinuity, but changes the burden contract for observed high prices. A capped or regularized burden is a new policy, not an existing universal market price. It requires explicit approval and diagnostic comparisons; no cap or new coefficient is selected here.

Recommend testing the third family against the simple reference baseline and prior-quote alternative before choosing an authoritative policy. Preserve the universal sale price law, observed prices and all real deliveries; any alternative burden valuation must be separately identified and cannot create output or seller income. No automatic subsidy, price publication or debt assumption.

## Settlement gate

Once an explicit valuation convention is approved, derive actual net credit from the existing settlement (do not subtract freight, external tolls, taxes or prepaid construction twice). Value complete generated demand at owner/node/commodity granularity, retain the observed versus reference components, and reconcile exact scaled monetary amounts. The approved conceptual contract permits a deficit to consume reserves; the existing candidate separates nonnegative remaining treasury from uncovered pressure. Conversion of that pressure into asset loss belongs to R240E. Do not silently introduce a debt carry-forward, rescue grant, or a new worker-demand default. Evaluate live trajectories only after settlement policy is approved.

The new tests do not run a market, mutate authority or change hashes. They document a known flaw in the candidate, not a proposed correction. Keep draft, stacked on #871, no merge. No local compilation; CI pending.
