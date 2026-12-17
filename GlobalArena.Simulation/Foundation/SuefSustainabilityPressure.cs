using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Read-only physical and financial insufficiency from the same
/// verified close. No cross-commodity weights, cash debit or loss law.</summary>
internal static class SuefSustainabilityPressure
{
    internal sealed record AssetKey(CivilizationId Owner,PhysicalWorkerId? Worker,
        FoundationProductiveTarget? Target,PhysicalTacticalEdgeId? Edge,StrategicCellId? RiverBank,
        PhysicalTacticalTileId? IndustrialNode=null,SuefIndustrialFamily? Industry=null,MilitaryUnitId? MilitaryUnit=null);
    // Same-good aggregation across actual presence nodes or edge endpoints.
    // Fulfilled and unmet have the same exact denominator; no rounding.
    internal sealed record Material(AssetKey Asset,CommodityId Item,BigInteger DemandMicro,
        BigInteger FulfilledNumerator,BigInteger UnmetNumerator,BigInteger Denominator);
    internal sealed record Finance(CivilizationId Owner,BigInteger CashBeforeCreditScaled,
        BigInteger CreditScaled,BigInteger ReservedGrowthScaled,BigInteger BurdenScaled,
        BigInteger AvailableScaled,BigInteger OperatingResultScaled,BigInteger CoveredScaled,
        BigInteger RemainingScaled,BigInteger UncoveredScaled)
    {
        // Signed actual balance if the entire realized burden is booked.
        internal BigInteger NetBalanceScaled=>AvailableScaled-BurdenScaled;
    }
    internal sealed record Reading(ulong SourceCycle,IReadOnlyList<Material> Materials,
        IReadOnlyList<Finance> Finances);

    internal static Finance EvaluateFinance(CivilizationId owner,BigInteger cash,BigInteger credit,
        BigInteger growth,BigInteger burden)
    {
        if(!owner.IsValid || credit.Sign<0 || growth.Sign<0 ||
            growth>BigInteger.Max(BigInteger.Zero,cash) || burden.Sign<0)
            throw new ArgumentException("Maintenance finance requires actual nonnegative amounts and reserved pre-sale growth.");
        var available=cash-growth+credit;
        var covered=BigInteger.Min(BigInteger.Max(BigInteger.Zero,available),burden);
        var remaining=BigInteger.Max(BigInteger.Zero,available-covered);
        var uncovered=burden-covered;
        return new(owner,cash,credit,growth,burden,available,credit-burden,
            covered,remaining,uncovered);
    }

    internal static Material[] ReadMaterials(IEnumerable<SuefRealizedMaintenance.Share> shares,
        IReadOnlyDictionary<MilitaryUnitId,SuefMilitarySupplyPolicy.Delivery>? supply=null,bool temporalSupply=false)
    {
        var result=new List<Material>();
        foreach(var group in shares.GroupBy(s=>(Asset:new AssetKey(s.Asset.Owner,s.Asset.Worker,
            s.Asset.Target,s.Asset.Edge,s.Asset.RiverBank,s.Asset.Industry.HasValue?s.Asset.Node:null,s.Asset.Industry,s.Asset.MilitaryUnit),s.Asset.Item))
            .OrderBy(g=>g.Key.Asset.Owner.Value).ThenBy(g=>g.Key.Asset.Worker?.Value??0UL)
            .ThenBy(g=>g.Key.Asset.Target?.Node.FineStrategicCellId.Value??0UL)
            .ThenBy(g=>g.Key.Asset.Target?.Activity).ThenBy(g=>g.Key.Asset.Target?.Mineral)
            .ThenBy(g=>g.Key.Asset.Edge?.FineStrategicEdgeId.Value??0UL)
            .ThenBy(g=>g.Key.Asset.RiverBank?.Value??0UL).ThenBy(g=>g.Key.Asset.IndustrialNode?.FineStrategicCellId.Value??0UL)
            .ThenBy(g=>g.Key.Asset.Industry).ThenBy(g=>g.Key.Asset.MilitaryUnit?.Value??0UL).ThenBy(g=>g.Key.Item.Value))
        {
            BigInteger need=BigInteger.Zero,n=BigInteger.Zero,d=BigInteger.One;
            var nodes=new HashSet<PhysicalTacticalTileId>();
            foreach(var share in group)
            {
                if(share.Denominator==0UL || share.Asset.DemandMicro==0UL ||
                    (!nodes.Add(share.Asset.Node) && !(temporalSupply && share.Asset.MilitaryUnit.HasValue)) || share.MaintainedNumerator.Sign<0 ||
                    share.UnmetNumerator.Sign<0 ||
                    share.MaintainedNumerator+share.UnmetNumerator!=(BigInteger)share.Asset.DemandMicro*share.Denominator)
                    throw new InvalidOperationException("Invalid same-good maintenance share.");
                need+=share.Asset.DemandMicro;
                // Only the remote anchor share needs last-leg delivery. A
                // landed unit's destination share is already local. Keep
                // procurement and its financial debit intact.
                uint fraction=share.Asset.MilitaryUnit is { } id && supply is not null &&
                    supply.TryGetValue(id,out var delivery) && delivery.Anchor==share.Asset.Node
                    ?delivery.FractionMicro:SuefMilitarySupplyPolicy.Scale;
                BigInteger delivered=share.MaintainedNumerator;
                BigInteger denominator=share.Denominator;
                if(fraction!=SuefMilitarySupplyPolicy.Scale)
                {
                    delivered*=fraction;
                    denominator*=SuefMilitarySupplyPolicy.Scale;
                }
                n=n*denominator+delivered*d;
                d*=denominator;
                var gcd=BigInteger.GreatestCommonDivisor(n,d);
                n/=gcd; d/=gcd;
            }
            // Normalize by this asset's actual demand for this one good.
            d*=need;
            var reduce=BigInteger.GreatestCommonDivisor(n,d);
            n/=reduce; d/=reduce;
            result.Add(new(group.Key.Asset,group.Key.Item,need,n,d-n,d));
        }
        return result.ToArray();
    }

    internal static Reading Read(SuefTimedEconomicClose verified,WorldState published,
        SuefRealizedMaintenance.Reading maintenance)
    {
        var ending=verified.Physical.Ending;
        if(maintenance.SourceCycle!=verified.Economic.Ordinal ||
            published.Revision!=maintenance.SourceCycle ||
            published.Treasury.LastSettledEconomicCycleOrdinal!=maintenance.SourceCycle)
            throw new InvalidOperationException("Sustainability evidence requires the matching accepted cycle.");
        var burdens=maintenance.Buckets.GroupBy(b=>b.Owner).ToDictionary(g=>g.Key,
            g=>g.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled));
        var seaFreight=maintenance.MilitarySeaFreight.GroupBy(r=>r.Owner).ToDictionary(g=>g.Key,
            g=>g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.BurdenScaled));
        var growth=verified.Witness.GrowthReservations.ToDictionary(r=>r.Owner,
            r=>r.MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        var finances=new List<Finance>();
        foreach(var account in verified.Witness.Accounts.OrderBy(a=>a.Civilization.Value))
        {
            var owner=account.Civilization;
            // The first SUEF close creates an explicitly zero opening
            // treasury. Later cash already excludes time-zero funding.
            if(!ending.Treasury.IsInitialized && ending.Revision!=0UL)
                throw new InvalidOperationException("Missing pre-credit treasury.");
            var cash=ending.Treasury.IsInitialized?ending.Treasury.Get(owner).CashScaled:BigInteger.Zero;
            var credit=account.SellerNetScaled+account.RevenueTaxScaled+account.TollIncomeScaled;
            var burden=burdens.GetValueOrDefault(owner)+seaFreight.GetValueOrDefault(owner);
            if(verified.Witness.Electrical is { } electrical)
            {
                var finance=electrical.Close.Finances.Single(f=>f.Owner==owner);
                credit+=finance.CreditScaled;burden+=finance.BurdenScaled;
                if(owner==electrical.Owner)cash-=GlobalArenaMoneyScale.FromMoneyMicro(electrical.FundedMoneyMicro);
            }
            var row=EvaluateFinance(owner,cash,credit,growth.GetValueOrDefault(owner),burden);
            if(row.AvailableScaled!=published.Treasury.Get(owner).CashScaled ||
                row.RemainingScaled+row.CoveredScaled!=BigInteger.Max(BigInteger.Zero,row.AvailableScaled) ||
                row.CoveredScaled+row.UncoveredScaled!=row.BurdenScaled)
                throw new InvalidOperationException("Sustainability shadow must reconcile existing cash and burden.");
            finances.Add(row);
        }
        var catalogue=verified.EffectiveProvider.MilitaryUnits;
        var supply=catalogue?.Supply is {NativeProcurement:false} legacy
            ?legacy.Project(verified.Physical.Beginning,verified.EffectiveProvider.Geography,catalogue):null;
        var shares=maintenance.Buckets.SelectMany(b=>b.Shares).Concat(maintenance.IndustrialElectricityShares);
        // Unreachable needs are real physical insufficiency, not market
        // claims or billed receipts. Include them only in integrity evidence.
        var unreachable=SuefRealizedMaintenance.PhysicalMilitaryClaims(verified.Physical.UnreachableMilitaryDemand)
            .Select(d=>new SuefRealizedMaintenance.Share(new SuefRealizedMaintenance.Asset(d.Owner,d.Node,d.Item,
                null,null,null,null,d.DemandMicro,MilitaryUnit:d.Unit),1UL,BigInteger.Zero,d.DemandMicro,BigInteger.Zero));
        return new(maintenance.SourceCycle,
            Array.AsReadOnly(ReadMaterials(shares.Concat(unreachable),supply,catalogue?.Supply?.TemporalSupply==true)),finances.AsReadOnly());
    }
}
