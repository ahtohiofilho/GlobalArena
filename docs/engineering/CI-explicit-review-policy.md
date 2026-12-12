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
