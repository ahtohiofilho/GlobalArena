# NAMES-01D — Spanish and French lexical pilots

Base #1831 / 817d38db03efbd4695304e24826a5f9616234f15: 4/4 focused tests and four successful workflows. The other scopes were explicit skips; their green status does not mean actual full regression execution.

Add 50 masculine, 50 feminine and 100 family-name entries for each of Spanish and French. Preserve compound given names and NFC diacritics. The Spanish reference is the INE 1930–1939 birth-cohort table for residents still alive in Spain on 2025-01-01, not historical birth counts. The first-surname top 100 uses the 2024-01-01 resident table; accents restored editorially. Includes shared regional forms from the reference population; no country/culture identity is exposed. French given names use the INSEE 1920 table, with customary accents restored. French surnames use the 1891–2000 national frequency list, excluding four later-rising Spanish forms (Garcia, Martinez, López, Sánchez), replaced by Rolland, Guillaume, Jean and Dupuy from Filae. This is an editorial linguistic distinction, not an exact top 100 or assertion of ancestry.

Sources:
- INE results: https://www.ine.es/dyngs/INEbase/operacion.htm?c=Estadistica_C&cid=1254736177009&idp=1254735572981&menu=resultados
- INE 1930s table reproduced at https://cuantossellaman.es/decada/1930/
- INE surname table reproduced at https://www.enterat.com/actualidad/apellidos-comunes-espana.php
- INSEE first-name data: https://www.insee.fr/fr/statistiques/8894961 ; 1920 extract at https://signification.eu/statistiques/prenoms/annees/1920/
- INSEE surname data: https://www.insee.fr/fr/statistiques/3536630 ; aggregate table at https://untilme.com/noms-de-famille-les-plus-portes
- Complementary surname frequency table: https://www.filae.com/nom-de-famille/classement-general-1

Neither pilot represents the exact aggregate ranking for 1900–1949. Composition remains deferred (in particular Spanish double surnames). Four matrices, 650 entries. No changes to Betawi, English, renderer, simulation or persisted state.

## CI scope

Continue the focused catalogue contract (counts, distinct entries, normalization, stable matrix keys, no fallback) for lexical changes. Existing CI admission requires explicit scope trailers; Godot, depth and cross-platform state-hash workflows remain explicit skips until a change touches their actual contracts. Do not remove required branch checks or interpret successful skips as execution. Run renderer tests for visual integration, state-hash tests when canonical state or replay is affected, depth only for relevant physical geography changes.
