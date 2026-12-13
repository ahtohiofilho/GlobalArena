# GA-Next — Economic sustainability and asset degradation contract

Status: revised conceptual design approved by the user on 2026-12-03, superseding the full-demand monetary burden and missing-price candidate. R240D.1 implements read-only evidence first; authoritative debits and asset losses remain separate gates.

## 1. Structural principles

- Every demand-generating asset (workers, installed productive/logistic capital, future military and industrial assets) generates a weighted reference basket for full sustenance. The same demand feeds the existing market; no second demand system.
- Distinguish reference need, actual received goods, maintenance consumption, excess receipt, and unmet material need. Keep the universal market law and spatial market allocation, all production sold, and no stockpiles.
- Charge only realized maintenance at the actual shared buyer-node commodity price. No invented quote for unmet demand; no reference-only valuation, price ceiling, historical quote, or zero-price fiction. A real observed zero remains distinct from no observation.
- Material insufficiency is not equivalent to a financial deficit. Cash cannot retroactively supply unavailable goods. Zero delivery with positive need means full material insufficiency for that commodity, not automatic loss of the entire asset or of unrelated revenue.
- The treasury represents abstract accumulated economic surplus, not individual buyer wallets or a closed monetary circuit. Excess goods above maintenance remain real sold/received quantities with existing revenues, but are not maintenance consumption or stock. The abstraction and its incentives must be evaluated before authority changes.
- The kernel remains blind to biological, social and military semantics. Use the existing demand basket and provenance, not arbitrary vulnerability, essentiality or asset priority coefficients. No immunity, automatic survival subsidy, scripted crisis or growth cap.

## 2. Realized accounting

At each existing owner/node/commodity demand bucket let D be generated need and Q the actual settled deliveries assigned to that owner at that node, not production at the source or all receipts of the shared market.

    C = min(D,Q)      realized maintenance
    I = D-C           material insufficiency
    X = Q-C           excess received
    D = C+I
    Q = C+X

Use the observed buyer-node price p (shared across owners at that tile) only when C>0. Charge B=p*C in the existing exact scaled integer money domain. If C=0, B=0 without requiring or manufacturing a price. Positive receipts with missing price are invalid settlement evidence. Zero receipts may coexist with a real shared quote from another owner's receipts.

For owner-wide existing net credit V (seller net + tax and toll receipts), available pre-credit cash A (after existing funding), realized burden B summed across markets:

    R = V-B
    remaining = max(0,A+R)
    uncovered = max(0,-A-R)
    A+R = remaining-uncovered

The covered/uncovered split remains a solvency diagnostic; see the signed balance amendment below. This was shadow arithmetic until the settlement gate. Do not deduct freight, taxes, tolls or prepaid construction twice. Financial and material pressure must be reconciled without double counting; no debt carry-forward or physical loss is implemented by this arithmetic. Historical full-demand diagnostics are retained only as comparative evidence, not the new authority policy.

## 3. Attribution and open gates

- Attribute maintenance and material insufficiency to actual worker and installed-asset contributions at each owner/node/commodity. Proportional allocation according to existing demand contributions is an implementation candidate; conserve quantities and stable identity, never transfer shortages or receipts between markets. Keep exact numerator evidence and distinguish rounding from policy. No independent priorities.
- Measure a weighted basket rather than a list of individually indispensable inputs. Do not sum unlike physical goods as a meaningful cross-commodity measure; the exact normalization/aggregation and substitutability of goods must be validated. The current primitive basket coefficients are not newly calibrated.
- Separate financially uncovered realized maintenance from already unmet material need. Define a consistent pressure representation, avoid charging the same need twice, reconcile funding and loss conversion, and resolve zero denominators and residual non-maintenance costs explicitly. The earlier monetary-only pressure formula is superseded, not silently reused.
- Establish physical conversion for continuous capital and indivisible units, fractions, timing, extinction, queues, transit, construction dependency and births. No new loss coefficient, replacement cost, or singleton protection is approved.
- Validate the actual one-worker, zero-cash opening, goods with no local access, partial and abundant supply, shared markets, international trade, unproductive demand generators, investment, and long-run survival/accumulation. In particular, realized-only charging can still reward demand-induced price increases or excess receipts; no claim of globally correct incentives follows from the isolated scarcity example.
- Preserve historical state and journal hashes in shadow gates, deterministic replay, exact conservation and privacy. Evaluate actual coupled trajectories before adopting a normal gameplay default.

## 4. Sequencing

R240A/B and R240C.1/C.2 remain historical approved technical gates. R240D.0 characterized the obsolete missing-price candidate. R240D.1 observes realized quantities and financial shadow from the existing verified local economic close, no second market solve. Next: exact per-asset attribution and primitive viability diagnostics, authoritative financial settlement, unified pressure and degradation, then integrated gameplay evaluation and autonomous management. No merge is implied.

## Historical diagnostics and calibration direction

The following prior entries document the original experimental model and progression direction. Their full-demand valuation and missing-price proposals are superseded by sections 1–4; retain their historical evidence, not their former policy.
 
## R240A diagnostic gate

Carry this approved contract forward from PR #856 without changing its rules. Base: #862 includes R239F (13/13 workflows, 99 exact trade publication checks) and the shared city-management contract. Manual population acceptance is explicit; the earlier manual investment checklist was not explicitly closed. No merge is implied.

First collect a shadow operating result without a new market solve or monetary mutation. Use actual seller gross and existing civilization credit (already net of freight and external tolls, with tax and toll income credited as before). Value full worker and installed-capital demand separately at the observed buyer-node commodity price. Missing price is not zero: report its demand and commodity coverage, and separately run a diagnostic sensitivity using the existing $1 initial reference quote for missing prices only. This is NOT an approved missing-price policy or an authoritative net result. A one-turn shadow result is not a counterfactual multi-turn simulation because the real baseline's cash, investment and population decisions remain unchanged. Report scaled integer money, and an observed-price partial result rather than a fully valued result when coverage is incomplete. Keep historical state hashes unchanged. Future gates: price/solvency contract; exact demand provenance without new rounding; debit/journal; degradation conversion and physical losses; coupled calibration and shared city manager. No arbitrary survival subsidy or loss coefficient.

## Progression calibration clarification (2026-12-03)

Use the sustainability mechanism to create genuine operating constraints and growth potential from a primitive opening, not to reproduce a predetermined historical development curve. Simple general rules apply across all scales; capital accumulation, construction effort, freight, marginal opportunity and recurring burdens should drive progress. Early gameplay must remain strategically meaningful rather than being compressed into a rush toward later mechanics. Historical analogies and extreme early-trade examples are qualitative diagnostic references, not mandatory era transitions, turn thresholds, distance limits or a fixed rate of growth. Avoid adding complexity solely to fit historical milestones. Evaluate representative openings, viable accumulation, investment trade-offs and emergent trajectories; distinguish exact technical invariants from qualitative gameplay calibration. The 149760 candidate and missing-price reference remain experimental and are not ratified by this clarification. No new numeric coefficients or runtime changes are authorized.

Calibration priority refinement: test transport costs, capital investment costs/effort and the productivity response to activated capital together with recurring demand and prices. Prefer simple functions with robust marginal behavior over narrow numeric optimization; avoid extreme outcomes while allowing the economy to evolve. No additional exponential curve, parameter, labor cap or separate charge is authorized by this refinement. See the autonomous city management contract for the existing root-response audit. Coupled reinvestment and sustainability must still be tested; isolated diminishing returns do not guarantee stable aggregate growth.

## Signed balance amendment (2026-12-13, operator decision)

Supersedes the capped actual debit in REC-C6A and the earlier no-deficit settlement assumption. The treasury books the entire realized maintenance burden once, even if the resulting balance is negative: S_next = S_open - already-authorized funding - pre-sale growth + verified net credits - realized maintenance. Negative balance persists in the same treasury, without interest, loan or separate debt currency. Ordinary production, trade, maintenance and already-financed construction continue; positive voluntary purchases require sufficient available cash at the existing admission boundary, including ground/productive funding and paid growth. No anticipation of future sales. Covered/uncovered measures are diagnostics, not another damage or debit. Realized material demand and capital degradation remain independent. Experimental policy only until gameplay calibration.
