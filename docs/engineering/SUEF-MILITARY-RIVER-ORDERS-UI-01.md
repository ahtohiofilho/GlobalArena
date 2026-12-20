# MILITARY-RIVER-ORDERS-UI-01 — Tactical river order entry

Base #1596 exact head c8c7be23708dcc18b1b4af2e6fa5d1dedc05b475: 51/51 focused, all four workflows green (historical cross-platform hash enabled). Actual native river/river round trip used two oriented half-reaches, river/ocean one; both reversed direction on the return. Two canonical seeds reported 1500000 combined cargo per exercised half-reach.

Player-facing controls, tactical view:
- Select an own land/sea unit normally or use the Military dialog's own-unit list. Shift+left-click a disclosed river stroke selects its own occupant if present; the unit list disambiguates multiple own occupants.
- Military > Arm move. Right-click a tile for the existing tile target; Shift+right-click a visible river stroke for the actual edge target.
- The gold draft overlay connects the actual endpoints. Cancel military draft or E/End Turn publishes through existing native admission. Invalid orders remain drafts; the accepted opening is not changed.
- A travelling unit shows remaining turns in the own-unit list and cannot overwrite a carried journey. E continues it; no additional order needed.
- River port construction already uses Ground/Port investment and the actual bank selection. Require own commissioned surviving stock to embark without a retained vessel. Natural eligible landing is allowed.
- Shift river gestures use the disclosed player's map and current projected vertices (flat or relief). Both endpoints must exist in the local projection. Nearest segment within ten presentation pixels is chosen, deterministic edge ID breaks ties; no fallback to tile if river pick fails. Review mode cannot submit a river move.

One owner-scoped player command accepts exactly one public physical ID per endpoint, checks the current own unit and absence of pending travel, then invokes the existing turn publisher. No alternate river state or direct UI mutation. Legacy tile-only API remains. No new simulation attributes or coefficients. Initial qualified movement is a single leg per unit; this UI preserves the existing one military draft slot per turn, not the kernel's full simultaneous-order capacity.

Native tests exercise the actual player-facing command through real purchased infantry, commissioned bank, longitudinal and mouth round trips, landing and V33 replay, including invalid endpoint atomicity and pending read model. Godot military smoke retains the historical native factory/purchase/move path; a detached river fixture checks the same projected river pick and inert endpoint draft construction, clipping and pending-order guard. This is not an actual Godot river gameplay smoke; manual player acceptance remains necessary. CI pending, no merge.
