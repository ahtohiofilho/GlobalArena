# R238E.1 — Natural mineral production contract

Baseline #813 dcc757263d271e635be39ee7b0530830f3699e48:
both native Godot workflows passed. The mineral-aware singleton opening
has a signed geological field. No geological recalibration in this slice.

Reserve distinct commodity IDs 9–20, in canonical mineral order:
Gold, Silver, Copper, Tin, Iron, Coal, PetroleumGas, Aluminum,
Phosphate, Lithium, Nickel, Uranium. Existing wood/stone and six crop
identities 1–8 are not changed. Geological IDs remain distinct from
economic IDs and worker occupations.

A read-only natural-production policy requires a matching mineral-signed
world binding (1002). Each tile/mineral quote reads only terrestrial
potential. Whole-turn natural output is floor(common base yield *
peak grade / 1,000,000). A common positive base is explicit configuration;
1,000,000 micro-goods is a test reference, not an approved balance value.
No rarity multiplier, price floor, area-based output penalty, extra
snow penalty or deposit depletion. The area measure remains separate
for potential future capacity models. Deposits on polar geological land
remain available; submerged deposits and sea ice return zero accessible
potential. Existing capital response is tested as a separate operation
and cannot create natural mineral output where none exists.

Tests cover the complete 20-ID mapping, every tile/mineral pair of four
signed G12/G18 worlds, unsigned wide arithmetic, canonical available
candidate ordering, invalid and foreign world rejection, unchanged
host hash and existing capital response. Dedicated Linux/Windows CI
compares availability witnesses. This is a policy foundation, not
a settled market or worker scheduler activation.

Next: carry explicit mineral identity through persistent work commands,
calendar slices, ranking/reservations and output/replay without overloading
crop identifiers or silently treating a mineral as stone. Review the
productive-infrastructure scope, commodity demand/cargo/reference
configuration, AI and native UI before enabling all twenty commodities
in a live session. Historical eight-commodity profiles remain unchanged.
No save migration, merge or CI success claim.