# WORLDGEN-13B2 — Existing macro uplift morphology comparison

Base #1545 exact head: all four workflows green. Godot smoke recorded GA_SUEF_RELIEF_PERSPECTIVE_PASS same_tiles=7 terrain_faces=210 tree_instances=0 picking=true restore=true. This is a small disclosed scope smoke, not a full-map performance benchmark. Neither mountain aesthetics nor projection UX is visually homologated.

## Product decision

The user clarified that aerial appearance is a descriptive means, not the objective. Optimize overall UX ROI: terrain and entity legibility, selection, navigation, information density, visual quality, stable performance on integrated graphics, implementation and maintenance cost. Keep the orthographic control; do not optimize towards an aircraft view or a real horizon as ends in themselves. Do not treat CI as visual approval.

## Candidate

Review suggests rounded massifs remain insufficiently expressive despite altitude amplification. Test the morphology of existing broad uplift foci, not another height multiplier or high-frequency layer. Preserve seeded 36 macro centers, signed amplitudes, radius draws, depression profile and all medium/micro foci. Positive macro kernels in the comparison have an independently seeded tangent orientation and semiaxes 1.5r and r/1.5 (equal area proxy in tangent space, not exact spherical area). The compact fade remains unchanged. Negative foci retain their original radial profile.

The original unamplified field and original sea percentile remain the reference. For original sea-relative height h<=300000, retain the 13C amplified sample exactly. Otherwise apply the signed difference between elongated and circular macro fields to the existing highland height using a smoothstep gate over h=300000..600000 and a bounded continuous contrast d/sqrt(0.15²+d²). Maximum relative adjustment ±30%, not an additional unbounded altitude increase. This is experimental calibration, not physical metres. Same continuous sampler for centers, vertices and edge samples; same renderer, same number of foci, no visual-only displacement. Local highland shape changes may propagate downstream to lakes, temperature, soils, natural productivity, routes and river selection. Preserve land/ocean classification, not necessarily retained lake outlines or every lowland terrain label adjacent to changed samples.

Opt-in mode DenseMicroReliefMountainRidges keeps prior mode DenseMicroReliefHighMountains as matched control. Retain canonical 4/8/16M cuts at G48. Verify raw hydrological conservation and canonical consumer parity, never force identical river masks across physically different fields. Compare two seeds, exact protection below gate, changed samples, bounded highland response, native startup/turn, peak and local curvature/neighbor contrast proxies. Proxies are not proof of natural ridges or visual quality. Extra macro sampling is confined to generation and highland samples; no change to steady-state viewer geometry. Actual generation time and GPU performance not measured.

## Next

VISUAL-PERSPECTIVE-02: compare modest FOV alternatives against orthographic and 18° at equivalent center scale, coverage, selection and navigation; keep existing bounded geometry unless evidence supports another approach. VISUAL-LIGHTING-01: assess directional lighting and river tint with no expensive dynamic shadows by default. WORLDGEN-13D: effective wetland proximity soil moisture separate from runoff. Integrated review, then approved LOGISTICS-PHYSICAL-01. Do not mark any candidate visually approved without evidence.

Focused CI: morphology, prior amplification and continuous preview tests plus existing viewer smoke; expensive optional depth/hash executions skipped.
