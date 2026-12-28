using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefRecomposedPlayerView(WorldStateHash OpeningHash,SuefPlayerSnapshot Snapshot,
    BigInteger? NextWorkerPriceMoneyMicro,bool CanPurchaseWorker);

internal sealed partial class SuefRecomposedFirstPublication
{
    internal SuefPlayerCartography CreatePlayerCartography()=>new(_provider.World);

    internal SuefRecomposedPlayerView ReadPlayer(CivilizationId owner)
    {
        return ReadPlayerCore(State,Hash,_provider,owner,SuefVisibilitySnapshot.BuildRecomposed(this,_provider.World).For(owner),
            ProvincePresence,LearnedProvinceNames,Close.Electrical,disclosed=>ProvincePresence is { } presence?
                SuefProvincialCommerce.Project(owner,Close.Economic.Result.Market.Sales,Close.Economic.Policy.Cargo,disclosed,presence.ProvinceOf):
                Array.Empty<SuefProvincialSale>());
    }

    internal static SuefRecomposedPlayerView ReadPlayerCore(WorldState state,WorldStateHash hash,
        SuefRecomposedCalendarProvider provider,CivilizationId owner,SuefOwnerVisibility view,
        SuefProvincePresenceHistory? presence,SuefLearnedProvinceNames learned,SuefElectricalTurn? grid,
        Func<IReadOnlySet<PhysicalTacticalTileId>,IReadOnlyList<SuefProvincialSale>> sales)
    {
        var known=view.KnownByScouts.ToHashSet();var units=view.UnitVisible.ToHashSet();
        var trade=view.CommercialVisible.ToHashSet();
        var residents=state.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        var pending=state.EdgeTravels.Pending.Where(p=>p.Owner==owner).ToDictionary(p=>p.Worker);
        var primary=provider.Primary;
        // Learned names persist even after sight is lost, but only on
        // already disclosed tiles. They cannot disclose geography by themselves.
        string? ProvinceName(PhysicalTacticalTileId tile)
            =>presence is null?null:
                learned.Read(owner,presence.ProvinceOf(tile),presence.Assignment);
        var ownObservations=state.SuefExploration!.Observations.Where(o=>o.Owner==owner)
            .ToDictionary(o=>o.Worker);
        ulong seed=provider.World.Donor.PhysicalIdentity.Seed;
        var assessed=residents.Where(w=>w.TacticalTileId.HasValue&&!pending.ContainsKey(w.Id)&&
            w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)
            .Select(w=>w.TacticalTileId!.Value).ToHashSet();
        IReadOnlyList<SuefPlayerMineral>? Minerals(PhysicalTacticalTileId node)
        {
            if(primary.Minerals is null||!assessed.Contains(node))return null;
            return Array.AsReadOnly(FoundationMineralCommodityCatalog.Minerals
                .Where(m=>primary.SupportsTarget(new(node,FoundationProductiveActivity.Mining,m)))
                .Select(m=>new SuefPlayerMineral(m,primary.QuoteWithCapital(state,owner,node,
                    PhysicalWorkerOccupation.Mining,FoundationMineralCommodityCatalog.CommodityFor(m)).WholeTurnOutput>0UL))
                .ToArray());
        }
        var tiles=known.Concat(units).Concat(trade).Distinct().OrderBy(n=>n.FineStrategicCellId.Value)
            .Select(n=>new SuefPlayerTile(n,provider.World.Soil[checked((int)n.FineStrategicCellId.Value-1)].Terrain,
                known.Contains(n),units.Contains(n),trade.Contains(n)){LocalMinerals=Minerals(n),ProvinceName=ProvinceName(n)}).ToArray();
        var workers=residents.Select(w=>
        {
            var travel=pending.GetValueOrDefault(w.Id);
            return new SuefPlayerWorker(w.Id,w.TacticalTileId!.Value,w.Activity,w.Occupation,w.Commodity,
                travel?.Destination,travel?.RemainingMicro??0UL)
            {
                DisplayName=SuefPersonalNameAssignment.Worker(seed,ownObservations[w.Id]).DisplayName,
                HumanEfficiencyMicro=state.HumanEfficiency is {AppliesToProduction:true} h?
                    h.ReadProductionEfficiency(w,state.Treasury.LastSettledEconomicCycleOrdinal):null
            };
        }).ToArray();
        var cash=state.Treasury.Get(owner).CashScaled;
        var snapshot=new SuefPlayerSnapshot(owner,state.Revision,cash,Array.AsReadOnly(tiles),
            Array.AsReadOnly(workers),Array.Empty<SuefFounderStep>())
        {
            ProvincialSales=sales(tiles.Select(t=>t.Tile).ToHashSet()),
            OwnCapital=SuefPlayerSession.ReadOwnCapital(state,owner),
            OwnIndustrialProjects=SuefPlayerSession.ReadOwnIndustrialProjects(state.Treasury,owner),
            IndustrialCapacityReport=provider.IndustrialConstructionRate is not null?
                SuefPlayerIndustrialCapacityReport.Project(state,owner,presence is null?null:presence.ProvinceOf):null,
            OwnElectricalProjects=SuefPlayerSession.ReadOwnElectricalProjects(state.Treasury,owner),
            ElectricalReport=grid is { } electrical?
                SuefPlayerElectricalReport.Project(electrical.Close,owner,state.Revision,
                    tiles.Select(t=>t.Tile).ToHashSet(),presence is null?null:presence.ProvinceOf):null,
            OwnGroundProjects=Array.AsReadOnly(state.Constructions.Projects.Where(p=>p.Investor==owner).ToArray()),
            OwnProductiveProjects=Array.AsReadOnly(state.ProductiveInfrastructure.Projects.Where(p=>p.Investor==owner).ToArray())
        };
        // Quote only within actual opening cash. Null is unaffordable or
        // disabled, not a capped price; no lottery or market preview.
        var price=provider.PurchasedGrowth is { } growth&&state.PurchasedDemography.IsInitialized?
            growth.QuoteBatchWithinBudget(state.PurchasedDemography.Get(owner),1UL,
                BigInteger.Max(BigInteger.Zero,cash)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro):null;
        bool canBuy=price.HasValue&&SuefPurchasedGrowthAdmission.EligibleParentsRecomposed(state,provider.World,owner).Length!=0;
        return new(hash,snapshot,price,canBuy);
    }

    // Read-only prospecting, not permission to build. Only an own
    // stationary resident and already scout-known adjacent banks.
    internal SuefPlayerElectricalSite? ReadPlayerElectricalSite(CivilizationId owner,PhysicalWorkerId worker)
        =>ReadPlayerElectricalSiteCore(_accepted,_provider,owner,worker);

    internal static SuefPlayerElectricalSite? ReadPlayerElectricalSiteCore(WorldState.SuefGenesisExploration accepted,
        SuefRecomposedCalendarProvider provider,CivilizationId owner,PhysicalWorkerId worker)
    {
        var row=accepted.Current.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(row?.TacticalTileId is not { } node||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)||
            accepted.Current.EdgeTravels.Pending.Any(p=>p.Worker==worker))return null;
        var world=provider.World;
        if(world.SurfaceAt(node.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)return null;
        var known=accepted.Knowledge(owner).KnownTiles.ToHashSet();
        if(!known.Contains(node))return null;
        var atlas=world.NaturalEnergy;
        var cell=world.Topology.Cells[checked((int)node.FineStrategicCellId.Value-1)];
        var rivers=new List<SuefHydroelectricSite>();
        foreach(var id in cell.IncidentEdgeIds)
        {
            var edge=world.Topology.Edges[checked((int)id.Value-1)];
            if(edge.IncidentCellIds.All(c=>known.Contains(new PhysicalTacticalTileId(world.Topology.Parameters,c)))&&
                atlas.RiverAt(new PhysicalTacticalEdgeId(world.Topology.Parameters,id)) is { } river)
                rivers.Add(river);
        }
        return new(atlas.At(node),Array.AsReadOnly(rivers.OrderByDescending(r=>r.PotentialMicro).ThenBy(r=>r.Edge.Value).ToArray()));
    }

    // The same local admission conditions as the shared electrical calendar.
    // Read-only options; the subsequent exact opening is checked again.
    internal IReadOnlyList<SuefPlayerElectricalChoice> ReadPlayerElectricalChoices(CivilizationId owner,PhysicalWorkerId worker)
        =>ReadPlayerElectricalChoicesCore(_accepted,_provider,owner,worker);

    internal static IReadOnlyList<SuefPlayerElectricalChoice> ReadPlayerElectricalChoicesCore(WorldState.SuefGenesisExploration accepted,
        SuefRecomposedCalendarProvider provider,CivilizationId owner,PhysicalWorkerId worker)
    {
        if(provider.ElectricalConstruction is null||ReadPlayerElectricalSiteCore(accepted,provider,owner,worker) is not { } site)
            return Array.Empty<SuefPlayerElectricalChoice>();
        var person=accepted.Current.Workers.Workers.Single(w=>w.Id==worker&&w.Owner==owner);
        var node=person.TacticalTileId!.Value;
        var world=provider.World;
        var projects=accepted.Current.Treasury.SuefElectricalProjects;
        bool canFund=accepted.Current.Treasury.HasClosedEconomicCycle&&
            accepted.Current.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(1UL);
        var choices=new List<SuefPlayerElectricalChoice>();
        foreach(var p in projects.Where(p=>p.Owner==owner&&p.Node==node&&!p.Activated))
            choices.Add(new(node,p.Edge,(FoundationGeneratorFamily)p.Family,p.GeneratorId,false));
        if(canFund)
        {
            foreach(var family in Enum.GetValues<FoundationGeneratorFamily>())
                if(family!=FoundationGeneratorFamily.Hydro&&SuefNaturalGeneration.Factor(family,node,null,world.NaturalEnergy)>0)
                    choices.Add(new(node,null,family,null,true));
            foreach(var river in site.KnownRivers)
            {
                var edge=new PhysicalTacticalEdgeId(world.Topology.Parameters,river.Edge);
                if(accepted.IsKnownConstructionSite(owner,edge,node)&&
                    !projects.Any(p=>p.GeneratorId!=0UL&&p.Edge==edge))
                    choices.Add(new(node,edge,FoundationGeneratorFamily.Hydro,null,true));
            }
        }
        foreach(var id in world.Topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value))
        {
            var edge=new PhysicalTacticalEdgeId(world.Topology.Parameters,id);
            if(!accepted.IsKnownConstructionSite(owner,edge,node)||
                !world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.All(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.Land))continue;
            var p=projects.SingleOrDefault(p=>p.GeneratorId==0UL&&p.Edge==edge);
            if(p is {Activated:false}&&p.Owner==owner)choices.Add(new(null,edge,null,null,false));
            else if(p is null&&canFund)choices.Add(new(null,edge,null,null,true));
        }
        return choices.AsReadOnly();
    }

    internal (IReadOnlyList<SuefElectricalFundingOrder> Funding,IReadOnlyList<SuefElectricalWorkOrder> Work)
        PreparePlayerElectricalConstruction(CivilizationId owner,PhysicalWorkerId worker,
            SuefPlayerElectricalChoice choice,ulong money)
        =>PreparePlayerElectricalConstructionCore(_accepted,_provider,Close.Physical.ElectricalInstallation,owner,worker,choice,money);

    internal static (IReadOnlyList<SuefElectricalFundingOrder> Funding,IReadOnlyList<SuefElectricalWorkOrder> Work)
        PreparePlayerElectricalConstructionCore(WorldState.SuefGenesisExploration accepted,SuefRecomposedCalendarProvider provider,
            FoundationElectricalInstallation? installation,CivilizationId owner,PhysicalWorkerId worker,
            SuefPlayerElectricalChoice choice,ulong money)
    {
        if(!ReadPlayerElectricalChoicesCore(accepted,provider,owner,worker).Contains(choice)||choice.NewFunding!=(money>0UL)||
            (money>0UL&&accepted.Current.Treasury.Get(owner).CashScaled<GlobalArenaMoneyScale.FromMoneyMicro(money)))
            throw new ArgumentException("Require an available own local project and affordable funding only for a new project.");
        var generator=choice.GeneratorId;
        if(choice.NewFunding&&choice.Node.HasValue)
            generator=checked(accepted.Current.Treasury.SuefElectricalProjects.Select(p=>p.GeneratorId).DefaultIfEmpty(0UL).Max()+1UL);
        var funding=choice.NewFunding?new[]{new SuefElectricalFundingOrder(owner,choice.Node,choice.Edge,choice.Family,money)}:
            Array.Empty<SuefElectricalFundingOrder>();
        // The exact reservation contract checks actual funding, work quote,
        // and representable line sizing on a private fork, not the live state.
        if(funding.Length!=0)
            _=SuefElectricalConstructionCalendar.ReserveRecomposed(accepted.Fork(),provider,installation,funding);
        return (Array.AsReadOnly(funding),Array.AsReadOnly(new[]{new SuefElectricalWorkOrder(worker,generator,generator.HasValue?null:choice.Edge)}));
    }

    internal IReadOnlyList<PhysicalTacticalTileId> ReadPlayerMoveChoices(CivilizationId owner,PhysicalWorkerId worker)
        =>ReadPlayerMoveChoicesCore(_accepted,owner,worker);

    internal static IReadOnlyList<PhysicalTacticalTileId> ReadPlayerMoveChoicesCore(WorldState.SuefGenesisExploration accepted,
        CivilizationId owner,PhysicalWorkerId worker)
    {
        var row=accepted.Current.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(row?.TacticalTileId is not { } origin||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)||
            accepted.Current.EdgeTravels.Pending.Any(p=>p.Worker==worker))
            return Array.Empty<PhysicalTacticalTileId>();
        var targets=accepted.KnownLand(owner).Crossings.Where(c=>c.A==origin||c.B==origin)
            .Select(c=>c.A==origin?c.B:c.A).Distinct().OrderBy(n=>n.FineStrategicCellId.Value);
        var valid=new List<PhysicalTacticalTileId>();
        foreach(var target in targets)
        {
            try{accepted.RequireKnownTimedEdge(new(owner,worker,origin,target));}
            catch(ArgumentException){continue;}
            valid.Add(target);
        }
        return valid.AsReadOnly();
    }
}
