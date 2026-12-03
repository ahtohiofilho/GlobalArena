# GA-Next — Autonomous city management and emergent economic expansion

Status: approved product direction, 2026-12-03 (Recife discussion dated night of 2026-12-02). Conceptual contract, not runtime policy or calibrated coefficients.

## 1. Gameplay division and shared authority

The human player should make strategic decisions rather than routinely micromanage individual worker allocation. Both human and AI civilizations must have the same autonomous operational economic management mechanism, enabled by default in the intended production profile. Existing individual automatic production is a baseline, not the complete manager.

The operational manager should handle allocation of available workers, productive opportunities, utilization of installed capital, and economically justified local expansion. Human strategic directives remain explicit: the player may choose to colonize a particular tile for strategic reasons even if the autonomous manager would not currently choose it. AI strategic reasoning is a separate layer, not a source of artificial bonuses. Automatic management must respect authorized orders, knowledge, physical location, actual travel, financing and infrastructure completion; exact priority/override UI and investment authorization boundaries remain to be designed. No automatic revelation of hidden terrain or foreign data.

## 2. Concentration versus expansion

Territorial expansion is not an independent operational objective or reward. Moving a worker to another tile must be justified by its economic opportunity relative to continuing to develop the existing node. Existing AI expansion incentives must be audited and recalibrated, not assumed to already satisfy this contract.

A growing city should exploit installed productive capital, natural potential, local demand and the absence of inter-node freight for local transactions. A new node requires its own initial infrastructure and actual movement and may incur freight. On the other hand, marginal returns to additional labor or capital at an established node may diminish, and the initial increments of productive investment at a new node may be less costly than equivalent expansion at a mature node.

The resulting trade-off should allow profitable concentration as well as economically justified neighboring expansion. Indiscriminate settlement should not be intrinsically advantageous. Efficient infrastructure, even when expensive, combined with natural productive potential should be capable of supporting profitable investments. Do not introduce fixed target populations, arbitrary penalties for territory, mandatory settlement spacing, expansion quotas, or preset city hierarchy to force the result.

Evaluate alternatives using existing or explicitly approved economic relationships (marginal production, demand, prices, freight, capital cost/efficiency, travel opportunity cost, future recurring inventory burden). Do not simply maximize gross production, current revenue or territory. Investment comparisons must account for the relevant time horizon and opportunity cost without double-counting capital charges or freight. Exact marginal-return functions, investment increments/cost curves, forecast horizon, search neighborhood, joint allocation and capital budget are open calibration/design matters; this contract does not approve particular formulas.

## 3. Emergent metropolitan influence

A nearby settlement economically justified by the development of an existing city is operational expansion, not necessarily a strategic colonization decision. A metropolis and neighboring productive nuclei should emerge through actual spatial economic relationships, not through a declared administrative entity, scripted metropolitan radius or mandatory dependence relationship. Strategic distant colonization remains a distinct player-directed or AI-strategic action. The operational/strategic boundary must not be defined solely by a hard geographic radius; exact scope and controls remain open.

## 4. Future commercial calibration targets

The user corrected the proposed primitive-trade trajectory. These are observable calibration targets, NOT hard-coded historical eras, technology locks, turn thresholds, mandatory distance caps, or a new market algorithm:

| Economic maturity (historical analogy only) | Desired international trade behavior |
| --- | --- |
| Primitive | No international trade in representative primitive openings. |
| Classical antiquity equivalent | Minimal external trade, normally limited to at most hundreds of kilometers, not Brazil-to-India-scale routes. |
| More advanced | Intermediate commercial reach/intensity between ancient economies and the Age of Discovery. |
| Next | Incipient global commerce. |
| Subsequent | Progressively mature global commerce. |

Achieve these through gradual calibration of economic/logistic relationships, infrastructure, productive scale and trade opportunity. Define physical distance mapping, representative seeds, maturity measures, international versus domestic inter-node transactions, route distance metric, volume and frequency before certification. Existing audit PR #861 confirms exact publication/geometry but not allocator optimality; long sparse international flows are known calibration observations, not a renderer defect. Do not force zero international trade via arbitrary prohibition without explicit later approval. Do not conflate absence of international trade with absence of domestic sales or domestic inter-node freight.

## 5. Incremental opportunity evaluation — design refinement

User scenario: node A has 10 workers and good shared agricultural infrastructure, with natural comparative advantages in wheat, barley and corn. Neighbor B is empty, has no installed agricultural capital, and its strongest crop is rice. For each additional available agricultural worker, the common manager should compare the feasible marginal opportunities across crops at A and B, including B's potential after an initial investment. Do not require A to reach a predetermined population threshold before considering B. Natural potential alone does not establish profitability; existing installed capital, local demand, marginal output and price changes, time/cost of physical relocation and building, freight, and future sustainability charges matter. The existing generic agricultural infrastructure benefits all six crops, not crop-specific buildings.

The user requires a computationally tractable approximation, not exhaustive mathematical optimization. The following is a candidate architecture, not approved numeric coefficients or final algorithm:
- Build a shared per-close opportunity index by owner/node/activity using static natural potential, installed capital, relevant worker effort, last closed price/demand information and existing freight/travel evidence. Distinguish absent market price from zero; use a bounded internally consistent estimator for an empty destination, not a fabricated authoritative quote.
- Evaluate currently available workers (new arrivals/newborns and genuinely available effort) and screen incumbent opportunities; don't gratuitously cancel manual or ongoing work. Group economically equivalent workers where exact inputs permit. Consider existing local activities and known, reachable adjacent opportunities, then progressively widen the search only where justified. Avoid scanning every tile for every worker. No hard metropolitan radius is approved.
- Compare staying, relocating without new capital, and relocating with a feasible initial productive investment. Optionally compare incremental investment at A. Use real investment/activation rules; B's future capital is hypothetical until funded and completed. Do not treat cash funding alone as installed capital, and include builder effort and relocation in the opportunity comparison.
- Cheap first-pass marginal estimates should reuse existing production/price/cost functions and account for incremental output's effect on existing sales, not just gross output multiplied by stale price. Estimate changes to net civilization result, including relocated demand, freight and future recurring inventory burden after sustainability implementation; avoid double counting. Reuse route caches and shared node/commodity estimates. Reserve provisional worker/capital allocations and update affected scores after each accepted decision so identical workers do not all follow stale rankings. Tie breaks and resource budgets must be deterministic. No new complete market solve for every individual alternative in normal gameplay. Use a limited exact reference comparison offline or as a bounded diagnostic/shortlist validation only if performance allows.
- Runtime decisions are plans, not guaranteed profit or authoritative market outcomes. The real calendar, construction financing, physical movement and market close retain existing authority and replay. Validate approximate rankings, regret and time/allocation cost against exact reference samples across seeds, city size and resource diversity. No fixed performance budget or investment horizon has been approved.
- Human financial delegation remains explicitly open: advisory investment suggestion, player-authorized spending budget, or another UI/control model. Same opportunity estimator for both owners, different authorized decision rights if configured. Do not automatically debit human treasury merely because a recommendation exists. AI may plan migration with an initial capital target, but execution remains subject to funding and physical construction rules.

Source audit at PR #862 base: FoundationPersistentEconomicAiPolicy currently uses a population-weighted adjacent destination potential hurdle (including available.Length multiplier, minimum three available workers and two-times source term), rather than an explicit stay/develop/relocate-with-capital comparison. This is a plausible expansion incentive, not a demonstrated sole cause of observed AI behavior. FoundationFrozenMarginalRevenueEstimator is an existing diagnostic frozen-market approximation; FoundationBaseMarginalRevenueEvaluator provides an expensive exact reference and equivalent-worker reuse; FoundationNewWorkerProductiveMarginalProjector uses full solves for existing productive archetypes. Reuse concepts or tested primitives where compatible, not uncritically activate historical diagnostics: mineral/installed demand, balanced economy, spatial migration and the future net-result model require verification.

## 6. Dependencies, governance and validation

- R239 population policy and R239F audit remain intact; no changes here.
- Coordinate with the separate sustainability/degradation contract PR #856: compare investments against recurring inventory demand valuation, treasury and insolvency effects once available. Do not prematurely invent an additional maintenance system.
- Implement in incremental gates. Audit current AI action scoring, worker allocation, production returns, construction financing and route policy first. Define candidate comparison and counterfactual tests, then shared autonomous manager for both owner types, player strategic override, long-horizon behavior and commercial maturity calibration.
- Suggested roadmap: retain R240 sustainability as next structural cycle after R239 manual close; establish shared-manager contract/dependency audit in parallel or following that cycle, before final management UI design. Do not treat this suggestion as a user-approved exact cycle number/order or delay hydrology by fiat.
- Test comparable human/AI economic inputs and decision logic; strong existing city versus inferior neighboring site; productive neighboring opportunity versus diminishing marginal returns; capital-intensive high-potential concentration; no territory-only reward; strategic human override; restricted knowledge; deterministic replay and actual physical movement; multiple seeds and maturity regimes. Preserve economic and demographic historical fixtures.

No code, merge, local execution, economic coefficients, arbitrary era schedule, fixed distance prohibition, or new UI implementation in this documentation gate.
