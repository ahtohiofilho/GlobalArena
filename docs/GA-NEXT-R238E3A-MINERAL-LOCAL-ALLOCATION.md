# R238E.3A — Local mineral allocation and initial price estimate

Baseline #821 d3dca612823352ce5330ce2a159688bb88a06db1:
all fifteen triggered workflows green after xUnit2031 correction.

Retain existing local allocation, not a hypothetical market solve.
For mineral-enabled opt-in scheduling, use all 20 explicitly configured
commodity demand and cargo identities, signed local geography and
accessible positive mineral output. Stone, crops and individual
minerals have distinct reservation keys. Canonical ordering and
estimated revenue/(1+already assigned automatic workers) are unchanged;
no arbitrary agricultural priority, investment threshold or resource
cap. Existing exclusive-node labor admission precedes ranking.
Reservations remain turn-local and count prior automatic choices
within the civilization/node, not manual worker reservations.

Observed price (including zero) always wins over fallback. For an
unobserved item estimate floor(1e6*sqrt(D/Q)) in price micro-units
using one worker's activity-specific configured demand intensity and
individual demand multiplier and whole-turn output. This is an estimate
only: no global price/demand override, no route search, no new market
clearing. Available fraction multiplies actual output. Exact integer
square root and BigInteger comparisons, no positive price floor.
The initial estimate omits other workers and infrastructure demand;
future inventory-demand integration must revisit this estimate with
actual evidence, not add a fifth demand source. Existing eight-item
profiles preserve uniform initial price reference and legacy output.

In this opt-in branch, the primary eight goods' production quote uses
the #819 candidate technical profile, existing owner-only activated
capital from the corresponding pool, and the candidate response K.
Six crops retain shared agricultural capital. No changes to ledger
reference, funding amounts, or transport construction parameters.
A subsequent capital-target revision must reconcile the ledger's
reference with the technical profile. Mineral output remains primitive
until its own productive targets exist; never borrows stone capital.

Automatic selections retain their distinct mineral identity on verified
calendar slices; a default automatic worker does not acquire a manual
preference. The opt-in temporal projector accepts automatic mineral
slices only with explicit authorization, for automatic/default
preferences, not manual incompatible preferences or legacy continuous
occupation orders. Authenticity relies on scheduler rederivation and
slice equality; projector alone is not an independent proof of ranking.
Manual mineral identity checks remain. Worker occupation alone is still
generic Mining; future read-model/UI must display selected commodity
from actual production/calendar evidence, not infer stone.

Tests: independent reservations, canonical ties, observed zero,
initial estimate including large integer inputs, real signed G18
calendar with ordinary basal demand and synthetic uranium-demand
shock to exercise mineral selection, exclusive labor between two
civilizations on same tile, production/replay and tampered slice
rejection. The shock is a test fixture, not gameplay calibration.
Cross-platform workflow includes these and historical ranker tests.
No claim of empirical balance or actual market settlement; CI pending.

Next: mineral-specific productive capital targets and consistent
opening capital quotes; integrate the verified scheduler into
collective journal and complete twenty-item market settlement; then
add productive/logistics/military inventory demand per approved
architecture and calibrate/measure compound growth and K/M/G/T
numeric scalability. No changes to 75/20/5, geology, coefficient
matrix, city/UI backlog, real host or historical fixtures. No merge.
