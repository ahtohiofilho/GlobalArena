using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Owner-scoped immutable presentation rows. Unknown geography is absent;
// commercial visibility is current, not an invented permanent discovery.
internal sealed record SuefPlayerTile(PhysicalTacticalTileId Tile,SuefTerrainKind Terrain,
    bool KnownByScouts,bool UnitVisible,bool CommercialVisible);
internal sealed record SuefPlayerWorker(PhysicalWorkerId Worker,PhysicalTacticalTileId Tile,
    PhysicalWorkerActivity Activity,PhysicalWorkerOccupation? Occupation,CommodityId Commodity,
    PhysicalTacticalTileId? TravelDestination,ulong RemainingTravelMicro);
internal sealed record SuefPlayerSnapshot(CivilizationId Owner,ulong Turn,BigInteger CashScaled,
    IReadOnlyList<SuefPlayerTile> Tiles,IReadOnlyList<SuefPlayerWorker> Workers,
    IReadOnlyList<SuefFounderStep> PendingMoves);

/// <summary>UI-neutral single-human session boundary. Trusted composition
/// supplies the bound session and AI policy once. Presentation cannot
/// substitute owners, origins, economic receipts or hidden terrain. This
/// first adapter exposes one next crossing per worker, not a new kernel
/// limit on movement. No second state ledger, legacy or Godot dependency.</summary>
internal sealed class SuefPlayerSession
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly SuefDemographicInteractionHost _demography;
    private readonly SuefAiGrowthRequest[] _ai;
    private WorldState _opening;
    private SuefFounderStep[] _moves=Array.Empty<SuefFounderStep>();
    private SuefPlayerCartography? _cartography;
    internal CivilizationId Owner=>_demography.HumanOwner;

    internal SuefPlayerSession(SuefConsecutiveEconomicSession session,CivilizationId owner,
        IEnumerable<SuefAiGrowthRequest> ai)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(ai);
        _session=session; _opening=session.Current;
        _demography=new(session,owner);
        var requests=ai.ToArray();
        SuefAiGrowthBatch.RequireValidRequests(_opening,requests);
        if(!requests.Select(r=>r.Owner).ToHashSet().SetEquals(
            _opening.Civilizations.Civilizations.Where(c=>c!=owner)))
            throw new ArgumentException("AI roster must be the exact nonhuman roster.",nameof(ai));
        _ai=requests.Select(r=>r with {
            Alternatives=Array.AsReadOnly((r.Alternatives??Array.Empty<FoundationEconomicOpportunityQuote>()).ToArray())
        }).ToArray();
    }

    private void RequireOpening()
    {
        if(!ReferenceEquals(_session.Current,_opening))
            throw new InvalidOperationException("Player session no longer owns its accepted opening.");
    }

    internal SuefPlayerSnapshot Snapshot()
    {
        RequireOpening();
        var view=_session.VisibilityFor(Owner);
        var known=view.KnownByScouts.ToHashSet();
        var units=view.UnitVisible.ToHashSet();
        var trade=view.CommercialVisible.ToHashSet();
        var surface=_session.CurrentProvider.Geography.Surface;
        var tiles=known.Concat(units).Concat(trade).Distinct()
            .OrderBy(n=>n.FineStrategicCellId.Value)
            .Select(n=>new SuefPlayerTile(n,surface.TerrainAt(n.FineStrategicCellId),
                known.Contains(n),units.Contains(n),trade.Contains(n))).ToArray();
        var pending=_opening.EdgeTravels.Pending.Where(p=>p.Owner==Owner).ToDictionary(p=>p.Worker);
        var workers=_opening.Workers.Workers.Where(w=>w.Owner==Owner).OrderBy(w=>w.Id.Value)
            .Select(w=>{
                var travel=pending.GetValueOrDefault(w.Id);
                return new SuefPlayerWorker(w.Id,w.TacticalTileId!.Value,w.Activity,w.Occupation,w.Commodity,
                    travel?.Destination,travel?.RemainingMicro??0UL);
            }).ToArray();
        var cash=_opening.Treasury.HasClosedEconomicCycle?
            _opening.Treasury.Get(Owner).CashScaled:BigInteger.Zero;
        return new(Owner,_opening.Revision,cash,Array.AsReadOnly(tiles),Array.AsReadOnly(workers),
            Array.AsReadOnly(_moves));
    }

    internal SuefPlayerMap Map(long riverCutoffRaw)
    {
        RequireOpening();
        _cartography??=new SuefPlayerCartography(_session.CurrentProvider.Geography);
        return _cartography.Project(Snapshot(),riverCutoffRaw);
    }

    internal SuefHumanGrowthView Growth
    {
        get { RequireOpening(); return _demography.Growth; }
    }
    internal bool TryBuyWorker() { RequireOpening(); return _demography.TryAddOne(); }
    internal bool RemoveWorkerPurchase() { RequireOpening(); return _demography.RemoveOne(); }
    internal void CancelPurchases() { RequireOpening(); _demography.CancelAll(); }

    internal void QueueMove(PhysicalWorkerId worker,PhysicalTacticalTileId destination)
    {
        RequireOpening();
        var row=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        if(row?.TacticalTileId is not { } origin || !destination.IsValid ||
            _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker))
            throw new ArgumentException("Move requires an owned stationary worker and valid destination.");
        var next=_moves.ToList();
        int index=next.FindIndex(m=>m.Worker==worker);
        var step=new SuefFounderStep(Owner,worker,origin,destination);
        if(index>=0) next[index]=step; else next.Add(step);
        ReplaceMoves(next.ToArray());
    }

    internal bool CancelMove(PhysicalWorkerId worker)
    {
        RequireOpening();
        var next=_moves.Where(m=>m.Worker!=worker).ToArray();
        if(next.Length==_moves.Length) return false;
        ReplaceMoves(next);
        return true;
    }

    private void ReplaceMoves(SuefFounderStep[] next)
    {
        // Native calendar preview checks exact known crossing, timing and
        // birth affordability. Do not commit the edit if it rejects.
        _demography.ReplaceHumanPlan(next);
        _moves=next;
    }

    internal void Advance()
    {
        RequireOpening();
        var result=_demography.Advance(_ai,_moves);
        // Only after accepted publication, clear transient intent.
        _opening=result.Publication.State;
        _moves=Array.Empty<SuefFounderStep>();
    }
}
