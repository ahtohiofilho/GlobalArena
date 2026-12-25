# NAMES-03D — German and Dutch compound toponyms

Base #1860 / 2bca52d5b42bfdd1eadf671c4b90b351701390bb: four workflows successful, focused 48/48 (51812648569); unrelated Godot/depth/state-hash scopes explicitly skipped.

## Catalogue increment

Add independent German and Dutch inventories with 50 leading stems and 50 trailing place-name elements per matrix. All 2500 pairings in each matrix are admissible without terrain or semantic screening. Use the existing compound join (one word), capitalization of the leading stem, lowercase ending, and explicitly curated linking forms such as German Eichen, Falken, Sonnen and Dutch Eiken, Wilgen and Zonne. These are editorial compound forms, not an attempt to infer every productive linking rule of either language. Some pairings may be unconventional; semantic freedom is intentional. No arbitrary syllables or transliteration of the existing Portuguese catalogue.

Examples: German Abendforst, Buchenkopf, Nebelfurt, Taubenwald; Dutch Avondgaard, Bliksemlaan, Maangracht, Sneeuwveld.

| Matrix | Capacity |
|---|---:|
| English | 2800 |
| Portuguese | 2500 |
| Spanish | 2500 |
| French | 2500 |
| Italian | 2500 |
| German | 2500 |
| Dutch | 2500 |

Seven of twenty matrices. Independent source enumeration: 17800 matrix-specific forms, 17795 distinct strings under lowercase comparison. No duplicates within any matrix. Five cross-matrix overlaps: Lindenmoor (English/German), Lindenberg, Lindenburg, Lindenhof, Lindenland (German/Dutch). Preserve shared natural vocabulary rather than artificially remove it; future planetary name allocator must check the global used-name set, not just the local matrix. Each matrix individually exceeds the 1442 G12 region capacity. Catalogue version 4, existing five inventories unchanged. No fallback for unfinished matrices.

## Validation and boundaries

Independent enumeration verified counts, NFC, allowed characters and intra-matrix uniqueness. Extend exhaustive C# tests across seven matrices; add German and Dutch compound contracts (50 x 50, lowercase trailing components, no spaces, fixed representative compositions). Lexical choices are provisional editorial selections, not exhaustive native-language review. No generation, lifecycle, display or canonical state integration; no changes to borders, geography, economy or military. New head not locally compiled or executed; focused regression requested. Godot/depth/hash explicitly skipped because detached lexical change. No merge. Next batch Russian/Polish; use language-specific agreement rather than imposing Germanic compound conventions.
