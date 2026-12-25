# NAMES-01B — Flexible lexical scope: Malay-Indonesian

Base #1829 / 01ef97fc64a18f701ae8a8eaa2da194f568e807e: 3/3 focused tests passed, all four workflows successful (Godot, depth and state hash explicit skips).

The operator authorizes smaller inventories where the original target is excessive, specifically Malay-Indonesian. Keep 50 masculine + 50 feminine + 100 family names as a reference for compatible traditions, not a universal requirement. A few thousand strings have negligible startup/storage cost; the real constraint is credible linguistic sourcing, not computation.

One canonical MalayIndonesian matrix, two internal pilot variants:
- Malay patronymic: 30 masculine and 30 feminine given names, no family-name inventory. Future composition may draw a father's given name from the masculine pool and add bin/binti (not a hereditary surname). This yields up to 1,800 combinations before exclusions, or fewer if parent identity is prescribed.
- Javanese mononym: 25 masculine and 25 feminine names, no family-name inventory; 50 single-name forms before any later productive morphology. Repeated names are allowed; persistent entity identity is independent. No forced patronymic or arbitrary second given name.

Both variants are editorial traditional-name pilots, not statistically ranked historical birth data. The Javanese sample is only one Indonesian tradition, and uses modernized spelling. Neither variant represents all Malaysian or Indonesian naming practices. No weights, variant allocation, script/transliteration policy or generation algorithm have been adopted yet. No claim that every selected name has a verified individual 1900–1949 frequency. The complete historical name inventory remains a later data gate.

Sources for the naming conventions (not the complete lexical lists):
- Balqis Suja', “bin / binti” or “Bin / Binti”? (2011), https://irep.iium.edu.my/6119/
- IFLA Names of Persons: Malaysia (2023), https://www.ifla.org/news/new-file-in-the-names-of-persons-project-for-malaysia/
- “Javanese Personal Names in Traditional and Global Contexts” (2023), https://link.springer.com/chapter/10.1007/978-981-99-4775-1_10
- “Naming as a dynamic process: The case of Javanese personal names” (2011), https://www.researchgate.net/publication/233149431_NAMING_AS_A_DYNAMIC_PROCESS_The_case_of_Javanese_personal_names

Implementation: immutable variant-specific cardinalities, exact NFC and uniqueness checks; a matrix with multiple variants must use Variants, not implicit first-variant selection. English pilot stays unchanged. Total: two matrices with pilot data, three lexical variants, 310 entries. Eighteen matrices remain unfilled. No user-visible cultures, names generated in gameplay, economic/military change or merge. Continue with additional batches of historically supported lexical inventories; adapt other naming systems when evidence warrants.
