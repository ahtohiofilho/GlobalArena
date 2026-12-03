"""R240N.2: compare full-food and existing reference-capped burdens.

Uses already reconciled native observations. No new market solve or live debit.
"""
import sys
from audit_r240d3_primitive_viability import read

BASIS_POINTS = 10_000

def excess_food_cost(row):
    demand, received, maintained, unmet, excess, burden = (
        int(row[k]) for k in ("demand", "received", "maintained", "unmet", "excess", "burden_scaled"))
    assert maintained == min(demand, received)
    assert demand == maintained + unmet and received == maintained + excess
    assert min(demand, received, maintained, unmet, excess, burden) >= 0
    if maintained == 0:
        # A positive receipt requires positive buyer demand in the current market.
        assert received == 0 and excess == 0 and burden == 0
        return 0
    price, residual = divmod(burden, maintained * BASIS_POINTS)
    assert residual == 0
    return excess * price * BASIS_POINTS

def main():
    with open(sys.argv[1], encoding="utf-8") as log:
        items, accounts = read(log)
    basket = int(sys.argv[2])
    assert set(accounts) == {(c, o) for c in range(1, 30) for o in (1, 2)}
    for owner in (1, 2):
        sums = [0, 0, 0]
        signs = [0, 0, 0]
        for cycle in range(1, 30):
            rows = [r for (c, o, n, i), r in items.items() if (c, o) == (cycle, owner)]
            assert rows
            a = accounts[cycle, owner]
            credit, burden, result = (int(a[k]) for k in ("credit_scaled", "burden_scaled", "result_scaled"))
            assert sum(int(r["burden_scaled"]) for r in rows) == burden
            assert credit - burden == result
            extra = sum(excess_food_cost(r) for r in rows if 3 <= int(r["commodity"]) <= 8)
            full = credit - burden - extra
            assert full <= result and full + extra == result
            for i, value in enumerate((result, extra, full)):
                sums[i] += value
            signs[0 if full > 0 else 1 if full == 0 else 2] += 1
            if cycle == 1:
                assert int(a["cash_before_credit_scaled"]) == 0
                print(f"GA_NEXT_R240N2_OPENING basket={basket} owner={owner} capped_scaled={result} extra_food_scaled={extra} full_food_scaled={full}")
        assert sums[0] == sums[1] + sums[2] and sum(signs) == 29
        print(f"GA_NEXT_R240N2_TOTAL basket={basket} owner={owner} capped_scaled={sums[0]} extra_food_scaled={sums[1]} full_food_scaled={sums[2]} positive={signs[0]} zero={signs[1]} negative={signs[2]}")
    print(f"GA_NEXT_R240N2_PASS basket={basket} cycles=29 owners=2 exact=true shadow_only=true")

if __name__ == "__main__":
    main()
