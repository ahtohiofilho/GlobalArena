# GA-Next — CI tiers (R240A.1)

Purpose: reduce the serial development lead time without deleting historical tests. Baseline PR #863 was 13/13 green before this change. The Windows CSharp vertical-slice job was observed at 28m21s.

## Development gate

The focused workflow builds the canonical test project, runs a stable set of core economic, replay, demography, construction, trade and geography contract classes, adds directly changed test classes by filename, and compiles the console on Linux. It is a minimum development gate, not proof of complete regression. Existing targeted workflows (including R170, R211, R213 and the native Godot smoke) retain their existing triggers and tests. A documentation-only PR does not trigger the new focused gate.

When a change touches a domain not adequately covered by the core list, explicitly run relevant domain workflows/tests before functional acceptance. New tests must use the repository's Tests.cs convention or be explicitly included. Shared serialization, world identity, journal, kernel contracts, economic settlement and cross-module behavior require targeted dependency review; escalate to complete regression when risk warrants. A filtered run is not equivalent to a full run.

## Integration gate

The following existing workflows retain all job steps, matrices, timeouts and manual dispatch; their automatic pull-request triggers now target main or integration/** base branches (not the source branch), with existing path filters retained:

- Cross-platform kernel regression
- CSharp physical worker vertical slice
- Turn-locked freight reference benchmark
- R119 shallow-depth routing A/B
- R238E6C3H long-horizon resource weight
- R238E6E1 primitive balance screen
- R238E6E3 primitive long horizon
- R238E6E4 independent seeds

Existing push-to-main triggers are unchanged. No test is deleted or disabled inside these suites. Existing workflow_dispatch definitions remain. Use explicit dispatch on the actual final candidate ref when ending a structural cycle, and verify completed results for its exact head; where dispatch cannot be used, use the integration PR path. Before merging into main require the complete relevant integration suite, including the full cross-platform regression and vertical slice; if a path filter omits a necessary workflow, explicitly dispatch it. Benchmarks and historical matrices can be deferred during iteration, not treated as passed when unrun. Re-run applicable integration checks after changes to the validated candidate.

## Governance and limitations

- Do not cancel currently running jobs for this migration. No concurrency cancellation introduced.
- No branch protection/ruleset changes. API access to main protection returned HTTP 403; required check compatibility remains unverified. If a required check is skipped by a branch filter, do not bypass it: use explicit integration validation or reconcile required check configuration with repository owner approval.
- Target 1–3 minutes focused, 3–8 minutes targeted; measurements pending, not guaranteed. R213 remains substantial and overlapping historical steps remain in integration suites. Measure before a second optimization.
- Preserve current workflow names and full test contents; no gameplay/kernel changes. This staged PR is not authorization to merge.
- Actual workflow coverage depends on PR base and changed paths; review the workflow list rather than interpreting absence as green. Historical #863 approval is not a certification of the new CI configuration.
