# CI governance — explicit review before publishing

Supersedes automatic source dependency inference for the focused kernel CI and the three optional checks controlled here (Godot, R118 depth and cross-platform state hash). Retain the workflow/check names, test commands, compilation of the test project and console, reporting and manual diagnostics. Other historical workflows are unchanged.

Before creating or updating a PR, inspect the actual changes and relevant test contracts. Choose exact test classes and decide the optional checks individually; include a concise reason. The latest commit must carry the following lines (replace the example SHA and names with the actual reviewed values):

```
GA-CI-Base: <40-character exact target branch SHA>
GA-CI-Tests: GlobalArena.Tests.ExampleTests,GlobalArena.Tests.OtherTests
GA-CI-Godot: skip
GA-CI-Depth: skip
GA-CI-StateHash: run
GA-CI-Reason: Reviewed affected contracts and reason for optional checks.
```

A full regression requires both GA-CI-Tests: full and GA-CI-Full: approved, after explicit operator approval. Never inherit an older plan or approval. Missing/invalid/duplicate fields, base change, undiscovered class or empty selection blocks the gate instead of silently expanding or passing. The executor validates syntax, test discovery and exact head/base; it does not infer impact. Record a fresh plan for every PR head, including fixes. Optional workflows share the code-change triggers so an explicit run cannot be silently suppressed by their former narrower path filters. A skip still yields a named lightweight check, preserving branch check identities. Manual dispatch of Godot/depth/hash and existing protected main hash push run normally; manual focused kernel dispatch requires explicit classes, and manual full dispatch remains available.

## PR #1088 review

The previous build passed, but selection failed on a lexical chain from the shared mixed route auditor through Godot and console. The change is in the detached SUEF entry and the shared toll guard; native callers still pass no detached title callback. Select the SUEF G48 fixture, native autonomy and mixed freight, resource load and congestion, lagged shadow market, audited seller toll and settled owner toll contracts. No broad economic workload, new benchmark or full regression. Godot full run is not needed for this change; the prior attempt already compiled the Godot client. R118 depth unrelated. Keep cross-platform state hash on this recovery PR as previously agreed; future PRs decide individually. No merge. CI validation pending.

## Scoped Godot SUEF entry

`GA-CI-Godot: suef` explicitly selects actual client compilation, official Mono runtime, resource import and isolated SUEF scene smoke. It does not execute legacy Main.tscn smoke suites. Existing `run` and `skip`, manual dispatch and other optional gate semantics remain unchanged. Use `run` when a legacy scene/shared viewer contract actually changes; use `suef` for changes confined to the separate experimental scene/adapter. The exact head plan remains mandatory.


## Qualification tiers (post-worldgen acceptance)

Review actual changed paths, direct/transitive contracts and expected cost before choosing exact-head CI trailers. Apply the narrowest existing scope that genuinely exercises the changed contract; if the appropriate smoke does not exist, isolate a meaningful witness rather than re-run the entire accumulated milestone suite by default. No automatic inference, unconditional green, or removal of existing regression tests.

| Tier | Selection rule |
| --- | --- |
| Focused | Exact affected xUnit classes and a narrowly relevant actual-scene scope, or skip Godot when no scene/client contract is affected. `suef-strategic-review` for isolated strategic cartography, disclosure, projection, theme or presentation changes; `suef-recomposed-energy` for the corresponding electrical scene when relevant. |
| Integrated | Relevant interactions and stress cases, e.g. `suef-perf-review` for tactical rendering/cache changes; choose other established feature scopes when their contracts are affected. Run at meaningful checkpoints or when change spans those boundaries. |
| Complete for affected subsystem | `suef-worldgen-review` for physical generation, climate, hydrology, terrain geometry or broader cross-profile regressions, and worldgen integration milestones. Retains all six actual scenes and prior witnesses. Broad project-wide xUnit regression still requires explicit operator approval and the existing full-plan trailer. |

Depth and cross-platform state hash remain individually reviewed gates, not mandatory expensive work on a presentation-only or test-harness-only edit. For the industrial/energy cycle, do not inherit the worldgen matrix merely because it is the latest branch: select industrial/energy and economic contracts as appropriate; add geographic regression only when the actual change crosses its boundary. Preserve fail-closed plan validation, build checks, scope reporting, explicit full regression approval and manual diagnostics.

New focused strategic gate launches one actual G96/G12 GeologicalHistory E world (seed 555555555, 24 civilizations). It verifies real founder projection, full/player-scoped province counts, atlas, accepted sales, all four strategic themes, scoped canonical exposed rivers, positive visible river geometry, horizon clipping, camera reprojection/source reuse, and unchanged accepted hash/turn. It exits before tactical benchmarks; requires a positive dedicated smoke marker and rejects tactical replay/coverage markers. No production game behavior changed. Existing perf and full worldgen paths remain intact. This is one representative strategic witness, not a substitute for multi-profile regression when physical contracts change.

Measured #1934 full worldgen scene step: approximately 637 seconds from first profile dispatch to last founder witness, with 538.015 seconds in six kernel initializations. E initialization was 74.170 seconds. One-world strategic step target approximately 1.5–2 minutes; measure actual new CI before claiming savings. Compilation, download/import and separate checks are outside that estimate.
