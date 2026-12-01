# R238E.2B — Manual mineral calendar and physical production

Baseline #820 exact head 0c7aad1a96c06785a9440512bd2a0e71f75a4768:
all twenty triggered workflows passed. Keep the candidate industrial
technical scale, approved 75/20/5 worker demand, four-source additive
inventory demand architecture, world geology and existing capital curve.

The persistent calendar now carries a distinct mineral ID on productive
slices. Manual mineral preference survives finite tasks and crossings.
Only a signed accessible terrestrial deposit with positive representable
primitive output is eligible. No deposit => idle, preference retained.
Travel, construction and idle slices carry no mineral ID. The calendar
uses the same signed geography instance and world binding as the
explicit mineral policy; replay checks full slice equality, including
mineral ID. Missing policy fails closed. Existing stone/crop semantics
remain intact.

The temporal output projector resolves the selected mineral commodity
instead of stone, using the common geological reference and the
technical catalog's primitive efficiency at zero installed mineral
capital. Aggregate effort by worker/node/activity/crop/mineral before
the single fractional-effort floor. No borrowing capital from the stone
ledger. The output policy rejects wrong binding, missing demand entry,
incompatible payload, missing accessible resource on a producing slice,
and removal or substitution of the selected mineral ID. Preference
validation here assumes the provided opening state contains the
verified manual preference used by the calendar. When collective
journal integration is added, distinguish the pre-calendar order-edit
state from the pre-turn capital/market opening; do not validate against
stale preferences or allow late capital to influence opening quotes.

Tests: actual signed G18 geography, all twelve minerals, full-turn
output at zero capital, idle on land without the selected resource,
explicit demand/policy guards, altered slice rejection, and residual
work following a real 1.4-turn ground crossing (0.4 travel + 0.6 work
in the second turn). Independent replay and exact state hash.
Existing #820 no-policy rejection remains. Dedicated Linux/Windows
gate includes both revisions. CI pending; no merge.

Scope boundary: opt-in manual scheduler and physical-input projection
only, not authoritative market settlement. Automatic scheduling is
explicitly incompatible with this intermediate policy until the
candidate ranking/reservation paths carry mineral IDs. Exclusive-node
labor in the current production profile depends on default automatic
allocation; integrate and test that authority together with automatic
work before exposing the feature to human/AI orders. The collective
economic journal and Godot host have not been wired to this opt-in
policy. No new money, sales, infrastructure investment, or actual
20-commodity game yet. Mineral-specific capital targets are next,
along with shared production quotes, initial price estimation and
automatic allocation. Preserve the legacy profiles, existing price
formation and all four demand sources. No change to city/UI backlog.
