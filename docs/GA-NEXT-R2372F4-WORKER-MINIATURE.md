# R237.2F.4 — Worker miniature normalization

Baseline #767 / 4aa52cf, all five checks successful. Owner requested that Worker artwork no longer resemble a Renaissance portrait and instead align with the existing isometric entity art and compact strategy-game readability.

New original editable asset: Assets/Art/Entities/worker.svg, 144 × 144, shared dark teal/graphite gradient, upper-left highlights, shadowed facets, restrained cloth/leather/metal colors. Full-body civilian worker and a generic hand tool; this illustration does not define an individual's culture, ethnicity, gender, actual occupation, available technology or orders. No copied Civilization asset. Original SVG is authored as vector paths with no embedded raster or external dependencies.

Production Graphite contextual dock now uses GaEntityArt.Read("worker"), the same cached catalog as land, water, ice and connection art. Retain 72 × 72 logical slot, input transparency, existing layout, worker selection, commands and map glyph. Earlier JPEG retained as historical reference but no longer loaded by this slot. No sprite/animation/LOD work. No simulation, funding, climate or renderer change.

CI retains the original Worker import, dimensions, passive-art and fitting checks, with the resource identity updated to the approved new asset, adds catalog cache verification and checks three foreground regions in the downsampled 72 × 72 texture. This is not a substitute for Windows artistic review. The R237.2D.1 log marker now describes an original miniature rather than the superseded portrait. F.4 visual acceptance and E.5 assignment/multiselect remain pending. No merge authorized.
