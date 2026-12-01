"""Aggregate the read-only R238D.3 calibration shards; fail on missing evidence."""
import csv
import json
import statistics
import sys
from collections import Counter
from pathlib import Path

MINERALS = ("Gold", "Silver", "Copper", "Tin", "Iron", "Coal",
            "PetroleumGas", "Aluminum", "Phosphate", "Lithium", "Nickel", "Uranium")
SEEDS = set(range(20261012, 20261212))
RESOLUTIONS = (12, 18)


def read_rows(root, suffix):
    rows = []
    files = sorted(root.rglob(f"*-{suffix}.csv"))
    if len(files) != 8:
        raise ValueError(f"{suffix}: expected 8 shard files, got {len(files)}")
    for path in files:
        with path.open(newline="", encoding="utf-8-sig") as stream:
            rows.extend(csv.DictReader(stream))
    return rows


def unique_map(rows, keys):
    result = {}
    for row in rows:
        key = tuple(row[k] if k == "mineral" else int(row[k]) for k in keys)
        if key in result:
            raise ValueError(f"duplicate row: {key}")
        result[key] = row
    return result


def n(row, key):
    return int(row[key])


def mean(values):
    values = list(values)
    return statistics.mean(values) if values else None


def percentile(values, p):
    values = sorted(values)
    return values[max(0, (len(values) * p + 99) // 100 - 1)] if values else None


def main():
    root, output = map(Path, sys.argv[1:])
    worlds = unique_map(read_rows(root, "worlds"), ("fine", "seed"))
    minerals = unique_map(read_rows(root, "minerals"), ("fine", "seed", "mineral"))
    expected = {(g, s) for g in RESOLUTIONS for s in SEEDS}
    if set(worlds) != expected or set(minerals) != {(g,s,m) for g,s in expected for m in MINERALS}:
        raise ValueError("incomplete or unexpected seed/mineral coverage")
    report = {"worlds": 400, "mineral_rows": 4800,
              "method": "QA founders; ground-edge distance only, no ownership or economic access",
              "resolutions": {}}
    for g in RESOLUTIONS:
        wr = [worlds[g, s] for s in sorted(SEEDS)]
        histogram = Counter(n(w, "missing") for w in wr)
        summary = {"worlds": len(wr), "missing_histogram": dict(sorted(histogram.items())),
                   "all_12": histogram[0], "at_most_one_missing": histogram[0] + histogram[1],
                   "max_missing": max(histogram), "mean_missing": mean(n(w, "missing") for w in wr),
                   "mean_empty_land_pct": mean(100*n(w,"empty_land")/n(w,"land_tiles") for w in wr),
                   "mean_multi_land_pct": mean(100*n(w,"multi_land")/n(w,"land_tiles") for w in wr),
                   "founder_surfaces": dict(Counter(w[f"founder{i}_surface"] for w in wr for i in (1,2))),
                   "projection_ms_p50": percentile([n(w,"projection_ms") for w in wr],50),
                   "projection_ms_p95": percentile([n(w,"projection_ms") for w in wr],95),
                   "minerals": {}}
        for s in sorted(SEEDS):
            rows = [minerals[g,s,m] for m in MINERALS]
            if sum(n(r,"emerged") == 0 for r in rows) != n(worlds[g,s],"missing"):
                raise ValueError(f"world absence mismatch {g}/{s}")
        for m in MINERALS:
            rows = [minerals[g,s,m] for s in sorted(SEEDS)]
            present = [r for r in rows if n(r,"emerged") > 0]
            distances = [[n(r,f"founder{i}_distance") for i in (1,2)] for r in rows]
            result = {
                "absent_worlds": len(rows)-len(present),
                "mean_emerged_tiles": mean(n(r,"emerged") for r in rows),
                "median_emerged_tiles": percentile([n(r,"emerged") for r in rows],50),
                "p95_emerged_tiles": percentile([n(r,"emerged") for r in rows],95),
                "mean_emerged_foci": mean(n(r,"emerged_foci") for r in rows),
                "mean_land_coverage_pct": mean(100*n(r,"emerged")/n(r,"land_tiles") for r in rows),
                "mean_land_area_pct_of_geological": mean(100*n(r,"land_area_pico")/n(r,"total_area_pico") for r in rows),
                "mean_connected_components": mean(n(r,"components") for r in rows),
                "mean_largest_component": mean(n(r,"largest_component") for r in rows),
                "mean_grade_present_tiles": sum(n(r,"land_grade_sum") for r in present)/sum(n(r,"emerged") for r in present) if present else None,
                "mean_peak_grade_present_worlds": mean(n(r,"land_grade_max") for r in present),
                "worlds_any_founder_at_home": sum(0 in d for d in distances),
                "worlds_both_founders_at_home": sum(d == [0,0] for d in distances),
                "worlds_any_founder_within_3": sum(any(0<=v<=3 for v in d) for d in distances),
                "worlds_both_founders_within_3": sum(all(0<=v<=3 for v in d) for d in distances),
                "worlds_any_ground_reachable": sum(any(v>=0 for v in d) for d in distances),
                "worlds_both_ground_reachable": sum(all(v>=0 for v in d) for d in distances),
                "median_reachable_distance": percentile([v for d in distances for v in d if v>=0],50),
                "worlds_with_frozen_land_deposit": sum(n(r,"frozen_land")>0 for r in rows),
                "worlds_with_sea_ice_deposit": sum(n(r,"sea_ice")>0 for r in rows)}
            summary["minerals"][m] = result
            print(f"R238D3_MINERAL G{g} {m} absent={result['absent_worlds']} mean_tiles={result['mean_emerged_tiles']:.2f} mean_foci={result['mean_emerged_foci']:.2f} both_near={result['worlds_both_founders_within_3']} both_ground={result['worlds_both_ground_reachable']}")
        report["resolutions"][str(g)] = summary
        print(f"R238D3_SUMMARY G{g} worlds=200 histogram={dict(sorted(histogram.items()))} all12={histogram[0]} max_missing={max(histogram)} mean_missing={summary['mean_missing']:.3f}")
    for s in sorted(SEEDS):
        for m in MINERALS:
            if n(minerals[12,s,m],"total_area_pico") != n(minerals[18,s,m],"total_area_pico"):
                raise ValueError(f"resolution-dependent total mineral area: {s}/{m}")
    report["paired_seed_missing_disagreement"] = sum(n(worlds[12,s],"missing")!=n(worlds[18,s],"missing") for s in SEEDS)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(report, indent=2, sort_keys=True)+"\n", encoding="utf-8")
    print("R238D3_CALIBRATION_PASS worlds=400 mineral_rows=4800 paired_area_conserved=true")


if __name__ == "__main__":
    main()
