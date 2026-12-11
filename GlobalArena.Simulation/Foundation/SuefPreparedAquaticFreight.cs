using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached SUEF aquatic monetary witness provider. Reuses the
/// native directed half-reach law and link contract without fabricating a
/// signed FineFirst graph. Positive residual flow, not the visual mask,
/// admits geometrically possible reaches; thermal availability and existing
/// procedural excess determine the quote. No ship authorization or fog
/// policy, settled port stock, tariff, autonomy, or temporal close.</summary>
public sealed class SuefPreparedAquaticFreight
{
    private readonly SuefAquaticContinuityProbe _continuity;
    private readonly SuefRetentionIntegratedCandidate _surface;
    private readonly Dictionary<StrategicEdgeId, FoundationBoundaryHydrologyEdge> _flows;
    private readonly Dictionary<StrategicEdgeId, FoundationSpillEdgeReading> _original;
    private readonly ulong _seaRate;
    public SuefPhysicalGeographyIdentity Identity { get; }
    internal ulong SeaReference => _seaRate;

    public SuefPreparedAquaticFreight(SuefRetentionIntegratedCandidate surface, ulong seaRate)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (seaRate == 0UL) throw new ArgumentOutOfRangeException(nameof(seaRate));
        _surface = surface;
        _seaRate = seaRate;
        Identity = SuefPhysicalGeographySignature.Compute(surface);
        // One raw runoff unit is the positive integer domain, NOT a
        // calibrated navigability or cartographic threshold.
        _continuity = new SuefAquaticContinuityProbe(surface, 1L);
        _flows = surface.Edges.Where(r => r.IsRiver && r.Residual.FlowRaw > 0)
            .ToDictionary(r => r.Residual.Edge, r => r.Residual);
        _original = surface.Source.Edges.ToDictionary(r => r.Flow.Edge);
    }

    internal long ResidualFlow(StrategicEdgeId id) => _flows[id].FlowRaw;
    internal bool DownstreamAt(StrategicEdgeId id, StrategicVertexId endpoint, bool leaving)
    {
        var flow = _flows[id];
        if (endpoint != flow.From && endpoint != flow.To)
            throw new ArgumentException("Foreign river endpoint.");
        return leaving ? endpoint == flow.To : endpoint == flow.From;
    }
    internal SuefAquaticJoinObservation? ObserveJoin(FoundationAquaticLocation a, FoundationAquaticLocation b) =>
        _continuity.LinkBetween(a,b);

    public FoundationRiverDirectionalRate? QuoteReach(StrategicEdgeId id)
    {
        if (!_flows.TryGetValue(id, out var flow)) return null;
        var source = _surface.Source;
        var world = source.World;
        var edge = world.PhysicalTopology.Edges[checked((int)id.Value - 1)];
        if (!edge.IncidentCellIds.All(c => _surface.SurfaceAt(c) == FoundationFineSurfaceKind.Land))
            return null;
        long head = checked(source.SpillLevelsSumRaw[flow.From] - source.SpillLevelsSumRaw[flow.To]);
        double temperature = edge.IncidentCellIds.Sum(c => world.Tiles[checked((int)c.Value - 1)].TemperatureRaw) / 2.0;
        int availability = FoundationFineRiverThermalNavigation.AvailabilityMicro(temperature, flow.FlowRaw);
        if (availability == 0) return null;
        var hydraulic = new FoundationSpillNavigationReading(_original[id] with { Flow = flow },
            head, FoundationSpillNavigation.Suitability(flow.FlowRaw, head), FoundationFineRiverKind.River);
        var thermal = new FoundationRiverThermalReading(hydraulic, temperature,
            FoundationFineRiverThermalNavigation.FlowProtectionRaw(flow.FlowRaw), availability,
            hydraulic.SuitabilityRaw * availability / FoundationFineRiverThermalNavigation.Scale,
            FoundationFineRiverKind.River);
        var rate = FoundationRiverDirectionalFreightPreview.Quote(_seaRate, head);
        ulong extra = FoundationRiverDirectionalFreightPreview.ProceduralExcess(thermal, _seaRate);
        return new(checked(rate.DownstreamUnitCostMicro + extra), checked(rate.UpstreamUnitCostMicro + extra));
    }

    /// <summary>Same mixed-market link type and half-money coordinates.
    /// River half direction depends on actual junction and traversal, not
    /// on the order of a river list. No invented midpoint adjacency.</summary>
    public FoundationSpillMixedLink? QuoteWaterLink(FoundationAquaticLocation a, FoundationAquaticLocation b)
    {
        var join = _continuity.LinkBetween(a, b);
        if (join is null) return null;
        ulong? Half(FoundationAquaticLocation loc, bool leaving)
        {
            if (loc.Kind == FoundationAquaticLocationKind.SeaTile) return _seaRate;
            var id = new StrategicEdgeId(loc.Ordinal);
            var rate = QuoteReach(id);
            if (!rate.HasValue) return null;
            var flow = _flows[id];
            var endpoint = join.Junction!.Value;
            if (endpoint != flow.From && endpoint != flow.To)
                throw new InvalidOperationException("Foreign river endpoint.");
            bool downstream = leaving ? endpoint == flow.To : endpoint == flow.From;
            return downstream ? rate.Value.DownstreamUnitCostMicro : rate.Value.UpstreamUnitCostMicro;
        }
        var departA = Half(a, true); var arriveB = Half(b, false);
        var departB = Half(b, true); var arriveA = Half(a, false);
        if (!departA.HasValue || !arriveB.HasValue || !departB.HasValue || !arriveA.HasValue) return null;
        return new(FoundationMixedLocation.Water(a), FoundationMixedLocation.Water(b),
            FoundationMixedFreightLinkKind.Aquatic, checked(departA.Value + arriveB.Value),
            checked(departB.Value + arriveA.Value), ulong.MaxValue);
    }

    public FoundationSpillMixedLink? QuotePortAccess(FoundationAquaticPortQuote port)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (!_continuity.IsPotentialAccess(port.Access)) return null;
        if (port.Access.Water.Kind == FoundationAquaticLocationKind.RiverEdge &&
            !QuoteReach(new StrategicEdgeId(port.Access.Water.Ordinal)).HasValue) return null;
        if (port.NaturalUnitCostMicro == 0UL || port.ReferenceConstructionMoneyMicro == 0UL ||
            port.ReferenceCargoMicro == 0UL || port.ReferenceCargoMicro == ulong.MaxValue)
            throw new ArgumentException("Positive finite terminal service required.");
        ulong cost = checked(2UL * port.EffectiveUnitCostMicro);
        return new(FoundationMixedLocation.Ground(port.Access.Land), FoundationMixedLocation.Water(port.Access.Water),
            FoundationMixedFreightLinkKind.PortAccess, cost, cost, port.ReferenceCargoMicro, PortAccess: port.Access);
    }

    /// <summary>Quote a supplied geographical voyage with exactly two
    /// independently quoted terminal services. The port quotes are explicit
    /// hypothetical inputs, not an assertion of real invested capital.
    /// Return null for unavailable water, invalid access or broken continuity.</summary>
    public FoundationSpillMixedRoute? QuoteVoyage(FoundationAquaticPortQuote entry,
        IReadOnlyList<FoundationAquaticLocation> water, FoundationAquaticPortQuote exit)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(exit);
        ArgumentNullException.ThrowIfNull(water);
        if (entry.Access.Land == exit.Access.Land ||
            !_continuity.IsPotentialVoyage(entry.Access, water, exit.Access)) return null;
        foreach (var endpoint in new[] { entry.Access.Water, exit.Access.Water })
            if (endpoint.Kind == FoundationAquaticLocationKind.RiverEdge &&
                !QuoteReach(new StrategicEdgeId(endpoint.Ordinal)).HasValue) return null;
        var first = QuotePortAccess(entry);
        var last = QuotePortAccess(exit);
        if (first is null || last is null) return null;
        var links = new List<FoundationSpillMixedLink> { first };
        for (int i = 1; i < water.Count; i++)
        {
            var quote = QuoteWaterLink(water[i - 1], water[i]);
            if (quote is null) return null;
            links.Add(quote);
        }
        links.Add(last with { A = last.B, B = last.A });
        ulong total = links.Aggregate(0UL, (sum,l) => checked(sum + l.AtoBHalfMicro));
        return new(total, Array.AsReadOnly(links.ToArray()));
    }
}
