# REC-PM1Y — Collective investment review scheduling

Base #1359: four workflows green on 88315651fea694f2f04e75bf1bbb869ce29b8290.

Schedule at most one bounded owner investment discovery and ranking per collective close. Reuse deterministic owner rotation and shared economic event detection, retaining pending owner IDs across closes and dropping disabled owners. New owners and explicit planning input changes request review. Explicit founder orders defer reviews. Update scheduling metadata only after successful native publication and copy it into diagnostic forks. No stale draft or forecast retention, new economic laws, new native closes, default automation or merge.

Existing profitable fixture covers the collective entry and duplicate-owner rejection; existing collective occupation fixture covers empty investment-owner fallback. Multi-owner investment rotation across consecutive closes is not directly exercised by the new assertions; existing owner rotation helper tests remain applicable. Budget rejection still fails closed; no automatic retry or benchmark claim. Exact-head focused CI pending.
