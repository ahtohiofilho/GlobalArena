# R241H — Strategic trade-offs with growing population

## R241G closure

PR #903 HEAD a5d8a6b: all 26 retrieved workflows successful, no merge conflict. Dedicated run 47163750904 / job 144458036408 certifies 6 profiles, 12 arms, 144 closes and deterministic replay. Fixed population stayed at two; automatic births produced 22 workers at close 12 (20 measured in that cycle) in every growing arm. First trade at distance 1/3: freight 1x fixed 1/none, growing 1/5; 2x fixed 1/none, growing 1/7; 4x fixed none/none, growing 7/none. Thus population growth alone can create trade in these selected fixtures. At freight 1x and distance 1, fixed/growing final food 6.781583/50.606689, measured H sum 3.600343/37.777852, cumulative imports 13.755892/113.403653. Per-worker comparisons divide by opening measured census 2/20, not closing census including newborns. No universal fertility, welfare or freight optimum inferred.

## R241H design

Use singleton starts and existing automatic birth policy in every arm. Same signed world, natural transport and geography, opening treasury 5 money/civilization, inventory demand, automatic allocation and inherited H. Two actual site configurations: R241C strong origin and best viable vacant adjacent destination; R241E superior adjacent destination stress selection. Freight 1/2/4 crossed with geography gives six profiles. Both initial civilizations are neighbors. Reproduce the identical first three closes in four branches and verify identical pre-decision canonical hash. At turn 4 choose control, funded agricultural capital at origin, funded road to foreign neighbor, or physical movement to the vacant neighbor. Actor is the original donor worker in all branches. Actual earned budget is min(2 money, one quarter of cumulative net cash earned); same amount for both funded branches, debit at start, work rate 1 money per worker-turn; expansion retains cash and pays actual travel time. No later strategic commands. Close 12 is the observation horizon. No new policy or rule changes.

## Gate

Six profiles, 24 arms, 288 actual closes including repeated matched pre-decision closes. Retain R241G census, birth timing, exact parent H inheritance/replacement, food/production quantum, treasury, and replay. Check same fork hash and earned budget; same actor; exact work, completed projects and activation; road cost reduction; physical arrival at turn 5 and two donor-occupied sites; zero funding for control/expansion; owner and location restrictions. Report population, food, H, trade persistence, cumulative output and donor cash delta vs control. Birth counts and economic winners are not prescribed. No artificial equal monetary spending for movement.

## Limits

This is a single deliberate strategic order in a growing economy, not autonomous strategic AI or a complete playthrough. The two geography fixtures are intentionally selected, not representative. Freight grid, budget fraction, treasury and 12-turn horizon are QA choices. No new production coefficients, fertility function, purchased births or industrial demand stimulus. Static review performed; no local compilation or merge. CI pending.
