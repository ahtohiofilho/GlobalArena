# WORLDGEN-21F — independent physical strategic cartography

Base #1911 0649d2328f89096d25bff5afb204c31e66df16c1. Four successful workflows, five successful jobs, actual G96 A/B/C/D and reported seed: 15/15 coverage configurations, 375 ray picks. The seed 555555555 with 24 founders passed the previously failing 1.80 zoom. This is an automated geometry result, not an exact screenshot or Intel UHD performance certification.

## Decision
The previous physical theme fills each G12 province with its majority land/water tint. This destroys small islands and coastal detail irrespective of camera zoom. G12 is an administrative partition, not a physical map.

Bake disclosed G96 nominal cell polygons to a six-face 768x768 cube atlas (2304x1536 RGBA8, 14,155,776 bytes). Clip cell boundaries in homogeneous face coordinates before division; scan-convert convex projected polygons and encode disclosure in alpha. No interpolation across faces or unknown areas. An inverse orthographic canvas shader projects the texture using the same center, north/bearing, scale and right basis as the administrative projection. Update shader uniforms during camera movement, not fine polygons. CPU atlas cache is keyed by immutable disclosed map reference; no undisclosed rows, alternate geography or kernel state. Physical theme replaces G12 fill only; province outlines, selection, names, markers and the other three themes remain G12. No new topology, no fine hit tests, no change to accepted reports.

## Limits and validation
This is G96 nominal cell cartography, not yet sub-tile exact shoreline, lake fringe or tactical river rendering. At planet-wide scale truly subpixel islands can remain invisible; no artificial island enlargement. Fixed resolution is an engineering starting point, not calibrated against local Intel UHD. One full atlas bake is required when the displayed immutable source changes. The texture plus retained CPU witness each use about 13.5 MiB (not including driver overhead). No claim of unchanged FPS.

Reuse the actual G96 review gate for all A/B/C/D profiles and the reported seed. Assert that every disclosed tile center samples the expected tint and that the test worlds contain land in otherwise water-majority provinces. Verify the normal-scope atlas separately and keep accepted opening unchanged, existing tactical coverage checks intact. This is a raster witness, not a rendered-pixel or exact coastline certificate. Manual rotation, zoom, small islands, fog, G12 overlay and local performance remain pending. No merge or final relief calibration.
