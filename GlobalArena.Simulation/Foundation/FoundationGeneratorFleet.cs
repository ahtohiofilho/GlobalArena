using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Stable identity, deliberately outside the existing twenty-item cargo
// catalog. Electricity will use its own network and access policy.
internal static class FoundationElectricityCommodity
{
    internal static CommodityId Item { get; } = new(21U);
}

internal enum FoundationGeneratorFamily : uint
{
    Thermal=1U, Nuclear=2U, Hydro=3U, Solar=4U, Wind=5U, Geothermal=6U
}

// Explicit technical inputs, not balanced defaults. Nameplate capacity
// measures installation size, NOT primitive extraction productivity or
// delivered energy. Geography, utilization and maintenance are later gates.
internal sealed record FoundationGeneratorReference(
    FoundationGeneratorFamily Family,ulong ReferenceCapitalMoneyMicro,
    ulong ReferenceCapacityMicroPerTurn,ulong MoneyMicroPerWholeWork);

internal sealed record FoundationGeneratorProject(
    ulong Id,CivilizationId Owner,PhysicalTacticalTileId Node,
    FoundationGeneratorFamily Family,FoundationConstructionProgress Progress,bool IsActivated=false,PhysicalTacticalEdgeId? HydroEdge=null);

// Detached immutable installation ledger. Reserve means a proposed
// already-financed project in this reference experiment, not a treasury
// debit or an authorized gameplay order. No world or replay schema change.
internal sealed class FoundationGeneratorFleet
{
    private readonly IReadOnlyDictionary<FoundationGeneratorFamily,FoundationGeneratorReference> _references;
    internal GoldbergParameters Physical { get; }
    internal IReadOnlyList<FoundationGeneratorProject> Projects { get; }

    internal FoundationGeneratorFleet(GoldbergParameters physical,
        IEnumerable<FoundationGeneratorReference> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        var rows=references.ToArray();
        if(!physical.IsValid ||
            rows.Any(r=>r is null || !Enum.IsDefined(r.Family) ||
                r.ReferenceCapitalMoneyMicro==0UL || r.ReferenceCapacityMicroPerTurn==0UL ||
                r.MoneyMicroPerWholeWork==0UL) ||
            rows.Length!=Enum.GetValues<FoundationGeneratorFamily>().Length ||
            rows.Select(r=>r.Family).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require one explicit positive reference for each generator family and a valid fine world.");
        Physical=physical;
        _references=rows.ToDictionary(r=>r.Family);
        Projects=Array.Empty<FoundationGeneratorProject>();
    }

    private FoundationGeneratorFleet(FoundationGeneratorFleet source,
        IEnumerable<FoundationGeneratorProject> projects)
    {
        Physical=source.Physical;_references=source._references;
        Projects=Array.AsReadOnly(projects.ToArray());
    }

    internal FoundationGeneratorFleet Reserve(CivilizationId owner,PhysicalTacticalTileId node,
        FoundationGeneratorFamily family,ulong capitalMoneyMicro,PhysicalTacticalEdgeId? hydroEdge=null)
    {
        if(!owner.IsValid || !node.IsValid || node.FineGoldbergParameters!=Physical ||
            !_references.TryGetValue(family,out var reference))
            throw new ArgumentException("Require an actual owner, compatible tile and configured generator family.");
        if(hydroEdge is { } edge && (family!=FoundationGeneratorFamily.Hydro || !edge.IsValid ||
            edge.FineGoldbergParameters!=Physical || Projects.Any(p=>p.HydroEdge==edge)))
            throw new ArgumentException("Hydroelectric river edge must be unique and compatible.");
        var progress=FoundationConstructionWorkPolicy.Quote(capitalMoneyMicro,reference.MoneyMicroPerWholeWork);
        ulong id=Projects.Count==0?1UL:checked(Projects[^1].Id+1UL);
        // Each expansion is a new immutable sizing commitment, including
        // on the same tile. No resizing or free initial capacity.
        return new(this,Projects.Append(new(id,owner,node,family,progress,HydroEdge:hydroEdge)));
    }

    internal (FoundationGeneratorFleet Fleet,ulong UsedWorkMicro,ulong UnusedWorkMicro)
        ApplyWork(CivilizationId owner,ulong id,ulong offeredWorkMicro)
    {
        var project=RequirePending(owner,id);
        if(offeredWorkMicro==0UL || project.Progress.IsComplete)
            throw new InvalidOperationException("Work requires unfinished own project and positive effort.");
        var result=project.Progress.Apply(offeredWorkMicro);
        return (Replace(project with {Progress=result.Progress}),
            result.UsedEffortMicro,result.UnusedEffortMicro);
    }

    internal FoundationGeneratorFleet Activate(CivilizationId owner,ulong id)
    {
        var project=RequirePending(owner,id);
        if(!project.Progress.IsComplete)
            throw new InvalidOperationException("Only completed installations can commission.");
        // Check representability at commissioning, not after publication.
        _=RatedCapacity(project);
        var next=Replace(project with {IsActivated=true});
        _=next.CapacityAt(project.Owner,project.Node);
        return next;
    }

    internal ulong CapacityAt(CivilizationId owner,PhysicalTacticalTileId node)
    {
        if(!owner.IsValid || !node.IsValid || node.FineGoldbergParameters!=Physical)
            throw new ArgumentException("Require a compatible owner/site.");
        ulong total=0UL;
        foreach(var project in Projects.Where(p=>p.IsActivated && p.Owner==owner && p.Node==node))
            total=checked(total+RatedCapacity(project));
        return total;
    }

    // Experimental continuous nameplate sizing: capacity = capital *
    // reference capacity / reference capital. Zero commissioned capital
    // means zero capacity. This is not a change to the universal primitive
    // productivity curve, and no plant can deliver energy yet.
    internal ulong RatedCapacity(FoundationGeneratorProject project)
    {
        var r=_references[project.Family];
        return checked((ulong)((BigInteger)project.Progress.FundedMoneyMicro*
            r.ReferenceCapacityMicroPerTurn/r.ReferenceCapitalMoneyMicro));
    }

    internal FoundationGeneratorFleet WithOwners(IReadOnlyDictionary<ulong,CivilizationId> owners)
        =>new(this,Projects.Select(p=>p with {Owner=owners.GetValueOrDefault(p.Id,p.Owner)}));

    private FoundationGeneratorProject RequirePending(CivilizationId owner,ulong id)
    {
        var project=Projects.SingleOrDefault(p=>p.Id==id && p.Owner==owner);
        if(project is null || project.IsActivated)
            throw new InvalidOperationException("Require own pending generator project.");
        return project;
    }

    private FoundationGeneratorFleet Replace(FoundationGeneratorProject project)
        =>new(this,Projects.Select(p=>p.Id==project.Id?project:p));
}
