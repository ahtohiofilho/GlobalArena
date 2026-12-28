using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// UI-neutral adapter. Do not expose the host, world, AI decisions,
// hypothetical receipts or foreign balances to the presentation caller.
internal sealed class SuefRecomposedPlayerSession : ISuefCivilianPlayerSession
{
    private readonly SuefRecomposedCivilianHost _host;
    private SuefRecomposedPlayerView? _cached;
    private SuefPlayerCartography? _cartography;
    private SuefPlayerMap? _map;
    private WorldStateHash? _mapOpening;
    private long _mapCutoff;
    internal SuefRecomposedPlayerSession(SuefRecomposedCivilianHost host)
        =>_host=host??throw new ArgumentNullException(nameof(host));
    public CivilizationId Owner=>_host.Human;
    public SuefCivilianSessionCapabilities Capabilities {get;}=new(true,true,true);

    public SuefRecomposedPlayerView Read()
    {
        var current=_host.Current;
        if(_cached is null||_cached.OpeningHash!=current.Hash)
            _cached=current.ReadPlayer(Owner);
        return _cached;
    }

    public SuefPlayerMap Map(long riverCutoffRaw)
    {
        var current=_host.Current;
        if(_map is null||_mapOpening!=current.Hash||_mapCutoff!=riverCutoffRaw)
        {
            _cartography??=current.CreatePlayerCartography();
            _map=_cartography.ProjectRecomposed(current,Owner,riverCutoffRaw);
            _mapOpening=current.Hash;
            _mapCutoff=riverCutoffRaw;
        }
        return _map;
    }

    // Diagnostic only; never replaces the normal map cache or read view.
    public SuefPlayerMap ReviewGeography(long riverCutoffRaw)
    {
        var current=_host.Current;
        _cartography??=current.CreatePlayerCartography();
        return _cartography.ReviewRecomposedGeography(current,Owner,riverCutoffRaw);
    }

    public SuefPlayerElectricalSite? ElectricalSite(PhysicalWorkerId worker)
        =>_host.Current.ReadPlayerElectricalSite(Owner,worker);

    public IReadOnlyList<SuefPlayerElectricalChoice> ElectricalChoices(PhysicalWorkerId worker)
        =>_host.Current.ReadPlayerElectricalChoices(Owner,worker);

    public void ValidateElectricalConstruction(WorldStateHash expectedOpening,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money)
    {
        var current=_host.Current;
        if(expectedOpening!=current.Hash)throw new InvalidOperationException("Stale player opening.");
        _=current.PreparePlayerElectricalConstruction(Owner,worker,choice,money);
    }

    public SuefRecomposedPlayerView SubmitElectricalConstruction(WorldStateHash expectedOpening,PhysicalWorkerId worker,
        SuefPlayerElectricalChoice choice,ulong money)
    {
        var current=_host.Current;
        if(expectedOpening!=current.Hash)throw new InvalidOperationException("Stale player opening.");
        var batch=current.PreparePlayerElectricalConstruction(Owner,worker,choice,money);
        return Submit(expectedOpening,Array.Empty<SuefFounderStep>(),electricalFunding:batch.Funding,electricalWork:batch.Work);
    }

    public IReadOnlyList<SuefMilitaryIndustryCapacity> MilitaryIndustryCapacity()
        =>SuefMilitaryIndustry.Read(_host.Current.State.Treasury,Owner);

    public IReadOnlyList<PhysicalTacticalTileId> MoveChoices(PhysicalWorkerId worker)
        =>_host.Current.ReadPlayerMoveChoices(Owner,worker);

    public IReadOnlyList<SuefTileConversionNomination> ConversionChoices(PhysicalWorkerId worker)
    {
        var current=_host.Current;
        var row=current.State.Workers.Workers.SingleOrDefault(w=>w.Owner==Owner&&w.Id==worker);
        if(row?.TacticalTileId is not { } node)return Array.Empty<SuefTileConversionNomination>();
        return Array.AsReadOnly(current.DiscoverConversionFinalists(Owner,0).Where(c=>c.Node==node).ToArray());
    }

    public IReadOnlyList<SuefRecomposedConstructionChoice> ConstructionChoices(PhysicalWorkerId worker)
        =>_host.Current.PlayerConstructionChoices(Owner,worker);

    public void ValidateConstruction(WorldStateHash expectedOpening,SuefRecomposedConstructionIntent intent)
    {
        var current=_host.Current;
        if(expectedOpening!=current.Hash)throw new InvalidOperationException("Stale player opening.");
        _=current.PreparePlayerConstruction(Owner,intent);
    }

    public SuefRecomposedPlayerView SubmitConstruction(WorldStateHash expectedOpening,SuefRecomposedConstructionIntent intent)
    {
        var current=_host.Current;
        if(expectedOpening!=current.Hash)throw new InvalidOperationException("Stale player opening.");
        var batch=current.PreparePlayerConstruction(Owner,intent);
        return Submit(expectedOpening,Array.Empty<SuefFounderStep>(),batch.Productive,batch.Work,batch.Edges,batch.EdgeWork);
    }

    // Explicit one-turn batch rather than a second mutable draft ledger.
    // All authority remains at the host and verified native calendar.
    public SuefRecomposedPlayerView Submit(WorldStateHash expectedOpening,
        IEnumerable<SuefFounderStep> moves,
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
        var current=_host.Current;
        if(expectedOpening!=current.Hash)throw new InvalidOperationException("Stale player opening.");
        var orders=conversion is null?Array.Empty<SuefLocalOccupationOrder>():
            current.PrepareCollectiveConversion(Owner,conversion);
        _host.Advance(expectedOpening,moves,productiveFunding,productiveConstruction,edgeFunding,edgeConstruction,
            purchases==0UL?null:new[]{new SuefGrowthPurchaseOrder(Owner,purchases)},orders,electricalFunding,electricalWork,industrialFunding,industrialWork);
        return Read();
    }
}
