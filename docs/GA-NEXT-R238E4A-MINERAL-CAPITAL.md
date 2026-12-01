# R238E.4A — Mineral-specific productive capital

Baseline #822 exact head 1341cf3db35e86dae5d514957f61841bdda9bbe1:
all fifteen triggered workflows passed.

Extend the existing productive target and reference records with
optional typed mineral identity. Mining with no mineral still means
stone. Agriculture still shares one pool across all six crops. Full
opt-in deployment contains 15 pools per tile where applicable (three
primary activities plus twelve mineral activities), not 20 pools.
Ledger references are either the complete legacy three or complete
fifteen; distinct target ownership and pending project constraints
remain unchanged. References are sorted by activity and mineral.
No new enum occupation or second funding/construction system.

A mineral ledger requires a mineral-signed world. The existing
funding executor validates accessible land deposits before using
the existing atomic treasury debit and project reservation. Existing
signed event replay includes target identity; existing worker BuildProductive
tasks identify projects by ledger ID, so approach, progress and activation
reuse the shared physical calendar. Funding may be any positive
representable amount with sufficient treasury balance and valid work
quote; technical K is not a minimum. The direct WorldState transition,
as before, relies on the signed command executor for geographic admission.

Canonical hash envelope 35 and section 61 bind mineral identities to
the existing reference and project rows of section 58. Legacy three-pool
worlds preserve existing encoding including v34 mineral preferences.
The full reference factory uses the #819 candidate K values for the
three primary pools and all minerals. The opt-in output quote uses only
owner's activated capital at the opening, validates matching technical K,
and is shared with the automatic ranker. No stone capital borrowing.
Pending money and work do not improve production; construction activation
at turn end affects next opening. Existing three-pool mineral tests
remain primitive. No forced profitability, new depletion, demand
coefficients or artificial economic era.

Test real signed G18 uranium deposit: $0.50 funded through ordinary
journal, exact cash debit, separate stone and iron pools, rejection of
foreign investor and absent deposit, forged target rejection, shared
half-turn construction plus residual half-turn primitive extraction,
commissioned benefit from the next opening, foreign owner gets no
benefit, exact replay. Full fifteen-reference schema and incomplete
schema rejection. Dedicated Windows/Linux CI includes this test and
R235C/R235D regression tests. CI pending.

Still opt-in: no real Godot production startup or twenty-commodity
collective settlement activation. The host, collective journal,
read model, AI funding and demand projection need explicit full-profile
integration, including no double counting of capital. Mineral presence
still controls initial positive eligibility; no minimum investment.
Preserve four demand sources, 75/20/5 basal demand, candidate technical
matrix, growth-emergence and K/M/G/T scalability requirements. No merge.
