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

## 5. Dependencies, governance and validation

- R239 population policy and R239F audit remain intact; no changes here.
- Coordinate with the separate sustainability/degradation contract PR #856: compare investments against recurring inventory demand valuation, treasury and insolvency effects once available. Do not prematurely invent an additional maintenance system.
- Implement in incremental gates. Audit current AI action scoring, worker allocation, production returns, construction financing and route policy first. Define candidate comparison and counterfactual tests, then shared autonomous manager for both owner types, player strategic override, long-horizon behavior and commercial maturity calibration.
- Suggested roadmap: retain R240 sustainability as next structural cycle after R239 manual close; establish shared-manager contract/dependency audit in parallel or following that cycle, before final management UI design. Do not treat this suggestion as a user-approved exact cycle number/order or delay hydrology by fiat.
- Test comparable human/AI economic inputs and decision logic; strong existing city versus inferior neighboring site; productive neighboring opportunity versus diminishing marginal returns; capital-intensive high-potential concentration; no territory-only reward; strategic human override; restricted knowledge; deterministic replay and actual physical movement; multiple seeds and maturity regimes. Preserve economic and demographic historical fixtures.

No code, merge, local execution, economic coefficients, arbitrary era schedule, fixed distance prohibition, or new UI implementation in this documentation gate.
