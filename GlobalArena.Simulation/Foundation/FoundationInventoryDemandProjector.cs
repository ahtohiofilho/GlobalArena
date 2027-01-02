using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Demand coefficients express micro-goods per whole monetary unit of
// installed capital, NOT a share of a fixed demand budget or a production K.
public enum FoundationInventoryDemandSource : byte
{
    Agriculture = 1, Forestry = 2, Stone = 3,
    Gold = 4, Silver = 5, Copper = 6, Tin = 7, Iron = 8, Coal = 9,
    PetroleumGas = 10, Aluminum = 11, Phosphate = 12, Lithium = 13,
    Nickel = 14, Uranium = 15, GroundLogistics = 16, PortLogistics = 17
}

public sealed record FoundationInventoryDemandCoefficient(
    FoundationInventoryDemandSource Source, CommodityId Commodity, ulong MicroGoodsPerWholeCapital);

/// <summary>Explicit optional linear transition of a marginal demand rate.
/// Capital is micro-money; rate is micro-goods per whole money.
/// A missing primitive link starts at zero. Advanced zero is allowed.
/// Explicit progressive policies may also use Start == End for an exact
/// marginal-rate threshold (continuous integrated demand, no demand jump).</summary>
public sealed record FoundationInventoryDemandTransition(
    FoundationInventoryDemandSource Source, CommodityId Commodity,
    ulong StartCapitalMoneyMicro, ulong EndCapitalMoneyMicro,
    ulong AdvancedMicroGoodsPerWholeCapital);

public sealed class FoundationInventoryDemandPolicy
{
    public IReadOnlyList<FoundationInventoryDemandCoefficient> Coefficients { get; }
    private readonly IReadOnlyDictionary<FoundationInventoryDemandSource, FoundationInventoryDemandCoefficient[]> _rows;

    public IReadOnlyList<FoundationInventoryDemandTransition> Transitions { get; }
    private readonly IReadOnlyDictionary<FoundationInventoryDemandSource, CommodityId[]> _items;
    private readonly IReadOnlyDictionary<(FoundationInventoryDemandSource, CommodityId), FoundationInventoryDemandTransition> _transitions;
    // One exact common denominator for the integrated marginal rates.
    // With no transitions this is 1, preserving historical arithmetic.
    internal BigInteger IntegrationDenominator { get; }

    public FoundationInventoryDemandPolicy(IEnumerable<FoundationInventoryDemandCoefficient> coefficients,
        IEnumerable<FoundationInventoryDemandTransition>? transitions = null,
        bool allowProgressiveThresholds = false)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        var rows = coefficients.ToArray();
        if (rows.Any(r => r is null || !Enum.IsDefined(r.Source) ||
                r.Commodity.Value is < 1U or > 20U || r.MicroGoodsPerWholeCapital == 0UL) ||
            rows.Select(r => (r.Source, r.Commodity)).Distinct().Count() != rows.Length ||
            (!allowProgressiveThresholds && rows.Select(r => r.Source).Distinct().Count() != Enum.GetValues<FoundationInventoryDemandSource>().Length))
            throw new ArgumentException("Each implemented inventory source needs an explicit nonempty unique commodity profile.");
        var ordered = rows.OrderBy(r => r.Source).ThenBy(r => r.Commodity.Value).ToArray();
        Coefficients = Array.AsReadOnly(ordered);
        var grouped = ordered.ToLookup(r => r.Source);
        _rows = Enum.GetValues<FoundationInventoryDemandSource>()
            .ToDictionary(source => source, source => grouped[source].ToArray());
        var changes = (transitions ?? Array.Empty<FoundationInventoryDemandTransition>()).ToArray();
        uint Own(FoundationInventoryDemandSource source) => source switch
        {
            FoundationInventoryDemandSource.Forestry => 1U,
            FoundationInventoryDemandSource.Stone => 2U,
            >= FoundationInventoryDemandSource.Gold and <= FoundationInventoryDemandSource.Uranium => (uint)source + 5U,
            _ => 0U
        };
        if (changes.Any(r => r is null || !Enum.IsDefined(r.Source) ||
                r.Commodity.Value is not (1U or 2U or >= 9U and <= 20U) ||
                r.Commodity.Value == Own(r.Source) ||
                r.EndCapitalMoneyMicro < r.StartCapitalMoneyMicro ||
                (!allowProgressiveThresholds && r.EndCapitalMoneyMicro == r.StartCapitalMoneyMicro) ||
                (r.AdvancedMicroGoodsPerWholeCapital == 0UL &&
                    !ordered.Any(b => b.Source == r.Source && b.Commodity == r.Commodity))) ||
            changes.Select(r => (r.Source, r.Commodity)).Distinct().Count() != changes.Length)
            throw new ArgumentException("Maturity transitions require unique valid nonfood cross-sector links and admissible widths.");
        var sorted = changes.OrderBy(r => r.Source).ThenBy(r => r.Commodity.Value).ToArray();
        Transitions = Array.AsReadOnly(sorted);
        _transitions = sorted.ToDictionary(r => (r.Source, r.Commodity));
        _items = _rows.ToDictionary(p => p.Key, p => p.Value.Select(r => r.Commodity)
            .Concat(sorted.Where(r => r.Source == p.Key).Select(r => r.Commodity))
            .Distinct().OrderBy(c => c.Value).ToArray());
        BigInteger denominator = BigInteger.One;
        foreach (var row in sorted)
        {
            BigInteger width = 2 * (BigInteger)(row.EndCapitalMoneyMicro - row.StartCapitalMoneyMicro);
            if (width.IsZero) continue; // exact threshold has no ramp denominator
            denominator = denominator / BigInteger.GreatestCommonDivisor(denominator, width) * width;
        }
        IntegrationDenominator = denominator;
    }

    internal IReadOnlyList<FoundationInventoryDemandCoefficient> For(FoundationInventoryDemandSource source) => _rows[source];

    // Integral of a nonnegative marginal rate. The primitive rate applies
    // through Start; it changes linearly to Advanced at End, then remains
    // constant. No floating point, no per-project or per-source rounding.
    // Returns capital*rate multiplied by IntegrationDenominator.
    internal IEnumerable<(CommodityId Commodity, BigInteger Numerator)> Integrate(
        FoundationInventoryDemandSource source, ulong installed)
    {
        foreach (var item in _items[source])
        {
            ulong primitive = _rows[source].FirstOrDefault(r => r.Commodity == item)?.MicroGoodsPerWholeCapital ?? 0UL;
            BigInteger n = (BigInteger)installed * primitive * IntegrationDenominator;
            if (_transitions.TryGetValue((source, item), out var row) && installed > row.StartCapitalMoneyMicro)
            {
                BigInteger width = row.EndCapitalMoneyMicro - row.StartCapitalMoneyMicro;
                BigInteger elapsed = installed - row.StartCapitalMoneyMicro;
                BigInteger ramp = BigInteger.Min(elapsed, width);
                BigInteger tail = elapsed - ramp;
                BigInteger delta = (BigInteger)row.AdvancedMicroGoodsPerWholeCapital - primitive;
                n += width.IsZero
                    ? delta * elapsed * IntegrationDenominator
                    : delta * (ramp * ramp + 2 * width * tail) * (IntegrationDenominator / (2 * width));
            }
            if (n.Sign < 0) throw new InvalidOperationException("Negative integrated demand.");
            if (n.Sign > 0) yield return (item, n);
        }
    }

    // Candidate only: no automatic activation, no calibration claim.
    // Noble metals have small cross-sector coefficients; omit direct
    // self-demand in this first audit to isolate cross-sector effects.
    public static FoundationInventoryDemandPolicy CreateCandidate()
    {
        var rows = new List<FoundationInventoryDemandCoefficient>();
        void Add(FoundationInventoryDemandSource source, uint own, params (uint Item, ulong Rate)[] links)
        {
            foreach (var (item, rate) in links.Concat(new (uint, ulong)[] { (9U, 1_000UL), (10U, 1_000UL) }))
                if (item != own)
                    rows.Add(new(source, new CommodityId(item), rate));
        }
        Add(FoundationInventoryDemandSource.Agriculture, 0, (1,100_000),(2,100_000),(17,5_000));
        Add(FoundationInventoryDemandSource.Forestry, 1, (2,50_000),(12,10_000),(13,25_000));
        Add(FoundationInventoryDemandSource.Stone, 2, (1,50_000),(12,10_000),(13,25_000));
        Add(FoundationInventoryDemandSource.Gold, 9, (1,20_000),(2,20_000),(13,10_000));
        Add(FoundationInventoryDemandSource.Silver, 10, (1,20_000),(2,20_000),(13,10_000));
        Add(FoundationInventoryDemandSource.Copper, 11, (13,20_000),(14,20_000),(15,10_000),(16,5_000),(19,5_000));
        Add(FoundationInventoryDemandSource.Tin, 12, (11,25_000),(14,25_000));
        Add(FoundationInventoryDemandSource.Iron, 13, (11,25_000),(14,25_000));
        Add(FoundationInventoryDemandSource.Coal, 14, (13,20_000),(11,20_000),(15,10_000),(16,5_000),(19,5_000));
        Add(FoundationInventoryDemandSource.PetroleumGas, 15, (16,25_000),(11,25_000),(19,10_000));
        Add(FoundationInventoryDemandSource.Aluminum, 16, (18,5_000),(19,10_000),(11,25_000));
        Add(FoundationInventoryDemandSource.Phosphate, 17, (2,20_000),(13,20_000),(14,10_000));
        Add(FoundationInventoryDemandSource.Lithium, 18, (11,20_000),(16,20_000),(20,1_000));
        Add(FoundationInventoryDemandSource.Nickel, 19, (11,20_000),(16,20_000),(20,1_000));
        Add(FoundationInventoryDemandSource.Uranium, 20, (13,25_000),(11,25_000),(16,25_000));
        Add(FoundationInventoryDemandSource.GroundLogistics, 0, (1,50_000),(2,100_000),(13,25_000),(14,10_000));
        Add(FoundationInventoryDemandSource.PortLogistics, 0, (1,50_000),(13,25_000),(11,10_000),(15,5_000));
        return new(rows);
    }

    // Explicit maturity calibration candidate, never selected implicitly.
    // Start/end are per-asset capital in whole monetary units, not K,
    // technology dates, civilization wealth, or a fixed demand budget.
    // Unlisted primitive links retain their original rate.
    public static FoundationInventoryDemandPolicy CreateMaturingCandidate()
    {
        var primitive = CreateCandidate();
        var transitions = new List<FoundationInventoryDemandTransition>();
        void Change(FoundationInventoryDemandSource source, ulong start, ulong end,
            params (uint Item, ulong AdvancedRate)[] links)
        {
            foreach (var (item, rate) in links)
                transitions.Add(new(source, new CommodityId(item),
                    checked(start * 1_000_000UL), checked(end * 1_000_000UL), rate));
        }
        Change(FoundationInventoryDemandSource.Agriculture, 50UL, 5_000UL,
            (1U, 35_000UL), (2U, 35_000UL), (17U, 40_000UL), (13U, 50_000UL), (15U, 30_000UL), (11U, 10_000UL));
        Change(FoundationInventoryDemandSource.Forestry, 100UL, 10_000UL,
            (2U, 20_000UL), (12U, 5_000UL), (13U, 50_000UL), (15U, 35_000UL), (11U, 10_000UL));
        Change(FoundationInventoryDemandSource.Stone, 100UL, 10_000UL,
            (1U, 20_000UL), (12U, 5_000UL), (13U, 50_000UL), (15U, 35_000UL), (11U, 10_000UL));
        Change(FoundationInventoryDemandSource.Gold, 1_000UL, 100_000UL,
            (1U, 8_000UL), (2U, 8_000UL), (13U, 30_000UL), (14U, 10_000UL), (15U, 15_000UL), (11U, 10_000UL));
        Change(FoundationInventoryDemandSource.Silver, 1_000UL, 100_000UL,
            (1U, 8_000UL), (2U, 8_000UL), (13U, 30_000UL), (14U, 10_000UL), (15U, 15_000UL), (11U, 10_000UL));
        Change(FoundationInventoryDemandSource.Copper, 10_000UL, 1_000_000UL,
            (13U, 35_000UL), (14U, 10_000UL), (15U, 25_000UL), (16U, 20_000UL), (19U, 15_000UL));
        Change(FoundationInventoryDemandSource.Tin, 1_000UL, 100_000UL,
            (11U, 35_000UL), (14U, 15_000UL), (13U, 30_000UL), (15U, 20_000UL));
        Change(FoundationInventoryDemandSource.Iron, 1_000UL, 100_000UL,
            (11U, 35_000UL), (14U, 40_000UL), (15U, 20_000UL), (19U, 15_000UL));
        Change(FoundationInventoryDemandSource.Coal, 10_000UL, 1_000_000UL,
            (13U, 35_000UL), (11U, 25_000UL), (15U, 20_000UL), (16U, 15_000UL), (19U, 10_000UL));
        Change(FoundationInventoryDemandSource.PetroleumGas, 10_000UL, 1_000_000UL,
            (16U, 35_000UL), (11U, 35_000UL), (19U, 20_000UL), (13U, 25_000UL));
        Change(FoundationInventoryDemandSource.Aluminum, 10_000UL, 1_000_000UL,
            (18U, 15_000UL), (19U, 20_000UL), (11U, 35_000UL), (13U, 20_000UL), (14U, 25_000UL));
        Change(FoundationInventoryDemandSource.Phosphate, 1_000UL, 100_000UL,
            (2U, 8_000UL), (13U, 35_000UL), (14U, 15_000UL), (15U, 25_000UL), (11U, 10_000UL));
        Change(FoundationInventoryDemandSource.Lithium, 100_000UL, 10_000_000UL,
            (11U, 35_000UL), (16U, 35_000UL), (20U, 5_000UL), (19U, 20_000UL), (15U, 15_000UL));
        Change(FoundationInventoryDemandSource.Nickel, 10_000UL, 1_000_000UL,
            (11U, 35_000UL), (16U, 35_000UL), (20U, 3_000UL), (13U, 25_000UL), (15U, 15_000UL));
        Change(FoundationInventoryDemandSource.Uranium, 100_000UL, 10_000_000UL,
            (13U, 35_000UL), (11U, 35_000UL), (16U, 35_000UL), (19U, 25_000UL), (15U, 15_000UL));
        Change(FoundationInventoryDemandSource.GroundLogistics, 100UL, 10_000UL,
            (1U, 20_000UL), (2U, 30_000UL), (13U, 80_000UL), (14U, 25_000UL), (11U, 25_000UL), (15U, 25_000UL));
        Change(FoundationInventoryDemandSource.PortLogistics, 1_000UL, 100_000UL,
            (1U, 15_000UL), (13U, 50_000UL), (11U, 25_000UL), (15U, 35_000UL), (16U, 25_000UL));
        Change(FoundationInventoryDemandSource.GroundLogistics, 100_000UL, 10_000_000UL,
            (16U, 20_000UL), (19U, 10_000UL), (18U, 5_000UL));
        Change(FoundationInventoryDemandSource.PortLogistics, 100_000UL, 10_000_000UL,
            (19U, 10_000UL), (18U, 5_000UL));
        Change(FoundationInventoryDemandSource.Agriculture, 100_000UL, 10_000_000UL,
            (16U, 10_000UL));
        return new(primitive.Coefficients, transitions);
    }
}

/// <summary>Pure projection from the exact signed opening inventory. No
/// worker requirement, market solver, treasury debit or physical recipe.
/// </summary>
public sealed class FoundationInventoryDemandProjector
{
    private readonly RuntimeWorldBinding _binding;
    private readonly PhysicalTacticalIncidenceMap _incidence;
    private readonly FoundationFineFirstPhysicalGeography _fine;
    private readonly FoundationInventoryDemandPolicy _policy;

    public FoundationInventoryDemandProjector(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography fine,
        FoundationFineFirstWorldgenIdentity signature, FoundationInventoryDemandPolicy policy)
    {
        _binding = RuntimeWorldBinding.FromFineFirst(world, incidence, fine, signature);
        if (!_binding.HasMineralWorldIdentity)
            throw new InvalidOperationException("Inventory demand requires the complete mineral-signed world.");
        _incidence = incidence;
        _fine = fine;
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
    }

    internal static FoundationInventoryDemandSource Source(FoundationProductiveTarget target)
    {
        if (!target.IsValid) throw new ArgumentException("Invalid productive target.");
        if (target.Mineral is { } m)
            return (FoundationInventoryDemandSource)(FoundationMineralCommodityCatalog.CommodityFor(m).Value - 5U);
        return target.Activity switch
        {
            FoundationProductiveActivity.Agriculture => FoundationInventoryDemandSource.Agriculture,
            FoundationProductiveActivity.Forestry => FoundationInventoryDemandSource.Forestry,
            FoundationProductiveActivity.Mining => FoundationInventoryDemandSource.Stone,
            _ => throw new ArgumentException("Unknown productive inventory type.")
        };
    }

    // Keep the exact pre-floor numerator and its deterministic share of
    // the original aggregate floor. A productive pool is identified by
    // owner + target; a logistics pool by owner + edge, at each demand node.
    internal sealed record Contribution(
        CivilizationId Owner, PhysicalTacticalTileId Node, CommodityId Commodity,
        FoundationInventoryDemandSource Source, FoundationProductiveTarget? Target,
        PhysicalTacticalEdgeId? Edge, ulong InstalledMoneyMicro, BigInteger Numerator,
        ulong DemandMicro = 0UL);

    internal sealed record Provenance(IReadOnlyList<FoundationPhysicalPresenceDemand> Demand,
        IReadOnlyList<Contribution> Contributions, BigInteger Denominator);

    // Largest remainder at the SAME owner/node/item floor. Stable asset
    // identity breaks exact ties, independent of project enumeration order.
    internal static Contribution[] Attribute(IEnumerable<Contribution> rows, BigInteger denominator)
    {
        if (denominator.Sign <= 0) throw new ArgumentOutOfRangeException(nameof(denominator));
        var result = new List<Contribution>();
        foreach (var group in rows.GroupBy(r => (r.Owner, r.Node, r.Commodity))
            .OrderBy(g => g.Key.Owner.Value).ThenBy(g => g.Key.Node.FineStrategicCellId.Value)
            .ThenBy(g => g.Key.Commodity.Value))
        {
            var ordered = group.OrderByDescending(r => r.Numerator % denominator)
                .ThenBy(r => r.Source).ThenBy(r => r.Edge?.FineStrategicEdgeId.Value ?? 0UL).ToArray();
            if (ordered.Any(r => r.Numerator.Sign <= 0 || r.Target.HasValue == r.Edge.HasValue) ||
                ordered.Select(r => (r.Source, r.Target, r.Edge)).Distinct().Count() != ordered.Length)
                throw new InvalidOperationException("Invalid installed contribution identity.");
            BigInteger residual = ordered.Aggregate(BigInteger.Zero, (sum, r) => sum + r.Numerator % denominator) / denominator;
            for (int i = 0; i < ordered.Length; i++)
            {
                var r = ordered[i];
                result.Add(r with { DemandMicro = checked((ulong)(r.Numerator / denominator +
                    (i < residual ? BigInteger.One : BigInteger.Zero))) });
            }
        }
        return result.ToArray();
    }

    internal Provenance ProjectWithProvenance(WorldState opening)
    {
        var raw = new List<Contribution>();
        var demand = ProjectCore(opening, raw);
        BigInteger denominator = 2_000_000UL * _policy.IntegrationDenominator;
        return new Provenance(demand, Array.AsReadOnly(Attribute(raw, denominator)), denominator);
    }

    // The edge split is applied before aggregation, with no repeated
    // rounding by individual project. The final floor is per owner/node/item.
    public IReadOnlyList<FoundationPhysicalPresenceDemand> Project(WorldState opening) =>
        ProjectCore(opening, null);

    private IReadOnlyList<FoundationPhysicalPresenceDemand> ProjectCore(WorldState opening,
        List<Contribution>? provenance)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (opening.WorldBinding != _binding || !opening.ProductiveInfrastructure.HasMineralReferences ||
            !opening.Transport.IsInitialized)
            throw new InvalidOperationException("Inventory projection requires its own signed full opening ledger.");
        var owners = opening.Civilizations.Civilizations.ToHashSet();
        var numerators = new Dictionary<(CivilizationId Owner, PhysicalTacticalTileId Node, CommodityId Item), BigInteger>();
        void Add(CivilizationId owner, PhysicalTacticalTileId node, FoundationInventoryDemandSource source,
            ulong installed, uint halves, FoundationProductiveTarget? target = null,
            PhysicalTacticalEdgeId? edge = null)
        {
            if (!owners.Contains(owner)) throw new InvalidOperationException("Inventory owner is not registered.");
            foreach (var row in _policy.Integrate(source, installed))
            {
                var key = (owner, node, row.Commodity);
                var numerator = row.Numerator * halves;
                numerators[key] = numerators.GetValueOrDefault(key) + numerator;
                provenance?.Add(new Contribution(owner, node, row.Commodity, source,
                    target, edge, installed, numerator));
            }
        }
        foreach (var group in opening.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
            .GroupBy(p => (p.Target, p.Investor)))
        {
            var target = group.Key.Target;
            if (_fine.SurfaceAt(target.Node) != FoundationFineSurfaceKind.Land ||
                (target.Mineral is { } m && _fine.Minerals.GetTerrestrial(
                    checked((int)target.Node.FineStrategicCellId.Value - 1), m).AreaPico == 0L))
                throw new InvalidOperationException("Installed productive inventory lacks valid signed geography.");
            Add(group.Key.Investor, target.Node, Source(target),
                group.Aggregate(0UL, (sum, p) => checked(sum + p.FundedMoneyMicro)), 2U, target: target);
        }
        var investedEdges = opening.Transport.Edges.Where(e => e.CommittedInvestmentMoneyMicro.GetValueOrDefault() > 0UL)
            .ToDictionary(e => e.Edge);
        if (investedEdges.Count > 0)
        foreach (var edge in _incidence.FineTopology.Edges)
        {
            var id = new PhysicalTacticalEdgeId(_incidence.Refinement.FineParameters, edge.Id);
            if (!investedEdges.Remove(id, out var capital)) continue;
            var owner = capital.InfrastructureOwner ?? throw new InvalidOperationException("Installed edge has no owner.");
            ulong installed = capital.CommittedInvestmentMoneyMicro!.Value;
            var a = new PhysicalTacticalTileId(_incidence.Refinement.FineParameters, edge.IncidentCellIds[0]);
            var b = new PhysicalTacticalTileId(_incidence.Refinement.FineParameters, edge.IncidentCellIds[1]);
            switch (_fine.CrossingAtIndices(checked((int)a.FineStrategicCellId.Value - 1), checked((int)b.FineStrategicCellId.Value - 1)))
            {
                case FoundationFineTransportCrossingKind.Ground:
                    Add(owner, a, FoundationInventoryDemandSource.GroundLogistics, installed, 1U, edge: id);
                    Add(owner, b, FoundationInventoryDemandSource.GroundLogistics, installed, 1U, edge: id);
                    break;
                case FoundationFineTransportCrossingKind.Port:
                    Add(owner, _fine.SurfaceAt(a) == FoundationFineSurfaceKind.Land ? a : b,
                        FoundationInventoryDemandSource.PortLogistics, installed, 2U, edge: id);
                    break;
                default: throw new InvalidOperationException("Nonbuildable crossing has installed capital.");
            }
        }
        if (investedEdges.Count != 0) throw new InvalidOperationException("Foreign installed edge.");
        return Array.AsReadOnly(numerators.Select(p => new FoundationPhysicalPresenceDemand(
                p.Key.Owner, p.Key.Node, p.Key.Item, checked((ulong)(p.Value / (2_000_000UL * _policy.IntegrationDenominator)))))
            .Where(r => r.DemandMicro > 0UL).OrderBy(r => r.Owner.Value)
            .ThenBy(r => r.Node.FineStrategicCellId.Value).ThenBy(r => r.Commodity.Value).ToArray());
    }
}
