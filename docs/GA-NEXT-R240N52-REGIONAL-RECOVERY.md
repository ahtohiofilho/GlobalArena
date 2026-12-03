# R240N.5.2 — Regional food supply and restart

Base #887 HEAD 791719d: all ten retrieved workflows successful. Dedicated job 144226037839, run 47098584880. Fixed census: six workers.

| Close | Control food micro | Global shock food micro | Global shock zero H workers |
| --- | ---: | ---: | ---: |
| 1 | 7357464 | 7357464 | 0 |
| 2 | 8147759 | 0 | 6 |
| 3 | 8574213 | 0 | 6 |
| 4 | 8795754 | 0 | 6 |
| 5 | 8908668 | 0 | 6 |

Global shock still produced 1911734 micro-goods of stone in close 2. Actual canonical ledger and replay confirm zero food and zero H in subsequent closes after explicit return to farming. This is evidence for a fixed-census absorbing state, not a final mortality or game-over policy.

## Regional experiment

Use the existing signed fine-world fixture, actual adjacent traversable land sites, complete twenty-item primitive demand, six workers, and explicit production orders. Select a productive donor site with a viable adjacent recipient site, using the existing low-cost natural freight fixture. Compare three trajectories from the same first close:
- Control: both civilizations farm.
- Global shock: both switch to stone for close 2.
- Regional shock: only recipient switches to stone; donor remains agricultural.

Require zero recipient food output in the regional shock, real positive food imports matched by donor exports, exact attribution of imports to recipient consumption, actual used trade edges, positive H, and recipient agricultural output after the explicit restart in closes 3–5. Reconcile journal replay, canonical nutrition records and monetary conservation for every close. No artificial food, forced H, changing freight coefficients during the experiment, or runtime changes.

This gate tests whether trade can bridge a temporary regional loss of agricultural output and prevent zero H; it does not establish persistent zero-to-positive regional rescue after isolation, a normal AI trajectory, or resilience across production and freight calibration ranges. The geography, adjacent sites and low-cost route are controlled fixtures. Fixed census excludes independent demographic rescue. CI pending; no local compile or merge.
