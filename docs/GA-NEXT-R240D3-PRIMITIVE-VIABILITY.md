# R240D.3 — Primitive viability, first diagnostic gate

Base #874 (7586a2fd): seven workflows green; R213 job 144090219587 emits R240D1_SHADOW_PASS, R240D2_ASSETS_PASS (99 closes, workers/productive/logistics/shortages) and R240C2_INVENTORY_PASS. No merge.

## Actual opening evidence

In the existing balanced-profile 99-close smoke, both civilizations begin with one worker and zero cash. The first settled close shows exactly 20 positive-demand commodities per owner, but only one received commodity (food id 8 for owner 1, id 4 for owner 2). Six foods each demand 999990 micro-goods, total 5999940. Basic goods ids 1/2 demand 1599984 each; twelve minerals demand 33333 each. Total 9599904; this is the doubled-basic balanced candidate (62.5% food, 33 1/3% basic, 4 1/6% minerals), NOT the original 75/20/5 primitive basket.

| Owner | Food received micro | Strict maintenance micro | Excess micro | Food need micro | Net credit scaled | Realized burden scaled | Shadow result scaled |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 1806736 | 999990 | 806746 | 5999940 | 13441411212960000 | 7439535603900000 | 6001875609060000 |
| 2 | 1880798 | 999990 | 880808 | 5999940 | 13714139544680000 | 7291587083400000 | 6422552461280000 |

Source: R213 #874 native job log GA_NEXT_R240D1_ITEM and SHADOW cycle=1; repeat replay evidence agrees for those rows. Strict food coverage 1/6 in both despite positive shadow cash. Under a purely illustrative equal-food conversion, pooled food coverage is 1806736/5999940 and 1880798/5999940 (approximately 30.1% and 31.3%). Neither measure proves physical viability or an appropriate loss fraction.

## Logical boundary

Distinct commodity markets and distinct asset needs do not imply that every food variety is individually indispensable. A worker receiving plenty of one food can satisfy more of its aggregate nutritional need than the per-item cap recognizes. Conversely, equating iron with wheat because both have a numeric quantity is unjustified. The existing settled food-intake projection already preserves all six actual food deliveries and exposes a nutrition candidate with explicit conversions. Do not replace or implicitly enable it, nor introduce a second market or a category price. Test whether substitutable uses are needed at the maintenance layer, preserving the separate commodity price and demand projections.

If a delivered excess becomes maintenance by substitution, the financial burden must be reconciled at its own observed price too: never claim the same quantity as both sustaining consumption and free surplus. No new conversion, weights, material-loss rate, singleton immunity, or production behavior is adopted. Equal-food pooling is a sensitivity only, not the general maintenance rule. Unmet needs for other commodities still exist.

## Next evidence

Reuse the existing 149760 and 299520 experimental 75/20/5 worker baskets, in two actual 29-close native runs with existing autonomous decisions and automatic births, without live debits or degradation. Check the exact opening basket and singleton-node evidence, deduplicate identical replay rows, reconcile financial burden and result across 58 owner/close observations per candidate. Report strict versus equal-food-pool coverage for the singleton opening and the number of commodities without receipt. Report positive closes and cumulative shadow result, not a counterfactual treasury or survival trajectory. Do not treat the total cross-commodity demand coefficient as a physical consumption unit. Compare both candidates without selecting a default.

CI pending. No local compilation, no merge, no runtime change. A later gate must assess the coupling of the chosen sustenance concept, actual cash, financial insufficiency, and asset degradation, including initial population and long-run incentives.
