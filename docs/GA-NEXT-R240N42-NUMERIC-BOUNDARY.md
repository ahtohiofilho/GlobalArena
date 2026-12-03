# R240N.4.2 — Numeric scarcity boundary

Base #884 HEAD 4881ba6, 12/12 green per supplied CI evidence. This is a test-only follow-up; no runtime or balance change.

## Exact domain
For a full worker turn and current equal conversion of 1,000,000 micro S per whole good, any positive integer food intake yields quality Q >= 1/1,000,000 because the diversity multiplier is >= 1. Thus the stored floor(1,000,000 sqrt(Q)) is >= 1,000. Zero attributed food yields exactly zero. A single food has Q = received_micro / 1,000,000. Tests check all six identities, exact floor inequalities, monotonic single-food samples, diversity at minimum quantities and large BigInteger inputs.

The generalized helper admits other conversion and time inputs: positive Q below 10^-12 can yield stored H=0. A deliberately noncanonical time of 1,000,001 with conversion 1 and intake 1 demonstrates this boundary; it is not a reachable canonical full-worker nutrition close. Future changes in normalization or conversion must revisit the proof.

## Output quantization
Physical output is floor(B_micro * t_micro * H_micro / 10^12). Positive work can still yield zero whole micro-goods. With H_micro=1,000 and full time, B_micro=999 yields zero and 1,000 yields one. With B_micro=1,000,000, time 999 yields zero and 1,000 yields one. No minimum output, grant or carry is authorized by these tests. Checked conversion at the ulong output boundary rejects overflow rather than silently wrapping. Arithmetic-only fixtures are not calibrated world sites or a complete economic trajectory.

No change to nutrition coefficients, market, timing, bootstrap, treasury, state format or mortality. The individual food attribution also uses discrete micro-goods; this gate does not certify that every individual receives food when aggregate supply is positive. Next investigate actual site quotes and temporal grouping in the persistent host under scarcity before deciding whether production quantization requires a design change.

CI pending; no local compilation or merge.
