# NAMES-03C — Spanish, French and Italian toponym inventories

Base #1859 / 93017e2276a5ae0d1e34ba65d526a26c46abfb93: four workflows successful; focused 45/45 (51811880518); unrelated Godot/depth/state-hash scopes explicitly skipped. User approved the open grammatical approach and independent vocabulary selection.

## New catalogue batch

Add independently curated Spanish, French and Italian lexical pools. Each matrix has 25 masculine and 25 feminine nouns and 50 compatible explicitly inflected modifiers per gender. All combinations within a row are permitted; no semantic filters, geographical inputs, language prevalence weights or requirement to match terrain. Preserve accents, ordinary agreement and the compact two-component presentation. Vocabulary includes built features, plants, birds, objects, symbols and evocative qualities; choose entries independently rather than translating the Portuguese inventory or following the user's earlier illustrative names. Postposed modifiers are an editorial toponym style; not every combination would be the most conventional everyday phrasing, and some may sound whimsical. No claim of historical frequency or comprehensive linguistic review.

| Matrix | Distinct compositions | Examples |
|---|---:|---|
| English (unchanged) | 2800 | Amber Anchor, Moonwick |
| Portuguese (unchanged) | 2500 | Bruma Radiante, Farol Antigo |
| Spanish | 2500 | Alcázar Boreal, Cuervo Magnífico, Encina Escondida |
| French | 2500 | Aigle Azur, Châtaignier Mystérieux, Églantine Douce |
| Italian | 2500 | Abete Armonioso, Cipresso Nevoso, Edera Fiera |

5/20 matrices, 12800 combinations. Independent enumeration of the final source verified exact counts, NFC, allowed characters and no case-insensitive repeated strings within or across these five inventories (JavaScript lowercase comparison for this audit; canonical C# uses OrdinalIgnoreCase). Each matrix exceeds 1442 fixed G12 provinces. Catalogue version 3; previous personal-name and approved English/Portuguese topographic vocabularies unchanged. No fallback for remaining fifteen matrices.

## Validation

Extend existing exhaustive composition test to all five matrices. Add three explicit language agreement fixtures and row cardinality checks. No assignments or persisted province names yet; no terrain or ownership change, no military mechanics, no UI changes. All grammar and assignment contracts requested as focused regression; unrelated scopes explicitly skipped. New head not locally compiled or executed. No merge. Subsequent batches should preserve the same capacity and editorial freedom, using locally appropriate composition rather than force noun/adjective grammar onto every language. Global collision handling and lifecycle remain NAMES-04/05.
