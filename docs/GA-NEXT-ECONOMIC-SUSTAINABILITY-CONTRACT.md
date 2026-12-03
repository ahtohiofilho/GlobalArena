# GA-Next — Economic sustainability and asset degradation contract

Status: approved conceptual design, 2026-12-02. Not a runtime implementation or a calibrated economic policy.

## 1. Purpose and approved principles

A civilization must be able not only to acquire assets but also to sustain its entire demand-generating inventory. The existing economy must not allow strategically unproductive accumulation of fleets or other assets to create unbounded treasury income merely because they increase commodity demand.

- Inventory includes workers, productive and logistical infrastructure, future military units and other demand-generating assets. Every such element contributes to recurring economic burden through its existing commodity demand profile.
- Value the full generated demand (not just fulfilled purchases) as an abstract recurring economic burden. This is not an individual purchaser wallet, material invoice or wage simulation.
- Economic result is production value less inventory demand value, with consistent treatment of spatial prices and existing freight and other costs. Positive result can accumulate treasury; negative result can consume treasury reserves.
- Uncovered negative result may generate asset degradation and loss, including population decline.
- Attribute degradation to the commodities contributing to the deficit, then to the assets that generate their demand. Reuse actual demand contributions rather than inventing vulnerability coefficients or arbitrary priority orders.
- The kernel is blind to social, biological and military semantics. No immunity or special essentiality hierarchy: a worker can be removed because of stone-related economic insufficiency, not only food. Do not distinguish death, emigration, deprivation or other narrative explanations at the authority layer unless a later separate design explicitly requires it.
- The same economic relationships determine expansion, sustainability and contraction; avoid artificial caps or scripted crises.

## 2. Candidate accounting and attribution

For a civilization c, commodity i and asset j, define D[c,j,i] as the existing demand contribution of that asset. D[c,i] = sum_j D[c,j,i]. For a simplified single-price local market, burden C[c] = sum_i p[i] * D[c,i]. Production value V[c] = sum_i p[i] * O[c,i]. Candidate operating result R[c] = V[c] - C[c].

The actual spatial implementation must reconcile owner, node, commodity, price and units using authoritative market evidence; a global uniform price is not approved. If local prices differ, use the actual valuation contributions, not unweighted quantities across heterogeneous prices.

Let L[i] = max(0, C[c,i] - V[c,i]), and U be the aggregate deficit left uncovered by treasury reserves after offsets from surpluses and existing costs. Where the deficit attribution denominator is positive, a candidate allocation is:

    W[i] = L[i] / sum_k L[k]
    A[j,i] = C[c,j,i] / C[c,i]
    pressure[j] = U * sum_i W[i] * A[j,i]

At equal local prices the second ratio reduces to the asset's demand quantity share. This is a candidate procedural attribution derived solely from existing economy values. No additional vulnerability multipliers. The sum of pressures must reconcile to the uncovered deficit, not the sum of gross per-commodity losses. Zero denominators and freight-only residual losses must be handled explicitly, never by inventing demand shares.

A pressure allocation is not yet a physical asset-loss rule.

## 3. Open design / implementation gates

- Establish monetary consistency: the current economy begins with zero treasury and credits gross sales less freight. Replacing this with full abstract demand charges changes aggregate monetary creation, solvency, and opening growth. Validate the initial singleton economy before choosing a balance or source of liquidity; no automatic grants or rescue policy approved.
- Define valuation for zero supply, zero demand, missing price and spatially inaccessible commodities. A quantity without a market quote cannot silently receive a zero or infinite value. Preserve finite deterministic accounting.
- Determine precisely how freight, existing construction prepayment, capital activation and recurring demand interact, with no duplicate deductions.
- Preserve demand provenance per asset in the authoritative opening/temporal ledger, including installed capital and individual worker presence. Current aggregation by owner/node/commodity may lose asset attribution; retain auditable evidence without another market solve.
- Convert uncovered monetary pressure into physical losses: capital reduction is a candidate for continuous infrastructure; indivisible workers and future military units need a separately approved conversion rule. Do not invent replacement costs or coefficients. Decide accumulated fractions, rounding, deterministic selection, remaining inventory caps, excess pressure and zero eligible targets.
- Resolve timing of settlement, degradation and automatic births, including workers removed from queues or in transit, destroyed infrastructure dependencies, extinction and subsequent eligibility. Keep conservation, journal replay, deterministic hashes and privacy.
- Test marginal incentives. With p=sqrt(D/O) and fixed O, (O-D)*sqrt(D/O) can rise with D below O/3. Full-demand charging constrains excessive demand but does not by itself prove that every additional asset reduces net income.
- Evaluate survival and accumulation from zero cash, commodity deficits, balanced specialization, domestic demand-induced price changes, overbuilt unproductive inventory, productive asset loss and recovery/decline spirals. No arbitrary food exemption, last-worker protection, or minimum survival guarantee has been approved.

## 4. Sequencing and governance

Complete R239 demographic work first (positive individual waiting weights; zero total means no birth). Treat sustainability as a separate structural economic cycle, proposed before structural UI/data presentation and hydrology, with explicit integration gates. Existing economic and demographic fixtures remain historical baselines.

This contract approves conceptual principles, not the exact attribution math under all spatial and monetary conditions, conversion rules, numeric balance, or source changes. No implementation, merge or local test is implied.

## R240A diagnostic gate

Carry this approved contract forward from PR #856 without changing its rules. Base: #862 includes R239F (13/13 workflows, 99 exact trade publication checks) and the shared city-management contract. Manual population acceptance is explicit; the earlier manual investment checklist was not explicitly closed. No merge is implied.

First collect a shadow operating result without a new market solve or monetary mutation. Use actual seller gross and existing civilization credit (already net of freight and external tolls, with tax and toll income credited as before). Value full worker and installed-capital demand separately at the observed buyer-node commodity price. Missing price is not zero: report its demand and commodity coverage, and separately run a diagnostic sensitivity using the existing $1 initial reference quote for missing prices only. This is NOT an approved missing-price policy or an authoritative net result. A one-turn shadow result is not a counterfactual multi-turn simulation because the real baseline's cash, investment and population decisions remain unchanged. Report scaled integer money, and an observed-price partial result rather than a fully valued result when coverage is incomplete. Keep historical state hashes unchanged. Future gates: price/solvency contract; exact demand provenance without new rounding; debit/journal; degradation conversion and physical losses; coupled calibration and shared city manager. No arbitrary survival subsidy or loss coefficient.

## Progression calibration clarification (2026-12-03)

Use the sustainability mechanism to create genuine operating constraints and growth potential from a primitive opening, not to reproduce a predetermined historical development curve. Simple general rules apply across all scales; capital accumulation, construction effort, freight, marginal opportunity and recurring burdens should drive progress. Early gameplay must remain strategically meaningful rather than being compressed into a rush toward later mechanics. Historical analogies and extreme early-trade examples are qualitative diagnostic references, not mandatory era transitions, turn thresholds, distance limits or a fixed rate of growth. Avoid adding complexity solely to fit historical milestones. Evaluate representative openings, viable accumulation, investment trade-offs and emergent trajectories; distinguish exact technical invariants from qualitative gameplay calibration. The 149760 candidate and missing-price reference remain experimental and are not ratified by this clarification. No new numeric coefficients or runtime changes are authorized.

Calibration priority refinement: test transport costs, capital investment costs/effort and the productivity response to activated capital together with recurring demand and prices. Prefer simple functions with robust marginal behavior over narrow numeric optimization; avoid extreme outcomes while allowing the economy to evolve. No additional exponential curve, parameter, labor cap or separate charge is authorized by this refinement. See the autonomous city management contract for the existing root-response audit. Coupled reinvestment and sustainability must still be tested; isolated diminishing returns do not guarantee stable aggregate growth.
