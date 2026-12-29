using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Opt-in single-human civilian session. No alternate state ledger, AI
// speculation, market preview, occupation conversion or military orders.
// The caller sees only its scoped view; Current belongs to this boundary.
internal sealed class SuefProvincePlayerSession : ISuefCivilianPlayerSession
{
    private SuefProvinceStationaryPublication _current;
    private SuefRecomposedPlayerView? _cached;
    private SuefPlayerCartography? _cartography;
    private SuefPlayerMap? _map;
    private WorldStateHash? _mapOpening;
    private long _mapCutoff;
    public CivilizationId Owner {get;}
    public SuefCivilianSessionCapabilities Capabilities {get;}=new(false,false,false);
    internal SuefProvincePlayerSession(SuefProvinceStationaryPublication opening,CivilizationId owner)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if(!opening.State.Civilizations.Civilizations.Contains(owner)||opening.State.Revision==0UL)
            throw new ArgumentException("Require an accepted provincial opening and a roster owner.");
        _current=opening;Owner=owner;
    }

    public SuefRecomposedPlayerView Read()
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.read");
        return _cached??= _current.ReadPlayer(Owner);
    }
    public SuefPlayerMap Map(long riverCutoffRaw)
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.map");
        if(_map is null||_mapOpening!=_current.Hash||_mapCutoff!=riverCutoffRaw)
        {
            _cartography??=_current.CreatePlayerCartography();
            _map=_cartography.ProjectProvincial(_current,Owner,riverCutoffRaw);
            _mapOpening=_current.Hash;
            _mapCutoff=riverCutoffRaw;
        }
        return _map;
    }

    // Unsupported read commands are explicit; never substitute unrestricted geography
    // or an empty list that could be mistaken for a completed economic review.
    public SuefPlayerMap ReviewGeography(long riverCutoffRaw)
        =>throw new NotSupportedException("Geography review is not enabled in the provincial civilian host.");
    public IReadOnlyList<SuefTileConversionNomination> ConversionChoices(PhysicalWorkerId worker)
        =>throw new NotSupportedException("Collective conversion is not enabled in the provincial civilian host.");

    private void RequireOpening(WorldStateHash expected)
    {
        if(expected!=_current.Hash)throw new InvalidOperationException("Stale provincial player opening.");
    }

    public IReadOnlyList<PhysicalTacticalTileId> MoveChoices(PhysicalWorkerId worker)
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.move_choices");
        return _current.ReadPlayerMoveChoices(Owner,worker);
    }
    internal IReadOnlyList<SuefWorkerContextChoice> WorkerContextChoices(PhysicalWorkerId worker)
        =>_current.WorkerContextChoices(Owner,worker);

    internal void ValidateWorkerContext(WorldStateHash expected,SuefWorkerContextChoice choice)
    {
        RequireOpening(expected);
        ArgumentNullException.ThrowIfNull(choice);
        if(!choice.Affordable||!WorkerContextChoices(choice.Worker).Contains(choice))
            throw new ArgumentException("Require current affordable owned worker context choice.");
    }

    internal SuefRecomposedPlayerView SubmitWorkerContext(WorldStateHash expected,SuefWorkerContextChoice choice)
    {
        ValidateWorkerContext(expected,choice);
        var opening=_current;
        var next=opening.AdvanceWorkerContext(Owner,choice);
        if(!ReferenceEquals(_current,opening)||next.State.Revision!=checked(opening.State.Revision+1UL))
            throw new InvalidOperationException("Require exactly one accepted contextual worker close.");
        var view=next.ReadPlayer(Owner);
        _current=next;_cached=view;_map=null;
        return view;
    }

    public IReadOnlyList<SuefRecomposedConstructionChoice> ConstructionChoices(PhysicalWorkerId worker)
    {
        using var phase=FoundationTurnProfiler.Measure("province.player.construction_choices");
        return _current.PlayerConstructionChoices(Owner,worker);
    }
    public SuefPlayerElectricalSite? ElectricalSite(PhysicalWorkerId worker)
        =>_current.ReadPlayerElectricalSite(Owner,worker);
    public IReadOnlyList<SuefPlayerElectricalChoice> ElectricalChoices(PhysicalWorkerId worker)
        =>_current.ReadPlayerElectricalChoices(Owner,worker);
    public IReadOnlyList<SuefMilitaryIndustryCapacity> MilitaryIndustryCapacity()
        =>SuefMilitaryIndustry.Read(_current.State.Treasury,Owner);

    public void ValidateConstruction(WorldStateHash expected,SuefRecomposedConstructionIntent intent)
    {
        RequireOpening(expected);
        _=_current.PreparePlayerConstruction(Owner,intent);
    }
    public SuefRecomposedPlayerView SubmitConstruction(WorldStateHash expected,SuefRecomposedConstructionIntent intent)
    {
        RequireOpening(expected);
        var batch=_current.PreparePlayerConstruction(Owner,intent);
        return Submit(expected,Array.Empty<SuefFounderStep>(),batch.Productive,batch.Work,batch.Edges,batch.EdgeWork);
    }
    public void ValidateElectricalConstruction(WorldStateHash expected,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money)
    {
        RequireOpening(expected);
        _=_current.PreparePlayerElectricalConstruction(Owner,worker,choice,money);
    }
    public SuefRecomposedPlayerView SubmitElectricalConstruction(WorldStateHash expected,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money)
    {
        RequireOpening(expected);
        var batch=_current.PreparePlayerElectricalConstruction(Owner,worker,choice,money);
        return Submit(expected,Array.Empty<SuefFounderStep>(),electricalFunding:batch.Funding,electricalWork:batch.Work);
    }

    // Ownership gate before the native calendar. The calendar still
    // independently validates all funding, projects, work, movement and
    // joint affordability. A thrown close or projection never replaces
    // the accepted opening or invalidates its cached presentation.
    public SuefRecomposedPlayerView Submit(WorldStateHash expected,IEnumerable<SuefFounderStep> moves,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        ulong purchases=0,SuefTileConversionNomination? conversion=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null)
    {
        RequireOpening(expected);
        if(conversion is not null)
            throw new NotSupportedException("Collective conversion is not enabled in the provincial civilian host.");
        ArgumentNullException.ThrowIfNull(moves);
        var opening=_current;
        var steps=moves.ToArray();
        var funding=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var work=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var roads=edgeFunding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var roadWork=edgeConstruction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var energy=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        var factories=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        var own=opening.State.Workers.Workers.Where(w=>w.Owner==Owner).Select(w=>w.Id).ToHashSet();
        if(steps.Any(s=>s.Owner!=Owner||!own.Contains(s.Worker))||
            funding.Any(o=>o is null||o.Investor!=Owner)||roads.Any(o=>o is null||o.Investor!=Owner)||
            work.Any(o=>o is null||!own.Contains(o.Worker))||roadWork.Any(o=>o is null||!own.Contains(o.Worker))||
            energy.Any(o=>o is null||o.Owner!=Owner)||energyWork.Any(o=>o is null||!own.Contains(o.Worker))||
            factories.Any(o=>o is null||o.Owner!=Owner)||factoryWork.Any(o=>o is null||!own.Contains(o.Worker)))
            throw new ArgumentException("Only own orders and workers may enter the provincial player boundary.");
        var next=opening.Advance(steps,funding,work,roads,roadWork,
            purchases==0UL?null:new[]{new SuefGrowthPurchaseOrder(Owner,purchases)},energy,energyWork,factories,factoryWork);
        if(!ReferenceEquals(_current,opening)||next.State.Revision!=checked(opening.State.Revision+1UL))
            throw new InvalidOperationException("Require exactly one accepted next provincial close.");
        SuefRecomposedPlayerView view;
        using(FoundationTurnProfiler.Measure("province.player.next_view"))view=next.ReadPlayer(Owner);
        _current=next;_cached=view;_map=null;
        return view;
    }
}
