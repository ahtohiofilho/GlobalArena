# R247Z — explicit viewer QA for transfer 0.2000

R247Y #1026 corrected SHA 842ed198c0b25983456d6423705f7168323d7f56 passed all three workflows. Expose its signed reduced-transfer market policy to the existing complete balanced mixed QA host as a separate opt-in mode. `Integrated` remains 0.4000/v47; `IntegratedReduced` uses 0.2000/v48; all other launcher modes, growth, movement, construction, autonomy and coefficients unchanged. No save migration or default activation.

Manual PowerShell, from repository root after CI:
```powershell
git fetch origin
git worktree add ../GA-QA-R247Z origin/feature/ga-next-r247z-reduced-transfer-host-20261209
cd ../GA-QA-R247Z
.\tools\GlobalArena.Godot\Launchers\GA-Next-R244J-Abrir-Visual.ps1 -LogisticsMode IntegratedReduced
```
Fresh opening. Use the same seed and manual city placements as R247V if practicable; record actual turn and IDs. On close, verify visible journal replay OK / hash v48 and log GA_NEXT_R247Z_LOGISTICS_READY and GA_NEXT_R246_LOGISTICS_CLOSE mode=integratedreduced. Observe actual river usage and unintended repeated sea/land changes, not a mandated river winner. Same UI participant privacy; no forced trade or worker moves. Turn-42 historical snapshot unavailable; comparison is qualitative unless identical orders/history are captured.

CI uses the same real Godot E handler twice per profile, retaining old v47 smoke and adding v48 in the existing workflow and artifact. Check policy flag, hash, replay, monetary conservation and participant publication. No claim that a river is used in two early closes. No new workflow. First validation via CI; manual QA after green.
