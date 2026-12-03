# R240N.3.2 — Human efficiency production bridge

Base #879, 7eeac47: five workflows successful. This increment moves from a generic work numerator to a commodity-output projection on the actual native calendar, using the existing opening technical/geographic/capital quote. It is not an authoritative state or save migration.

For each existing production group (worker, node, occupation, crop, mineral), aggregate physical time t first and use the same whole-turn technical quote B as ProjectPersistent:

    goods_micro = floor(B * t_micro * H_micro / 10^12)

No double rounding of effort or multiplication of geographic productivity. Baseline H=1 must reproduce the total goods of the actual verified settlement. Use the recorded prior-close H for established workers, including true zero; in the QA comparison only, supply explicit neutral H=1 for verified newborns with no preceding food reading. The opening founder is not covered by this next-turn projection. A missing established reading still fails. No minimum floor for observed H. Time, demand, travel and construction remain unchanged.

The bridge computes hypothetical physical supply, not a second market solve, price change, AI decision or a posted commodity. It does not feed new production back into the next observation. Use BigInteger for diagnostic output and explicitly consider the existing ulong goods representation boundary before live activation. The fixed-point precision and beta/S conversions remain experimental as previously documented.

Six new parameterized/fact cases cover zero, scarcity, neutral, 30x, single rounding, wide quantities and invalid inputs. Native CI requires 28 transitions per existing candidate, exact baseline against ProducedGoodsMicro, at least one different candidate output and actual newborn production. Prior replay, nutrition and accounting gates remain unchanged.

Next: canonical per-worker H ledger and event/replay/hash contract, explicit founder/newborn and zero-recovery policy, then an opt-in closed-loop producer using the bridge. The initial H=1 experiment is not a ratified demographic policy. No canonical persistence or live activation accomplished here. Financial accumulation interpretation and construction/AI coupling remain open. No local compilation or merge; CI pending.
