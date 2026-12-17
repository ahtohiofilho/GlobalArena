# MILITARY-24 — Permanent military exploration

Base #1460 homologated at 431b680211816d7ae2806796a40a7454820103df: all four workflows successful.

## Verified closing discoveries

Optional military exploration requires the current military observation policy. At the accepted close, after economic settlement, maintenance, combat and any closing ground advance, each surviving active military unit contributes its physical tile and the adjacent one-ring to its own civilization's permanent geography. Embarked passengers observe from their actual maritime location; aircraft and submarines use the same existing topology. New acquisitions contribute their closing location. Destroyed units do not contribute new observations at that close; prior discoveries survive loss, retreat and disembarkation.

Store only a monotonic set per civilization inside the canonical SUEF exploration state, not per-unit scout histories or artificial workers. Existing worker observations and visited anchors retain their original meaning. Closing publication and adoption independently derive and compare the exact military knowledge from the verified units. Forks and newborn/worker transitions preserve the immutable observations.

## Shared geographic read

The existing civilization knowledge projection merges validated worker knowledge with permanent military discoveries on the same bound surface. This exposes the combined known territory to the existing military movement, cartography, construction and logistics knowledge predicates; it does not bypass ownership, capital, natural geography, prior operational access or individual worker crossing checks. Current sight and submarine detection remain separate; historical knowledge does not reveal current enemy units. An already legal known military step can expose the next ring for subsequent turns. No arbitrary teleportation, automatic construction, territorial title or transfer of civilian visited anchors.

Discovery is published at close, not during order validation or economic settlement of the same cycle. Thus the next accepted opening can use newly discovered geography. The existing one-crossing movement scope, provisional one-ring radius and individual worker movement rules remain unchanged.

## Replay and testing

Hash format 69 commits ordered owner discovery sets together with all prior military metadata; opt-out retains previous encodings. Policy identity distinguishes permanent exploration; existing economic replay commands reconstruct the discoveries without a new archive command. Tests extend the native coastal fixture with a new unknown-water frontier, actual subsequent movement into the discovered tile, return and disembarkation, persistent map knowledge after loss of current sight, unchanged worker knowledge and replay. The two-owner native victory scenario checks separate knowledge sets, closing advance and retention after elimination. Preserve previous coastal modes and focused detection/combat regressions.

No local compilation, full suite or merge. Supply distance, interception logistics, empty transport persistence and full integration of cross-domain combat remain outside this increment. Individual worker path planning still uses its own observations rather than automatically inheriting every shared crossing.
