# R241B — Integrated calibration: technical reference sensitivity

## Baseline evidence

R241A #897 HEAD a9d0cd3: screenshot 23 checks green, no conflicts; 20 retrieved workflow runs successful including dedicated job 144323763083 / run 47126367219. Four profiles, 72 postfork closes, replay true. With actual equal earned funding of 2 money, fast builds activate in close 5, slow in close 7. Road unit cost falls ~29.3%, crop technical quote rises ~41.4%. Farm final food and donor cumulative income exceed road in all four profiles; only fast farm reaches nonnegative cash delta relative to control by close 9. Freight 10x has no observed trade even after road activation. This is not a universal ordering or approval of final coefficients.

## R241B isolation

Use identical signed adjacent sites, six workers and fixed census, live nutrition and automatic local marginal allocation, three common closes, equal earned funding capped at 2 money / 25% of net earned cash, one same builder, work rate 1 money per worker-turn. Compare no investment, road, farm for closes 4–15. Freight 1x and 4x (an intermediate QA point between R241A 1x and 10x), same slope and primitive output. Vary one K at a time: road/farm references in money (2,2), (1,2), (8,2), (2,1), (2,8). Ten profiles, 30 shared closes plus 360 postfork closes. No new grants, orders or post-genesis coefficient edits.

The shared agricultural K is read from the existing immutable canonically hashed productive reference ledger when the mineral-enabled technical profile is used. All six crops share that single reference; the no-argument catalog continues to produce exactly the existing defaults. All other technical references and primitive efficiencies remain fixed and the journal validates their exact match. Zero K remains invalid under the ledger constructor. The road K is set through the signed natural transport seeding policy at genesis; the selected crossing reference is asserted as base K plus the exact quadratic surcharge reconstructed from signed elevations. CI keys the matrix by base K and checks the separately logged effective K and invariant surcharge. The fixed construction work-per-money parameter is separate from either technical K. No new saved fields or hashing format changes. The configurable agricultural reference is a runtime generalization of the existing mineral-enabled candidate, not a change to the default calibration.

## Gate and interpretation

Preserve exact R241A funding, one-worker work/activation, opening productive quote, authoritative freight quote, treasury, food, exact production quantum, fixed census and independent replay assertions. Check canonical hash differs for non-default agricultural K. Dedicated CI parses all 390 closes (360 explicit postfork rows and 30 shared closes executed by test), checks equal earned cash and unchanged control across K profiles, unaffected funded arm invariance when only the other K varies, same required work and activation, no premature benefit, monotone direct technical response. Report turn 9 and 15 cash deltas (includes initial debit), first nonnegative cash delta at/after activation, first nonnegative cash delta sustained through the observed end, cumulative food delta, final output, imports, aggregate H and effective quotes. Nonnegative observed delta is not guaranteed future payback. No required economic winner; no target output growth or forced trade.

## Scope / next

The intermediate freight point, K grid and observation horizon are QA choices, not production coefficients. Road reference changes the land seeding band at genesis, not just one edge; no other road investment is ordered in this fixture. No normal singleton start, expansion, growing census, long-distance trade or autonomous investment decisions yet. Analyze actual CI observations before deciding whether to vary primitive s or move to concentration versus expansion. No local compilation or merge. CI pending.

## R241B correction — terrain-conditioned reference

HEAD b4aa605: eight workflows failed, all exclusively on the ten new R241BCapitalReferenceSensitivity cases at line 7772. Existing tests in those logs passed. The initial assertion incorrectly equated the land base quote to the terrain-conditioned edge quote (observed surcharge 6160 money micro at every tested base). Preserve the canonical slope rule; assert base plus independently calculated surcharge and distinguish base/effective K in the workflow. No production code or calibration coefficient changed in this correction. CI must rerun before closure.
