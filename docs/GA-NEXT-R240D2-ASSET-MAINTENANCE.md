# R240D.2 — Exact individual maintenance attribution

Base #873, head 7fc988f: 7/7 workflows successful including restored R213 native smoke. No merge.

For one owner/node/commodity, let D be the actual integer demand used by the market, d_j the already audited contribution of asset j, C=min(D,Q) realized maintenance, I=D-C and B the exact realized scaled monetary burden. For D>0:

    C_j = d_j*C/D
    I_j = d_j*I/D
    B_j = d_j*B/D

This is a neutral proportional accounting candidate, not an actual individual consumption measurement or loss rule. Keep exact rational numerator and denominator rather than rounding each asset to micro-units, so no additional tie-break priority or quantization bias is introduced. The already-established installed demand projection and its rounding remain unchanged. Contributions with zero integer demand are not assigned a share; their original exact capital numerator evidence remains in the existing projector audit. Empty zero-demand buckets have no shares. Excess receipts do not belong to maintenance and are not allocated as such.

One worker may contribute in multiple nodes according to actual temporal presence; ground infrastructure may contribute at both endpoints; productive infrastructure uses its activated pool identity. Never move demand or shortages across owners, nodes or commodities. Do not sum raw unlike goods into a general measure of deterioration. Verify sum of shares equals market maintenance, unmet quantity and cost, plus each asset's need equals its maintenance plus insufficiency, using exact cross multiplication.

Unit cases cover no supply, partial, exact, excess, reverse enumeration, foreign owner, duplicate identity and missing contributions. Native smoke reuses the 99 existing closes, with actual worker/productive/logistic contribution coverage and shortage evidence; all earlier gates and hashes remain. The new evidence is only a transient synthetic audit. No new market solve, authoritative state mutation, debit, depreciation, priority, coefficients or merge. No local compilation; CI pending.

Next assess the singleton opening with weighted basket/substitutability and separate material and financial pressures. A positive uncovered fraction is not automatically a physical loss fraction. Do not select a loss coefficient or protect the first worker by exception.
