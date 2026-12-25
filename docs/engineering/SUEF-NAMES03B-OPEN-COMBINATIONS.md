# NAMES-03B — Open grammatical toponym combinations

Base #1858 / 1d57426a939bbb987dd2c43a74149e9245e8e813: four workflows successful, focused 45/45 (51809997106); unrelated scopes explicitly skipped.

## Approved change of direction

2026-12-25: user approved high combinatorial diversity, basic linguistic compatibility, freedom of semantic combinations and independence from terrain. Choose vocabulary independently, without using the user's illustrative names as lexical prompts. Picaresque or poetic combinations are acceptable; do not curate only geographically literal settlements. Avoid costly semantic matching and geographic weighting. Future assignment should avoid names already used on the planet.

Replace the detached English/Portuguese pilot inventories, rather than inherit their narrow semantic categories. Retire the unused geography-hint enum/property. Keep only explicit compatible pools and joining conventions. Catalogue version 2; no existing names were activated. No constraints on the actual terrain or on meaning within each row.

## New independent editorial inventories

| Matrix | Grammatical row | Capacity |
|---|---|---:|
| English | 50 modifiers x 50 nouns, spaced | 2500 |
| English | 20 roots x 15 joined endings | 300 |
| Portuguese | 25 masculine nouns x 50 matching adjective forms | 1250 |
| Portuguese | 25 feminine nouns x 50 matching adjective forms | 1250 |

English 2800 distinct compositions; Portuguese 2500. 5300 in total across these two inventories. Each individual inventory exceeds 1442 G12 regions, even in the limiting case of one linguistic matrix naming the entire planet. Counts are possible distinct strings, not a guarantee of uniqueness across the eventual twenty matrices. Vocabulary draws from nature, built features, materials, symbols, time, colors and qualities. Independently selected; not historical frequency lists. Examples: Amber Anchor, Sleeping Chapel, Scarlet Heron, Moonwick, Starreach; Farol Antigo, Granito Celeste, Sino Régio, Cervo Encantado, Bruma Radiante, Memória Fecunda, Cotovia Pacífica. Meaning may be surprising; no semantic filters. Explicit masculine/feminine adjective pools avoid inventing inflections from suffixes. Joined English forms preserve a recognizable compact place-name style in a supplementary pool.

## Validation and next gates

Independently enumerated new pool counts and checked distinctness before publication. Focused C# tests exhaustively compose all forms, validate exact counts and capacity >=1442 per implemented matrix, normalization, capitalization, grammatical row sizes, example forms and rejection of incompatible cross-gender combinations in the generated inventory. Existing invalid-input/immutable pool/no-fallback checks remain. Only 2/20 matrices complete at the new scale. No procedural assignment yet; subsequent batches should use locally appropriate grammar with similarly ample diversity rather than translate the same vocabulary literally. For final generation choose among all distinct combinations (not equally among unequal-sized rows unless explicitly desired), and handle collisions with a deterministic finite search over remaining available names, no unbounded resampling. Planet-wide uniqueness and exhaustion handling require separate validation after all inventories are available. No geography inputs, province boundary changes, personal name changes, military, save or UI activation. No merge. New head not locally compiled/executed; focused CI requested, Godot/depth/hash skipped because this is a detached lexical change.
