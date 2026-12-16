# ENERGY-07 — Electrical construction in the existing SUEF interface

ENERGY-06A (#1426) green on six workflow gates. Add an explicit electrical profile (recipe 7), accessible from territorial setup; reuse existing map, HUD, investment, orders, economy and save dialogs. Separate save slot preserves existing profiles. No default recipe switch.

Select a stationary own worker, Invest > Electricity, choose a plant family or known incident land line, set positive funding for a new project or choose a pending project, queue construction, then End Turn. The UI permits one electrical draft at a time, unlike the general native API. Accepted and pending orders survive save/load. Actual worker time and existing treasury are authoritative. Report presents available capacity, actual injection, delivery, losses, demand, received and unmet electricity. Item 21 has a safe display label. No new work during rendering.

All six families have identical explicit QA sizing references, not a final balance: 0.1 money per unit rated capacity, 1 money per whole worker-turn, demand 0.1 per producing worker-turn; line retention 95%. No fuel/geographic suitability, degradation, industrial effect, or power-grid map overlay yet. Carried AI expansion still blocks electrical draft. Joint ordinary funding and purchases remain subject to native pre-sale admission. No new economic policy for previous recipes.

Focused real Godot test uses actual controls to queue, save, load, commission a solar plant, advance to service, and open report; captures the real report frame. No full Godot regression or merge. Manual visual acceptance and line construction test in the player UI remain necessary.
