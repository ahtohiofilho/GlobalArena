#!/usr/bin/env python3
"""Execute an explicitly reviewed CI plan; never infer source dependencies."""
import os
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
TEST_PROJECT = "GlobalArena.Tests/GlobalArena.Tests.csproj"
SAFE_CLASS = re.compile(r"[A-Za-z_]\w*(?:[.+][A-Za-z_]\w*)+")
FIELDS = ("Base", "Tests", "Godot", "Depth", "StateHash", "Reason")
GATES = {"godot": "Godot", "depth": "Depth", "state-hash": "StateHash", "tests": "Tests"}
# Explicit opt-out, not a dependency inference. Restrict it to reviewed
# viewer-only changes and the CI planner's own infrastructure. Unknown
# paths, shared build inputs, kernel code and xUnit tests fail closed.
CI_PLANNER_PATHS = {
    ".github/ci/select_impacted_tests.py",
    ".github/workflows/ga-next-development-ci.yml",
    ".github/workflows/ga-godot-foundation-runtime-smoke.yml",
    ".github/workflows/cross-platform-state-hash.yml",
}

def validate_skip_paths(plan, paths):
    if plan["Tests"] != "skip":
        return
    def viewer(path):
        return path.startswith(("tools/GlobalArena.Godot/Scripts/", "tools/GlobalArena.Godot/Scenes/"))
    if not paths or any(not viewer(p) and p not in CI_PLANNER_PATHS for p in paths):
        raise ValueError("Tests: skip requires viewer-only or CI-planner-only changes")
    if any(viewer(p) for p in paths) and plan["Godot"] == "skip":
        raise ValueError("Viewer changes require an explicit Godot validation scope")

def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT).decode("utf-8-sig")

def test_names(value):
    names = value.split(",")
    if not names or any(not SAFE_CLASS.fullmatch(n) for n in names) or len(set(names)) != len(names):
        raise ValueError("Supply unique, comma-separated fully qualified test classes")
    return names

def parse_plan(message, base):
    values = {}
    for line in message.splitlines():
        if not line.startswith("GA-CI-"):
            continue
        key, sep, value = line[len("GA-CI-"):].partition(": ")
        if not sep or key not in (*FIELDS, "Full") or key in values or not value.strip() or value != value.strip():
            raise ValueError("Invalid or duplicate CI plan field: " + key)
        values[key] = value
    if any(field not in values for field in FIELDS):
        raise ValueError("Missing explicit CI plan on exact PR head: " + ", ".join(f for f in FIELDS if f not in values))
    if not re.fullmatch(r"[0-9a-f]{40}", base) or values["Base"] != base:
        raise ValueError("PR base changed; review scope and issue a fresh head plan")
    if values["Godot"] not in ("run", "skip", "suef", "suef-nutrition", "suef-mineral-nutrition", "suef-territorial", "suef-electrical", "suef-relief", "suef-relief-player", "suef-fault-review", "suef-naming", "suef-recomposed-energy", "suef-worldgen-review", "suef-perf-review", "suef-strategic-review", "suef-ux-civilian", "suef-visual-infra", "suef-visual-framing", "suef-province-civilian", "suef-economy-g96", "suef-startup-perf", "civ-flag-catalog") or any(
            values[k] not in ("run", "skip") for k in ("Depth", "StateHash")):
        raise ValueError("Optional workflows need run or skip; Godot also accepts suef, suef-nutrition, suef-mineral-nutrition, suef-territorial suef-electrical or suef-relief or suef-relief-player")
    if values["Tests"] == "full":
        if values.get("Full") != "approved":
            raise ValueError("Full regression requires separate exact-head approval")
    else:
        if "Full" in values:
            raise ValueError("Full approval must accompany Tests: full")
        if values["Tests"] != "skip":
            test_names(values["Tests"])
    return values

def pr_plan():
    base, head = os.environ.get("BASE_SHA"), os.environ.get("HEAD_SHA")
    if bool(base) != bool(head):
        raise ValueError("Incomplete PR endpoints")
    if not base:
        return None
    for sha in (base, head):
        if not re.fullmatch(r"[0-9a-f]{40}", sha):
            raise ValueError("Invalid PR endpoint")
        subprocess.run(["git", "merge-base", "--is-ancestor", sha, "HEAD"], cwd=ROOT, check=True)
    plan = parse_plan(git("show", "-s", "--format=%B", head), base)
    if plan["Tests"] == "skip":
        paths = git("diff", "--name-only", "--no-renames", base, head).splitlines()
        validate_skip_paths(plan, paths)
    return plan

def discover():
    p = subprocess.run(["dotnet", "test", TEST_PROJECT, "-c", "Release", "--no-build",
                        "--list-tests"], cwd=ROOT, text=True, stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, check=True)
    marker = "The following Tests are available:"
    if marker not in p.stdout:
        raise ValueError("test discovery header not recognized")
    classes = set()
    for line in p.stdout.split(marker, 1)[1].splitlines():
        if not line.strip():
            continue
        m = re.match(r"^\s+([A-Za-z_][\w.+]*\.[A-Za-z_]\w*)(?=\s*\(|\s*$)", line)
        if not m:
            raise ValueError("unrecognized discovery row: " + line[:120])
        cls = m[1].rsplit(".", 1)[0]
        if not SAFE_CLASS.fullmatch(cls):
            raise ValueError("unsupported discovered class: " + cls)
        classes.add(cls)
    if not classes:
        raise ValueError("no tests discovered")
    return classes

def publish_gate(gate):
    plan = pr_plan()
    scope = "run" if plan is None else plan[GATES[gate]]
    if gate == "tests" and plan is not None and scope not in ("skip", "full"):
        scope = "focused"
    run = scope != "skip"
    reason = "non-PR execution (manual or protected push)" if plan is None else plan["Reason"]
    message = gate + ": " + ("RUN " + scope if run else "SKIP expensive execution") + " — " + reason
    print(message)
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as f:
        f.write("run=" + str(run).lower() + "\n")
        f.write("scope=" + scope + "\n")
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as f:
        f.write("## Explicit CI plan\n" + message + "\n")

def execute_plan():
    plan = pr_plan()
    if plan is None:
        full = os.environ.get("GA_SUITE") == "full"
        names = [] if full else test_names(os.environ.get("GA_MANUAL_TESTS", ""))
        reason = "explicit manual dispatch"
    else:
        if plan["Tests"] == "skip":
            raise ValueError("Focused execution must be bypassed by the explicit tests workflow gate")
        full = plan["Tests"] == "full"
        names = [] if full else test_names(plan["Tests"])
        reason = plan["Reason"]
    if not full:
        missing = set(names) - discover()
        if missing:
            raise ValueError("Selected classes not discovered: " + ", ".join(sorted(missing)))
    filt = "|".join("FullyQualifiedName~" + c + "." for c in sorted(names))
    if len(filt) > 48000:
        raise ValueError("Explicit filter too large; review scope")
    print("CI scope:", "full" if full else "explicit-focused")
    print("Selection reason:", reason)
    print("Selected classes:", "all" if full else len(names))
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as f:
        f.write("## Explicit CI plan\n" + reason + "\n\n")
        f.write("Full xUnit regression approved.\n" if full else "".join("- " + n + "\n" for n in sorted(names)))
        if plan is not None:
            f.write("\n" + "\n".join(k + ": " + plan[k] for k in GATES.values()) + "\n")
    with open(os.environ["GITHUB_ENV"], "a", encoding="utf-8") as f:
        f.write("GA_IMPACT_FULL=" + ("1" if full else "0") + "\n")
        f.write("GA_TEST_FILTER=" + filt + "\n")

def self_test():
    base = "a" * 40
    message = ("Review scope\n\nGA-CI-Base: " + base +
        "\nGA-CI-Tests: GlobalArena.Tests.ExampleTests\nGA-CI-Godot: skip"
        "\nGA-CI-Depth: skip\nGA-CI-StateHash: run\nGA-CI-Reason: Reviewed contracts")
    assert parse_plan(message, base)["Godot"] == "skip"
    assert test_names(parse_plan(message, base)["Tests"]) == ["GlobalArena.Tests.ExampleTests"]
    def rejected(msg, b=base):
        try:
            parse_plan(msg, b)
        except ValueError:
            return
        raise AssertionError("Invalid CI plan accepted")
    rejected(message, "b" * 40)
    rejected(message.replace("GA-CI-Godot: skip\n", ""))
    rejected(message + "\nGA-CI-Godot: run")
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef"),base)["Godot"] == "suef"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-nutrition"),base)["Godot"] == "suef-nutrition"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-mineral-nutrition"),base)["Godot"] == "suef-mineral-nutrition"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-territorial"),base)["Godot"] == "suef-territorial"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-relief"),base)["Godot"] == "suef-relief"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-relief-player"),base)["Godot"] == "suef-relief-player"
    rejected(message.replace("GA-CI-Depth: skip","GA-CI-Depth: suef"))
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-fault-review"),base)["Godot"] == "suef-fault-review"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-naming"),base)["Godot"] == "suef-naming"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-recomposed-energy"),base)["Godot"] == "suef-recomposed-energy"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-worldgen-review"),base)["Godot"] == "suef-worldgen-review"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-perf-review"),base)["Godot"] == "suef-perf-review"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-strategic-review"),base)["Godot"] == "suef-strategic-review"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-ux-civilian"),base)["Godot"] == "suef-ux-civilian"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-visual-infra"),base)["Godot"] == "suef-visual-infra"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-visual-framing"),base)["Godot"] == "suef-visual-framing"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-province-civilian"),base)["Godot"] == "suef-province-civilian"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-economy-g96"),base)["Godot"] == "suef-economy-g96"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: suef-startup-perf"),base)["Godot"] == "suef-startup-perf"
    assert parse_plan(message.replace("GA-CI-Godot: skip","GA-CI-Godot: civ-flag-catalog"),base)["Godot"] == "civ-flag-catalog"
    skip = parse_plan(message.replace("GlobalArena.Tests.ExampleTests", "skip"), base)
    assert skip["Tests"] == "skip"
    validate_skip_paths(skip, [".github/ci/select_impacted_tests.py"])
    viewer_skip = dict(skip, Godot="suef-economy-g96")
    validate_skip_paths(viewer_skip, ["tools/GlobalArena.Godot/Scripts/SuefLab.WorkerContext.cs"])
    for plan, paths in (
            (skip, ["tools/GlobalArena.Godot/Scripts/SuefLab.WorkerContext.cs"]),
            (viewer_skip, ["GlobalArena.Simulation/Foundation/SuefPhysicalCalendar.cs"]),
            (viewer_skip, ["GlobalArena.Tests/SuefLaborGenesisGrowthTests.cs"]),
            (viewer_skip, ["Directory.Build.props"]),
            (viewer_skip, ["tools/GlobalArena.Godot/GlobalArena.Godot.csproj"]),
            (viewer_skip, [])):
        try:
            validate_skip_paths(plan, paths)
        except ValueError:
            continue
        raise AssertionError("Unsafe test skip accepted")
    rejected(message.replace("GA-CI-Godot: skip","GA-CI-Godot: arbitrary"))
    rejected(message.replace("ExampleTests", "ExampleTests|Other"))
    rejected(message.replace("GlobalArena.Tests.ExampleTests", "full"))
    rejected(message + "\nGA-CI-Full: approved")
    full = message.replace("GlobalArena.Tests.ExampleTests", "full") + "\nGA-CI-Full: approved"
    assert parse_plan(full, base)["Tests"] == "full"
    print("Explicit CI plan self-tests passed")

if __name__ == "__main__":
    try:
        self_test()
        if sys.argv[1:] == ["--self-test"]:
            pass
        elif len(sys.argv) == 3 and sys.argv[1] == "--workflow-gate" and sys.argv[2] in GATES:
            publish_gate(sys.argv[2])
        elif len(sys.argv) == 1:
            execute_plan()
        else:
            raise ValueError("Unknown CI plan invocation")
    except (OSError, ValueError, subprocess.SubprocessError) as exc:
        print("::error::CI plan review required: " + str(exc))
        sys.exit(2)
