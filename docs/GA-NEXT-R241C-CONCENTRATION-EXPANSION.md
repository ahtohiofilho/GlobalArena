# R241C — Concentration versus physical expansion

## R241B closure

PR #898 HEAD 58c6ee9: all 28 retrieved workflows successful, no merge conflict. Dedicated run 47139813703 / job 144371884967 certifies ten profiles, 30 common and 360 postfork closes, exact replay. Under freight 1x, final food at turn 15 is 23.476965 without funding, 25.977381 at farm K=8, 32.853213 at K=2, 42.146012 at K=1. Investor cash relative to control first becomes nonnegative and stays so within horizon at turn 8 for K=1 and 9 for K=2, not for K=8, at both freight factors. All road arms remain cash-negative versus control through turn 15. At freight 4x, turn-15 food imports are zero in control but 4.139032, 1.891534, 1.594624 at road base K=1,2,8 respectively. The stronger road response does not imply larger investor cash return. This closes the scoped technical sensitivity gate, not final economic calibration.

## R241C design

Reuse R241B signed geography, fixed six-person census (three per civilization), inherited H, endogenous nutrition, automatic local marginal allocation, inventory demand, initial treasury, seed, actual earned-budget cap, fixed work rate and road base K=2. Compare freight 1x/4x and agricultural K=1/2/8 (six profiles). Three common closes then three counterfactual arms from the same immutable state, through close 15:

- Control: remain concentrated and produce automatically, no new orders or capital.
- Farm: invest actual earned capital up to 2 money or 25% of earned net cash in the shared agricultural pool at origin, same first-ranked donor worker builds; no later orders.
- Expand: same first-ranked worker receives one persistent Move order at close 4 toward best viable vacant adjacent ground tile (highest primitive crop quote, stable ID tie break; exclude foreign site). No funding, no fabricated teleportation or grant. Capital is retained in treasury; actual travel consumes worker time and production resumes automatically on arrival. Other workers remain in their original sites. No claim of political title or automatic city creation by movement.

A move and construction are not equal monetary costs: this is intentional. Compare choices facing the same opening resources, not forced expenditure. The second tile may change local marginal allocation and market geography even if its natural crop quote is lower; no economic winner is required.

## Gate

Execute 18 shared and 216 postfork closes; preserve treasury reconciliation, funding/activation, technical quote, nutrition, fixed census, production quantum and replay assertions. Log target geography, movement order, actual travel and production time for the same actor, destination production, location count, cash and income relative to control, food output, imports and H. Gate proves target is vacant initially and distinct from foreign site, same site across all profiles, one move order, positive actual travel and later target production, other workers stay, no new funding for expansion, two donor-occupied tiles at end, matched control and expansion invariance across unused agricultural K. Funding arm alone changes agricultural capital; no economic outcome assertion. No runtime rule or production parameter change.

## Limitations

This is a controlled first adjacent expansion under fixed census, not AI decision testing, newborn migration, city founding, a normal singleton start, multi-hop network, or long-run metropolitan formation. Chosen neighbor, two freight factors and 15-turn horizon are QA choices. No local compilation or merge. CI pending. Analyze actual returns before testing additional distances, heterogeneous sites and endogenous population/AI expansion.
