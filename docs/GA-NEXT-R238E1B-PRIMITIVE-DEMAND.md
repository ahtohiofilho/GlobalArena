# R238E.1B — Primitive worker demand and capital-access realignment

Baseline #815 dd2a305ce5259bfd283952740bad018077d25886:
all eight triggered workflows completed successfully.

User-approved basal worker-demand composition for the full twenty-item
catalog: six foods 75%, wood and stone 20%, twelve minerals 5%.
Equal coefficients within each group are an initial calibration choice,
not a runtime group allocation. Fixed integer weights per item are
30, 24 and 1 respectively; 33,333 micro-goods per weight yields
999,990 per crop, 799,992 per basic resource and 33,333 per mineral.
Total 7,999,920 micro-goods per standard worker-turn (approximately 8),
exact category shares and no dilution on adding/removing items from the
active catalog. The current purchased-demography eight-item opening
uses the corresponding eight fixed coefficients, with no redistribution
of the mineral share. Existing historical unit and non-unit QA profiles
remain unchanged. Preserve worker-time, individual modifiers, rounding,
price formation and all existing monetary coefficients. The 20-item
demand factory is ready, not yet a 20-commodity market activation.

Tests preserve the previous unit-demand witness, add exact 75/20/5
integer ratios and eight-to-twenty temporal invariance; native integrated
smoke independently verifies the weighted demand at each of 29 real
closes in both deterministic runs. CI pending, no reference replacement.

## Capital-access contract requested by user

No minimum productive investment or age/technology gate to extract an
available terrestrial resource, including uranium and petroleum. The
physical presence of the resource, land access, worker eligibility and
ownership constraints remain applicable. Different technical difficulty
at zero capital must be represented by positive, item-specific parameters,
not by changing geological rarity or requiring a construction first.
Low initial demand and low primitive productivity jointly suppress
advanced activities; investment and induced inventory demand can improve
their viability. No guaranteed profitability, artificial profit floor,
depletion, new physical recipe or price control.

Code review: FoundationInfrastructureCapitalResponse already shares
sqrt(1+I/B) between productive output P0 * M and unit freight C0 / M.
The temporal production projector uses only opening activated capital,
exclusive to its owner. At zero investment the output is the natural
quote; all three productive activity reference values in the current
Godot profile equal 2,000,000 monetary micro-units. The six crops share
an agricultural pool, wood is Forestry and stone is Mining; minerals
are not yet carried by the scheduler. R238E.1's mineral policy takes
a common positive reference output times accessible geological grade,
with no mineral-specific technical difficulty yet.

Candidate mathematical generalization for review (not implemented):
M_i(I)=sqrt(s_i^2 + I/K_i), s_i>0, K_i>0. Output P_i=G_i*M_i
where G_i is the geographically conditioned technical reference output.
Same response with s=1 reproduces existing math. Equivalently, for
positive parameters, P0=G*s and B=K*s^2 in the existing function;
direct fixed-point arithmetic can avoid intermediate rounding or zero
reference. For logistics use inverse response C=C_ref/M, keeping
the existing physical and maritime access constraints and calibrating
baseline freight without duplicating its natural penalty. Existing
activated capital and fractional worker effort semantics stay intact.
Agriculture remains shared across six crops; mineral-specific capital
target design and parameters to be reviewed before activation. No
difficulty coefficient selected here.

Initial price reference for local allocation is currently uniform;
calibrate demand-aware expected revenue for unobserved markets, while
preserving actual observed prices (including zero) and local allocation
semantics. Keep future demand additive from active physical infrastructure
and military inventory, not production/consumption recipes. Audit
geographic choice, early return on capital, self-induced demand,
economic feedback, replay and affordability; do not impose forced
agricultural selection or economic stages.

No production curve, freight, minerals, city naming or UI changes
in this slice. No merge or CI-success claim.
