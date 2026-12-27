# UX-03 — Direct civilian movement

## Accepted engineering baseline
PR #1937 exact head 81f48c294b2d7aff729f04c3e9d6a4d9903ec931: four successful workflows. Focused runtime log 52157538566 contains actual GA_SUEF_UX02_SHELL_PASS and GA_CI_STRATEGIC_PASS; focused kernel run 52157538581 reports one test. Depth and state-hash expensive executions were explicitly skipped. Operator visual review remains pending.

## Input semantics
In tactical player view, left-click selects an owned worker and right-click on a legal disclosed adjacent destination drafts movement directly, without the former compulsory G step. The existing optional arming shortcut remains for compatibility during migration. The selected actor owns the right-click intent: an invalid or undisclosed destination reports a rejection rather than silently recentering. Right-click the worker's own tile retains existing opt-in energy context behavior. With no actor selected, and in strategic or development review modes, right-click retains navigation behavior. X cancels the pending draft without deselection; Escape cancels an existing draft/armed state or deselects when idle. No automatic publication, no overwrite of the one pending draft, no new movement rules, no military activation.

## Qualification
New explicit scope suef-ux-civilian runs one real default G48 civilian scene at seed 104729, using actual relief picking and GUI callbacks. It requires shell witness, select/invalid/direct/repeat/cancel/strategic isolation, accepted hash unchanged until E, and a real published move or journey. Session test class checks disclosed choices, ownership and accepted publication. Existing broader scopes unchanged. The focused witness is not a substitute for integrated G96, energy, GUI hit-routing and operator visual acceptance.

## Open decisions
Keep optional G and contextual own-tile energy action during migration; revisit after contextual production/construction UI. The current selection survives left-click terrain inspection, preserving current workflows; Escape explicitly leaves actor context. No new permanent visual elements added.
