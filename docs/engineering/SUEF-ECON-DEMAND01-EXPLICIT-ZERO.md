# ECON-DEMAND-01 — Explicit absence of worker demand

2026-12-31. Operator approved the basic food/wood/stone laboratory after the manual G96 D1 trajectory (seed 920218352): agricultural surplus, zero operating result with two farmers in one L1, recovery on spatial diversification, reported treasury decline on forestry and recovery on return to crops. At turn 172 the observed operating result was +0.204376. No matched forestry close was retained, so this is evidence of a product concern, not a quantified causal comparison. Baseline #2117 9eb79777dec7ccbd419a164187221d9679b13256 is documentation-only; qualified executable #2116 had green checks.

## Scope and direction

Worker demand is food only; retain the existing six food coefficients and H10. L1 primary food/wood/stone capital has no own material needs. Higher capital introduces needs from actual installed surviving stock. Start with food/wood/stone relationships already in the inventory catalogue. Proposed experiment, not final calibration: alpha per unit above L1 for agriculture wood/stone .10/.10; forestry stone .05; quarry wood .05; road wood/stone .05/.10. Road L1 exemption and depreciation exposure limited to dependent capital are initial hypotheses. No residual dummy demand, nonexistent goods debit, external stock, new market, contractual guarantee, industrial/mineral development or military cycle. Preserve signed treasury and physical shortage distinct from money. Explicitly exclude unsold goods from sales and consumption when that future boundary is qualified.

## First bounded increment

Add opt-in explicit zero intensities to the existing complete activity-by-commodity policy. Missing and duplicate entries remain invalid; default constructor still rejects zeros. Existing physical stationary and temporal projection skip explicit zero pairs (no phantom buyer, no zero demand contribution), preserve positive demand and time/ownership evidence. Positive sub-micro behavior is unchanged. Detached FoodOnly adapter copies the entire commodity catalogue and existing six food coefficients; all other worker intensities zero. Not a change to military-unit demand. No default startup/provider/recipe activation, no change to market or stock, no new solver. Current scenarios still use original positive policy. Tests isolate projection, retained contributions, schedule permutation, catalogue/supply preservation and strict legacy admission.

## Integration gates (not independently playable)

1. Explicit-zero worker demand (this PR).
2. Inventory policy supports zero-demand primitive capital and a progressive marginal rate on surviving capital above the reference, without requiring dummy rows. Verify exact attribution and empty baskets/capital ledger transitions.
3. Before any new policy is activated, audit and qualify zero buyers and unsold quantities through route admission, both source and destination accounting, nutrition/maintenance conservation and accepted publication. Existing provincial clearing can return unsold balances, but later strict settlement rejects them. Do not simply delete assertions or fabricate local sales; preserve production = sold + unsold and sold = received, no stock or revenue for unsold. Consider disposition of physically unallocated output explicitly.
4. Calibrate material matrix and exposed capital loss (no artificial immunity from other kinds of damage). Preserve root response and examine partial maintenance and reconvergence.
5. Owner-scoped actual per-item balance and prices from accepted close; integrate fresh D1 profile only when the above contracts compose. Bind policy/replay identity and run actual G48/G96 + cross-platform checks. Manual Lab: evaluate multiple choices, not guarantee positive cash or survival.

No runtime policy activation or game change in this increment. Existing launcher remains valid. Optimized compilation default is a separate UX backlog item. No merge. No local tests executed; CI pending.
