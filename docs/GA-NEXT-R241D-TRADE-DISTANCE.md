# R241D — Trade onset across ground distances

## R241C closure

PR #899 HEAD 087a361: 22 retrieved workflows successful, no merge conflict. Dedicated run 47147749972 / job 144400376509 certifies six profiles, 18 common and 216 postfork closes, replay. The actor traveled 1.4 turns, reached the vacant neighbor on turn 5, and produced there for 10.6 worker-turns through turn 15. Source primitive best crop quote 1.986722, destination 1.913386. At freight 1x, final food was 23.476965 control, 24.194035 expansion, 25.977381 / 32.853213 / 42.146012 farm K=8/2/1. Expansion cash was below control at both freight factors; concentration beat expansion in this fixture, not a general finding. Fixed census, excellent origin, slightly inferior destination, no new resource access objective. No final balance approval.

## Design

Keep R241B/C signed geography, six fixed workers, live H, inventory demand, automatic local marginal production, default capital references, no funding, no movement after genesis, same donor. Use 1,2,4,10 times natural freight base (slope surcharge unchanged) and exact shortest ground-only hop rings 1,2,3. Ring 1 retains the established adjacent recipient; other rings choose the viable site closest to the adjacent recipient's six primitive crop quotes by sum of absolute differences with stable ID tie break. This reduces but cannot remove geography as a confound; distance comparisons are descriptive, freight comparisons within each ring are matched.

Independently compute shortest ground-only cost from the signed terrain graph using natural edge costs. This is a diagnostic, not a claim about the actual settled trade route; maritime or alternative market routing may differ. No change to transport, capital or economic rules. Measure all-item and food imports, first observed trade turn, active trade turns, cumulative and final volumes, gross sales, freight, treasury and H over 12 closes per profile. No forced trade or expected monotonic economic outcome. The initial population is intentionally not the production singleton start.

## Gate and limitations

12 profiles, 144 closes; check signed geographic selection, fixed population/location, no projects, actual treasury reconciliation, imports equal exports, exact production/food/efficiency and replay. Gate verifies matched sites/crop quotes across freight factors and positive monotonically increasing minimum ground cost, not prescribed trade onset. Distances, freight factors, matching criterion and horizon are QA choices. This is one donor and three counterpart sites on one signed world, not global calibration, not controlled sea-distance or route-attribution study, no autonomous expansion, no capital feedback yet. No local compilation or merge. CI pending.

## R241D correction — compiler scope

HEAD e07493f: dedicated R241D, focused CI and Windows/Linux hash validation logs all report CS0136 at FoundationTemporalEconomicJournalGateTests.cs line 7846. The inner recipient crop-matching local `baseline` conflicts with an existing enclosing declaration. Rename it to `adjacentRecipientCropQuotes` without changing matching, topology, coefficients, assertions or runtime. No test results are inferred from the failed build. CI must rerun before closure.
