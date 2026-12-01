# R238E.1D.2 — Industrial-scale technical calibration

Baseline #818 44c38e77b1bd2dbabadc15a9a909b56dedfad173:
all eight workflows passed. The candidate balance was rejected by the
user: at $7 invested, petroleum/uranium already reached approximately
76% of geographic technical reference. Technical CI is not economic
acceptance. The new candidate supersedes the R238E.1D coefficients,
without changing the universal function or 75/20/5 worker demand.

| Commodity | Primitive efficiency | Capital reference (money units) |
| --- | ---: | ---: |
| Six foods | 1 | 2 |
| Wood | .60 | 5 |
| Stone | .50 | 5 |
| Gold | .15 | 100 |
| Silver | .10 | 300 |
| Copper | .06 | 1000 |
| Tin | .10 | 100 |
| Iron | .08 | 100 |
| Coal | .12 | 1000 |
| PetroleumGas | .001 | 10000 |
| Aluminum | .002 | 10000 |
| Phosphate | .12 | 100 |
| Lithium | .0005 | 100000 |
| Nickel | .005 | 3000 |
| Uranium | .0001 | 1000000 |

These are compressed game-scale hypotheses, not real-world monetary
estimates or hard technological tiers. All activities remain accessible
at zero investment wherever geography and ownership allow. K is capital
at the relevant productive target, not total civilization wealth or a
minimum construction quote. For uranium at $7 the new multiplier is
about .002648, rather than .764; at $10,000 it is about .1, and at
$1,000,000 about 1. A very low-efficiency project can still be profitable
given exceptional local demand or geography. No guarantee that uranium
only becomes relevant at a certain turn or aggregate GDP.

The prior four-world diagnostic returned 3099 agricultural and 177 basic
resource winners out of 3276 terrestrial tiles at zero capital; no
mineral winners. This established only a hypothetical one-producer
D*Q comparison, not actual early-game choices or industrial relevance.
The new test adds 160 deterministic scale witnesses (20 items x 8
investments from zero through $1m). For a unit geographical reference,
record output and the demand required to match the gross revenue of
Q=1,D=1 under P=sqrt(D/Q). Required demand uses ceil(10^12/output_micro)
in micro-units; no market price override. Check monotonicity, no
artificial production cap through 100*K, distinct petroleum/uranium
response at small capital, and positive primitive extraction on actual
signed geography. Compare 257 total witnesses across Windows/Linux.
No imposed winners or runtime admission thresholds.

## Demand progression and next calibration

Keep the additive inventory-based demand design, not a staged unlock.
Population supplies fixed basal item coefficients; the first active
agricultural infrastructure should induce basic-resource demand, wood
and stone infrastructure should induce iron/tin demand, and iron/tin
capital should induce copper/coal demand. Later diversified productive
and logistics capital can induce advanced mineral demand; noble metals
remain transversal. Exact coefficients and links for the full catalog
are a later explicit calibration, not implemented by this slice.
Infrastructure demand must be attributed once to installed capital and
its location/ownership, not to gross commodity production or spending
in the current turn. Do not normalize by the newly enlarged production
K automatically: a technical reference scale and inventory demand
intensity are independent parameters. Evaluate additive demand with
actual accumulated capital, local and traded supply, competition,
cash affordability and reinvestment. A high K alone cannot guarantee
economic chronology. Test early investments at $1-$10, sequential
agriculture/basic/metal investment, then industrial cases spanning
several orders of magnitude, including extreme numeric range and
performance. Calibrate against attainable capital over actual game
turns before freezing this matrix; no artificial growth caps, price
floors, forced eras or mandatory technological prerequisites.

No activation of candidate production parameters, no change to
logistics or geological distribution, no actual infrastructure demand
implementation or new market commodities in this revision. CI pending;
no merge.
