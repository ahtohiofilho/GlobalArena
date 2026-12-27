using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Owner-scoped immutable presentation rows. Unknown geography is absent;
// commercial visibility is current, not an invented permanent discovery.
internal sealed record SuefPlayerMineral(FoundationMineralId Mineral,bool ExtractionViable);
internal sealed record SuefPlayerTile(PhysicalTacticalTileId Tile,SuefTerrainKind Terrain,
    bool KnownByScouts,bool UnitVisible,bool CommercialVisible)
{
    // Null means not locally assessed in this projection, never a negative
    // geological claim. Empty means assessed with no supported occurrence.
    internal IReadOnlyList<SuefPlayerMineral>? LocalMinerals { get; init; }
    // Name only, not the founding civilization or linguistic matrix.
    internal string? ProvinceName {get;init;}
}
internal sealed record SuefPlayerWorker(PhysicalWorkerId Worker,PhysicalTacticalTileId Tile,
    PhysicalWorkerActivity Activity,PhysicalWorkerOccupation? Occupation,CommodityId Commodity,
    PhysicalTacticalTileId? TravelDestination,ulong RemainingTravelMicro)
{
    // Own accepted efficiency only; absent for the historical opt-out.
    internal BigInteger? HumanEfficiencyMicro { get; init; }
    internal string? DisplayName {get;init;}
}
internal sealed record SuefPlayerProductionChoice(PhysicalWorkerOccupation Occupation,CommodityId Commodity,string Name);
internal sealed record SuefPlayerElectricalSite(SuefNaturalEnergySite Natural,IReadOnlyList<SuefHydroelectricSite> KnownRivers);
internal sealed record SuefPlayerElectricalChoice(PhysicalTacticalTileId? Node,PhysicalTacticalEdgeId? Edge,
    FoundationGeneratorFamily? Family,ulong? GeneratorId,bool NewFunding);
internal sealed record SuefPlayerElectricalProject(ulong GeneratorId,PhysicalTacticalTileId? Node,PhysicalTacticalEdgeId? Edge,
    uint Family,ulong FundedMoneyMicro,ulong RequiredWorkMicro,ulong CompletedWorkMicro,bool Activated)
{
    internal ulong LostMoneyMicro {get;init;}
    internal ulong SurvivingMoneyMicro=>FundedMoneyMicro-LostMoneyMicro;
}
internal sealed record SuefPlayerIndustrialProject(ulong Id,PhysicalTacticalTileId Node,SuefIndustrialFamily Family,ulong SurvivingMoneyMicro,bool Activated)
{
    internal bool Matches(SuefIndustrialFundingOrder order)=>Node==order.Node&&Family==order.Family;
}
internal sealed record SuefPlayerElectricalReading(BigInteger Available,BigInteger Injected,BigInteger DeliveredByOwnPlants,
    BigInteger OwnPlantLoss,BigInteger Demand,BigInteger Received,BigInteger Unmet);
internal sealed record SuefPlayerProductiveWork(PhysicalWorkerId Worker,FoundationProductiveTarget Target);
internal sealed record SuefPlayerGroundChoice(PhysicalTacticalEdgeId Edge,PhysicalTacticalTileId Neighbor,bool CanFund,bool CanWork,bool IsCoastal=false,StrategicCellId? RiverBank=null);
internal sealed record SuefPlayerGroundWork(PhysicalWorkerId Worker,PhysicalTacticalEdgeId Edge,StrategicCellId? RiverBank=null);
internal sealed record SuefPlayerCapital(SuefCapitalAssetKey Asset,ulong CommissionedMoneyMicro,ulong SurvivingMoneyMicro)
{
    // Presentation exposes only the established physical identities.
    // The Runtime ledger key remains internal to the kernel.
    internal FoundationProductiveTarget? Target=>Asset.Target;
    internal PhysicalTacticalEdgeId? Edge=>Asset.Edge;
    internal StrategicCellId? RiverBank=>Asset.RiverBank;
}
internal sealed record SuefPlayerSnapshot(CivilizationId Owner,ulong Turn,BigInteger CashScaled,
    IReadOnlyList<SuefPlayerTile> Tiles,IReadOnlyList<SuefPlayerWorker> Workers,
    IReadOnlyList<SuefFounderStep> PendingMoves)
{
    internal IReadOnlyList<SuefLocalOccupationOrder> PendingProduction { get; init; }=Array.Empty<SuefLocalOccupationOrder>();
    internal IReadOnlyList<SuefProductiveFundingOrder> PendingProductiveFunding { get; init; }=Array.Empty<SuefProductiveFundingOrder>();
    internal IReadOnlyList<SuefPlayerProductiveWork> PendingProductiveWork { get; init; }=Array.Empty<SuefPlayerProductiveWork>();
    internal IReadOnlyList<SuefEdgeFundingOrder> PendingGroundFunding { get; init; }=Array.Empty<SuefEdgeFundingOrder>();
    internal IReadOnlyList<SuefPlayerGroundWork> PendingGroundWork { get; init; }=Array.Empty<SuefPlayerGroundWork>();
    internal IReadOnlyList<SuefMapMilitaryUnit> OwnMilitaryFigures {get;init;}=Array.Empty<SuefMapMilitaryUnit>();
    internal IReadOnlyList<SuefDetectedMilitaryUnit> DetectedMilitaryUnits {get;init;}=Array.Empty<SuefDetectedMilitaryUnit>();
    internal IReadOnlyList<SuefMilitaryTileControl> MilitaryTileControl {get;init;}=Array.Empty<SuefMilitaryTileControl>();
    internal IReadOnlyList<SuefProvincialSale> ProvincialSales {get;init;}=Array.Empty<SuefProvincialSale>();
    internal IReadOnlyList<SuefPlayerCapital> OwnCapital { get; init; }=Array.Empty<SuefPlayerCapital>();
    internal IReadOnlyList<FoundationConstructionProject> OwnGroundProjects { get; init; }=Array.Empty<FoundationConstructionProject>();
    internal IReadOnlyList<FoundationProductiveConstructionProject> OwnProductiveProjects { get; init; }=Array.Empty<FoundationProductiveConstructionProject>();
    internal IReadOnlyList<SuefPlayerIndustrialProject> OwnIndustrialProjects {get;init;}=Array.Empty<SuefPlayerIndustrialProject>();
    internal IReadOnlyList<SuefPlayerElectricalProject> OwnElectricalProjects { get; init; }=Array.Empty<SuefPlayerElectricalProject>();
    internal SuefPlayerElectricalReport? ElectricalReport {get;init;}
    internal SuefPlayerIndustrialCapacityReport? IndustrialCapacityReport {get;init;}
    internal IReadOnlyList<SuefElectricalFundingOrder> PendingElectricalFunding { get; init; }=Array.Empty<SuefElectricalFundingOrder>();
    internal IReadOnlyList<SuefElectricalWorkOrder> PendingElectricalWork { get; init; }=Array.Empty<SuefElectricalWorkOrder>();
}

// Typed in-memory continuation, bound to an exact accepted opening.
internal sealed record SuefPlayerContinuation(WorldStateHash OpeningHash,CivilizationId Owner,
    ulong PendingPurchases,IReadOnlyList<SuefFounderStep> Moves,
    IReadOnlyList<SuefLocalOccupationOrder> Production,
    IReadOnlyList<SuefProductiveFundingOrder> ProductiveFunding,
    IReadOnlyList<SuefPlayerProductiveWork> ProductiveWork,
    IReadOnlyList<SuefEdgeFundingOrder> GroundFunding,
    IReadOnlyList<SuefPlayerGroundWork> GroundWork,SuefAiContinuation Ai)
{
    internal SuefProvincialExpansionSavedState? Expansion { get; init; }
    internal SuefProvincialExpansionSavedRoster? ExpansionRoster { get; init; }
    internal SuefStrategicExpansionCommitment? StrategicCommitment { get; init; }
    internal IReadOnlyList<SuefElectricalFundingOrder> ElectricalFunding { get; init; }=Array.Empty<SuefElectricalFundingOrder>();
    internal IReadOnlyList<SuefElectricalWorkOrder> ElectricalWork { get; init; }=Array.Empty<SuefElectricalWorkOrder>();
}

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
    private SuefLocalOccupationOrder[] _production=Array.Empty<SuefLocalOccupationOrder>();
    private SuefProductiveFundingOrder[] _productiveFunding=Array.Empty<SuefProductiveFundingOrder>();
    private SuefPlayerProductiveWork[] _productiveWork=Array.Empty<SuefPlayerProductiveWork>();
    private SuefEdgeFundingOrder[] _groundFunding=Array.Empty<SuefEdgeFundingOrder>();
    private SuefPlayerGroundWork[] _groundWork=Array.Empty<SuefPlayerGroundWork>();
    private SuefElectricalFundingOrder[] _electricalFunding=Array.Empty<SuefElectricalFundingOrder>();
    private SuefElectricalWorkOrder[] _electricalWork=Array.Empty<SuefElectricalWorkOrder>();
    private SuefPlayerCartography? _cartography;
    private SuefProvincialExpansionTurnRequest? _expansion;
    private SuefProvincialExpansionCommitment? _expansionCommitment;
    private IReadOnlyList<SuefProvincialExpansionTurnRequest>? _expansionRoster;
    private SuefProvincialExpansionSchedule? _expansionSchedule;
    private SuefStrategicExpansionCommitment? _strategicCommitment;

    // Player-facing provincial permission. Resolve the province from an
    // actual own resident, not from a hidden or caller-selected region ID.
    internal (StrategicCellId Province,SuefProvincialExpansionMode Mode,ulong Limit,ulong Reserve)
        ReadHumanProvinceExpansion(PhysicalWorkerId worker)
    {
        RequireOpening();
        if(_session.CurrentProvider.TerritorialProduction is null || _expansionRoster is null)
            throw new InvalidOperationException("Provincial automation requires the integrated territorial profile.");
        var resident=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner)
            ??throw new ArgumentException("Select an owned worker in the province.");
        var current=_expansionRoster.SingleOrDefault(r=>r.Policy.Owner==Owner && r.Policy.Province==resident.CellId);
        return (resident.CellId,current?.Permission.Mode??SuefProvincialExpansionMode.Manual,
            current?.InvestmentPolicy?.MaxMoneyMicro??0UL,current?.InvestmentPolicy?.MinimumCashReserveMoneyMicro??0UL);
    }

    internal void SetHumanProvinceExpansion(PhysicalWorkerId worker,SuefProvincialExpansionMode mode,
        ulong limitMoneyMicro=0UL,ulong reserveMoneyMicro=0UL)
    {
        var current=ReadHumanProvinceExpansion(worker);
        if(!Enum.IsDefined(mode) ||
            (mode==SuefProvincialExpansionMode.WithInvestments?limitMoneyMicro<2UL:
                limitMoneyMicro!=0UL || reserveMoneyMicro!=0UL))
            throw new ArgumentException("Choose manual, bare, or an explicit investment limit of at least two micro-units.");
        var scope=new SuefProvincialExpansionScope(Owner,current.Province);
        var roster=_expansionRoster!;
        // A manual scope remains present if already configured, so the
        // existing scheduler can pause rather than discard funded work.
        if(mode==SuefProvincialExpansionMode.Manual && !roster.Any(r=>SuefProvincialExpansionScope.From(r)==scope))
            return;
        SuefProvincialInvestmentPolicy? permission=null;
        SuefProvincialExpansionInvestmentSizes? sizes=null;
        if(mode==SuefProvincialExpansionMode.WithInvestments)
        {
            permission=new(Owner,new[]{new SuefProvincialInvestmentPermission(current.Province,true,true,limitMoneyMicro)},
                limitMoneyMicro,reserveMoneyMicro);
            ulong ground=limitMoneyMicro/2UL;
            sizes=new(ground,limitMoneyMicro-ground,20);
        }
        var request=new SuefProvincialExpansionTurnRequest(
            new(Owner,current.Province,4,BigInteger.Zero),new(current.Province,mode),
            100,3,96,1536L,16,1024L,10_000_000L,InvestmentPolicy:permission,InvestmentSizes:sizes);
        ConfigureCollectiveProvincialExpansion(roster.Where(r=>SuefProvincialExpansionScope.From(r)!=scope)
            .Append(request).OrderBy(r=>r.Policy.Owner.Value).ThenBy(r=>r.Policy.Province.Value).ToArray());
    }

    // Explicit trusted roster configuration, with a single world-wide
    // review slot. Preserve the cursor across edits and retain the funded
    // scope until its native commitment clears.
    internal void ConfigureCollectiveProvincialExpansion(IReadOnlyList<SuefProvincialExpansionTurnRequest>? requests)
    {
        RequireOpening();
        if(requests is null)
        {
            if(_expansionSchedule?.Commitment is not null || _strategicCommitment is not null)
                throw new InvalidOperationException("Cannot remove an active expansion commitment.");
            _expansionRoster=null;_expansionSchedule=null;
            return;
        }
        if(_expansion is not null || _expansionCommitment is not null)
            throw new InvalidOperationException("Disable the single expansion scope before configuring a roster.");
        var rows=requests.ToArray();
        if(rows.Length==0)throw new ArgumentException("Use null to disable the expansion roster.");
        foreach(var row in rows)_session.RequireProvincialExpansionTurnRequest(row);
        if(rows.Select(SuefProvincialExpansionScope.From).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique expansion scopes.");
        if(_expansionSchedule?.FundedScope is { } funded &&
            !rows.Any(r=>SuefProvincialExpansionScope.From(r)==funded))
            throw new InvalidOperationException("Retain the funded province in the roster.");
        // Do not retain caller-mutable permission collections.
        var frozen=rows.Select(r=>r.InvestmentPolicy is { } policy
            ?r with {InvestmentPolicy=policy with {Provinces=Array.AsReadOnly(policy.Provinces.ToArray())}}
            :r).ToArray();
        _expansionRoster=Array.AsReadOnly(frozen);
        _expansionSchedule??=new();
    }

    // Trusted composition only: one review slot, for a human or AI owner.
    // Do not silently discard funded labor when the host changes policy.
    internal void ConfigureProvincialExpansion(SuefProvincialExpansionTurnRequest? request)
    {
        RequireOpening();
        if(request is not null)
        {
            if(_expansionRoster is not null)
                throw new InvalidOperationException("Disable the expansion roster before configuring a single scope.");
            _session.RequireProvincialExpansionTurnRequest(request);
        }
        if(_expansionCommitment is not null &&
            (request is null || _expansion is null || request.Policy.Owner!=_expansion.Policy.Owner ||
                request.Policy.Province!=_expansion.Policy.Province))
            throw new InvalidOperationException("Retain the funded expansion scope; Manual permission can pause it.");
        _expansion=request;
    }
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

    internal SuefPlayerContinuation CaptureContinuation()
    {
        RequireOpening();
        SuefProvincialExpansionSavedRoster? roster=null;
        if(_expansionRoster is not null)
        {
            var schedule=_expansionSchedule??throw new InvalidOperationException("Missing expansion schedule.");
            var carried=schedule.Commitment?.Identity;
            if(carried is null && schedule.Commitment?.Execution is { } fundedExecution)
                carried=_session.CaptureProvincialExpansionCommitmentIdentity(fundedExecution);
            if(schedule.FundedScope.HasValue!=(carried is not null))
                throw new InvalidOperationException("Missing funded expansion identity.");
            roster=new(_expansionRoster,schedule.LastReviewed,schedule.FundedScope,carried);
        }
        var identity=_expansionCommitment?.Identity;
        if(identity is null && _expansionCommitment?.Execution is { } execution)
            identity=_session.CaptureProvincialExpansionCommitmentIdentity(execution);
        return new(new CanonicalWorldStateHasher().Compute(_opening),Owner,Growth.PendingQuantity,
            Array.AsReadOnly(_moves),Array.AsReadOnly(_production),
            Array.AsReadOnly(_productiveFunding),Array.AsReadOnly(_productiveWork),
            Array.AsReadOnly(_groundFunding),Array.AsReadOnly(_groundWork),
            _demography.CaptureFixedContinuation(_ai))
        {Expansion=_expansion is null?null:new(_expansion,identity),ExpansionRoster=roster,
            StrategicCommitment=_strategicCommitment,ElectricalFunding=Array.AsReadOnly(_electricalFunding),
            ElectricalWork=Array.AsReadOnly(_electricalWork)};
    }

    // Only a fresh controller is edited. Neither replayed accepted state nor
    // the original live controller can be modified by a rejected restore.
    internal static SuefPlayerSession RestoreContinuation(SuefConsecutiveEconomicSession session,
        CivilizationId owner,IEnumerable<SuefAiGrowthRequest> ai,SuefPlayerContinuation continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);
        if(continuation.Owner!=owner ||
            continuation.OpeningHash!=new CanonicalWorldStateHasher().Compute(session.Current))
            throw new InvalidDataException("Player continuation does not match accepted opening.");
        var result=new SuefPlayerSession(session,owner,ai);
        var workers=result._opening.Workers.Workers.Where(w=>w.Owner==owner).Select(w=>w.Id).ToArray();
        // Funding retains its original ordering, which determines future
        // project IDs. Re-discover an eligible resident, never trust a saved
        // provisional project ID or a caller-supplied economic receipt.
        foreach(var order in continuation.ProductiveFunding)
        {
            var worker=workers.FirstOrDefault(w=>result.ProductiveFundingChoices(w).Contains(order.Target));
            result.QueueProductiveFunding(worker,order.Target,order.MoneyMicro);
        }
        foreach(var order in continuation.GroundFunding)
        {
            var worker=workers.FirstOrDefault(w=>result.GroundChoices(w)
                .Any(c=>c.CanFund && c.Edge==order.Edge && c.RiverBank==order.RiverBank));
            result.QueueGroundFunding(worker,order.Edge,order.MoneyMicro,order.RiverBank);
        }
        foreach(var order in continuation.Moves) result.QueueMove(order.Worker,order.Target);
        foreach(var order in continuation.Production) result.QueueProduction(order.Worker,order.Occupation,order.Commodity);
        foreach(var order in continuation.ProductiveWork) result.QueueProductiveWork(order.Worker,order.Target);
        foreach(var order in continuation.GroundWork) result.QueueGroundWork(order.Worker,order.Edge,order.RiverBank);
        // The existing doubling price and budget bound the number of
        // successful iterations; the first unavailable purchase rejects.
        for(ulong i=0;i<continuation.PendingPurchases;i++)
            if(!result.TryBuyWorker()) throw new InvalidDataException("Pending purchase exceeds restored budget.");
        result._demography.RestoreFixedContinuation(continuation.Ai,result._ai);
        if(continuation.Expansion is not null && continuation.ExpansionRoster is not null)
            throw new InvalidDataException("Mixed expansion continuation modes.");
        if(continuation.ExpansionRoster is { } roster)
        {
            try
            {
                result.ConfigureCollectiveProvincialExpansion(roster.Requests);
                if(roster.LastReviewed is { } last &&
                    (!session.Current.Civilizations.Civilizations.Contains(last.Owner) ||
                     !session.CurrentProvider.Geography.Boards.ContainsKey(last.Province)))
                    throw new ArgumentException("Unknown saved rotation cursor.");
                if(roster.FundedScope.HasValue!=(roster.Commitment is not null))
                    throw new ArgumentException("Unmatched saved funded scope.");
                SuefProvincialExpansionCommitment? carried=null;
                if(roster.FundedScope is { } funded && roster.Commitment is { } identity)
                {
                    var request=roster.Requests.SingleOrDefault(r=>SuefProvincialExpansionScope.From(r)==funded)
                        ??throw new ArgumentException("Missing funded scope in saved roster.");
                    var opening=session.LatestAccepted??throw new InvalidOperationException("Missing accepted funding history.");
                    session.RequireProvincialExpansionIdentityScope(request.Policy,identity,opening);
                    carried=new(null,opening,identity);
                }
                result._expansionSchedule=new(roster.LastReviewed,roster.FundedScope,carried);
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException)
            { throw new InvalidDataException("Invalid saved expansion roster.",ex); }
        }
        if(continuation.Expansion is { } expansion)
        {
            try
            {
                result.ConfigureProvincialExpansion(expansion.Request);
                if(expansion.Commitment is { } identity)
                {
                    var opening=session.LatestAccepted??throw new InvalidOperationException("Missing accepted funding history.");
                    session.RequireProvincialExpansionIdentityScope(expansion.Request.Policy,identity,opening);
                    result._expansionCommitment=new(null,opening,identity);
                }
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException)
            { throw new InvalidDataException("Invalid saved expansion scope or commitment.",ex); }
        }
        if(continuation.StrategicCommitment is { } strategic)
        {
            try
            {
                var strategicOwner=strategic.Candidate.FirstStep.Owner;
                if(result._expansionRoster is null || result._expansionSchedule?.Commitment is not null ||
                    !result._ai.Any(r=>r.Owner==strategicOwner && r.EnableTerritorialStrategic))
                    throw new InvalidOperationException("Require an enabled strategic AI in a compatible collective roster.");
                result._strategicCommitment=SuefStrategicCommitmentController.Attach(session,strategicOwner,strategic).Commitment;
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException)
            { throw new InvalidDataException("Invalid strategic continuation.",ex); }
        }
        result.RestoreElectricalDraft(continuation.ElectricalFunding,continuation.ElectricalWork);
        var actual=result.CaptureContinuation();
        if(!actual.Moves.SequenceEqual(continuation.Moves) ||
            !actual.Production.SequenceEqual(continuation.Production) ||
            !actual.ProductiveFunding.SequenceEqual(continuation.ProductiveFunding) ||
            !actual.ProductiveWork.SequenceEqual(continuation.ProductiveWork) ||
            !actual.GroundFunding.SequenceEqual(continuation.GroundFunding) ||
            !actual.GroundWork.SequenceEqual(continuation.GroundWork) ||
            !actual.ElectricalFunding.SequenceEqual(continuation.ElectricalFunding) ||
            !actual.ElectricalWork.SequenceEqual(continuation.ElectricalWork) ||
            actual.PendingPurchases!=continuation.PendingPurchases ||
            actual.Ai.HasPriorRequests!=continuation.Ai.HasPriorRequests ||
            !actual.Ai.DeferredOwners.SequenceEqual(continuation.Ai.DeferredOwners))
            throw new InvalidDataException("Player continuation differs after native admission.");
        return result;
    }

    // One aggregate per commissioned asset, never an invented allocation
    // of damage to individual historical projects. Pending work is separate.
    internal static IReadOnlyList<SuefPlayerCapital> ReadOwnCapital(WorldState opening,CivilizationId owner,
        SuefSurvivingCapitalLedger? detached=null)
    {
        return Array.AsReadOnly(SuefSurvivingCapitalLedger.Commissioned(opening.Constructions,opening.ProductiveInfrastructure)
            .Where(p=>p.Key.Owner==owner)
            .Select(p=>new SuefPlayerCapital(p.Key,p.Value,SuefCapitalRead.Surviving(opening,p.Key,p.Value,detached)))
            .ToArray());
    }

    // Shared accepted-ledger read for both player hosts. No policy, funding
    // or simulation work is authorized by projecting a project.
    internal static IReadOnlyList<SuefPlayerIndustrialProject> ReadOwnIndustrialProjects(
        CivilizationTreasuryRuntimeState treasury,CivilizationId owner)
        =>Array.AsReadOnly(treasury.SuefIndustrialProjects.Where(p=>p.Owner==owner)
            .Select(p=>new SuefPlayerIndustrialProject(p.Id,p.Node,p.Family,p.SurvivingMoneyMicro,p.Activated)).ToArray());

    internal static IReadOnlyList<SuefPlayerElectricalProject> ReadOwnElectricalProjects(
        CivilizationTreasuryRuntimeState treasury,CivilizationId owner)
        =>Array.AsReadOnly(treasury.SuefElectricalProjects.Where(p=>p.Owner==owner)
            .Select(p=>new SuefPlayerElectricalProject(p.GeneratorId,p.Node,p.Edge,p.Family,p.FundedMoneyMicro,
                p.RequiredWorkMicro,p.CompletedWorkMicro,p.Activated){LostMoneyMicro=p.LostMoneyMicro}).ToArray());

    internal SuefPlayerSnapshot Snapshot()
    {
        RequireOpening();
        var view=_session.VisibilityFor(Owner);
        var known=view.KnownByScouts.ToHashSet();
        var units=view.UnitVisible.ToHashSet();
        var trade=view.CommercialVisible.ToHashSet();
        var provider=_session.CurrentProvider;
        var surface=provider.Geography.Surface;
        ulong namingSeed=provider.Geography.PhysicalIdentity.Seed;
        var ownObservations=_opening.SuefExploration!.Observations.Where(o=>o.Owner==Owner).ToDictionary(o=>o.Worker);
        var naming=_session.ReadProvinceNaming();
        string? ProvinceName(PhysicalTacticalTileId tile)=>naming.Presence is { } presence?
            naming.Learned.Read(Owner,presence.ProvinceOf(tile),presence.Assignment):null;
        var primary=provider.PrimaryProduction;
        var assessed=primary?.Minerals is null?new HashSet<PhysicalTacticalTileId>():
            _opening.Workers.Workers.Where(w=>w.Owner==Owner && w.TacticalTileId.HasValue &&
                w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other &&
                !_opening.EdgeTravels.Pending.Any(p=>p.Worker==w.Id))
                .Select(w=>w.TacticalTileId!.Value).ToHashSet();
        IReadOnlyList<SuefPlayerMineral>? LocalMinerals(PhysicalTacticalTileId node)
        {
            if(!assessed.Contains(node)) return null;
            return Array.AsReadOnly(FoundationMineralCommodityCatalog.Minerals
                .Where(m=>primary!.SupportsTarget(new(node,FoundationProductiveActivity.Mining,m)))
                .Select(m=>new SuefPlayerMineral(m,primary!.QuoteWithCapital(_opening,Owner,node,
                    PhysicalWorkerOccupation.Mining,FoundationMineralCommodityCatalog.CommodityFor(m)).WholeTurnOutput>0UL))
                .ToArray());
        }
        var tiles=known.Concat(units).Concat(trade).Distinct()
            .OrderBy(n=>n.FineStrategicCellId.Value)
            .Select(n=>new SuefPlayerTile(n,surface.TerrainAt(n.FineStrategicCellId),
                known.Contains(n),units.Contains(n),trade.Contains(n)) {LocalMinerals=LocalMinerals(n),ProvinceName=ProvinceName(n)}).ToArray();
        var pending=_opening.EdgeTravels.Pending.Where(p=>p.Owner==Owner).ToDictionary(p=>p.Worker);
        var workers=_opening.Workers.Workers.Where(w=>w.Owner==Owner).OrderBy(w=>w.Id.Value)
            .Select(w=>{
                var travel=pending.GetValueOrDefault(w.Id);
                return new SuefPlayerWorker(w.Id,w.TacticalTileId!.Value,w.Activity,w.Occupation,w.Commodity,
                    travel?.Destination,travel?.RemainingMicro??0UL) {
                    DisplayName=SuefPersonalNameAssignment.Worker(namingSeed,ownObservations[w.Id]).DisplayName,
                    HumanEfficiencyMicro=_opening.HumanEfficiency is { AppliesToProduction:true } h
                        ? h.ReadProductionEfficiency(w,_opening.Treasury.LastSettledEconomicCycleOrdinal):null
                };
            }).ToArray();
        var cash=_opening.Treasury.HasClosedEconomicCycle?
            _opening.Treasury.Get(Owner).CashScaled:BigInteger.Zero;
        return new(Owner,_opening.Revision,cash,Array.AsReadOnly(tiles),Array.AsReadOnly(workers),
            Array.AsReadOnly(_moves)) {
                PendingProduction=Array.AsReadOnly(_production),
                PendingProductiveFunding=Array.AsReadOnly(_productiveFunding),
                PendingProductiveWork=Array.AsReadOnly(_productiveWork),
                PendingGroundFunding=Array.AsReadOnly(_groundFunding),
                PendingGroundWork=Array.AsReadOnly(_groundWork),
                OwnMilitaryFigures=Array.AsReadOnly(OwnMilitaryUnits().Select(u=>SuefMilitaryFigures.Own(u) with {
                    OwnCommanderName=SuefPersonalNameAssignment.Commander(namingSeed,u.Id,u.Owner).DisplayName}).ToArray()),
                DetectedMilitaryUnits=view.DetectedMilitary,
                MilitaryTileControl=SuefMilitaryTerritorialControl.ForOwner(
                    SuefMilitaryTerritorialControl.Read(_opening),Owner,view.UnitVisible),
                OwnCapital=ReadOwnCapital(_opening,Owner),
                OwnGroundProjects=Array.AsReadOnly(_opening.Constructions.Projects.Where(p=>p.Investor==Owner).ToArray()),
                OwnProductiveProjects=Array.AsReadOnly(_opening.ProductiveInfrastructure.Projects
                    .Where(p=>p.Investor==Owner).ToArray()),
                OwnIndustrialProjects=ReadOwnIndustrialProjects(_opening.Treasury,Owner),
                OwnElectricalProjects=ReadOwnElectricalProjects(_opening.Treasury,Owner),
                PendingElectricalFunding=Array.AsReadOnly(_electricalFunding),PendingElectricalWork=Array.AsReadOnly(_electricalWork)
            };
    }

    internal SuefPlayerMap Map(long riverCutoffRaw)
    {
        RequireOpening();
        _cartography??=new SuefPlayerCartography(_session.CurrentProvider.Geography);
        return _cartography.Project(Snapshot(),riverCutoffRaw,_session.LatestAccepted);
    }

    internal SuefPlayerMap ReviewGeography(long riverCutoffRaw,SuefPlayerMap normal)
    {
        RequireOpening();
        if(normal.Turn!=_opening.Revision)throw new ArgumentException("Require current player projection.");
        _cartography??=new SuefPlayerCartography(_session.CurrentProvider.Geography);
        return _cartography.ReviewGeography(normal,riverCutoffRaw);
    }

    // Explicit full-geography review only. Do not expose basin totals
    // through the ordinary owner-scoped terrain inspector.
    internal SuefLakeAuditReading? ReviewLakeHydrology(SuefPlayerMap review,PhysicalTacticalTileId tile,bool includeExpansion=false)
    {
        RequireOpening();
        if(!review.GeographyReview||review.Turn!=_opening.Revision||
            review.Physical!=_session.CurrentProvider.Geography.Surface.Source.World.PhysicalTopology.Parameters||
            !review.Tiles.Any(t=>t.State.Tile==tile))
            throw new ArgumentException("Require current full-geography review and selected tile.");
        return SuefLakeHydrologyAudit.Read(_session.CurrentProvider.Geography.Surface,tile.FineStrategicCellId,includeExpansion);
    }

    private SuefPlayerEconomicReport? _economicReport;
    internal SuefPlayerEconomicReport EconomicReport()
    {
        RequireOpening();
        return _economicReport??=SuefPlayerEconomicReport.Read(Owner,_session.Accepted);
    }

    internal SuefHumanGrowthView Growth
    {
        get { RequireOpening(); return _demography.Growth; }
    }
    internal bool TryBuyWorker()
    {
        RequireOpening();
        if(_electricalFunding.Length!=0 &&
            (Growth.NextPrice.ExactMoneyMicro is not { } price ||
             Growth.RemainingCashScaled<(price+_electricalFunding[0].MoneyMicro)*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro))
            return false;
        return _demography.TryAddOne();
    }
    internal bool RemoveWorkerPurchase() { RequireOpening(); return _demography.RemoveOne(); }
    internal void CancelPurchases() { RequireOpening(); _demography.CancelAll(); }

    internal bool NaturalGenerationEnabled=>_session.CurrentProvider.Electrical?.NaturalGeneration==true;
    internal bool ElectricalEnabled=>_session.CurrentProvider.Electrical?.ManualOrders==true;
    internal bool ElectricalBlocked=>_strategicCommitment is not null || _expansionCommitment is not null ||
        _expansionSchedule?.Commitment is not null;

    internal SuefPlayerElectricalReading? ElectricalReading()
    {
        RequireOpening();
        if(_session.LatestAccepted?.Witness.Electrical?.Close is not { } close)return null;
        var supply=close.Balance.Supply.Where(r=>r.Supply.Site.Owner==Owner).ToArray();
        var sales=close.Sales.Where(s=>s.Dispatch.Seller.Owner==Owner).ToArray();
        var demand=close.Receipts.Where(r=>r.Demand.Demand.Site.Owner==Owner).ToArray();
        return new(supply.Aggregate(BigInteger.Zero,(s,r)=>s+r.Supply.AvailableMicro),
            supply.Aggregate(BigInteger.Zero,(s,r)=>s+r.InjectedMicro),
            sales.Aggregate(BigInteger.Zero,(s,r)=>s+r.Dispatch.Transfer.DeliveredMicro),
            sales.Aggregate(BigInteger.Zero,(s,r)=>s+r.Dispatch.Transfer.LossMicro),
            demand.Aggregate(BigInteger.Zero,(s,r)=>s+r.Demand.Demand.RequestedMicro),
            demand.Aggregate(BigInteger.Zero,(s,r)=>s+r.Demand.DeliveredMicro),
            demand.Aggregate(BigInteger.Zero,(s,r)=>s+r.Maintenance.UnmetMicro));
    }

    // No arbitrary global resource query: scope this preview to a resident
    // own worker, and disclose hydro readings only on known land crossings.
    internal SuefPlayerElectricalSite? ElectricalSite(PhysicalWorkerId worker)
    {
        RequireOpening();
        if(!ElectricalEnabled)return null;
        var person=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        if(person?.TacticalTileId is not { } node || _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker))return null;
        var geography=_session.CurrentProvider.Geography;
        var surface=geography.Surface;
        if(surface.SurfaceAt(node.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)return null;
        var atlas=geography.NaturalEnergy;
        var cell=surface.Source.World.PhysicalTopology.Cells[checked((int)node.FineStrategicCellId.Value-1)];
        var rivers=new List<SuefHydroelectricSite>();
        foreach(var id in cell.IncidentEdgeIds)
        {
            var edge=new PhysicalTacticalEdgeId(node.FineGoldbergParameters,id);
            if(_session.IsKnownConstructionSite(Owner,edge,node) && atlas.RiverAt(edge) is { } river)
                rivers.Add(river);
        }
        return new(atlas.At(node),Array.AsReadOnly(rivers.OrderByDescending(r=>r.PotentialMicro).ThenBy(r=>r.Edge.Value).ToArray()));
    }

    internal IReadOnlyList<SuefPlayerElectricalChoice> ElectricalChoices(PhysicalWorkerId worker)
    {
        RequireOpening();
        var person=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        if(!ElectricalEnabled || ElectricalBlocked || person?.TacticalTileId is not { } node ||
            person.Activity is not (PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing) ||
            _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker) || _moves.Any(p=>p.Worker==worker) ||
            _production.Any(p=>p.Worker==worker) || _productiveWork.Any(p=>p.Worker==worker) ||
            _groundWork.Any(p=>p.Worker==worker))return Array.Empty<SuefPlayerElectricalChoice>();
        var provider=_session.CurrentProvider;
        var surface=provider.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var projects=_opening.Treasury.SuefElectricalProjects;
        var choices=new List<SuefPlayerElectricalChoice>();
        foreach(var project in projects.Where(p=>p.Owner==Owner && p.Node==node && !p.Activated))
            choices.Add(new(node,project.Edge,(FoundationGeneratorFamily)project.Family,project.GeneratorId,false));
        if(_opening.Treasury.HasClosedEconomicCycle && Growth.RemainingCashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(1UL))
        {
            foreach(var f in Enum.GetValues<FoundationGeneratorFamily>())
            {
                if(!NaturalGenerationEnabled || (f!=FoundationGeneratorFamily.Hydro &&
                    SuefNaturalGeneration.Factor(f,node,null,provider.Geography.NaturalEnergy)>0))
                    choices.Add(new(node,null,f,null,true));
            }
            if(NaturalGenerationEnabled && ElectricalSite(worker) is { } site)
                foreach(var river in site.KnownRivers)
                {
                    var edge=new PhysicalTacticalEdgeId(topology.Parameters,river.Edge);
                    if(!projects.Any(p=>p.GeneratorId>0UL && p.Edge==edge))
                        choices.Add(new(node,edge,FoundationGeneratorFamily.Hydro,null,true));
                }
        }
        foreach(var id in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value))
        {
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,id);
            // Check own disclosed crossing before reading its surface.
            if(!_session.IsKnownConstructionSite(Owner,edge,node) ||
                !topology.Edges[checked((int)id.Value-1)].IncidentCellIds.All(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land))continue;
            var p=projects.SingleOrDefault(x=>x.GeneratorId==0UL && x.Edge==edge);
            if(p is {Activated:false} && p.Owner==Owner)choices.Add(new(null,edge,null,null,false));
            else if(p is null && _opening.Treasury.HasClosedEconomicCycle &&
                Growth.RemainingCashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(1UL))choices.Add(new(null,edge,null,null,true));
        }
        return choices.AsReadOnly();
    }

    // One UI draft at a time, no debit or turn on a click. The native
    // construction orders remain general and accept multiple projects.
    internal void QueueElectricalConstruction(PhysicalWorkerId worker,SuefPlayerElectricalChoice choice,ulong money)
    {
        RequireOpening();
        if(!ElectricalChoices(worker).Contains(choice) || choice.NewFunding!=(money>0UL) ||
            (money>0UL && Growth.RemainingCashScaled<GlobalArenaMoneyScale.FromMoneyMicro(money)))
            throw new ArgumentException("Choose an available own local project and affordable positive funding for new construction.");
        var generator=choice.GeneratorId;
        if(choice.NewFunding && choice.Node.HasValue)
        {
            ulong last=_opening.Treasury.SuefElectricalProjects.Select(p=>p.GeneratorId).DefaultIfEmpty(0UL).Max();
            generator=checked(last+1UL);
        }
        _electricalFunding=choice.NewFunding?new[]{new SuefElectricalFundingOrder(Owner,choice.Node,choice.Edge,choice.Family,money)}:
            Array.Empty<SuefElectricalFundingOrder>();
        _electricalWork=new[]{new SuefElectricalWorkOrder(worker,generator,generator.HasValue?null:choice.Edge)};
    }

    internal void CancelElectricalConstruction()
    {
        RequireOpening();_electricalFunding=Array.Empty<SuefElectricalFundingOrder>();_electricalWork=Array.Empty<SuefElectricalWorkOrder>();
    }

    private void RestoreElectricalDraft(IReadOnlyList<SuefElectricalFundingOrder> funding,IReadOnlyList<SuefElectricalWorkOrder> work)
    {
        if(funding.Count==0 && work.Count==0)return;
        if(work.Count!=1 || funding.Count>1)throw new InvalidDataException("Invalid electrical draft cardinality.");
        var w=work[0];
        var choices=ElectricalChoices(w.Worker);
        var f=funding.SingleOrDefault();
        var choice=choices.SingleOrDefault(c=>f is null
            ?!c.NewFunding && c.GeneratorId==w.GeneratorId && (w.GeneratorId.HasValue || c.Edge==w.Edge)
            :c.NewFunding && c.Node==f.Node && c.Edge==f.Edge && c.Family==f.Family);
        if(choice is null)throw new InvalidDataException("Electrical draft no longer admissible.");
        QueueElectricalConstruction(w.Worker,choice,f?.MoneyMicro??0UL);
        if(!_electricalFunding.SequenceEqual(funding) || !_electricalWork.SequenceEqual(work))
            throw new InvalidDataException("Electrical draft identity differs after admission.");
    }

    // Local primary options are scoped to the actual owned worker. No
    // arbitrary node lookup, yield disclosure or ranking. Opt-in mineral choices
    // expose viable local extraction only; no prospecting/discovery ledger.
    internal IReadOnlyList<SuefPlayerProductionChoice> ProductionChoices(PhysicalWorkerId worker)
    {
        RequireOpening();
        var row=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        var primary=_session.CurrentProvider.PrimaryProduction;
        if(row?.TacticalTileId is not { } node || primary is null ||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
            _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker) || _moves.Any(m=>m.Worker==worker) ||
            _productiveWork.Any(o=>o.Worker==worker) || _groundWork.Any(o=>o.Worker==worker) || _electricalWork.Any(o=>o.Worker==worker))
            return Array.Empty<SuefPlayerProductionChoice>();
        var choices=primary.Crops.Select(c=>new SuefPlayerProductionChoice(PhysicalWorkerOccupation.Agriculture,c.Value,c.Key.ToString()))
            .Append(new(PhysicalWorkerOccupation.Forestry,primary.Wood,"Wood"))
            .Append(new(PhysicalWorkerOccupation.Mining,primary.Stone,"Stone"));
        if(primary.Minerals is not null)
            choices=choices.Concat(FoundationMineralCommodityCatalog.Minerals.Select(m=>
                new SuefPlayerProductionChoice(PhysicalWorkerOccupation.Mining,
                    FoundationMineralCommodityCatalog.CommodityFor(m),m.ToString())));
        return Array.AsReadOnly(choices.Where(c=>(c.Occupation!=row.Occupation || c.Commodity!=row.Commodity) &&
            primary.QuoteWithCapital(_opening,Owner,node,c.Occupation,c.Commodity).WholeTurnOutput>0UL)
            .OrderBy(c=>c.Commodity.Value).ToArray());
    }

    internal void QueueProduction(PhysicalWorkerId worker,PhysicalWorkerOccupation occupation,CommodityId commodity)
    {
        RequireOpening();
        if(!ProductionChoices(worker).Any(c=>c.Occupation==occupation && c.Commodity==commodity))
            throw new ArgumentException("Production requires an available local alternative for an owned stationary worker.");
        var node=_opening.Workers.Workers.Single(w=>w.Id==worker && w.Owner==Owner).TacticalTileId!.Value;
        var next=_production.Where(o=>o.Worker!=worker).Append(new SuefLocalOccupationOrder(Owner,worker,node,occupation,commodity))
            .OrderBy(o=>o.Worker.Value).ToArray();
        // This order changes neither the pre-sale cash nor parent eligibility
        // (stationary land Producing/Other -> Producing); no new growth quote.
        _production=next;
    }

    internal bool CancelProduction(PhysicalWorkerId worker)
    {
        RequireOpening();
        var next=_production.Where(o=>o.Worker!=worker).ToArray();
        if(next.Length==_production.Length) return false;
        _production=next;
        return true;
    }

    // Funding only at an actual owned resident's disclosed land node.
    // Native preview authorizes title, known site, amount, work and budget.
    internal IReadOnlyList<FoundationProductiveTarget> ProductiveFundingChoices(PhysicalWorkerId worker)
    {
        RequireOpening();
        var row=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        var provider=_session.CurrentProvider;
        if(row?.TacticalTileId is not { } node || provider.PrimaryProduction is not { } primary ||
            provider.Policy.ConstructionMoneyMicroPerWholeWork is null ||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
            _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker))
            return Array.Empty<FoundationProductiveTarget>();
        var targets=Enum.GetValues<FoundationProductiveActivity>().Select(a=>new FoundationProductiveTarget(node,a));
        if(primary.Minerals is not null)
            targets=targets.Concat(FoundationMineralCommodityCatalog.Minerals.Select(m=>
                new FoundationProductiveTarget(node,FoundationProductiveActivity.Mining,m)));
        return Array.AsReadOnly(targets.Where(target=>
        {
            if(!primary.SupportsTarget(target)) return false;
            var ledger=_opening.ProductiveInfrastructure;
            if(!ledger.IsInitialized) return true;
            var reading=ledger.Read(target);
            return reading.PendingCapitalMoneyMicro==0UL &&
                (!reading.ReservedOwner.HasValue || reading.ReservedOwner.Value==Owner);
        }).ToArray());
    }

    internal void QueueProductiveFunding(PhysicalWorkerId worker,FoundationProductiveTarget target,ulong moneyMicro)
    {
        RequireOpening();
        if(moneyMicro==0UL || !ProductiveFundingChoices(worker).Contains(target))
            throw new ArgumentException("Funding requires positive money and an available own local target.");
        var next=_productiveFunding.Where(o=>o.Target!=target)
            .Append(new SuefProductiveFundingOrder(Owner,target,moneyMicro)).ToArray();
        ReplaceProductiveFunding(next);
    }

    internal void CancelProductiveFunding(PhysicalWorkerId worker,FoundationProductiveTarget target)
    {
        RequireOpening();
        var row=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        if(row?.TacticalTileId is not { } node) throw new ArgumentException("Own worker required.");
        if(target.Node!=node) throw new ArgumentException("Own local target required.");
        var next=_productiveFunding.Where(o=>o.Target!=target).ToArray();
        if(next.Length!=_productiveFunding.Length) ReplaceProductiveFunding(next);
    }

    internal void CancelAllProductiveFunding()
    {
        RequireOpening();
        if(_productiveFunding.Length!=0) ReplaceProductiveFunding(Array.Empty<SuefProductiveFundingOrder>());
    }

    private void ReplaceProductiveFunding(SuefProductiveFundingOrder[] next)
    {
        _demography.ReplaceHumanPlan(_moves,_groundFunding,productiveFunding:next);
        _productiveFunding=next;
        // A canceled unfunded project cannot retain orphaned labor drafts.
        _productiveWork=_productiveWork.Where(o=>HasProductiveProject(o.Target,next)).ToArray();
    }

    private bool HasProductiveProject(FoundationProductiveTarget target,IReadOnlyList<SuefProductiveFundingOrder> funding)
        =>funding.Any(o=>o.Target==target) || _opening.ProductiveInfrastructure.Projects.Any(p=>
            p.Investor==Owner && p.Target==target && !p.IsActivated && !p.IsComplete);

    internal IReadOnlyList<FoundationProductiveTarget> ProductiveWorkChoices(PhysicalWorkerId worker)
    {
        RequireOpening();
        var row=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        if(row?.TacticalTileId is not { } node ||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
            _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker) ||
            _moves.Any(m=>m.Worker==worker) || _production.Any(o=>o.Worker==worker) || _groundWork.Any(o=>o.Worker==worker) || _electricalWork.Any(o=>o.Worker==worker))
            return Array.Empty<FoundationProductiveTarget>();
        return Array.AsReadOnly(_opening.ProductiveInfrastructure.Projects.Where(p=>p.Investor==Owner &&
                !p.IsActivated && !p.IsComplete && p.Target.Node==node).Select(p=>p.Target)
            .Concat(_productiveFunding.Where(o=>o.Target.Node==node).Select(o=>o.Target))
            .Distinct().OrderBy(t=>t.Activity).ThenBy(t=>t.Mineral).ToArray());
    }

    internal void QueueProductiveWork(PhysicalWorkerId worker,FoundationProductiveTarget target)
    {
        RequireOpening();
        if(!ProductiveWorkChoices(worker).Contains(target))
            throw new ArgumentException("Work requires own stationary worker and own local unfinished or drafted project.");
        _productiveWork=_productiveWork.Where(o=>o.Worker!=worker)
            .Append(new SuefPlayerProductiveWork(worker,target)).OrderBy(o=>o.Worker.Value).ToArray();
    }

    internal bool CancelProductiveWork(PhysicalWorkerId worker)
    {
        RequireOpening();
        var next=_productiveWork.Where(o=>o.Worker!=worker).ToArray();
        if(next.Length==_productiveWork.Length) return false;
        _productiveWork=next;
        return true;
    }

    private FoundationProductiveWorkerAssignment[] ResolveProductiveWork()
    {
        // Match native reservation order; AI funding is appended after
        // explicit funding by AdvanceWithAiGrowth. Never expose provisional IDs.
        var projects=_opening.ProductiveInfrastructure.Projects;
        var ids=projects.Where(p=>p.Investor==Owner && !p.IsActivated && !p.IsComplete)
            .ToDictionary(p=>p.Target,p=>p.Id);
        ulong next=projects.Count==0?0UL:projects[^1].Id;
        foreach(var order in _productiveFunding) ids.Add(order.Target,checked(++next));
        return _productiveWork.Select(o=>new FoundationProductiveWorkerAssignment(o.Worker,ids[o.Target])).ToArray();
    }

    // Ground, coastal and river-bank assets share the native edge ledger.
    // The full key is (edge, optional river bank), not just the edge.
    internal IReadOnlyList<SuefPlayerGroundChoice> GroundChoices(PhysicalWorkerId worker)
    {
        RequireOpening();
        var row=_opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker && w.Owner==Owner);
        var provider=_session.CurrentProvider;
        if(row?.TacticalTileId is not { } node || provider.Policy.ConstructionMoneyMicroPerWholeWork is null ||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other) ||
            _opening.EdgeTravels.Pending.Any(p=>p.Worker==worker))
            return Array.Empty<SuefPlayerGroundChoice>();
        var surface=provider.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var known=_session.VisibilityFor(Owner).KnownByScouts.ToHashSet();
        var choices=new List<SuefPlayerGroundChoice>();
        bool free=!_moves.Any(o=>o.Worker==worker) && !_production.Any(o=>o.Worker==worker) &&
            !_productiveWork.Any(o=>o.Worker==worker) && !_electricalWork.Any(o=>o.Worker==worker);
        foreach(var id in topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value))
        {
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,id);
            var other=topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Single(n=>n!=node.FineStrategicCellId);
            var neighbor=new PhysicalTacticalTileId(topology.Parameters,other);
            if(!known.Contains(neighbor)) continue;
            var otherSurface=surface.SurfaceAt(other);
            bool coastal=otherSurface==FoundationFineSurfaceKind.OpenWater;
            if((otherSurface!=FoundationFineSurfaceKind.Land && !coastal) ||
                !_session.IsKnownConstructionSite(Owner,edge,node)) continue;
            void AddChoice(StrategicCellId? bank)
            {
                var projects=_opening.Constructions.Projects.Where(p=>p.Edge==edge && p.SuefRiverBank==bank).ToArray();
                bool canFund=projects.All(p=>p.IsActivated && p.Investor==Owner);
                bool canWork=free && HasGroundProject(edge,bank,_groundFunding);
                if(canFund || canWork) choices.Add(new(edge,neighbor,canFund,canWork,coastal,bank));
            }
            AddChoice(null);
            if(!coastal && provider.HasNavigableRiverBank(edge,node.FineStrategicCellId) &&
                _session.IsKnownConstructionSite(Owner,edge,node,node.FineStrategicCellId))
                AddChoice(node.FineStrategicCellId);
        }
        return Array.AsReadOnly(choices.ToArray());
    }

    private bool HasGroundProject(PhysicalTacticalEdgeId edge,StrategicCellId? bank,IReadOnlyList<SuefEdgeFundingOrder> funding)
        =>funding.Any(o=>o.Edge==edge && o.RiverBank==bank) || _opening.Constructions.Projects.Any(p=>
            p.Edge==edge && p.SuefRiverBank==bank && p.Investor==Owner && !p.IsActivated && !p.IsComplete);

    internal void QueueGroundFunding(PhysicalWorkerId worker,PhysicalTacticalEdgeId edge,ulong moneyMicro,StrategicCellId? bank=null)
    {
        if(moneyMicro==0UL || !GroundChoices(worker).Any(c=>c.Edge==edge && c.RiverBank==bank && c.CanFund))
            throw new ArgumentException("Funding requires positive money and an available known local ground or coastal edge.");
        ReplaceGroundFunding(_groundFunding.Where(o=>o.Edge!=edge || o.RiverBank!=bank).Append(new SuefEdgeFundingOrder(Owner,edge,moneyMicro) {RiverBank=bank}).ToArray());
    }

    internal void CancelGroundFunding(PhysicalTacticalEdgeId edge,StrategicCellId? bank=null)
    {
        RequireOpening();
        var next=_groundFunding.Where(o=>o.Edge!=edge || o.RiverBank!=bank).ToArray();
        if(next.Length!=_groundFunding.Length) ReplaceGroundFunding(next);
    }

    private void ReplaceGroundFunding(SuefEdgeFundingOrder[] next)
    {
        _demography.ReplaceHumanPlan(_moves,next,productiveFunding:_productiveFunding);
        _groundFunding=next;
        _groundWork=_groundWork.Where(o=>HasGroundProject(o.Edge,o.RiverBank,next)).ToArray();
    }

    internal void QueueGroundWork(PhysicalWorkerId worker,PhysicalTacticalEdgeId edge,StrategicCellId? bank=null)
    {
        if(!GroundChoices(worker).Any(c=>c.Edge==edge && c.RiverBank==bank && c.CanWork))
            throw new ArgumentException("Work requires own available worker at an incident unfinished ground or coastal project.");
        _groundWork=_groundWork.Where(o=>o.Worker!=worker).Append(new SuefPlayerGroundWork(worker,edge,bank))
            .OrderBy(o=>o.Worker.Value).ToArray();
    }

    internal void CancelGroundWork(PhysicalWorkerId worker)
    {
        RequireOpening();
        _groundWork=_groundWork.Where(o=>o.Worker!=worker).ToArray();
    }

    private FoundationConstructionWorkerAssignment[] ResolveGroundWork()
    {
        var projects=_opening.Constructions.Projects;
        var ids=projects.Where(p=>p.Investor==Owner && !p.IsActivated && !p.IsComplete)
            .ToDictionary(p=>(p.Edge,p.SuefRiverBank),p=>p.Id);
        ulong next=projects.Count==0?0UL:projects[^1].Id;
        foreach(var order in _groundFunding) ids.Add((order.Edge,order.RiverBank),checked(++next));
        return _groundWork.Select(o=>new FoundationConstructionWorkerAssignment(o.Worker,ids[(o.Edge,o.RiverBank)])).ToArray();
    }

    internal void QueueMove(PhysicalWorkerId worker,PhysicalTacticalTileId destination)
    {
        RequireOpening();
        if(_production.Any(o=>o.Worker==worker) || _productiveWork.Any(o=>o.Worker==worker) || _groundWork.Any(o=>o.Worker==worker) || _electricalWork.Any(o=>o.Worker==worker))
            throw new InvalidOperationException("Cancel the pending production or construction assignment before moving this worker.");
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
        _demography.ReplaceHumanPlan(next,_groundFunding,productiveFunding:_productiveFunding);
        _moves=next;
    }

    internal void Advance()=>AdvanceWithReceipt();

    // Same native publication path, with the existing orchestration
    // receipt exposed for trusted diagnostics. No second planning pass.
    internal SuefAiGrowthTurnReceipt AdvanceWithReceipt()
        =>AdvanceWithElectricalOrders(_electricalFunding,_electricalWork);

    // Explicit owner-scoped submission alongside ordinary pending orders.
    // Electrical orders are submitted atomically, not retained UI drafts.
    internal SuefAiGrowthTurnReceipt AdvanceWithElectricalOrders(
        IEnumerable<SuefElectricalFundingOrder> funding,IEnumerable<SuefElectricalWorkOrder> work)
        =>AdvanceWithConstructionOrders(funding,work,Array.Empty<SuefIndustrialFundingOrder>(),Array.Empty<SuefIndustrialWorkOrder>());

    internal IReadOnlyList<SuefMilitaryIndustryCapacity> MilitaryIndustryCapacity()
    {
        RequireOpening();return SuefMilitaryIndustry.Read(_opening.Treasury,Owner);
    }

    // Resolve catalogue family at the simulation boundary. Creating an
    // order is not admission, funding or a state mutation.
    internal SuefIndustrialFundingOrder MilitaryIndustryFundingForUnit(PhysicalTacticalTileId node,uint type,ulong money)
    {
        RequireOpening();
        var definition=_session.CurrentProvider.MilitaryUnits?.Definitions.SingleOrDefault(d=>d.Id==type)
            ??throw new ArgumentException("Unknown military catalogue type.");
        return new(Owner,node,definition.Family,money);
    }

    internal IReadOnlyList<SuefPlayerMilitaryType> MilitaryTypes()
    {
        RequireOpening();
        return Array.AsReadOnly((_session.CurrentProvider.MilitaryUnits?.Definitions??Array.Empty<SuefMilitaryUnitDefinition>())
            .Select(t=>new SuefPlayerMilitaryType(t.Id,Enum.IsDefined(typeof(SuefMilitaryCandidateType),t.Id)?
                ((SuefMilitaryCandidateType)t.Id).ToString():$"Type {t.Id}",t.Family.ToString(),t.PriceMoneyMicro,t.RequiredIndustryMoneyMicro)).ToArray());
    }

    // Resolve project identities from the accepted opening, not from
    // UI guesses. A zero funding amount means continue the oldest own
    // unfinished project at this site/family.
    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryFactory(PhysicalWorkerId worker,PhysicalTacticalTileId node,uint type,ulong money)
    {
        var funding=MilitaryIndustryFundingForUnit(node,type,money);
        if(!_opening.Workers.Workers.Any(w=>w.Id==worker&&w.Owner==Owner&&w.TacticalTileId==node))
            throw new ArgumentException("Select an own worker at the construction site.");
        var projects=_opening.Treasury.SuefIndustrialProjects;
        if(money==0UL)
        {
            var project=projects.Where(p=>p.Owner==Owner&&p.Node==node&&p.Family==funding.Family&&!p.Activated)
                .OrderBy(p=>p.Id).FirstOrDefault()??throw new InvalidOperationException("No unfinished matching factory.");
            return AdvanceWithMilitaryIndustryOrders(Array.Empty<SuefIndustrialFundingOrder>(),new[]{new SuefIndustrialWorkOrder(worker,project.Id)});
        }
        var id=checked(projects.Select(p=>p.Id).DefaultIfEmpty(0UL).Max()+1UL);
        return AdvanceWithMilitaryIndustryOrders(new[]{funding},new[]{new SuefIndustrialWorkOrder(worker,id)});
    }

    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryIndustryOrders(
        IEnumerable<SuefIndustrialFundingOrder> funding,IEnumerable<SuefIndustrialWorkOrder> work)
        =>AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,funding,work);

    internal IReadOnlyList<MilitaryUnitRuntimeState> OwnMilitaryUnits()
    {
        RequireOpening();return Array.AsReadOnly(_opening.Warfare.Units.Where(u=>u.Owner==Owner && u.IsActiveSuefUnit).ToArray());
    }

    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryPurchase(PhysicalTacticalTileId node,StrategicCellId province,uint type)
        =>AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,Array.Empty<SuefIndustrialFundingOrder>(),
            Array.Empty<SuefIndustrialWorkOrder>(),new SuefMilitaryPurchaseOrder(Owner,node,province,type));

    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryMove(MilitaryUnitId unit,PhysicalTacticalTileId origin,PhysicalTacticalTileId target)
        =>AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,Array.Empty<SuefIndustrialFundingOrder>(),
            Array.Empty<SuefIndustrialWorkOrder>(),move:new SuefMilitaryMoveOrder(Owner,unit,origin,target));

    // Viewer boundary accepts public physical IDs, never a fabricated
    // bank tile or a client-supplied runtime state. Native turn admission
    // remains the sole authority for geometry, rights and duration.
    internal SuefAiGrowthTurnReceipt AdvanceWithQualifiedMilitaryMove(MilitaryUnitId unit,
        PhysicalTacticalTileId? originTile,PhysicalTacticalEdgeId? originRiver,
        PhysicalTacticalTileId? targetTile,PhysicalTacticalEdgeId? targetRiver)
    {
        RequireOpening();
        static SuefMilitaryPosition At(PhysicalTacticalTileId? tile,PhysicalTacticalEdgeId? river)
            =>(tile,river) switch
            {
                ({ } t,null)=>SuefMilitaryPosition.AtTile(t),
                (null,{ } r)=>SuefMilitaryPosition.AtRiver(r),
                _=>throw new ArgumentException("Choose exactly one physical position per endpoint.")
            };
        var from=At(originTile,originRiver);var to=At(targetTile,targetRiver);
        var own=OwnMilitaryUnits().SingleOrDefault(u=>u.Id==unit);
        if(own is null||own.Position!=from||own.PendingPositionTravel is not null)
            throw new InvalidOperationException("Require current own unit without pending travel.");
        if(from==to)throw new ArgumentException("Choose a different destination.");
        var order=SuefMilitaryMoveOrder.AtPositions(Owner,unit,from,to);
        return AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,Array.Empty<SuefIndustrialFundingOrder>(),
            Array.Empty<SuefIndustrialWorkOrder>(),move:order);
    }

    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryEngagement(MilitaryUnitId attacker,MilitaryUnitId defender)
        =>AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,Array.Empty<SuefIndustrialFundingOrder>(),
            Array.Empty<SuefIndustrialWorkOrder>(),engagement:new SuefMilitaryEngagementOrder(Owner,attacker,defender));

    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryHostility(CivilizationId other)
        =>AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,Array.Empty<SuefIndustrialFundingOrder>(),
            Array.Empty<SuefIndustrialWorkOrder>(),hostility:new SuefMilitaryHostilityOrder(Owner,other));

    internal SuefAiGrowthTurnReceipt AdvanceWithMilitaryInfrastructure(MilitaryUnitId unit,SuefCapitalAssetKey asset)
        =>AdvanceWithConstructionOrders(_electricalFunding,_electricalWork,Array.Empty<SuefIndustrialFundingOrder>(),
            Array.Empty<SuefIndustrialWorkOrder>(),infrastructure:new SuefMilitaryInfrastructureOrder(Owner,unit,asset));

    private SuefAiGrowthTurnReceipt AdvanceWithConstructionOrders(
        IEnumerable<SuefElectricalFundingOrder> funding,IEnumerable<SuefElectricalWorkOrder> work,
        IEnumerable<SuefIndustrialFundingOrder> industrialFunding,IEnumerable<SuefIndustrialWorkOrder> industrialWork,
        SuefMilitaryPurchaseOrder? purchase=null,SuefMilitaryMoveOrder? move=null,SuefMilitaryEngagementOrder? engagement=null,SuefMilitaryHostilityOrder? hostility=null,SuefMilitaryInfrastructureOrder? infrastructure=null)
    {
        ArgumentNullException.ThrowIfNull(funding);ArgumentNullException.ThrowIfNull(work);
        RequireOpening();
        var energyFunding=funding.ToArray();var energyWork=work.ToArray();
        ArgumentNullException.ThrowIfNull(industrialFunding);ArgumentNullException.ThrowIfNull(industrialWork);
        var factoryFunding=industrialFunding.ToArray();var factoryWork=industrialWork.ToArray();
        if(factoryFunding.Any(o=>o is null || o.Owner!=Owner || !SuefIndustrialFamilies.IsMilitary(o.Family)) ||
            factoryWork.Any(o=>o is null || !_opening.Workers.Workers.Any(w=>w.Id==o.Worker && w.Owner==Owner)))
            throw new ArgumentException("Military industry player orders must belong to the human owner.");
        if(factoryWork.Length!=0)
        {
            var projects=_opening.Treasury.SuefIndustrialProjects.ToDictionary(p=>p.Id,p=>(p.Owner,p.Family));
            ulong last=projects.Keys.DefaultIfEmpty(0UL).Max();
            foreach(var o in factoryFunding)projects.Add(checked(++last),(o.Owner,o.Family));
            if(factoryWork.Any(o=>!projects.TryGetValue(o.ProjectId,out var p) || p.Owner!=Owner || !SuefIndustrialFamilies.IsMilitary(p.Family)))
                throw new ArgumentException("Military industry work requires an own military project.");
        }
        if(energyFunding.Any(o=>o is null || o.Owner!=Owner) ||
            energyWork.Any(o=>o is null || !_opening.Workers.Workers.Any(w=>w.Id==o.Worker && w.Owner==Owner)))
            throw new ArgumentException("Electrical player orders must belong to the human owner.");
        RequireOpening();
        var result=_demography.Advance(_ai,_moves,funding:_groundFunding,construction:ResolveGroundWork(),productiveFunding:_productiveFunding,
            productiveConstruction:ResolveProductiveWork(),occupationOrders:_production,
            expansion:_expansion,expansionCommitment:_expansionCommitment,
            expansionRoster:_expansionRoster,expansionSchedule:_expansionSchedule,
            strategicCommitment:_strategicCommitment,electricalFunding:energyFunding,electricalWork:energyWork,
            industrialFunding:factoryFunding,industrialWork:factoryWork,militaryPurchases:purchase is null?null:new[]{purchase},militaryMoves:move is null?null:new[]{move},militaryEngagements:engagement is null?null:new[]{engagement},militaryHostility:hostility is null?null:new[]{hostility},militaryInfrastructure:infrastructure is null?null:new[]{infrastructure});
        // Only after accepted publication, retain scheduling metadata and
        // clear transient intent. Rejected closes leave both unchanged.
        if(result.StrategicExpansion is { } strategic)_strategicCommitment=strategic.Commitment;
        else if(result.ScheduledExpansion is { } scheduled)_expansionSchedule=scheduled.Next;
        else _expansionCommitment=result.Expansion?.Commitment;
        _opening=result.Publication.State;
        _economicReport=null;
        _moves=Array.Empty<SuefFounderStep>();
        _production=Array.Empty<SuefLocalOccupationOrder>();
        _productiveFunding=Array.Empty<SuefProductiveFundingOrder>();
        _productiveWork=Array.Empty<SuefPlayerProductiveWork>();
        _groundFunding=Array.Empty<SuefEdgeFundingOrder>();
        _groundWork=Array.Empty<SuefPlayerGroundWork>();
        CancelElectricalConstruction();
        return result;
    }
}
