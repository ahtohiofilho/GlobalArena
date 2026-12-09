# R249C — candidate complete viewing rings

R249B #1032 corrected commit 4b23ab4d8cd114daca0546ba5c3d791a713ba18b passed all three workflows (48318503564 R118; 48318503528 state hash; 48318503552 focused). Job 148354349789: 377/377 tests. Same signatures G6 and G12:
- hexagon: 1,6,12,18,6 tiles by distance 0..4; ring 3 has 12 exclusive + 6 two-parent; ring 4 has 6 triple-parent; total 43.
- pentagon: 1,5,10,15,5; ring 3 has 10 exclusive + 5 two-parent; ring 4 has 5 triple-parent; total 36.
- No literal shared outer rim; every board has disconnected shared incidence subset. Twelve ambiguous medians and twelve selected median kind mismatches at each scale; all actual anchors are among graph medians, no anchor has nonminimal sum. The original failure was the tie-break, not a missing polygon.
The existing materializer is a nearest-anchor partition, not a literal shared annulus. Canonical physical identity and continuous adjacency remain valid.

## Next experiment
Compare full graph-distance balls of radii 3,4,5 around actual canonical anchors on G6→G36 and G12→G72. These are *viewing footprints only*, not a new incidence/ownership map. Measure board size, holes, repeated references, maximum overlap, full and literal outer rim equality, connectivity of shared subset, shared interior references, outer unshared references, omissions of original incidence, nonadjacent parent pair overlap and missing strategic edge contact. Keep the same canonical fine IDs, avoid duplicate simulation state. All candidate radii use the existing map and local BFS, no new workflow. No selected radius or geography rule yet. CI first execution; test uses assertions for identity, anchor, connectivity and accounting, but does not require an unproven geometric outcome.

Next decision after telemetry: determine whether overlapping viewing footprints are sufficient or whether literal rings/refinement variants are worth investigating. Do not conflate a visual overlap with physical terrain influence or economic allocation. Procedural geographic extrapolation will be a separate experiment. Preserve checkpoint and no production activation.
