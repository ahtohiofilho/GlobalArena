# R237.2I.5 — Exact money input and keyboard focus
Baseline: #789 / 2de4184, 12 CI workflows passed. Tracks #747.

- Shared money editor accepts ASCII digits and a single decimal point. Invalid printable keystrokes are ignored; an invalid bulk edit clears the amount rather than silently converting it. Empty and incomplete decimal edits are allowed; the existing exact six-decimal parser and overflow rejection are unchanged.
- Native editing/navigation/clipboard shortcuts stay available. Global game shortcuts yield whenever an editable visible LineEdit has keyboard focus, including the demographic quantity editor; Escape retains its existing close/cancel priority. No automatic command or investment submission.
- Six existing step buttons (-100, -10, -1, +1, +10, +100) retain exact micro-unit arithmetic, invalid-as-zero, zero floor, saturation at the maximum, and read-only/disabled gates. No funding rule changes.
- Actual viewport keyboard events and native text-change signal checks added in ordinary Connection, quick funding and productive Build fixtures; malformed bulk edit uses the text-change boundary, not OS clipboard automation. Existing native step tests retained.
- CI and manual Windows keyboard/numpad/paste acceptance pending. No merge or local compilation.

## CI corrective follow-up
The first HEAD 4fd4aaf compiled successfully and passed the ordinary Connection and quick-funding input witnesses. R213 failed in the productive fixture on the first invalid key: its full refresh hid the parent panel, dropping native keyboard focus before the key arrived. Keep the panel visible throughout authorized refreshes, hiding it only when the context is unavailable or rejected. Strengthen the same native editor smoke to assert focus immediately after refresh and after accepted decimal/digit edits; no test bypass or synthetic focus restoration. Existing foreign-context hiding assertion remains required. Re-run all applicable CI gates.
