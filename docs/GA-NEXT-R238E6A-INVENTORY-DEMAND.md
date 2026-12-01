# R238E.6A — Additive installed-inventory demand projection

Baseline #825 383157e884f4041c56afe5a6d70e25a5b715fa26:
all 12 returned workflows passed, including native R213. Its actual
default 20-commodity profile completed two 29-close runs with identical
hashes, replay and exact 75/20/5 worker-time demand. Both civilizations
first purchased a worker at close 2; AI purchased 13 by close 29.
Those observations are not progression targets.

Preserve approved architecture: workers, productive infrastructure,
logistics infrastructure and military units are the four sources.
No turn, era, growth index, physical recipe, inventory of inputs or
monetary rescaling. Worker intensity remains 75/20/5 throughout the
game, independent of installed capital. Military units are not yet
implemented; do not invent a military census or coefficient profile.

Implement a data-driven candidate coefficient policy for the 15
productive infrastructure types and ground/port logistics. Each
coefficient represents micro-goods of demand per whole monetary unit
of active capital per turn. For source capital I in money micro-units,
demand in goods micro-units = floor(I * coefficient / 1,000,000),
with spatial splitting and summation before the final floor per
owner/node/item. This is independent of technical production K.
BigInteger intermediate numerators and checked ulong outputs.
No cap or positive floor. Candidate profiles: agriculture -> wood,
stone and phosphate; wood/stone -> each other, tin and iron;
iron/tin -> copper/coal; copper/coal -> oil/gas, aluminum, nickel
and related basic metals; further links to lithium and uranium;
gold/silver small transversal contributions. Ground and port have
distinct coefficients. See exact source matrix in
FoundationInventoryDemandProjector.cs. All coefficient values,
omission of direct own-output links and detailed links are provisional
engineering choices, not newly approved balance decisions. No capital
food demand in this candidate. Revisit self-induced profitability and
indirect loops before freezing calibration.

Use only installed/activated productive ledger amounts, grouped by
target and actual investor. No pending money, unfinished work,
completed but uncommissioned projects, natural infrastructure or
double counting of activated construction history. Ground edge
committed capital is counted once, attributed half to each endpoint;
port capital is counted once on its land endpoint. These spatial
attribution choices are candidate, not a user-approved change.
Idle capital retains demand even if no worker is present, scoped
to its owner. No ocean-side port demand and no direct open sea capital.
Use the exact signed world binding. Military source may be added
when authoritative units exist, without changing this additive model.

Audit actual G18 signed state at $10, $1G and $1T per asset:
opening zero contribution, funded/partially completed/completed but
unactivated assets zero, installed agriculture without workers,
split vs single productive project invariance, ground split, port
land attribution, uranium infrastructure under another owner,
separate ownership and exact output, unchanged opening hash and
revision-independent rows. Detached inventory projector only;
the full market still receives worker-time demand alone in this PR.
Windows/Linux gate includes new tests. CI pending; no merge.

Next: integrate the projected opening inventory into the existing
temporal market exactly once; include inventory-only nodes with
zero workers in buyer aggregation, local settled evidence, route
readout and safe accounting; distinguish food attribution to actual
workers from any future non-worker food demand. Audit exact
settlement and replay, idle assets, and observed return/feedback.
Then enable in the production host after integrated gates, and
calibrate with real trajectories rather than prescribing growth.
