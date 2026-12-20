using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A military consignment starts at its actual opening supply port. The
// civilian delivery ends there; this separate cost covers only the next leg.
internal static class SuefMilitarySeaFreight
{
    internal sealed record Charge(MilitaryUnitId Unit,CivilizationId Owner,
        PhysicalTacticalTileId Anchor,CommodityId Item,ulong GoodsMicro,ulong CargoMicro,
        ulong RateHalfMicro,BigInteger BurdenScaled,SuefMilitarySupplyPolicy.SeaPath? Path=null,
        SuefMilitaryAquaticSupplyRoute? AquaticRoute=null);

    internal static ulong RateHalfMicro(ulong departureRate,ulong seaRate,uint hops,ulong autonomy,
        ulong capability,FoundationMaritimeAutonomyLaw law)
    {
        if(hops==0U || departureRate==0UL)throw new ArgumentException("Sea delivery must leave an operational port.");
        // The first hop is the land/water transfer. Subsequent hops are
        // full sea edges in the existing half-edge autonomy convention.
        return checked(2UL*departureRate+FoundationMaritimeAutonomyPreview.Quote(
            seaRate,2UL*(hops-1U),autonomy,capability,law));
    }

    internal static ulong ReceivedGoods(ulong requested,SuefRealizedMaintenance.Share share)
    {
        if(requested>share.Asset.DemandMicro || share.Asset.DemandMicro==0UL || share.Denominator==0UL ||
            share.MaintainedNumerator.Sign<0 || share.MaintainedNumerator>(BigInteger)share.Denominator*share.Asset.DemandMicro)
            throw new InvalidOperationException("Remote cargo exceeds actual maintenance claim.");
        return checked((ulong)(share.MaintainedNumerator*requested/((BigInteger)share.Denominator*share.Asset.DemandMicro)));
    }

    internal static BigInteger Burden(ulong cargoMicro,ulong rateHalfMicro)
        =>(BigInteger)cargoMicro*rateHalfMicro*(FoundationPhysicalEconomicAccountingProposal.BasisPoints/2U);

    // Same proportional maintenance receipt as the later publication,
    // calculated before the single shared history close (no second market).
    internal static IReadOnlyList<Charge> ReadShared(SuefAquaticResourceScope.Shared.Opening opening,
        FoundationPhysicalCommodityMarketInputs market,FoundationPhysicalEconomicAccountingProposal accounting,
        SuefBoundNaturalLogistics provider,SuefEconomicCyclePolicy policy,
        IReadOnlyList<SuefMilitarySupplyPolicy.LastLegClaim> claims)
    {
        var rows=claims.Where(r=>!r.Air).ToArray();
        if(rows.Length==0)return Array.Empty<Charge>();
        var demand=market.DemandByCivilization.ToDictionary(d=>(d.Owner,d.Tile,d.Commodity),d=>d.DemandMicro);
        var receipts=accounting.Lines.GroupBy(l=>(l.Buyer,l.BuyerTile,l.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)));
        var priorQuotes=opening.Prior?.Quotes.ToDictionary(q=>q.Profile.Resource);
        var result=new List<Charge>();
        // Multiple presence slices may share a procurement bucket. Their
        // combined requested goods must never exceed the actual market claim.
        foreach(var bucket in rows.GroupBy(r=>(r.Need.Owner,r.Need.Node,r.Need.Item)))
            if(!demand.TryGetValue(bucket.Key,out ulong totalDemand)||
                bucket.Aggregate(0UL,(sum,r)=>checked(sum+r.Need.DemandMicro))>totalDemand)
                throw new InvalidOperationException("Remote claims exceed opening demand.");
        foreach(var group in rows.GroupBy(r=>(r.Need.Unit,r.Need.Owner,r.Need.Node,r.Need.Item,r.Hops,r.Port,r.Path,r.AquaticRoute)))
        {
            var key=group.Key;
            var bucket=(key.Owner,key.Node,key.Item);
            var total=demand[bucket];
            var requested=group.Aggregate(0UL,(sum,r)=>checked(sum+r.Need.DemandMicro));
            if(total==0UL || requested>total)throw new InvalidOperationException("Invalid admitted remote claim.");
            var goods=checked((ulong)((BigInteger)requested*Math.Min(total,receipts.GetValueOrDefault(bucket))/total));
            if(goods==0UL)continue;
            var cargo=policy.Cargo.CargoMicro(key.Item,goods);
            if(key.AquaticRoute is { } aquatic)
            {
                if(key.Port is not null||key.Path is not null||
                    group.Any(r=>r.Need.Remote is not {Air:false} remote||remote.Position!=aquatic.Destination)||
                    aquatic.Origin.Land!=key.Node.FineStrategicCellId||
                    key.Hops!=checked((uint)aquatic.AquaticWitness.Count+1U))
                    throw new InvalidOperationException("Aquatic receipt does not match admitted remote claim.");
                ulong aquaticRate=aquatic.TotalHalfMicro;
                result.Add(new(key.Unit,key.Owner,key.Node,key.Item,goods,cargo,aquaticRate,
                    Burden(cargo,aquaticRate),AquaticRoute:aquatic));
                continue;
            }
            var port=key.Port??throw new InvalidOperationException("Missing opening port.");
            var path=key.Path??throw new InvalidOperationException("Missing opening sea path.");
            if(path.Water.Count!=key.Hops)throw new InvalidOperationException("Sea distance and path disagree.");
            var capability=FoundationMaritimeAutonomyPreview.Capability(port.Capital,
                provider.Policy.Construction.CoastBaseCostMoneyMicro);
            var free=checked(2UL*provider.MilitaryDepartureRate(port.Edge,port.Capital));
            var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                key.Node.FineStrategicCellId.Value,path.Water[0].FineStrategicCellId.Value);
            var portMemory=FoundationUniversalUseConsolidationPreview.Finite(resource);
            ulong departure=PriceMemory(opening,portMemory,free);
            if(priorQuotes is not null && priorQuotes.TryGetValue(resource,out var quote))
                departure=checked(departure+quote.ForwardNextSurchargeHalfMicro);
            var rate=checked(departure+FoundationMaritimeAutonomyPreview.Quote(provider.Policy.SeaRate,
                2UL*(key.Hops-1U),policy.ReferenceAutonomyHalfEdges,capability,policy.AutonomyLaw));
            ulong seaFree=checked(2UL*provider.Policy.SeaRate);
            foreach(var memory in SeaKeys(path))
                rate=checked(rate+PriceMemory(opening,memory,seaFree)-seaFree);
            result.Add(new(key.Unit,key.Owner,key.Node,key.Item,goods,cargo,rate,Burden(cargo,rate),path));
        }
        return Array.AsReadOnly(result.ToArray());
    }

    internal static IEnumerable<FoundationUseConsolidationKey> SeaKeys(SuefMilitarySupplyPolicy.SeaPath path)
    {
        for(int i=1;i<path.Water.Count;i++)
            yield return FoundationUniversalUseConsolidationPreview.Sea(
                FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(path.Water[i-1].FineStrategicCellId)),
                FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(path.Water[i].FineStrategicCellId)));
    }

    internal static ulong PriceMemory(SuefAquaticResourceScope.Shared.Opening opening,
        FoundationUseConsolidationKey key,ulong free)
        =>FoundationUniversalUseConsolidationPreview.Quote(key.Kind,free,opening.Penalty,
            opening.Prior?.Memory.GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale)
                ??FoundationGroundUseConsolidationPreview.ShareScale);

    internal static IReadOnlyList<Charge> Read(SuefTimedEconomicClose verified,
        IEnumerable<SuefRealizedMaintenance.Bucket> buckets)
    {
        var provider=verified.EffectiveProvider;
        if(provider.MilitaryUnits?.Supply?.SettleSeaFreight!=true)return Array.Empty<Charge>();
        if(provider.MilitaryUnits?.Supply?.SharedSeaHistory==true)return verified.Economic.Result.MilitarySeaFreight;
        var policy=verified.Witness.CyclePolicy;
        var shares=buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.MilitaryUnit.HasValue)
            .ToDictionary(s=>(Unit:s.Asset.MilitaryUnit!.Value,s.Asset.Owner,s.Asset.Node,s.Asset.Item));
        var result=new List<Charge>();
        foreach(var group in verified.Witness.MilitaryLastLeg.Where(r=>!r.Air)
            .GroupBy(r=>(r.Need.Unit,r.Need.Owner,r.Need.Node,r.Need.Item,r.Hops,r.Port)))
        {
            var key=group.Key;
            var port=key.Port??throw new InvalidOperationException("Sea freight lacks an opening launch port.");
            var requested=group.Aggregate(0UL,(sum,r)=>checked(sum+r.Need.DemandMicro));
            var goods=ReceivedGoods(requested,shares[(key.Unit,key.Owner,key.Node,key.Item)]);
            if(goods==0UL)continue;
            var cargo=policy.Cargo.CargoMicro(key.Item,goods);
            var capability=FoundationMaritimeAutonomyPreview.Capability(port.Capital,
                provider.Policy.Construction.CoastBaseCostMoneyMicro);
            var rate=RateHalfMicro(provider.MilitaryDepartureRate(port.Edge,port.Capital),
                provider.Policy.SeaRate,key.Hops,policy.ReferenceAutonomyHalfEdges,capability,policy.AutonomyLaw);
            result.Add(new(key.Unit,key.Owner,key.Node,key.Item,goods,cargo,rate,Burden(cargo,rate)));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}