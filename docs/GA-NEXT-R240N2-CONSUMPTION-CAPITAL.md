# R240N.2 — Consumption, efficiency and investable surplus

Base #876, head 700c4db: 8/8 workflows successful. Native 29-close candidates passed, 58 owner-close observations and 762 worker-close observations per candidate. Existing economy remains legacy credit-only, H is not applied to production.

## Verified nutrition diagnostics

Experimental equal conversion 1 S per whole food unit and beta=.44, not approved balance. In both runs initial H is 1.3441488012865241 and 1.3714218898646762 for owners 1 and 2. For 149760 candidate H range 1.0920027919326196–1.4716768100733635; for 299520 range 1.10091922334345–1.470776804861105. Zero intake worker-closes: 0 in both runs. Source native jobs 144129767115 and 144129766711, GA_NEXT_R240N1_ROOT rows. Replay observations deduplicated by owner/cycle. Neither proves coupled stability or general nutritional adequacy.

## Exact retrospective accounting sensitivity

Keep the realized per-item maintenance cap for nonfood; compare charging all actually received food instead of just the maintained food amount. For each food at owner/node/commodity, additional charge = excess quantity times actual settled buyer-node price in the existing scaled monetary domain. Recover the exact price from maintenance burden divided by maintained micro-goods and basis points; assert divisibility. Positive receipt without positive need is already invalid in this market. Never infer a missing quote or use a new market solve. All existing freight and tax/toll deductions remain included exactly once in net credit.

| Candidate | Owner | Capped cumulative result scaled | Full-food cumulative result scaled | Full-food positive/zero/negative closes |
| --- | --- | ---: | ---: | --- |
| 149760 | 1 | 1117849660708560000 | 64287142145760000 | 21/8/0 |
| 149760 | 2 | 947858995770150000 | 0 | 0/29/0 |
| 299520 | 1 | 1544610835034930000 | 21532603896330000 | 14/15/0 |
| 299520 | 2 | 1123647579875590000 | 0 | 0/29/0 |

MoneyScale = 10^16. All four opening full-food results are exactly zero, with zero initial cash. These are recomputations on the existing trajectories, not a simulation of available capital, population or investment under full-food debits. New QA script repeats the exact accounting across both native runs without changing runtime.

## Structural issue, not parameter fitting

In a closed, isolated, food-only economy with one owner, all output sold and all receipts consumed, no freight, and equal buyer/seller price, food sale value and full food expenditure cancel identically: p*O-p*O=0 at every production level. A higher H or lower price cannot create monetary surplus in this interpretation. This is not a defect in the root curve, nor solved by changing demand magnitude. Current construction requires cash plus labor, not a physical food or material stock. Therefore a zero-cash singleton with this behavior cannot fund construction through food sales alone, though other production or other authorized sources could change its circumstances.

Consider explicit design interpretations, not hidden concessions:
1. Reference-maintenance surplus: treasury represents abstract economic capacity in excess of a reference reproduction cost, not the literal net of every household transaction. Actual food intake may raise H, while the same economy yields an abstract investable surplus above the reference charge. This does not mean the physical food was saved; no physical input recipe currently consumes it again in construction. Nevertheless it could overstate investable capacity or reward unproductive demand and must be tested. The current per-item cap is not yet coherent with a shared nutritional reference; a later gate would need reconcile the reference maintenance valuation and material sufficiency with actual food substitution, using actual prices and explicit allocation, not a fictional quote. This is a candidate interpretation, not an approved rule.
2. Full realized-consumption debit: literal monetary accounting for actual food use, coherent under that definition, but excludes cash accumulation from isolated self-consumed food. To permit autonomous capital formation requires an explicit separate resource/financing mechanism (e.g. a redesigned direct self-investment path using labor) or diversification/trade that actually provides net credit. Do not introduce an automatic grant or free capital.
3. Explicit competing allocation between consumption and investment: could introduce a real use trade-off, but requires revisiting the current all-received-food-consumed assumption and defining what happens physically and economically to non-consumed output. No phantom buyer, fictitious inventory or compulsory cap on H. Not authorized here.

Recommend first clarify the treasury's intended meaning in the existing abstract money-plus-labor construction model. Prefer preserving the user's previously approved abstraction where logically defensible, rather than retrofitting a household monetary circuit. Do not claim the alternatives are equivalent or that the capped model is validated for authority. Preserve independent commodity prices, H's root response, no stocks, and the principle of no arbitrary rescue. No new beta, S conversion, price, capital grant, live debit, degradation, runtime multiplier, or merge. CI pending; no local compilation.
