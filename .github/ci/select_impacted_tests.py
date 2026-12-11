#!/usr/bin/env python3
"""Conservative source-level test impact selection, independent of branch names.
Not a semantic C# compiler or a replacement for the full integration suite."""
import collections
import os
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
TEST_PROJECT = "GlobalArena.Tests/GlobalArena.Tests.csproj"
POLICY = ".github/ci/select_impacted_tests.py"
WORKFLOW = ".github/workflows/ga-next-development-ci.yml"
ECONOMIC = "FoundationTemporalEconomicJournalGateTests"
# Stable regression floor inherited from the successful short CI, not a
# registry of future feature tests. New tests are discovered automatically.
CORE = set("""
CanonicalWorldStateHasherTests
FoundationPhysicalPresenceDemographicTests
FoundationTemporalFinancialReconciliationTests
FoundationPhysicalEconomicAccountingProposalTests
FoundationPhysicalMarginalMarketDistributorTests
FoundationLastClosedEconomicTradePublicationTests
FoundationPersistentOrderJournalTests
FoundationWorkerOrderQueueTests
FoundationIndependentCommodityDemandTests
FoundationMineralProductionPolicyTests
FoundationConstructionEffortTests
FoundationFineFirstPhysicalGeographyTests
FoundationCanonicalRiverCapacityTests
FoundationCapitalSensitiveCongestionTests
FoundationLogisticsCapitalComparisonTests
FoundationLogisticsResourceCongestionTests
FoundationLogisticsResourceLoadTests
FoundationLogisticsSnapshotCongestionTests
FoundationRiverLaggedCongestionShadowTests
FoundationMaritimeAutonomyTests
FoundationNaturalLogisticsBaselineTests
FoundationOperatorRiverCorridorTests
FoundationSuefLab03AEdgeDrainageTests
FoundationSuefLab04AMovementExplorationTests
""".split())
TOKEN = re.compile(r"[A-Za-z_][A-Za-z_0-9]*")
# A deliberately overinclusive identifier index (including comments/strings)
# catches ordinary references, nameof, using aliases and literal type names.
TYPE = re.compile(r"\b(?:record(?:\s+(?:class|struct))?|class|struct|interface|enum)\s+@?([A-Za-z_]\w*)\b([^;{}]*)")
DELEGATE = re.compile(r"\bdelegate\s+[^;{}()]+?\s+@?([A-Za-z_]\w*)\s*(?:<[^;{}()]*>)?\s*\(")
UNSAFE = re.compile(r"\bglobal\s+using\b|\[\s*(?:assembly|module)\s*:|\bthis\s+(?:(?:ref|in|scoped)\s+)*[A-Za-z_]\w*|\bextension\s*\(|\bdynamic\b|\b(?:Activator\s*\.\s*CreateInstance|Assembly\s*\.\s*Load|GetTypes\s*\()")
# Mask conventional comments/literals only for declaration/special-construct
# recognition. Raw text is still used for reference tokens. A lexical
# approximation can overselect or miss implicit runtime relationships.
MASK = re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'')
SAFE_CLASS = re.compile(r"[A-Za-z_]\w*(?:[.+][A-Za-z_]\w*)+")
def declarations(source):
    code = MASK.sub(" ", source)
    names, bases = set(DELEGATE.findall(code)), set()
    for m in TYPE.finditer(code):
        names.add(m[1])
        header = m[2].split("where", 1)[0]
        if ":" in header:
            bases.update(TOKEN.findall(header.split(":", 1)[1]))
    return names, bases, bool(UNSAFE.search(code))

def class_short(name):
    return re.split(r"[.+]", name)[-1]

def is_test(path):
    return path.startswith("GlobalArena.Tests/")

def is_doc(path):
    return path.startswith("docs/") and path.lower().endswith(".md")

def workflow_shell(source):
    # Only the selection step and its explicit dispatch plumbing are
    # operational exceptions. Build/test/checkout/permissions edits are not.
    a = "      - name: Select core and directly changed test contracts\n"
    b = "      - name: Run selected contracts\n"
    if source.count(a) != 1 or source.count(b) != 1:
        return None
    start, end = source.index(a), source.index(b)
    if end <= start:
        return None
    return (source[:start] + a + source[end:]).replace(
        "      - '.github/ci/**'\n", "").replace(
        'if [[ "$GA_SUITE" == "full" || "' + '$' + '{GA_IMPACT_FULL:-0}" == "1" ]]; then',
        'if [[ "$GA_SUITE" == "full" ]]; then')

def choose(sources, old, changed, discovered, workflow_safe=False):
    """Return mode, class->reason set, or full-suite reason.
    sources/old are path->text; old contains pre-change versions only."""
    reasons = collections.defaultdict(set)
    by_short = collections.defaultdict(set)
    for cls in discovered:
        by_short[class_short(cls)].add(cls)
    for name in CORE:
        for cls in by_short[name]:
            reasons[cls].add("stable regression floor")
    # Missing historic floor is not silently ignored.
    if CORE - set(by_short):
        return "full", {}, "historic regression floor not discovered"
    operational = {POLICY}
    if workflow_safe:
        operational.add(WORKFLOW)
    code_changes = {p for p in changed if p.endswith(".cs") and p in (sources.keys() | old.keys())}
    unknown = changed - code_changes - operational - {p for p in changed if is_doc(p)}
    if unknown:
        return "full", {}, "unclassified/configuration paths: " + ", ".join(sorted(unknown))
    if not code_changes:
        return "impact", reasons, "selector/documentation only; no application source changed"
    index, owners, parsed = collections.defaultdict(set), collections.defaultdict(set), {}
    for path in sorted(sources.keys() | old.keys()):
        versions = [v for v in (sources.get(path), old.get(path)) if v is not None]
        names, bases, unsafe = set(), set(), False
        for src in versions:
            n, b, u = declarations(src)
            names.update(n); bases.update(b); unsafe |= u
            for token in set(TOKEN.findall(src)):
                index[token].add(path)
        parsed[path] = names, bases, unsafe
        for name in names:
            owners[name].add(path)
    mapped = set()
    test_classes = {}
    for path, (names, _, _) in parsed.items():
        if is_test(path):
            test_classes[path] = set().union(*(by_short[n] for n in names))
            mapped.update(test_classes[path])
    for cls in discovered - mapped:
        reasons[cls].add("discovered test has no reliable source mapping")
    for origin in sorted(code_changes):
        pending, visited, reached = collections.deque([origin]), set(), set()
        parents = {origin: None}
        while pending:
            path = pending.popleft()
            if path in visited:
                continue
            visited.add(path)
            names, bases, unsafe = parsed[path]
            if not names or unsafe:
                chain = [path]
                while parents[chain[-1]] is not None:
                    chain.append(parents[chain[-1]])
                return "full", {}, "implicit/unsupported source relationship: " + " -> ".join(reversed(chain))
            if is_test(path):
                for cls in test_classes[path]:
                    reasons[cls].add(origin + (" (direct)" if path == origin else " (transitive via " + path + ")"))
                    reached.add(cls)
            # Include callers, partial declarations and interface/base
            # consumers. Never propagate a test-only change into production.
            neighbors = set()
            for name in names:
                neighbors.update(index[name])
                neighbors.update(index[name.removesuffix("Attribute")] if name.endswith("Attribute") else ())
            if not is_test(path):
                for name in bases:
                    neighbors.update(owners[name])
            for neighbor in sorted(p for p in neighbors - visited if not is_test(path) or is_test(p)):
                if neighbor not in parents:
                    parents[neighbor] = path
                    pending.append(neighbor)
        if not reached:
            return "full", {}, "no discovered test dependency for " + origin
    return "impact", reasons, "source identifier dependency closure"

def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT).decode("utf-8-sig")

def tracked(ref):
    return set(filter(None, git("ls-tree", "-r", "--name-only", "-z", ref).split("\0")))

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

def run():
    if os.environ.get("GA_SUITE") == "full":
        return "full", {}, "explicit full regression"
    found = discover()
    base, head = os.environ.get("BASE_SHA"), os.environ.get("HEAD_SHA")
    if not base or not head:
        # Preserve explicit manual focused dispatch; full remains available.
        selected = {c: {"manual focused regression"} for c in found if class_short(c) in CORE | {ECONOMIC}}
        if (CORE | {ECONOMIC}) - {class_short(c) for c in selected}:
            return "full", {}, "manual regression floor not discovered"
        return "manual-focused", selected, "explicit focused dispatch"
    # Analyze the actual checkout (including PR merge result), not a
    # potentially different branch tip. Fail closed for missing ancestry.
    for commit in (base, head):
        if subprocess.run(["git", "merge-base", "--is-ancestor", commit, "HEAD"], cwd=ROOT).returncode:
            return "full", {}, "checkout does not contain both PR endpoints"
    changed = set(filter(None, git("diff", "--no-renames", "--name-only", "-z", base, "HEAD", "--").split("\0")))
    before, after = tracked(base), tracked("HEAD")
    safe = False
    if WORKFLOW in changed and WORKFLOW in before and WORKFLOW in after:
        a, b = workflow_shell(git("show", base + ":" + WORKFLOW)), workflow_shell((ROOT / WORKFLOW).read_text())
        safe = a is not None and a == b
    sources = {p: (ROOT / p).read_text(encoding="utf-8-sig") for p in after if p.endswith(".cs")}
    old = {p: git("show", base + ":" + p) for p in changed & before if p.endswith(".cs")}
    return choose(sources, old, changed, found, safe)

FULL_APPROVAL_TRAILER = "GA-CI-Full: approved"

def full_run_authorized(suite, head_message=""):
    """Explicit manual full dispatch or an approval on the exact PR head.
    Never inherit an approval from an ancestor commit."""
    return suite == "full" or FULL_APPROVAL_TRAILER in head_message.splitlines()

def publish(mode, selected, why):
    filt = "|".join("FullyQualifiedName~" + c + "." for c in sorted(selected))
    if not filt or len(filt) > 48000:
        mode, why, filt = "full", why + "; empty or oversized filter", ""
    if mode == "full":
        message = ""
        if os.environ.get("BASE_SHA") and os.environ.get("HEAD_SHA"):
            try:
                message = git("show", "-s", "--format=%B", os.environ["HEAD_SHA"])
            except (OSError, ValueError, subprocess.SubprocessError):
                pass
        if not full_run_authorized(os.environ.get("GA_SUITE"), message):
            mode = "review-required"
            why += "; automatic full regression blocked: inspect impact before approving"
    print("CI scope:", mode)
    print("Selection reason:", why)
    print("Deferred economic sweep:", mode == "review-required" or
          (mode != "full" and not any(class_short(c) == ECONOMIC for c in selected)))
    print("Selected classes:", "none (review required)" if mode == "review-required" else
          "all" if mode == "full" else len(selected))
    lines = ["## Impact CI: " + mode, why, ""]
    if mode == "review-required":
        lines.extend(["No tests launched. This is a blocked gate, NOT a pass.",
                      "Resolve the dependency uncertainty or explicitly approve a full run.",
                      "Manual full dispatch remains available. For a PR full gate, use the exact head commit trailer GA-CI-Full: approved after operator approval."])
    elif mode != "full":
        for cls, causes in sorted(selected.items()):
            line = cls + ": " + "; ".join(sorted(causes))
            print(line)
            lines.append("- " + line)
    else:
        lines.append("Full xUnit regression selected.")
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a") as f:
        f.write("\n".join(lines) + "\n")
    if mode == "review-required":
        print("::error::Full regression requires explicit scope review; no tests executed.")
        raise SystemExit(2)
    with open(os.environ["GITHUB_ENV"], "a") as f:
        f.write("GA_IMPACT_FULL=" + ("1" if mode == "full" else "0") + "\n")
        f.write("GA_TEST_FILTER=" + filt + "\n")

def self_test():
    base_classes = {"GlobalArena.Tests." + n for n in CORE}
    test = "GlobalArena.Tests/NovelTests.cs"
    helper = "GlobalArena.World/RouteHelper.cs"
    source = "GlobalArena.World/NovelMovement.cs"
    econ = "GlobalArena.Tests/" + ECONOMIC + ".cs"
    econ_cls = "GlobalArena.Tests." + ECONOMIC
    novel_cls = "GlobalArena.Tests.NovelTests"
    data = {
        source: "public class NovelMovement {}",
        helper: "public class RouteHelper { NovelMovement movement; }",
        test: "public class NovelTests { RouteHelper helper; }",
        econ: "public class " + ECONOMIC + " { EconomicState state; }",
        "GlobalArena.World/EconomicState.cs": "public class EconomicState {}",
    }
    # Mock actual test discovery, including a new class not in the floor.
    found = base_classes | {econ_cls, novel_cls}
    for cls in base_classes:
        n = class_short(cls)
        data["GlobalArena.Tests/" + n + ".cs"] = "public class " + n + " {}"
    def pick(paths, old=None, safe=False, src=None):
        return choose(data if src is None else src, old or {}, set(paths), found, safe)
    m, s, _ = pick([source])
    assert m == "impact" and novel_cls in s and econ_cls not in s
    assert novel_cls in pick([test])[1]
    assert econ_cls in pick(["GlobalArena.World/EconomicState.cs"])[1]
    assert econ_cls not in pick([POLICY, WORKFLOW], safe=True)[1]
    assert pick([WORKFLOW])[0] == "full"
    assert pick(["Directory.Build.props"])[0] == "full"
    assert pick([source, "unknown.bin"])[0] == "full"
    renamed = dict(data); del renamed[source]
    assert novel_cls in pick([source], old={source: data[source]}, src=renamed)[1]
    orphan = dict(data); orphan[source] = "public class Unreferenced {}"
    assert pick([source], src=orphan)[0] == "full"
    unsafe = dict(data); unsafe[source] = "public class NovelMovement { void M(dynamic x) {} }"
    assert pick([source], src=unsafe)[0] == "full"
    ext = dict(data); ext[source] = "public static class NovelMovement { extension(RouteHelper r) { } }"
    assert pick([source], src=ext)[0] == "full"
    # Implementations may be reached through their interface only.
    poly = dict(data); poly[source] = "public class NovelMovement : IRoute {}"
    poly["GlobalArena.World/IRoute.cs"] = "public interface IRoute {}"
    poly[helper] = "public class RouteHelper { IRoute route; }"
    assert novel_cls in pick([source], src=poly)[1]
    assert declarations("public record struct R(int X); public delegate void D();")[0] == {"R", "D"}
    assert declarations("// class Fake\npublic class Real {}")[0] == {"Real"}
    # An unresolved transitive dependency must show its source chain.
    uncertain = dict(data)
    uncertain["GlobalArena.Console/Program.cs"] = "var x = new RouteHelper();"
    mode, _, cause = pick([source], src=uncertain)
    assert mode == "full" and source in cause and helper in cause and "GlobalArena.Console/Program.cs" in cause
    assert not full_run_authorized("focused")
    assert not full_run_authorized("focused", "mentions GA-CI-Full: approved in prose")
    assert full_run_authorized("focused", "Reviewed scope\n\nGA-CI-Full: approved")
    assert full_run_authorized("full")
    print("Impact selector self-tests passed")

if __name__ == "__main__":
    self_test()
    if "--self-test" not in sys.argv:
        try:
            result = run()
        except (OSError, ValueError, subprocess.SubprocessError) as exc:
            result = ("full", {}, "impact analysis could not establish coverage: " + str(exc))
        publish(*result)
