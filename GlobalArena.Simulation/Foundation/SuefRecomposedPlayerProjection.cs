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
        var state=State;
        var view=SuefVisibilitySnapshot.BuildRecomposed(this,_provider.World).For(owner);
        var known=view.KnownByScouts.ToHashSet();var units=view.UnitVisible.ToHashSet();
        var trade=view.CommercialVisible.ToHashSet();
        var residents=state.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        var pending=state.EdgeTravels.Pending.Where(p=>p.Owner==owner).ToDictionary(p=>p.Worker);
        var primary=_provider.Primary;
        var presence=ProvincePresence;
        // Learned names persist even after sight is lost, but only on
        // already disclosed tiles. They cannot disclose geography by themselves.
        string? ProvinceName(PhysicalTacticalTileId tile)
            =>presence is null?null:
                LearnedProvinceNames.Read(owner,presence.ProvinceOf(tile),presence.Assignment);
        var ownObservations=state.SuefExploration!.Observations.Where(o=>o.Owner==owner)
            .ToDictionary(o=>o.Worker);
        ulong seed=_provider.World.Donor.PhysicalIdentity.Seed;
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
            .Select(n=>new SuefPlayerTile(n,_provider.World.Soil[checked((int)n.FineStrategicCellId.Value-1)].Terrain,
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
            ProvincialSales=presence is null?Array.Empty<SuefProvincialSale>():
                SuefProvincialCommerce.Project(owner,Close.Economic.Result.Market.Sales,Close.Economic.Policy.Cargo,
                    tiles.Select(t=>t.Tile).ToHashSet(),presence.ProvinceOf),
            OwnCapital=SuefPlayerSession.ReadOwnCapital(state,owner),
            OwnIndustrialProjects=SuefPlayerSession.ReadOwnIndustrialProjects(state.Treasury,owner),
            OwnElectricalProjects=SuefPlayerSession.ReadOwnElectricalProjects(state.Treasury,owner),
            OwnGroundProjects=Array.AsReadOnly(state.Constructions.Projects.Where(p=>p.Investor==owner).ToArray()),
            OwnProductiveProjects=Array.AsReadOnly(state.ProductiveInfrastructure.Projects.Where(p=>p.Investor==owner).ToArray())
        };
        // Quote only within actual opening cash. Null is unaffordable or
        // disabled, not a capped price; no lottery or market preview.
        var price=_provider.PurchasedGrowth is { } growth&&state.PurchasedDemography.IsInitialized?
            growth.QuoteBatchWithinBudget(state.PurchasedDemography.Get(owner),1UL,
                BigInteger.Max(BigInteger.Zero,cash)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro):null;
        bool canBuy=price.HasValue&&SuefPurchasedGrowthAdmission.EligibleParentsRecomposed(state,_provider.World,owner).Length!=0;
        return new(Hash,snapshot,price,canBuy);
    }

    internal IReadOnlyList<PhysicalTacticalTileId> ReadPlayerMoveChoices(CivilizationId owner,PhysicalWorkerId worker)
    {
        var row=State.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(row?.TacticalTileId is not { } origin||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)||
            State.EdgeTravels.Pending.Any(p=>p.Worker==worker))
            return Array.Empty<PhysicalTacticalTileId>();
        var targets=_accepted.KnownLand(owner).Crossings.Where(c=>c.A==origin||c.B==origin)
            .Select(c=>c.A==origin?c.B:c.A).Distinct().OrderBy(n=>n.FineStrategicCellId.Value);
        var valid=new List<PhysicalTacticalTileId>();
        foreach(var target in targets)
        {
            try{_accepted.RequireKnownTimedEdge(new(owner,worker,origin,target));}
            catch(ArgumentException){continue;}
            valid.Add(target);
        }
        return valid.AsReadOnly();
    }
}
