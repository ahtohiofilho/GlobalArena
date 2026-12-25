# NAMES-01A — Linguistic catalogue and English pilot

Base #1827 / 19b96e3465d051dab9c9e07dc1fb60c7214c0c85: 61/61 focused tests and four green workflows. Documentation-only closeout #1828 is separate; no workflow runs were visible for its head when this branch was created. Earlier syllabic draft #1816 remains suspended and is not a dependency.

## Scope

The 20 stable internal linguistic matrix IDs follow the operator's canonical order. They are not countries, public culture labels, civilization IDs or gameplay modifiers. Multiple civilizations may eventually use one matrix. One strategic region is a province; current economic resolution remains at actual physical tactical nodes. Naming must not change that resolution.

Target per matrix: 50 distinct masculine and 50 distinct feminine given names, with early twentieth-century (1900–1949) popularity as the reference, plus 100 familiar family-name entries, adapted to local naming conventions. A family-name pool is a lexical inventory, not a requirement to impose Western surnames on all matrices. For patronymic, mononym, compound and inflection-based traditions, subsequent composition rules must respect those conventions. Names should be Unicode NFC and preserve accents. Explicitly record source coverage, geography, date range, selection method, and gaps. Do not present a curated list as an exact historical ranking.

## Initial data

The English pilot has 200 entries: 50 male and 50 female given names from the SSA top 50 for US births 1920–1929; 100 English-language-compatible family names curated in frequency order from the US Census 1990 file (through Ellis, rank 114). The surname filter is editorial, not an assertion of ethnicity or a ranking of English-language names worldwide. These are pilot inputs, not the final aggregate for 1900–1949. The attempted download of the SSA annual national ZIP did not succeed; the public decade table was accessible. Before final acceptance, aggregate available annual counts over 1900–1949, document selection and consider a historical UK reference as a complementary source. Use public aggregate data rather than individual records.

Sources:
- SSA 1920s table: https://www.ssa.gov/oact/babynames/decades/names1920s.html
- SSA national annual dataset and limitations: https://www.ssa.gov/oact/babynames/limits.html
- US Census 1990 aggregate surname file: https://www2.census.gov/topics/genealogy/1990surnames/dist.all.last
- Census methodology and files: https://www.census.gov/topics/population/genealogy/data/1990_census/1990_census_namefiles.html
- ONS historical UK given-name rankings, sampled every ten years: https://www.ons.gov.uk/peoplepopulationandcommunity/birthsdeathsandmarriages/livebirths/datasets/babynamesenglandandwalestop100babynameshistoricaldata

No implicit fallback to English for the other 19 matrices. Immutable data and validation only; no name draw, sex assignment, culture allocation, province title, serialization, hash, economic or viewer changes. Stable catalog version is preliminary. Tests verify exact IDs, pool sizes, duplicates, NFC and input-copy isolation.

## Next gates

NAMES-01: complete historically informed lexical inventories in batches and review linguistic coverage. NAMES-02: small composition grammars and deterministic identity-bound generation (do not use mutable ownership or turn number). NAMES-03/04: toponym stems and productive patterns, then optional geographic weighting. NAMES-05: province/worker naming lifecycle, canonical persistence as needed and visual admission. The permanence and first-settlement naming rules are provisional design proposals until confirmed. Color assignment remains independent and unresolved. No default activation or merge.
