# CONS-02 — Minimal playable territorial start

Use the opt-in `SuefExperimentalStartup.TerritorialCandidate(seed, physical, civilizationCount).Start()` composition. The existing player session, native territorial production, mineral catalog, finance and collective provincial scheduler now share the same real founder opening. Historical candidate recipes and Godot defaults are unchanged.

Initial AI-only founder scopes use the existing bare expansion mode and one world-wide bounded review slot (4-turn horizon, 100 candidates, one evaluation, eight quotes, existing 100 buyer/pair and 10M graph bounds). These are laboratory bounds, not production calibration. The human remains manually controlled, with the existing optional provincial permissions available. Unconfigured territorial turns publish normally, with H7 owners explicitly deferred; human orders and verified purchase drafts are preserved.

This is a first integrated headless player flow, not complete economic AI. Strategic mode remains available through the existing demographic host, not yet automatically scheduled by this bootstrap. Funded expansion, occupation and investment controllers remain native but are not enabled by this bare default. AI worker purchases are not supported by H7 in territorial mode. No new planner, economic law, recipe version, save format or UI change.

Focused CI: experimental startup, territorial close, provincial expansion and aligned AI growth. Next: ordinary multi-owner behavior and real bottlenecks, not more synthetic forced winners.
