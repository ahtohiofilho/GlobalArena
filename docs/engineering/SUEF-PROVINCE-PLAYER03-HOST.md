# PROVINCE-PLAYER-03 — Explicit civilian host integration

## Baseline
PR #1984 at f2b90733155d75743e3fbfb7530ec19402f37e9d: 5/5 checks green, 27/27 focused tests, 12/12 state hash tests on each OS. Godot and depth intentionally skipped. Hybrid and refined 15/15 qualified closes each, coarse 3/7 (4 blocked), no fallback.

## Contract
Both civilian sessions implement the internal UI-neutral ISuefCivilianPlayerSession. Existing native host and call sites are unchanged in behavior. Supported movement, funding, work, purchase, electrical and industrial batches keep their exact calendar and accepted-opening guard. The provincial session rejects collective conversion submissions and conversion/geography review queries explicitly; its capabilities also declare no autonomous strategic orders. Military industry capacity is a read, not military command authority. Actual project and purchase availability remains governed by the accepted view/calendar, not capability flags.

Experimental startup selects the hybrid provincial calendar explicitly through StartProvinceCivilian, reusing the same trusted genesis preparation. Caller supplies the aquatic qualification budget; there is no retry, native fallback, implicit AI policy, or new balance law. First and subsequent published hashes derive solely from actual provincial closes. No default activation, Godot changes, durable save, trade overlay or AI implementation in this increment.

## Qualification
Exercise existing native and provincial read/submit contracts through the same interface; check unsupported conversion and review rejection without cache/state mutation. New startup fixture compares first and next accepted hashes against direct hybrid publication and rejects stale submission. Keep targeted investment, growth, electrical and industry batch parity tests. No new market algorithm; do not repeat G96 scale ladder in this increment. CI pending; no local execution claimed. Next gate: actual provincial trade visualization and explicit Godot wiring.
