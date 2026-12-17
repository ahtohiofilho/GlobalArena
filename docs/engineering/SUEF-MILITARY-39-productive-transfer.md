# MILITARY-39 — Productive capital ownership at verified conquest

Base #1475 at ddd2ad054e292656afc82aa1967d260520a43a66 homologated on all four workflows.

The experimental candidate transfers hostile productive targets (agriculture, forestry, mining including mineral-specific pools) at the accepted conquest close, under the same surviving land garrison/title rule as industry. All projects at a target transfer together to preserve exclusive operational ownership, including unfinished projects. Each project retains its historical payer, gross funded money, activation and completed work. The existing Investor field is the operational title, while HistoricalInvestor is the original payer. Normal new reservations remain attributed to their own payer. Historical treasury debits are reconciled to the original payer; no additional construction debit or cash transfer.

The surviving-capital ledger currently uses an owner-scoped physical target key. At conquest its loss entry moves atomically with the entire target pool, retaining cumulative loss, exact fractional residue and closing cycle. The next opening production and maintenance use the new owner and actual surviving capital. The independent capital-loss preview reconstructs the pre-transfer gross keys, applies the ordinary maintenance and combat losses, and then moves the loss entries to their final keys. No duplicated assets or restoration of destroyed capital. The closing adoption boundary verifies the complete productive project identities against independently derived transfers. Canonical hash version 74/section 90 commits nondefault historical productive investors; legacy formats remain unchanged without these fields.

Tests cover a captured damaged agricultural pool in the native victory/withdrawal scenario, exact independent loss preview and replay, plus complete pool transfer, residual loss, unfinished progress, recapture and multiple historical payers in a detached contract. No new command schema or gameplay efficiency penalty.

Electrical and logistics capital are not transferred in this increment. Cross-owner edge title rules, partial journeys, supply integration, industrial production capacity and AI/UI remain pending. No local compilation, full suite, performance benchmark or merge. Mandatory military-cycle review gate remains.

