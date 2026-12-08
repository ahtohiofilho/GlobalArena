namespace GlobalArena.World;

public enum FoundationAquaticLocationKind : byte
{
    SeaTile = 1, RiverEdge = 2
}

/// <summary>A tagged fine topology identity, scoped by the containing signed world.
/// A river has one position, not one per bank. No unit state is implied.</summary>
public readonly record struct FoundationAquaticLocation(FoundationAquaticLocationKind Kind, ulong Ordinal)
{
    public static FoundationAquaticLocation Sea(StrategicCellId id) => new(FoundationAquaticLocationKind.SeaTile, id.Value);
    public static FoundationAquaticLocation River(StrategicEdgeId id) => new(FoundationAquaticLocationKind.RiverEdge, id.Value);
}

public readonly record struct FoundationAquaticLink(FoundationAquaticLocation A, FoundationAquaticLocation B);
public readonly record struct FoundationAquaticBankAccess(StrategicCellId Land, FoundationAquaticLocation Water);

/// <summary>Detached bidirectional aquatic connectivity and potential land access.
/// No costs, ownership, permission, icebreaking or passage through nonnavigable reaches.</summary>
public sealed class FoundationFineAquaticTopology
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public GoldbergParameters FineParameters { get; }
    public FoundationFineRiverThresholds Thresholds { get; }
    public bool UsesSpillThermal { get; }
    public bool IsCanonicalRiverPotential { get; }
    public IReadOnlyList<FoundationAquaticLocation> Locations { get; }
    public IReadOnlyList<FoundationAquaticLink> Links { get; }
    public IReadOnlyList<FoundationAquaticBankAccess> BankAccesses { get; }

    private FoundationFineAquaticTopology(FoundationFineFirstWorldgenIdentity identity,
        GoldbergParameters fine, FoundationFineRiverThresholds thresholds,
        FoundationAquaticLocation[] locations, FoundationAquaticLink[] links,
        FoundationAquaticBankAccess[] accesses, bool usesSpillThermal, bool isCanonicalRiverPotential)
    {
        SourceIdentity = identity;
        FineParameters = fine;
        Thresholds = thresholds;
        UsesSpillThermal = usesSpillThermal;
        IsCanonicalRiverPotential = isCanonicalRiverPotential;
        Locations = Array.AsReadOnly(locations);
        Links = Array.AsReadOnly(links);
        BankAccesses = Array.AsReadOnly(accesses);
    }

    public static FoundationFineAquaticTopology Generate(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography,
        FoundationFineRiverThresholds thresholds)
    {
        var hydrology = FoundationFineHydrology.Generate(world, incidence, geography);
        var boundary = FoundationFineBoundaryHydrology.Generate(hydrology);
        var classified = FoundationFineRiverClassification.Generate(boundary, thresholds);
        return Build(incidence, geography, classified.SourceIdentity, thresholds,
            classified.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate).Select(r => r.Flow));
    }

    /// <summary>Opt-in B.2/R243Q/R243S natural topology; legacy A remains unchanged.</summary>
    public static FoundationFineAquaticTopology GenerateSpillThermal(WorldGenerationResult world,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography geography)
    {
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        return FromSpillThermal(incidence, geography, thermal);
    }

    /// <summary>R246A detached geographical potential: all and only visible
    /// canonical river reaches, even when their current thermal suitability
    /// is poor. This is not an operational graph or voyage authorization.
    /// Existing gameplay and legacy graph generation remain unchanged.</summary>
    public static FoundationFineAquaticTopology GenerateCanonicalRiverPotential(
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography,
        out FoundationFineRiverThermalNavigation thermal)
    {
        thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        return Build(incidence, geography, thermal.SourceIdentity,
            FoundationFineRiverThresholds.R243GProvisionalG18,
            thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
                .Select(r => r.Hydraulic.Edge.Flow), true, true);
    }

    /// <summary>Detached R247E research: all positive liquid drainage with
    /// nonzero representable thermal availability. No cartographic or
    /// navigability threshold. Zero availability is not open water.
    /// The normal operational and potential topology remain unchanged.</summary>
    public static FoundationFineAquaticTopology GenerateProceduralNavigationResearch(
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography)
    {
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, geography);
        return Build(incidence, geography, thermal.SourceIdentity,
            FoundationFineRiverThresholds.R243GProvisionalG18,
            thermal.Readings.Where(r => r.Hydraulic.Edge.Flow.FlowRaw > 0 && r.AvailabilityMicro > 0)
                .Select(r => r.Hydraulic.Edge.Flow), true);
    }

    // Only the world assembly may bind an already generated profile. The
    // public entry derives the signed thermal source itself.
    internal static FoundationFineAquaticTopology FromSpillThermal(PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationFineRiverThermalNavigation thermal) =>
        Build(incidence, geography, thermal.SourceIdentity, FoundationFineRiverThresholds.R243GProvisionalG18,
            thermal.Readings.Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate).Select(r => r.Hydraulic.Edge.Flow), true);

    private static FoundationFineAquaticTopology Build(PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography geography, FoundationFineFirstWorldgenIdentity identity,
        FoundationFineRiverThresholds thresholds, IEnumerable<FoundationBoundaryHydrologyEdge> navigable,
        bool usesSpillThermal = false, bool isCanonicalRiverPotential = false)
    {
        var topology = incidence.FineTopology;
        FoundationFineSurfaceKind Surface(StrategicCellId id) =>
            geography.SurfaceAtIndex(checked((int)id.Value - 1));
        var nodes = new HashSet<FoundationAquaticLocation>();
        var links = new HashSet<FoundationAquaticLink>();
        var accesses = new HashSet<FoundationAquaticBankAccess>();
        var riversAt = new Dictionary<StrategicVertexId, List<FoundationAquaticLocation>>();
        var vertices = topology.Vertices.ToDictionary(v => v.Id);

        void Connect(FoundationAquaticLocation a, FoundationAquaticLocation b)
        {
            if (a == b) throw new InvalidOperationException("Aquatic self-link.");
            if ((byte)a.Kind > (byte)b.Kind || (a.Kind == b.Kind && a.Ordinal > b.Ordinal))
                (a, b) = (b, a);
            links.Add(new(a, b));
        }

        foreach (var cell in topology.Cells)
            if (Surface(cell.Id) == FoundationFineSurfaceKind.OpenWater)
                nodes.Add(FoundationAquaticLocation.Sea(cell.Id));
        foreach (var edge in topology.Edges)
        {
            var a = edge.IncidentCellIds[0];
            var b = edge.IncidentCellIds[1];
            var sa = Surface(a);
            var sb = Surface(b);
            if (sa == FoundationFineSurfaceKind.OpenWater && sb == FoundationFineSurfaceKind.OpenWater)
                Connect(FoundationAquaticLocation.Sea(a), FoundationAquaticLocation.Sea(b));
            else if (sa == FoundationFineSurfaceKind.Land && sb == FoundationFineSurfaceKind.OpenWater)
                accesses.Add(new(a, FoundationAquaticLocation.Sea(b)));
            else if (sb == FoundationFineSurfaceKind.Land && sa == FoundationFineSurfaceKind.OpenWater)
                accesses.Add(new(b, FoundationAquaticLocation.Sea(a)));
        }
        foreach (var flow in navigable)
        {
            var edge = topology.Edges[checked((int)flow.Edge.Value - 1)];
            if (edge.IncidentCellIds.Any(id => Surface(id) != FoundationFineSurfaceKind.Land))
                throw new InvalidOperationException("A navigable boundary river requires two land banks.");
            var river = FoundationAquaticLocation.River(edge.Id);
            nodes.Add(river);
            foreach (var land in edge.IncidentCellIds)
                accesses.Add(new(land, river));
            foreach (var vertex in edge.IncidentVertexIds)
            {
                if (!riversAt.TryGetValue(vertex, out var incident))
                    riversAt.Add(vertex, incident = new List<FoundationAquaticLocation>());
                incident.Add(river);
            }
            // Only an actual coastal drainage terminal touching open water
            // can connect this reach to a sea tile. No passage through ice.
            var terminal = flow.To;
            if (vertices[terminal].IncidentCellIds.Any(id => Surface(id) != FoundationFineSurfaceKind.Land))
                foreach (var cell in vertices[terminal].IncidentCellIds)
                    if (Surface(cell) == FoundationFineSurfaceKind.OpenWater)
                        Connect(river, FoundationAquaticLocation.Sea(cell));
        }
        foreach (var incident in riversAt.Values)
            for (int i = 0; i < incident.Count; i++)
                for (int j = i + 1; j < incident.Count; j++)
                    Connect(incident[i], incident[j]);

        if (links.Any(l => !nodes.Contains(l.A) || !nodes.Contains(l.B)) ||
            accesses.Any(a => !nodes.Contains(a.Water)))
            throw new InvalidOperationException("Aquatic connectivity references a missing position.");

        return new FoundationFineAquaticTopology(identity, topology.Parameters, thresholds,
            nodes.OrderBy(n => n.Kind).ThenBy(n => n.Ordinal).ToArray(),
            links.OrderBy(l => l.A.Kind).ThenBy(l => l.A.Ordinal).ThenBy(l => l.B.Kind).ThenBy(l => l.B.Ordinal).ToArray(),
            accesses.OrderBy(a => a.Land.Value).ThenBy(a => a.Water.Kind).ThenBy(a => a.Water.Ordinal).ToArray(), usesSpillThermal, isCanonicalRiverPotential);
    }
}
