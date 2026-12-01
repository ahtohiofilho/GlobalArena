# R238E.1C — Universal primitive-access capital response

Baseline #816 51f2aee532841ba10d05dcf0bfcc393aa13a7386:
all eight triggered workflows passed, including native R213.
Retain exact 75/20/5 primitive worker demand and its fixed per-item
coefficients.

Implement the approved mathematical family M=sqrt(s^2+I/K),
Q=G*M and C=Cref/M. G and Cref are geographically conditioned
technical reference values before primitive-efficiency penalty.
s is a positive fixed-point fraction, 1..1,000,000 micro (0<s<=1);
K is a positive monetary reference and I is activated capital.
No minimum investment, price, era or activity gate belongs to this
function. With I=0, production is G*s and freight Cref/s. Zero
geographic potential remains zero with any investment. The existing
freight minimum of one micro-unit is retained; production has no
artificial minimum. Sub-micro production can round to zero, so
calibration must ensure meaningful positive representable primitive
output on accessible deposits; no clamp to create nonexistent ore.

Exact integer encoding: N=K*s_micro^2+I*scale^2,
D=K*scale^2. Production=floor(sqrt(G^2*N/D));
freight=max(1,floor(sqrt(Cref^2*D/N))). BigInteger intermediates,
checked conversion, a single final floor, no floating point.
For s=1 cancel scale factors and use the same legacy rational
arithmetic; all existing 3-argument callers delegate to this
specialization, including current production and logistics. Zero
investment uses exact integer multiplication/division for output.
Preserve pending/activated distinction and ownership at call sites.

Tests: 360 combinations with independent squared inequalities,
exact examples, positive primitive access, monotonicity, diminishing
productive returns, reference/capital rescaling, invalid inputs,
overflow and sub-micro precision, plus original R235B tests.
The existing four signed mineral-world tests now also verify every
tile/mineral quote at illustrative s=2% and I/K=0.2496, including
absent/submerged zero and positive accessible primitive production.
Neither 2% nor 0.2496 is a selected gameplay parameter. Windows/Linux
CI requires all tests and compares witnesses.

This revision changes the shared mathematical implementation, but
does not activate non-unit efficiencies in the live production or
freight profile. No calibrated per-item s or K, no new capital ledger
targets, no economic mineral extraction/market activation, no price
changes. Next calibrate explicit technical profiles for the 20 items
and transport; use actual natural yields, demand, reference money
and lagged price/ranking behavior. Avoid double counting difficulty
in natural grade and the capital multiplier. Retain shared agriculture
capital and physical navigation constraints. No new hash fixture or
merge. CI pending.
