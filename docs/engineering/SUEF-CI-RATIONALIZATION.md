# GA-Next CI rationalization — 2026-12-10

Baseline #1049 / 0154a8fe4439c3c225ffc8f5cd370bf2c08ebbf5; focused job 149152879007, 383/383 tests, wall time 15m51s, xUnit time 14.7357 minutes. TemporalEconomicJournalGateTests alone reported 272 cases and approximately 793 cumulative seconds (rounded durations; not wall time). Current LAB-03 hydrology class reported approximately 39 cumulative seconds. This is a scheduling change, not a weakening of individual test assertions.

## Scope

- All PRs retain canonical test compilation, console compilation, prior focused contracts (except the explicitly deferred temporal economic sweep in the fast lane), and directly changed test classes. Other workflows, including cross-platform hash validation and depth diagnostics, are unchanged.
- Fast lane: only ancestor-based stacked LAB-03 experimental branches with every changed file matching the narrow retention/lake/conservative-flow/edge-drainage, LAB-03 test or LAB-03 documentation path family. Always include the existing LAB-03 hydrology contract class. Preserve the other original focused classes, including economic accounting, finance, market, demographic and logistics contracts. Defer only FoundationTemporalEconomicJournalGateTests.
- Broad focused: any shared code, other project, integration/release branch, build/configuration/workflow change, unknown path, missing diff context or divergent base. Retains original selection including the full temporal economic class. Git failures fail the step rather than falsely passing.
- One explicit bootstrap benchmark exception for the CI-only PR based on the exact green LAB-03H commit, with only this workflow and this document changed. Its result is evidence of fast-path timing, not a full economic regression.
- Manual workflow dispatch focused remains broad; full runs the entire xUnit suite. Run broad/full integration validation on the exact candidate before activation/merge to the integration or production baseline, and before release. A fast laboratory check is not sufficient release evidence. No branch protection changes; integration/release full-suite requirement is a process gate, not an automated branch rule in this PR.

The scope classifier has embedded regression checks for economic/shared changes, build/workflow changes, non-lab branches, divergent base, empty diff and the bootstrap exception. The job summary explicitly identifies deferred coverage. Rename detection is disabled for path selection so both old and new paths are assessed.

## Operating cadence

Group related implementations into one coherent increment, rather than requiring a separate PR and user checkpoint for each mathematical substep. Keep draft lab isolation; use full integration validation at the end of a coherent milestone, not between disconnected experimental calculations. No test source is removed or modified here.

Target for the focused lab job: 2–3 minutes, subject to runner variance and measured evidence. Compare the bootstrap run to baseline; also record total PR gate time across all workflows. If other workflows become the critical path, measure before changing their coverage. Future fast lanes require explicit path/consumer review; do not expand by blanket skipping.

Next work resumes from this branch once its policy benchmark is green. Keep the existing hydrology findings and pending visual review; no gameplay or production changes.
