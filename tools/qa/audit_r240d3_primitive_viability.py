"""Diagnostic only: audit the native singleton opening, not a survival rule."""
import re
import sys
from fractions import Fraction

def read(log):
    items, accounts = {}, {}
    for line in log:
        if not line.startswith(("GA_NEXT_R240D1_ITEM ", "GA_NEXT_R240D1_SHADOW ")):
            continue
        r = dict(re.findall(r"(\w+)=([^\s]+)", line))
        cycle, owner = int(r["cycle"]), int(r["owner"])
        if "commodity" in r:
            key = cycle, owner, int(r["node"]), int(r["commodity"])
            store = items
        else:
            key = cycle, owner
            store = accounts
        if key in store and store[key] != r:
            raise ValueError(f"Replay evidence differs: {key}")
        store[key] = r
    return items, accounts

def main():
    with open(sys.argv[1], encoding="utf-8") as log:
        items, accounts = read(log)
    expected = int(sys.argv[2])
    assert set(accounts) == {(c, o) for c in range(1, 30) for o in (1, 2)}
    for owner in (1, 2):
        opening = [r for (c, o, n, i), r in items.items() if c == 1 and o == owner]
        assert len(opening) == 20 and len({r["node"] for r in opening}) == 1
        assert {int(r["commodity"]) for r in opening} == set(range(1, 21))
        assert sum(int(r["demand"]) for r in opening) == expected
        foods = [r for r in opening if 3 <= int(r["commodity"]) <= 8]
        need = sum(int(r["demand"]) for r in foods)
        assert need * 4 == expected * 3
        # Equal food conversion is a diagnostic assumption only. This is
        # NOT a new nutrition or maintenance rule, nor a sum of unlike goods.
        strict = sum(int(r["maintained"]) for r in foods)
        pooled = min(need, sum(int(r["received"]) for r in foods))
        assert 0 <= strict <= pooled <= need
        a = accounts[1, owner]
        assert int(a["cash_before_credit_scaled"]) == 0
        for c in range(1, 30):
            a_c = accounts[c, owner]
            burden = sum(int(r["burden_scaled"]) for (cy, o, n, i), r in items.items()
                         if cy == c and o == owner)
            assert burden == int(a_c["burden_scaled"])
            assert int(a_c["credit_scaled"]) - burden == int(a_c["result_scaled"])
        total = sum(int(accounts[c, owner]["result_scaled"]) for c in range(1, 30))
        positives = sum(int(accounts[c, owner]["result_scaled"]) > 0 for c in range(1, 30))
        print(f"GA_NEXT_R240D3_OPENING owner={owner} basket={expected} "
              f"foods_received={sum(int(r['received']) for r in foods)} food_need={need} "
              f"strict_food_fraction={Fraction(strict, need)} "
              f"equal_food_pool_fraction={Fraction(pooled, need)} "
              f"unreceived_items={sum(int(r['received']) == 0 for r in opening)} "
              f"result_scaled={a['result_scaled']} "
              f"positive_closes={positives} cumulative_shadow_scaled={total}")
    print(f"GA_NEXT_R240D3_PASS basket={expected} cycles=29 owners=2 shadow_only=true")

if __name__ == "__main__":
    main()
