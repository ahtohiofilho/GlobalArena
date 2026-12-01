# R238E.6B.1 — Installed demand admission boundary

Baseline: #826 da1b5d9e259d4707cd1701858a22b55f54382b9c (20 successful checks reported in the prior UI).

First isolated step of R238E.6B. Add an internal opt-in market-input path for additive, preprojected installed demand, grouped by owner/node/item. Worker count is unchanged; an inventory-only participant has zero workers. Reject duplicate inventory keys, zero demand, unknown owner and unknown commodity. Preserve supply and the original worker presence report. Existing calls continue to pass no inventory demand.

The existing temporal planner accepts the same optional rows. The regression test uses a real travel timeline with synthetic extra demand and exercises the existing progressive distribution, checking the empty-tile market and complete allocation. The Windows/Linux mineral workflow explicitly includes the test. No new solver, coefficients or physical input chains.

Not yet live: the signed-opening projector must still be invoked by the authoritative close and independently by replay; financial accounting and settled local economics must use the same aggregate while food/demographic evidence remains worker-only. Host activation, signed inventory scenarios, actual economic comparison and full multiscale checks remain pending. This incremental PR is not an economic balance or homologation claim. No local .NET run performed; CI required.
