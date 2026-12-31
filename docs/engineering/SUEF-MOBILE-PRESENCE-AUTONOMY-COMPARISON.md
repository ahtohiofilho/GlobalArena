# SUEF — Controlled comparison of existing maritime autonomy laws

Date 2026-12-31. Baseline #2114 bf9b693d0c75f97364f666fde51dc50da654df47. Model B is already accepted direction; this is a detached comparison of two existing laws, not authorization to change numerical policy. #2112 excluded. Prior #2113/#2114 documentation heads have no listed workflow runs at review; #2111 runtime baseline was green.

## 1. Isolate the capital response

The existing universal capital response is F=sqrt(1+I/K) at primitive efficiency one, with activated capital I and construction reference K. Full maritime law: c*d/F + c*d^2/(A*F^2). Rate-only law: (c*d+c*d^2/A)/F. Both preserve positive distance-dependent marginal freight and the convex distance penalty; neither includes elapsed deployment time. Both also retain the independently capital-sensitive departure service. Full law amplifies the reduction of the long-distance term, effectively pricing long distance as d/F before applying the distance curve. This may represent genuinely greater reach, but the source does not independently establish a distinct autonomy investment.

The reviewed SuefExperimentalStartup constructor uses full law and A=1 half-edge; the comparison also varies A=4 without changing either default. Confirm later profile-specific calibration before generalizing.

## 2. Matched arithmetic experiment

Use actual code units: sea distance d in half-edges; departure quote 500,000 per whole cargo doubled into half-money units; sea reference c=100,000; fixed K=100; same one whole cargo, no tariffs, congestion or learning differences; all values below are half-money-micro per whole cargo. The nearby reference-capability port has I=0 (F=1); this is a mathematical reference, NOT an assertion that a zero-capital port is operational. Distant port I=15K yields F=4. No route or capacity admission is inferred. Independent direct arithmetic computed before adding the regression contract.

| A | Distance d | F | I/K | Full | Rate-only |
|---:|---:|---:|---:|---:|---:|
| 1 | 4 | 1 | 0 | 3,000,000 | 3,000,000 |
| 1 | 20 | 1 | 0 | 43,000,000 | 43,000,000 |
| 1 | 4 | 2 | 3 | 1,100,000 | 1,500,000 |
| 1 | 20 | 2 | 3 | 11,500,000 | 21,500,000 |
| 1 | 4 | 4 | 15 | 450,000 | 750,000 |
| 1 | 20 | 4 | 15 | 3,250,000 | 10,750,000 |
| 4 | 4 | 1 | 0 | 1,800,000 | 1,800,000 |
| 4 | 20 | 1 | 0 | 13,000,000 | 13,000,000 |
| 4 | 4 | 2 | 3 | 800,000 | 900,000 |
| 4 | 20 | 2 | 3 | 4,000,000 | 6,500,000 |
| 4 | 4 | 4 | 15 | 375,000 | 450,000 |
| 4 | 20 | 4 | 15 | 1,375,000 | 3,250,000 |

Under A=1, the distant F=4 alternative is only 250,000 above near F=1 in full law, but 7,750,000 above in rate-only. At A=4 full law already favors the distant alternative by 425,000, whereas rate-only leaves a 1,450,000 premium. Add a hypothetical identical comparison of upstream access costs: distant zero and nearby 500,000; full favors the distant service for both A values, rate-only favors nearby for both. This is a sensitivity demonstration, not actual integrated source/base choice. Equal capital always favors the nearer port in both variants. A viable nearby base must have real infrastructure, access rights, market supply and complete path costs.

## 3. Interpretation and recommendation

Full law promotes investment concentration and can substitute large port capital for geographic proximity much more strongly at high distance. Rate-only follows the universal single inverse-capability multiplier, preserves convex geography, and is the more parsimonious candidate if the target is to keep distant bases meaningful without adding a second capital benefit. This does not establish that the existing full law is defective: stronger economies of reach may be intended; very distant supply also needs actual cargo, available money, rights, and route connectivity. Real base construction, upstream costs, tariffs, finite congestion, learning, alternative routes and return on investment may change the comparison. A full cost/benefit decision cannot be inferred from these detached rates alone.

Recommendation: retain the current baseline for now, designate rate-only as the preferred next comparison candidate, and request operator choice before any default migration. Do not introduce time-at-sea penalties, new stocks or artificial range. If the operator approves a change, scope it to the existing enum across commercial and remote maritime quotes consistently, with replay and deterministic regressions; do not alter capital, demand, air or military movement laws at the same time.

## 4. Evidence and scope

New focused theory in FoundationMaritimeAutonomyTests checks both existing quotations against independent arithmetic, plus a near/far rank reversal under a hypothetical upstream increment. Existing contracts already cover commercial scale selection and shared congestion; no duplicated implementation. No production code changed; no tests executed locally or accepted-turn/Manual Lab results claimed. CI must execute the focused class if triggered. No merge, no activation of #2112, no military cycle.
