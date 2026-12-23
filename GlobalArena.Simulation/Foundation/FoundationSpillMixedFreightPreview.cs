using GlobalArena.World;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Two directed costs for a genuine logical adjacency. Cost units
/// are HALF money-micro per whole cargo, so odd whole-reach quotes divide
/// exactly. No rendered distances or artificial extra navigable positions.</summary>
public sealed record FoundationSpillMixedLink(
    FoundationMixedLocation A, FoundationMixedLocation B, FoundationMixedFreightLinkKind Kind,
    ulong AtoBHalfMicro, ulong BtoAHalfMicro, ulong ReferenceCargoMicro,
    StrategicEdgeId? GroundEdge = null, FoundationAquaticBankAccess? PortAccess = null,
    PhysicalTacticalEdgeId? InventoryEdge = null, CivilizationId? InfrastructureOwner = null,
    ulong SellerTariffHalfMicro = 0UL)
{
    // Detached symmetric additive sea-memory charge on a mixed mouth link.
    // Open sea retains its existing rate-minus-distance decomposition.
    internal ulong MouthSeaConsolidationHalfMicro { get; init; }

    // Derived from the signed surface classification. Firm ice remains
    // ground freight but does not accumulate natural terrestrial familiarity.
    internal bool TouchesFirmSeaIce { get; init; }
}

public sealed record FoundationSpillMixedRoute(ulong CostHalfMicro, IReadOnlyList<FoundationSpillMixedLink> Links)
{
    private FoundationWideMoney _cost=new(CostHalfMicro);
    public ulong CostHalfMicro {get=>_cost.ToUInt64();init=>_cost=new(value);}
    internal FoundationWideMoney ExactCost {get=>_cost;init=>_cost=value;}
    public override string ToString()=>$"Route cost={_cost.Exact} links={Links.Count}";
    public ulong ExternalTariffHalfMicro => Links.Aggregate(0UL, (sum, l) => checked(sum + l.SellerTariffHalfMicro));
    public ulong PhysicalHalfMicro => checked(CostHalfMicro - ExternalTariffHalfMicro);
}

/// <summary>Opt-in detached B.2 natural multimodal graph, not a market,
/// installed capital inventory or unit movement authorization.</summary>
public sealed class FoundationSpillMixedFreightPreview
{
    public FoundationFineAquaticTopology Topology { get; }
    public CivilizationId? QuotedSeller { get; }
    public bool IncludesHydrology { get; }
    public FoundationFineRiverThermalNavigation Thermal { get; }
    public FoundationRiverDirectionalFreightPreview Directional { get; }
    public IReadOnlyList<FoundationMixedLocation> Locations { get; }
    public IReadOnlyList<FoundationSpillMixedLink> Links { get; }
    private readonly Dictionary<FoundationMixedLocation, int> _indices;
    private readonly List<(int To, int Link, ulong Cost)>[] _adj;

    private FoundationSpillMixedFreightPreview(FoundationFineAquaticTopology topology,
        FoundationFineRiverThermalNavigation thermal, FoundationRiverDirectionalFreightPreview directional,
        FoundationMixedLocation[] locations, FoundationSpillMixedLink[] links, CivilizationId? quotedSeller = null, bool includesHydrology = true)
    {
        QuotedSeller = quotedSeller;
        IncludesHydrology = includesHydrology;
        Topology = topology;
        Thermal = thermal;
        Directional = directional;
        Locations = Array.AsReadOnly(locations);
        Links = Array.AsReadOnly(links);
        _indices = locations.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        _adj = locations.Select(_ => new List<(int To, int Link, ulong Cost)>()).ToArray();
        for (int i = 0; i < links.Length; i++)
        {
            var l = links[i];
            int a = _indices[l.A], b = _indices[l.B];
            if (a == b || l.AtoBHalfMicro == 0 || l.BtoAHalfMicro == 0)
                throw new InvalidOperationException("Nonpositive or self link.");
            _adj[a].Add((b, i, checked(l.AtoBHalfMicro + l.SellerTariffHalfMicro)));
            _adj[b].Add((a, i, checked(l.BtoAHalfMicro + l.SellerTariffHalfMicro)));
        }
    }

    public static FoundationSpillMixedFreightPreview Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy, uint crossingMultiplier = 4U)
    {
        return GenerateCore(world, incidence, geography, operatingPolicy, monetaryPolicy, crossingMultiplier, false);
    }

    private static FoundationSpillMixedFreightPreview GenerateCore(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy, uint crossingMultiplier, bool procedural)
    {
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        var topology = procedural
            ? FoundationFineAquaticTopology.GenerateProceduralNavigationResearch(world, incidence, geography)
            : FoundationFineAquaticTopology.GenerateSpillThermal(world, incidence, geography);
        if (thermal.SourceIdentity != topology.SourceIdentity || !topology.UsesSpillThermal)
            throw new InvalidOperationException("Mismatched spill topology.");
        ulong seaRate = operatingPolicy.Sea.FreePhysicalCostMicroPerWholeCargoUnit;
        var directional = procedural
            ? FoundationRiverDirectionalFreightPreview.GenerateProceduralResearch(thermal, seaRate)
            : FoundationRiverDirectionalFreightPreview.Generate(thermal, seaRate);
        var rates = directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value);
        var barrier = thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .Select(r => r.Hydraulic.Edge.Flow.Edge).ToHashSet();
        var riverPolicy = new FoundationExperimentalRiverFreightPolicy(
            FoundationFineRiverThresholds.R243GProvisionalG18, crossingMultiplier);
        var flow = operatingPolicy.UseContinuousRiverResistance
            ? thermal.Readings.ToDictionary(r => r.Hydraulic.Edge.Flow.Edge, r => r.Hydraulic.Edge.Flow.FlowRaw)
            : null;
        var ports = FoundationAquaticPortPreview.Generate(topology, operatingPolicy, monetaryPolicy);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(
            world, incidence, geography, operatingPolicy, monetaryPolicy);
        var rows = natural.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var fine = incidence.FineTopology;
        var locations = fine.Cells.Where(c => geography.CanTraverseOnFoot(checked((int)c.Id.Value - 1)))
            .Select(c => FoundationMixedLocation.Ground(c.Id))
            .Concat(topology.Locations.Select(FoundationMixedLocation.Water))
            .OrderBy(n => n.Kind).ThenBy(n => n.Ordinal).ToArray();
        var links = new List<FoundationSpillMixedLink>();
        foreach (var e in fine.Edges)
        {
            var a = e.IncidentCellIds[0]; var b = e.IncidentCellIds[1];
            if (geography.CrossingAtIndices(checked((int)a.Value - 1), checked((int)b.Value - 1))
                != FoundationFineTransportCrossingKind.Ground) continue;
            var row = rows[e.Id];
            ulong rate = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row);
            if (flow is not null)
                rate = FoundationRiverTransverseResistance.Apply(rate, flow.GetValueOrDefault(e.Id), crossingMultiplier);
            else if (barrier.Contains(e.Id)) rate = riverPolicy.Apply(rate);
            ulong twice = checked(2UL * rate);
            links.Add(new(FoundationMixedLocation.Ground(a), FoundationMixedLocation.Ground(b),
                FoundationMixedFreightLinkKind.Ground, twice, twice, row.CargoMicroAtReferenceLoad, GroundEdge: e.Id)
            {
                TouchesFirmSeaIce = geography.SurfaceAtIndex(checked((int)a.Value - 1)) == FoundationFineSurfaceKind.FirmSeaIce ||
                    geography.SurfaceAtIndex(checked((int)b.Value - 1)) == FoundationFineSurfaceKind.FirmSeaIce
            });
        }
        foreach (var p in ports.Ports)
        {
            ulong twice = checked(2UL * p.EffectiveUnitCostMicro);
            links.Add(new(FoundationMixedLocation.Ground(p.Access.Land), FoundationMixedLocation.Water(p.Access.Water),
                FoundationMixedFreightLinkKind.PortAccess, twice, twice, p.ReferenceCargoMicro, PortAccess: p.Access));
        }
        // For a junction, depart one midpoint to the common endpoint, then
        // enter the next midpoint. Each half contributes one whole quote in
        // half-micro units. Tributary-to-tributary turns are not forced to be
        // downhill in both halves. Sea/river mouths use half each as well.
        ulong Half(FoundationAquaticLocation loc, StrategicVertexId junction, bool leaving)
        {
            if (loc.Kind == FoundationAquaticLocationKind.SeaTile) return seaRate;
            var r = rates[loc.Ordinal];
            var f = r.River.Hydraulic.Edge.Flow;
            if (junction != f.From && junction != f.To) throw new InvalidOperationException("Invalid junction.");
            bool downstream = leaving ? junction == f.To : junction == f.From;
            return downstream ? r.Rate.DownstreamUnitCostMicro : r.Rate.UpstreamUnitCostMicro;
        }
        foreach (var l in topology.Links)
        {
            ulong ab, ba;
            if (l.A.Kind == FoundationAquaticLocationKind.SeaTile && l.B.Kind == FoundationAquaticLocationKind.SeaTile)
                ab = ba = checked(2UL * seaRate);
            else
            {
                StrategicVertexId junction;
                if (l.A.Kind == FoundationAquaticLocationKind.RiverEdge && l.B.Kind == FoundationAquaticLocationKind.RiverEdge)
                {
                    var a = rates[l.A.Ordinal].River.Hydraulic.Edge.Flow;
                    var b = rates[l.B.Ordinal].River.Hydraulic.Edge.Flow;
                    junction = new[] { a.From, a.To }.Intersect(new[] { b.From, b.To }).Single();
                }
                else
                {
                    var river = l.A.Kind == FoundationAquaticLocationKind.RiverEdge ? l.A : l.B;
                    junction = rates[river.Ordinal].River.Hydraulic.Edge.Flow.To;
                }
                ab = checked(Half(l.A, junction, true) + Half(l.B, junction, false));
                ba = checked(Half(l.B, junction, true) + Half(l.A, junction, false));
            }
            links.Add(new(FoundationMixedLocation.Water(l.A), FoundationMixedLocation.Water(l.B),
                FoundationMixedFreightLinkKind.Aquatic, ab, ba, ulong.MaxValue));
        }
        return new(topology, thermal, directional, locations, links.ToArray());
    }


    /// <summary>R243Y: read-only, seller-specific candidate prices using an
    /// actual opening snapshot. Ground and existing coastal crossings retain
    /// their real capital response, owner and external toll. New river banks
    /// have only the explicit natural quote: no title or cash invented.
    /// Requires the unmodified natural freight policy (no research seeding).
    /// Not a settlement, authoritative candidate adapter or boarding permit.</summary>
    public static FoundationSpillMixedFreightPreview FromSnapshot(WorldState snapshot,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operatingPolicy,
        FoundationMonetaryConstructionPolicy monetaryPolicy, CivilizationId seller,
        uint crossingMultiplier = 4U, bool includeHydrology = true, bool proceduralRiverNavigation = false,
        bool progressiveNaturalCosts = false, bool reducedTransferCosts = false)
    {
        if (reducedTransferCosts && !progressiveNaturalCosts)
            throw new ArgumentException("Reduced transfer requires progressive natural costs.",nameof(reducedTransferCosts));
        if (progressiveNaturalCosts && !proceduralRiverNavigation)
            throw new ArgumentException("Progressive natural costs require procedural navigation.",nameof(progressiveNaturalCosts));
        if (proceduralRiverNavigation && !includeHydrology)
            throw new ArgumentException("Procedural navigation requires hydrology.",nameof(proceduralRiverNavigation));
        ArgumentNullException.ThrowIfNull(snapshot);
        var binding = snapshot.WorldBinding ?? throw new InvalidOperationException("Missing signed world.");
        var identity = binding.HasMineralWorldIdentity
            ? FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, geography)
            : FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, geography);
        if (binding != RuntimeWorldBinding.FromFineFirst(world, incidence, geography, identity) ||
            !snapshot.Transport.HasMonetaryConstructionCosts || !snapshot.Treasury.IsInitialized ||
            !snapshot.Civilizations.Civilizations.Contains(seller))
            throw new InvalidOperationException("Mixed freight candidate requires the identical signed economy and real seller.");
        var projected = FoundationPhysicalAuthoritativeTransportProjector.FromWorld(snapshot, incidence);
        var costs = projected.Roads.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var scales = snapshot.Transport.Edges.ToDictionary(r => r.Edge.FineStrategicEdgeId);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, geography,
            operatingPolicy, monetaryPolicy).Transport.Edges;
        // Fail closed rather than multiply an already river-adjusted quote
        // or silently mix a shallow/research profile with the natural graph.
        foreach (var n in natural)
        {
            var r = scales[n.Edge.FineStrategicEdgeId];
            if (r.FreePhysicalCostMicroPerWholeCargoUnit != n.FreePhysicalCostMicroPerWholeCargoUnit ||
                r.NaturalConstructionCostMoneyMicro != n.NaturalConstructionCostMoneyMicro ||
                r.CargoMicroAtReferenceLoad != n.CargoMicroAtReferenceLoad)
                throw new InvalidOperationException("Snapshot natural transport differs from the explicit baseline policy.");
        }
        var baseGraph = GenerateCore(world, incidence, geography, operatingPolicy, monetaryPolicy, crossingMultiplier, proceduralRiverNavigation);
        var riverReadings = proceduralRiverNavigation ? baseGraph.Directional.Readings.ToDictionary(
            r => r.River.Hydraulic.Edge.Flow.Edge.Value) : null;
        var barrier = baseGraph.Thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .Select(r => r.Hydraulic.Edge.Flow.Edge).ToHashSet();
        var riverPolicy = new FoundationExperimentalRiverFreightPolicy(
            FoundationFineRiverThresholds.R243GProvisionalG18, crossingMultiplier);
        var flow = (operatingPolicy.UseContinuousRiverResistance || progressiveNaturalCosts)
            ? baseGraph.Thermal.Readings.ToDictionary(r => r.Hydraulic.Edge.Flow.Edge, r => r.Hydraulic.Edge.Flow.FlowRaw)
            : null;
        var coastal = incidence.FineTopology.Edges
            .Where(e => geography.CrossingAtIndices(checked((int)e.IncidentCellIds[0].Value - 1),
                checked((int)e.IncidentCellIds[1].Value - 1)) == FoundationFineTransportCrossingKind.Port)
            .ToDictionary(e => (Math.Min(e.IncidentCellIds[0].Value,e.IncidentCellIds[1].Value),
                Math.Max(e.IncidentCellIds[0].Value,e.IncidentCellIds[1].Value)), e => e.Id);
        // The exact R247C joint vector: a signed opt-in, not a new
        // default or a modification of the deployed inventory.
        FoundationNaturalLogisticsCostPreview? progressive = progressiveNaturalCosts
            ? new(80_000UL, 300_000UL, 100_000UL, 600_000UL,
                reducedTransferCosts ? 200_000UL : 400_000UL, true) : null;
        ulong GroundNatural(StrategicEdgeId id)
        {
            var e = incidence.FineTopology.Edges[checked((int)id.Value - 1)];
            int a = checked((int)e.IncidentCellIds[0].Value - 1);
            int b = checked((int)e.IncidentCellIds[1].Value - 1);
            return progressive!.Ground(geography.FineTemperatureRaw[a], geography.FineMoistureRaw[a],
                geography.FineTemperatureRaw[b], geography.FineMoistureRaw[b],
                Math.Abs(geography.FineElevationRaw[a] - geography.FineElevationRaw[b]),
                flow!.GetValueOrDefault(id));
        }
        ulong AccessNatural(FoundationAquaticBankAccess access)
        {
            int a = checked((int)access.Land.Value - 1);
            long delta;
            if (access.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
            {
                var e = incidence.FineTopology.Edges[checked((int)access.Water.Ordinal - 1)];
                int x = checked((int)e.IncidentCellIds[0].Value - 1);
                int y = checked((int)e.IncidentCellIds[1].Value - 1);
                delta = Math.Abs(geography.FineElevationRaw[x] - geography.FineElevationRaw[y]) / 2;
            }
            else delta = Math.Max(0L, geography.FineElevationRaw[a] - geography.SeaLevelRaw);
            return progressive!.Access(geography.FineTemperatureRaw[a], geography.FineMoistureRaw[a], delta);
        }
        var links = baseGraph.Links.Where(l => includeHydrology ||
            (l.A.Kind != FoundationMixedLocationKind.RiverEdge && l.B.Kind != FoundationMixedLocationKind.RiverEdge)).Select(l =>
        {
            StrategicEdgeId? id = l.GroundEdge;
            if (l.PortAccess is { } p && p.Water.Kind == FoundationAquaticLocationKind.SeaTile)
                id = coastal[(Math.Min(p.Land.Value,p.Water.Ordinal), Math.Max(p.Land.Value,p.Water.Ordinal))];
            if (!id.HasValue)
            {
                // River-bank service remains natural and untitled; the
                // same deployment excess as the detached procedural graph
                // prevents a zero-distance ferry bypass of low-flow costs.
                if (proceduralRiverNavigation && l.PortAccess is { } bank &&
                    bank.Water.Kind == FoundationAquaticLocationKind.RiverEdge)
                {
                    ulong excess = FoundationRiverDirectionalFreightPreview.ProceduralExcess(
                        riverReadings![bank.Water.Ordinal].River,operatingPolicy.Sea.FreePhysicalCostMicroPerWholeCargoUnit);
                    ulong naturalHalf = progressive is null ? l.AtoBHalfMicro : checked(2UL * AccessNatural(bank));
                    ulong half = checked(naturalHalf + excess);
                    return l with { AtoBHalfMicro = half, BtoAHalfMicro = half };
                }
                return l;
            }
            var row = costs[id.Value];
            ulong rate = row.PhysicalCostMicroPerWholeCargoUnit;
            if (progressive is not null)
            {
                // Apply the existing capital response exactly once to the
                // complete progressive natural rate. The drainage term is
                // already included; no legacy transverse multiplier.
                ulong naturalRate = l.GroundEdge.HasValue
                    ? GroundNatural(id.Value) : AccessNatural(l.PortAccess!.Value);
                var asset = scales[id.Value];
                ulong investment = asset.CommittedInvestmentMoneyMicro ?? 0UL;
                rate = investment == 0UL ? naturalRate :
                    FoundationInfrastructureCapitalResponse.ProjectUnitCost(naturalRate,
                        investment, asset.NaturalConstructionCostMoneyMicro!.Value);
            }
            else if (includeHydrology && l.GroundEdge.HasValue)
            {
                if (flow is not null)
                    rate = FoundationRiverTransverseResistance.Apply(rate, flow.GetValueOrDefault(id.Value), crossingMultiplier);
                else if (barrier.Contains(id.Value)) rate = riverPolicy.Apply(rate);
            }
            ulong toll = row.InfrastructureOwner.HasValue && row.InfrastructureOwner.Value != seller
                ? checked(2UL * row.ExternalTariffMicroPerWholeCargoUnit) : 0UL;
            return l with { AtoBHalfMicro = checked(2UL * rate), BtoAHalfMicro = checked(2UL * rate),
                ReferenceCargoMicro = scales[id.Value].CargoMicroAtReferenceLoad,
                InventoryEdge = row.Edge, InfrastructureOwner = row.InfrastructureOwner,
                SellerTariffHalfMicro = toll };
        }).ToArray();
        return new(baseGraph.Topology, baseGraph.Thermal, baseGraph.Directional,
            baseGraph.Locations.Where(n => includeHydrology || n.Kind != FoundationMixedLocationKind.RiverEdge).ToArray(),
            links, seller, includeHydrology);
    }

    /// <summary>Detached frozen graph with candidate resource surcharges.
    /// Preserve base graph, actual external tariffs, title and topology.
    /// No market clearing or authority to publish closed-cycle prices.</summary>
    public FoundationSpillMixedFreightPreview WithResourceCongestion(
        FoundationCanonicalRiverCapacityPreview potential,
        IEnumerable<FoundationLogisticsResourceQuote> quotes)
    {
        ArgumentNullException.ThrowIfNull(potential);
        ArgumentNullException.ThrowIfNull(quotes);
        if (potential.PotentialTopology.SourceIdentity != Topology.SourceIdentity ||
            potential.PotentialTopology.FineParameters != Topology.FineParameters)
            throw new InvalidOperationException("Resource quotes require the same signed world.");
        return WithResourceCongestionCore(potential.Reaches.ToDictionary(r => r.FromHalf.Edge.Value), quotes);
    }

    // Opening canonical memory is sparse. Reuse directional reassembly
    // with current free-flow profiles and prior absolute monetary surcharges.
    internal FoundationSpillMixedFreightPreview WithOpeningCongestion(
        IReadOnlyList<FoundationLogisticsResourceProfile> profiles,
        IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)> sparse,
        long referenceFlow, ulong referenceCargo,
        IReadOnlyDictionary<ulong, ulong>? virginAdditions = null, bool includeRiverHalfReaches = true)
    {
        if (sparse.Count == 0 && (virginAdditions is null || virginAdditions.Count == 0)) return this;
        var keys = profiles.Select(p => p.Resource).ToHashSet();
        if (sparse.Keys.Any(k => !keys.Contains(k)))
            throw new InvalidOperationException("Opening congestion contains an unknown resource.");
        var quotes = profiles.Select(p =>
        {
            var surcharge = sparse.GetValueOrDefault(p.Resource);
            // Capacity and observed cargo are not consumed by reassembly.
            ulong virgin = p.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing
                ? virginAdditions?.GetValueOrDefault(p.Resource.Primary) ?? 0UL : 0UL;
            return new FoundationLogisticsResourceQuote(p, p.NaturalReferenceCargoMicro,
                0UL, checked(surcharge.Forward + virgin), checked(surcharge.Reverse + virgin));
        });
        var reaches = includeRiverHalfReaches
            ? FoundationLogisticsResourceCongestionPreview.OperationalReaches(this, referenceFlow, referenceCargo)
            : new Dictionary<ulong, FoundationCanonicalRiverCapacityReading>();
        return WithResourceCongestionCore(reaches, quotes, includeRiverHalfReaches);
    }

    // Detached research only. All additions are calculated from the
    // original free-flow graph; congestion and familiarity do not compound.
    // The sea reference and geometric half-edge distance remain unchanged.
    internal FoundationSpillMixedFreightPreview WithUniversalConsolidationResearch(
        IReadOnlyList<FoundationLogisticsResourceProfile> profiles,
        IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> congestion,
        uint groundPenaltyMicro, long referenceFlow, ulong referenceCargo)
    {
        var references = FoundationUniversalUseConsolidationPreview.References(this,profiles,1UL);
        if (memory.Keys.Any(k => !references.ContainsKey(k)) ||
            memory.Values.Any(p => p > FoundationGroundUseConsolidationPreview.ShareScale))
            throw new ArgumentException("Invalid opening consolidation memory.",nameof(memory));
        var additions = profiles.ToDictionary(p => p.Resource,p =>
        {
            var key = FoundationUniversalUseConsolidationPreview.Finite(p.Resource);
            uint residual = memory.GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale);
            var prior = congestion.GetValueOrDefault(p.Resource);
            ulong Add(ulong free,ulong surcharge) => !references.ContainsKey(key) ? surcharge : checked(surcharge +
                FoundationUniversalUseConsolidationPreview.Quote(key.Kind,free,groundPenaltyMicro,residual)-free);
            return (Forward:Add(p.ForwardFreeHalfMicro,prior.Forward),Reverse:Add(p.ReverseFreeHalfMicro,prior.Reverse));
        });
        if (congestion.Keys.Any(k => !additions.ContainsKey(k)))
            throw new ArgumentException("Unknown opening congestion resource.",nameof(congestion));
        var finite = WithOpeningCongestion(profiles,additions,referenceFlow,referenceCargo);
        var links = finite.Links.Select(l =>
        {
            if (l.Kind != FoundationMixedFreightLinkKind.Aquatic) return l;
            if (FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B))
            {
                var mouthKey = FoundationUniversalUseConsolidationPreview.MouthSea(l.A,l.B);
                uint mouthResidual = memory.GetValueOrDefault(mouthKey,FoundationGroundUseConsolidationPreview.ShareScale);
                ulong seaHalf = Directional.StillWaterUnitCostMicro;
                ulong charge = checked(FoundationUniversalUseConsolidationPreview.Quote(
                    mouthKey.Kind,seaHalf,groundPenaltyMicro,mouthResidual)-seaHalf);
                return l with { AtoBHalfMicro = checked(l.AtoBHalfMicro+charge),
                    BtoAHalfMicro = checked(l.BtoAHalfMicro+charge), MouthSeaConsolidationHalfMicro = charge };
            }
            if (!FoundationUniversalUseConsolidationPreview.OpenSea(l.A,l.B)) return l;
            var key = FoundationUniversalUseConsolidationPreview.Sea(l.A,l.B);
            uint residual = memory.GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale);
            return l with {
                AtoBHalfMicro = FoundationUniversalUseConsolidationPreview.Quote(key.Kind,l.AtoBHalfMicro,groundPenaltyMicro,residual),
                BtoAHalfMicro = FoundationUniversalUseConsolidationPreview.Quote(key.Kind,l.BtoAHalfMicro,groundPenaltyMicro,residual)
            };
        }).ToArray();
        return new(Topology,Thermal,Directional,Locations.ToArray(),links,QuotedSeller,IncludesHydrology);
    }

    private FoundationSpillMixedFreightPreview WithResourceCongestionCore(
        IReadOnlyDictionary<ulong, FoundationCanonicalRiverCapacityReading> reaches,
        IEnumerable<FoundationLogisticsResourceQuote> quotes, bool includeRiverHalfReaches = true)
    {
        var byKey = quotes.ToDictionary(q => q.Profile.Resource);
        var used = new HashSet<FoundationLogisticsResourceKey>();
        var result = new FoundationSpillMixedLink[Links.Count];
        for (int i = 0; i < Links.Count; i++)
        {
            var link = Links[i];
            ulong ab = 0, ba = 0;
            foreach (var key in FoundationLogisticsResourceLoadPreview.ResourcesForLink(link, reaches, includeRiverHalfReaches))
            {
                if (!byKey.TryGetValue(key, out var q))
                    throw new ArgumentException("Missing resource quote.", nameof(quotes));
                used.Add(key);
                if (key.Kind == FoundationLogisticsResourceKind.RiverHalfReach)
                {
                    var r = reaches[key.Primary];
                    if (q.Profile.ForwardFreeHalfMicro != r.DirectionalRate.DownstreamUnitCostMicro ||
                        q.Profile.ReverseFreeHalfMicro != r.DirectionalRate.UpstreamUnitCostMicro ||
                        q.Profile.NaturalReferenceCargoMicro != r.NaturalReferenceCargoMicro)
                        throw new InvalidOperationException("River quote does not match natural half-reach.");
                    bool leaving = link.A.Kind == FoundationMixedLocationKind.RiverEdge &&
                        link.A.Ordinal == key.Primary;
                    bool downstream = leaving
                        ? key.Secondary == r.ToHalf.Endpoint.Value
                        : key.Secondary == r.FromHalf.Endpoint.Value;
                    ab = checked(ab + (downstream ? q.ForwardNextSurchargeHalfMicro : q.ReverseNextSurchargeHalfMicro));
                    ba = checked(ba + (downstream ? q.ReverseNextSurchargeHalfMicro : q.ForwardNextSurchargeHalfMicro));
                }
                else
                {
                    if (q.Profile.ForwardFreeHalfMicro != link.AtoBHalfMicro ||
                        q.Profile.ReverseFreeHalfMicro != link.BtoAHalfMicro ||
                        q.Profile.NaturalReferenceCargoMicro != link.ReferenceCargoMicro)
                        throw new InvalidOperationException("Quote does not match frozen crossing.");
                    ab = checked(ab + q.ForwardNextSurchargeHalfMicro);
                    ba = checked(ba + q.ReverseNextSurchargeHalfMicro);
                }
            }
            result[i] = link with { AtoBHalfMicro = checked(link.AtoBHalfMicro + ab),
                BtoAHalfMicro = checked(link.BtoAHalfMicro + ba) };
        }
        if (used.Count != byKey.Count)
            throw new ArgumentException("Foreign resource quotes.", nameof(quotes));
        return new(Topology, Thermal, Directional, Locations.ToArray(), result,
            QuotedSeller, IncludesHydrology);
    }

    // Research expansion on the already signed, primitive seller graph.
    // Preserve ground and ocean rates and real coastal inventory identity;
    // only river nodes, links and water-service costs are experimental.
    internal FoundationSpillMixedFreightPreview WithProceduralNavigationResearch(
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography,
        FoundationNaturalTransportSeedingPolicy operating, FoundationMonetaryConstructionPolicy monetary,
        Func<FoundationAquaticBankAccess, ulong> shoreRate)
    {
        if (QuotedSeller is null || Links.Any(l => l.InfrastructureOwner.HasValue || l.SellerTariffHalfMicro != 0))
            throw new InvalidOperationException("Procedural screen needs an unfunded seller graph.");
        var expanded = GenerateCore(world, incidence, geography, operating, monetary, 4U, true);
        if (expanded.Topology.SourceIdentity != Topology.SourceIdentity ||
            expanded.Topology.FineParameters != Topology.FineParameters)
            throw new InvalidOperationException("Foreign research geography.");
        bool River(FoundationSpillMixedLink l) => l.A.Kind == FoundationMixedLocationKind.RiverEdge ||
            l.B.Kind == FoundationMixedLocationKind.RiverEdge;
        var fixedLinks = Links.Where(l => !River(l)).ToDictionary(l => (l.A,l.B));
        var readings = expanded.Directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value);
        var newLinks = expanded.Links.Select(l =>
        {
            if (!River(l)) return fixedLinks[(l.A,l.B)];
            if (l.PortAccess is not { } p) return l;
            // The local shore price is unchanged. Charge a separate
            // symmetric water-service deployment premium on the bank arc:
            // half the excess whole-reach cost at each end. Otherwise a
            // same-midpoint ferry would bypass every longitudinal charge.
            ulong service = FoundationRiverDirectionalFreightPreview.ProceduralExcess(
                readings[p.Water.Ordinal].River, operating.Sea.FreePhysicalCostMicroPerWholeCargoUnit);
            ulong half = checked(2UL * shoreRate(p) + service);
            return l with { AtoBHalfMicro = half, BtoAHalfMicro = half };
        }).ToArray();
        return new(expanded.Topology, expanded.Thermal, expanded.Directional,
            expanded.Locations.ToArray(), newLinks, QuotedSeller, true);
    }

    // Detached primitive research only. The caller supplies natural
    // whole-cargo rates, never replaces topology, water quotes or tariffs.
    // No call from authoritative settlement or funded transport projection.
    internal FoundationSpillMixedFreightPreview WithPrimitiveNaturalResearchRates(
        Func<StrategicEdgeId, ulong> groundRate,
        Func<FoundationAquaticBankAccess, ulong> accessRate)
    {
        ArgumentNullException.ThrowIfNull(groundRate);
        ArgumentNullException.ThrowIfNull(accessRate);
        if (Links.Any(l => l.InfrastructureOwner.HasValue || l.SellerTariffHalfMicro != 0))
            throw new InvalidOperationException("Primitive diagnostic cannot replace titled rates.");
        var links = Links.Select(l =>
        {
            if (l.GroundEdge is null && l.PortAccess is null) return l;
            ulong rate = l.GroundEdge is { } edge ? groundRate(edge) : accessRate(l.PortAccess!.Value);
            if (rate == 0) throw new InvalidOperationException("Natural research rates must be positive.");
            ulong half = checked(2UL * rate);
            return l with { AtoBHalfMicro = half, BtoAHalfMicro = half };
        }).ToArray();
        return new(Topology, Thermal, Directional, Locations.ToArray(), links,
            QuotedSeller, IncludesHydrology);
    }

    // Detached R247X screen: only on a primitive, unpriced seller graph
    // generated with the R247U progressive vector. Reduce its common
    // transfer component, not the whole port rate or deployment excess.
    // Zero transfer is a diagnostic control, never a gameplay policy.
    internal FoundationSpillMixedFreightPreview WithPrimitiveTransferReductionResearch(ulong reductionMicro)
    {
        if (QuotedSeller is null || reductionMicro > 400_000UL ||
            Links.Any(l => l.InfrastructureOwner.HasValue || l.SellerTariffHalfMicro != 0 ||
                l.MouthSeaConsolidationHalfMicro != 0))
            throw new InvalidOperationException("Expected primitive progressive research graph.");
        ulong delta = checked(2UL * reductionMicro);
        var links = Links.Select(l =>
        {
            if (l.Kind != FoundationMixedFreightLinkKind.PortAccess) return l;
            if (l.AtoBHalfMicro != l.BtoAHalfMicro || l.AtoBHalfMicro <= delta)
                throw new InvalidOperationException("Invalid primitive bank reduction.");
            return l with { AtoBHalfMicro = l.AtoBHalfMicro - delta,
                BtoAHalfMicro = l.BtoAHalfMicro - delta };
        }).ToArray();
        return new(Topology, Thermal, Directional, Locations.ToArray(), links, QuotedSeller, IncludesHydrology);
    }

    public FoundationSpillMixedRoute? FindRoute(FoundationMixedLocation origin,
        FoundationMixedLocation destination, bool groundOnly = false)
    {
        if (!_indices.TryGetValue(origin, out int start) || !_indices.TryGetValue(destination, out int end))
            throw new ArgumentException("Unknown endpoint.");
        if (groundOnly && (origin.Kind != FoundationMixedLocationKind.GroundTile || destination.Kind != FoundationMixedLocationKind.GroundTile))
            throw new ArgumentException("Ground-only route requires ground endpoints.");
        var dist = new ulong?[Locations.Count];
        var prev = Enumerable.Repeat(-1, Locations.Count).ToArray();
        var via = Enumerable.Repeat(-1, Locations.Count).ToArray();
        var queue = new PriorityQueue<int, (ulong Cost, int Node)>();
        dist[start] = 0;
        queue.Enqueue(start, (0, start));
        while (queue.TryDequeue(out int at, out var p))
        {
            if (dist[at] != p.Cost) continue;
            if (at == end) break;
            foreach (var (to, link, cost) in _adj[at])
            {
                if (groundOnly && Links[link].Kind != FoundationMixedFreightLinkKind.Ground) continue;
                ulong next = checked(p.Cost + cost);
                if (dist[to].HasValue && dist[to]!.Value <= next) continue;
                dist[to] = next; prev[to] = at; via[to] = link;
                queue.Enqueue(to, (next, to));
            }
        }
        if (!dist[end].HasValue) return null;
        var path = new List<FoundationSpillMixedLink>();
        for (int at = end; at != start; at = prev[at]) path.Add(Links[via[at]]);
        path.Reverse();
        return new(dist[end]!.Value, Array.AsReadOnly(path.ToArray()));
    }
}
