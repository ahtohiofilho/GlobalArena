using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileAutomationRequest(CivilizationId Owner,int MaxOrigins,long MaxPairs,
    long MaxGraphLocations,int MaxQuotes,long MaxBuyerChecks,BigInteger MarginScaled,bool PlanningInputsChanged=false);

internal sealed record SuefTileAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,PhysicalTacticalTileId? AssessedTile,
    IReadOnlyList<SuefLocalOccupationOrder> SubmittedAutomaticOrders,int RemainingTiles,
    SuefTerritorialBudgetLimit? BudgetLimit=null);

// Null province scope means civilization-wide permission, empty means
// manual only. No automatic conversion of partially authorized tiles.
internal sealed record SuefTileAutomationOwner(CivilizationId Owner,BigInteger MarginScaled,
    bool PlanningInputsChanged=false,IReadOnlyList<StrategicCellId>? EnabledProvinces=null);
internal sealed record SuefCollectiveTileAutomationRequest(IReadOnlyList<SuefTileAutomationOwner> Owners,
    int MaxOrigins,long MaxPairs,long MaxGraphLocations,int MaxQuotes,long MaxBuyerChecks);
internal sealed record SuefTileAutomationOwnerReading(CivilizationId Owner,SuefTerritorialAutomationStatus Status,
    SuefTerritorialAutomationTrigger Triggers,int RemainingTiles);
internal sealed record SuefCollectiveTileAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,IReadOnlyList<SuefTileAutomationOwnerReading> Owners,
    CivilizationId? AssessedOwner,PhysicalTacticalTileId? AssessedTile,
    IReadOnlyList<SuefLocalOccupationOrder> SubmittedAutomaticOrders,SuefTerritorialBudgetLimit? BudgetLimit=null);

internal sealed record SuefTileAutomationCandidate(PhysicalTacticalTileId Node,PhysicalWorkerId Worker,bool Idle);

// Finite immutable sweep; idle-first on refresh, then drain existing
// queue even when the same resident stays idle or new events arrive.
// The current worker representative is resolved afresh each turn.
internal sealed class SuefTileAutomationSweep
{
    private readonly PhysicalTacticalTileId[] _remaining;
    private readonly bool _refresh;
    internal static SuefTileAutomationSweep Empty {get;}=new(Array.Empty<PhysicalTacticalTileId>(),false);
    internal int RemainingCount=>_remaining.Length;

    private SuefTileAutomationSweep(PhysicalTacticalTileId[] remaining,bool refresh)
    {
        _remaining=remaining;_refresh=refresh;
    }

    internal SuefTileAutomationSweep RequestRefresh()=>new(_remaining,true);

    internal (SuefTileAutomationSweep Sweep,SuefTileAutomationCandidate? Candidate,
        SuefTerritorialAutomationTrigger Triggers) Select(IReadOnlyList<SuefTileAutomationCandidate> eligible,
        SuefTerritorialAutomationTrigger events)
    {
        var byNode=eligible.ToDictionary(c=>c.Node);
        var remaining=_remaining.Where(byNode.ContainsKey).ToArray();
        bool continuation=remaining.Length!=0||_refresh;
        bool refresh=_refresh;
        if(remaining.Length==0)
        {
            if(events==SuefTerritorialAutomationTrigger.None&&!refresh)
                return (Empty,null,events);
            remaining=eligible.OrderBy(c=>c.Idle?0:1).ThenBy(c=>c.Node.FineStrategicCellId.Value)
                .Select(c=>c.Node).ToArray();
            refresh=false;
        }
        else if((events&~SuefTerritorialAutomationTrigger.IdleResident)!=SuefTerritorialAutomationTrigger.None)
            refresh=true;
        if(continuation)events|=SuefTerritorialAutomationTrigger.PendingSweep;
        return (new(remaining,refresh),remaining.Length==0?null:byNode[remaining[0]],events);
    }

    internal SuefTileAutomationSweep Complete(PhysicalTacticalTileId node)
    {
        if(_remaining.Length==0||_remaining[0]!=node)
            throw new InvalidOperationException("Require exact assessed tile at sweep head.");
        return new(_remaining.Skip(1).ToArray(),_refresh);
    }
}
