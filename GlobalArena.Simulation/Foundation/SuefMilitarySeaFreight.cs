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
        ulong RateHalfMicro,BigInteger BurdenScaled);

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

    internal static IReadOnlyList<Charge> Read(SuefTimedEconomicClose verified,
        IEnumerable<SuefRealizedMaintenance.Bucket> buckets)
    {
        var provider=verified.EffectiveProvider;
        if(provider.MilitaryUnits?.Supply?.SettleSeaFreight!=true)return Array.Empty<Charge>();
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