# R237.2I.5 — Exact money input and keyboard focus
Baseline: #789 / 2de4184, 12 CI workflows passed. Tracks #747.

- Shared money editor accepts ASCII digits and a single decimal point. Invalid printable keystrokes are ignored; an invalid bulk edit clears the amount rather than silently converting it. Empty and incomplete decimal edits are allowed; the existing exact six-decimal parser and overflow rejection are unchanged.
- Native editing/navigation/clipboard shortcuts stay available. Global game shortcuts yield whenever an editable visible LineEdit has keyboard focus, including the demographic quantity editor; Escape retains its existing close/cancel priority. No automatic command or investment submission.
- Six existing step buttons (-100, -10, -1, +1, +10, +100) retain exact micro-unit arithmetic, invalid-as-zero, zero floor, saturation at the maximum, and read-only/disabled gates. No funding rule changes.
- Actual viewport keyboard events and native text-change signal checks added in ordinary Connection, quick funding and productive Build fixtures; malformed bulk edit uses the text-change boundary, not OS clipboard automation. Existing native step tests retained.
- CI and manual Windows keyboard/numpad/paste acceptance pending. No merge or local compilation.
