using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Exact realized maintenance of the verified native market.
/// Shares are rational accounting, not extra allocations or cash debits.
/// Bank identity is independent of the transverse ground crossing.</summary>
internal static class SuefRealizedMaintenance
{
    internal sealed record Asset(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item,
        PhysicalWorkerId? Worker,FoundationProductiveTarget? Target,PhysicalTacticalEdgeId? Edge,
        StrategicCellId? RiverBank,ulong DemandMicro,SuefIndustrialFamily? Industry=null,MilitaryUnitId? MilitaryUnit=null,ulong? FuelGeneratorId=null,(ulong GeneratorId,PhysicalTacticalEdgeId? Edge)? ElectricalCapital=null);
    internal sealed record Share(Asset Asset,ulong Denominator,BigInteger MaintainedNumerator,
        BigInteger UnmetNumerator,BigInteger BurdenNumerator);
    internal sealed record Bucket(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item,
        ulong? PriceMicro,FoundationRealizedMaintenanceReading Market,IReadOnlyList<Share> Shares);
    // Shared province boundaries must not duplicate a unit's physical claim.
    internal static IEnumerable<SuefMilitaryUnitDemand> PhysicalMilitaryClaims(IEnumerable<SuefMilitaryUnitDemand> demands)
        =>demands.GroupBy(d=>(d.Unit,d.Owner,d.Node,d.Item)).Select(g=>g.First() with {
            DemandMicro=g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro))});

    internal sealed record Reading(ulong SourceCycle,IReadOnlyList<Bucket> Buckets)
    {
        // Electricity is already billed by the grid close. These shares
        // expose industrial receipt provenance, never another finance debit.
        internal IReadOnlyList<Share> IndustrialElectricityShares {get;init;}=Array.Empty<Share>();
        internal IReadOnlyList<SuefMilitarySeaFreight.Charge> MilitarySeaFreight {get;init;}=Array.Empty<SuefMilitarySeaFreight.Charge>();
    }

    internal static Share[] Attribute(FoundationRealizedMaintenanceReading market,IEnumerable<Asset> assets)
    {
        // The common one-claim bucket needs neither duplicate grouping
        // nor a sequence of independent sums. Same rational witness.
        var rows=assets as Asset[]??assets.ToArray();
        if(rows.Length!=1)return AttributeGeneral(market,rows);
        var asset=rows[0];
        if(InvalidAsset(asset)||asset.DemandMicro!=market.DemandMicro)
            throw new InvalidOperationException("Invalid SUEF maintenance demand attribution.");
        RequireMarket(market);
        // Demand equals this single denominator. With the market identities
        // verified, all four conservation identities follow by multiplication.
        return new[]{CreateShare(market,asset)};
    }

    private static bool InvalidAsset(Asset a)=>a.DemandMicro==0UL ||
        (a.Worker.HasValue?1:0)+(a.Target.HasValue?1:0)+(a.Edge.HasValue?1:0)+(a.Industry.HasValue?1:0)+(a.MilitaryUnit.HasValue?1:0)+(a.FuelGeneratorId.HasValue?1:0)+(a.ElectricalCapital.HasValue?1:0)!=1 ||
        a.FuelGeneratorId==0UL ||
        (a.Industry is { } family && !Enum.IsDefined(family)) ||
        (a.RiverBank.HasValue && (!a.Edge.HasValue || a.RiverBank.Value!=a.Node.FineStrategicCellId));

    private static void RequireMarket(FoundationRealizedMaintenanceReading market)
    {
        if(market.MaintainedMicro!=Math.Min(market.DemandMicro,market.ReceivedMicro) ||
            (BigInteger)market.MaintainedMicro+market.UnmetMicro!=market.DemandMicro ||
            (BigInteger)market.MaintainedMicro+market.ExcessMicro!=market.ReceivedMicro ||
            market.BurdenScaled.Sign<0 || (market.MaintainedMicro==0UL&&!market.BurdenScaled.IsZero))
            throw new InvalidOperationException("Invalid realized maintenance quantities.");
    }

    private static Share CreateShare(FoundationRealizedMaintenanceReading market,Asset a)
        =>new(a,market.DemandMicro,(BigInteger)a.DemandMicro*market.MaintainedMicro,
            (BigInteger)a.DemandMicro*market.UnmetMicro,a.DemandMicro*market.BurdenScaled);

    // Retain the general exact reader for mixed assets and matched tests.
    internal static Share[] AttributeGeneral(FoundationRealizedMaintenanceReading market,Asset[] rows)
    {
        if(rows.Any(InvalidAsset) ||
            rows.Select(a=>(a.Worker,a.Target,a.Edge,a.RiverBank,a.Industry,a.MilitaryUnit,a.FuelGeneratorId,a.ElectricalCapital)).Distinct().Count()!=rows.Length ||
            rows.Select(a=>(a.Owner,a.Node,a.Item)).Distinct().Count()>1 ||
            rows.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.DemandMicro)!=market.DemandMicro)
            throw new InvalidOperationException("Invalid SUEF maintenance demand attribution.");
        RequireMarket(market);
        var shares=rows.Select(a=>CreateShare(market,a)).ToArray();
        BigInteger d=market.DemandMicro;
        if(shares.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.MaintainedNumerator)!=d*market.MaintainedMicro ||
            shares.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.UnmetNumerator)!=d*market.UnmetMicro ||
            shares.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.BurdenNumerator)!=d*market.BurdenScaled ||
            shares.Any(a=>a.MaintainedNumerator+a.UnmetNumerator!=d*a.Asset.DemandMicro))
            throw new InvalidOperationException("Maintenance shares do not conserve the bucket.");
        return shares;
    }

    private static List<Bucket> ReadBuckets(
        Dictionary<(CivilizationId,PhysicalTacticalTileId,CommodityId),Asset[]> contributions,
        IReadOnlyList<FoundationPhysicalEconomicAccountingLine> lines,
        IReadOnlyList<FoundationPhysicalCommodityDemandLine> demand)
        =>ReadBucketsFromReceipts(contributions,lines.Select(l=>(l.Buyer,l.BuyerTile,l.Commodity,l.GoodsMicro,
            l.MarketPriceMicroPerWholeGood)),demand);

    private static List<Bucket> ReadBucketsFromReceipts(
        Dictionary<(CivilizationId,PhysicalTacticalTileId,CommodityId),Asset[]> contributions,
        IEnumerable<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro,ulong PriceMicro)> lines,
        IReadOnlyList<FoundationPhysicalCommodityDemandLine> demand)
    {
        var receipts=lines.GroupBy(l=>(l.Buyer,l.BuyerTile,l.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)));
        var prices=lines.GroupBy(l=>(l.BuyerTile,l.Commodity)).ToDictionary(g=>g.Key,g=>
            g.Select(l=>l.PriceMicro).Distinct().Single());
        var buckets=new List<Bucket>();
        foreach(var d in demand)
        {
            var key=(d.Owner,d.Tile,d.Commodity);
            if(!contributions.Remove(key,out var assets))
                throw new InvalidOperationException("Settled maintenance lacks actual demand provenance.");
            receipts.Remove(key,out ulong received);
            ulong? price=prices.TryGetValue((d.Tile,d.Commodity),out ulong observed)?observed:null;
            var market=FoundationRealizedMaintenance.Evaluate(d.DemandMicro,received,price);
            buckets.Add(new(d.Owner,d.Tile,d.Commodity,price,market,Array.AsReadOnly(Attribute(market,assets))));
        }
        if(contributions.Count!=0 || receipts.Count!=0)
            throw new InvalidOperationException("Maintenance provenance or receipts outside settled market.");
        return buckets;
    }

    internal static Reading ReadRecomposed(SuefRecomposedEconomicClose verified)
        =>ReadRecomposedFromReceipts(verified.Physical,verified.Economic.Ordinal,
            verified.Economic.Result.Accounting.Lines.Select(l=>(l.Buyer,l.BuyerTile,l.Commodity,l.GoodsMicro,
                l.MarketPriceMicroPerWholeGood)),verified.Electrical);

    // Same asset provenance and rational shares for both economic backends.
    // No fabricated seller/buyer pairs, no provincial maintenance average.
    internal static Reading ReadRecomposedFromReceipts(SuefPhysicalCalendar physical,ulong ordinal,
        IEnumerable<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro,ulong PriceMicro)> receipts,
        SuefElectricalTurn? grid)
    {
        var workers=physical.Calendar.Presence.WorkerDemandContributions??
            throw new InvalidOperationException("Missing worker demand provenance.");
        var installed=physical.InstalledDemand??
            throw new InvalidOperationException("Missing installed demand provenance.");
        var contributions=workers.Where(w=>w.DemandMicro>0UL).Select(w=>
            new Asset(w.Owner,w.Node,w.Commodity,w.Worker,null,null,null,w.DemandMicro))
            .Concat(installed.Contributions.Where(a=>a.DemandMicro>0UL).Select(a=>
                new Asset(a.Owner,a.Node,a.Commodity,null,a.Target,a.Edge,a.RiverBank,a.DemandMicro)))
            .Concat((physical.IndustrialDemand?.Contributions??Array.Empty<SuefIndustrialMaintenancePolicy.Contribution>())
                .Where(a=>a.DemandMicro>0UL && a.Item!=FoundationElectricityCommodity.Item)
                .Select(a=>new Asset(a.Owner,a.Node,a.Item,null,null,null,null,a.DemandMicro,a.Family)))
            .Concat(physical.ElectricalFuelDemand).Concat(physical.ElectricalMaintenanceDemand)
            .GroupBy(a=>(a.Owner,a.Node,a.Item)).ToDictionary(g=>g.Key,g=>g.ToArray());
        return new(ordinal,ReadBucketsFromReceipts(contributions,receipts,
            physical.Market.DemandByCivilization).AsReadOnly())
        {IndustrialElectricityShares=ReadIndustrialElectricity(physical.IndustrialDemand,grid).AsReadOnly()};
    }

    private static List<Share> ReadIndustrialElectricity(SuefIndustrialMaintenancePolicy.Reading? demand,SuefElectricalTurn? grid)
    {
        var electricity=new List<Share>();
        if(demand is {Electricity.Count:>0} industry)
        {
            var receiptsBySite=(grid??throw new InvalidOperationException("Missing industrial grid close."))
                .Close.Receipts.ToDictionary(r=>r.Demand.Demand.Site);
            foreach(var group in industry.Contributions.Where(a=>a.Item==FoundationElectricityCommodity.Item && a.DemandMicro>0UL)
                .GroupBy(a=>new FoundationElectricalEndpoint(a.Owner,a.Node)))
            {
                if(!receiptsBySite.TryGetValue(group.Key,out var receipt))
                    throw new InvalidOperationException("Industrial electricity demand missing from grid close.");
                ulong total=receipt.Maintenance.DemandMicro;
                if(total==0UL || group.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.DemandMicro)>total)
                    throw new InvalidOperationException("Industrial electricity exceeds verified grid demand.");
                foreach(var a in group)
                    electricity.Add(new(new Asset(a.Owner,a.Node,a.Item,null,null,null,null,a.DemandMicro,a.Family),total,
                        (BigInteger)a.DemandMicro*receipt.Maintenance.MaintainedMicro,
                        (BigInteger)a.DemandMicro*receipt.Maintenance.UnmetMicro,
                        a.DemandMicro*receipt.Maintenance.BurdenScaled));
            }
        }
        return electricity;
    }

    internal static Reading Read(SuefTimedEconomicClose verified)
    {
        var physical=verified.Physical;
        var witness=verified.Witness;
        var workers=physical.Calendar.Presence.WorkerDemandContributions??
            throw new InvalidOperationException("Missing worker demand provenance.");
        var installed=physical.InstalledDemand??
            throw new InvalidOperationException("Missing installed demand provenance.");
        var contributions=workers.Where(w=>w.DemandMicro>0UL).Select(w=>
            new Asset(w.Owner,w.Node,w.Commodity,w.Worker,null,null,null,w.DemandMicro))
            .Concat(installed.Contributions.Where(a=>a.DemandMicro>0UL).Select(a=>
                new Asset(a.Owner,a.Node,a.Commodity,null,a.Target,a.Edge,a.RiverBank,a.DemandMicro)))
            .Concat((physical.IndustrialDemand?.Contributions??Array.Empty<SuefIndustrialMaintenancePolicy.Contribution>())
                .Where(a=>a.DemandMicro>0UL && a.Item!=FoundationElectricityCommodity.Item)
                .Select(a=>new Asset(a.Owner,a.Node,a.Item,null,null,null,null,a.DemandMicro,a.Family)))
            .Concat(PhysicalMilitaryClaims(physical.MilitaryProcurement).Where(a=>a.Item!=FoundationElectricityCommodity.Item)
                .Select(a=>new Asset(a.Owner,a.Node,a.Item,null,null,null,null,a.DemandMicro,MilitaryUnit:a.Unit)))
            .GroupBy(a=>(a.Owner,a.Node,a.Item)).ToDictionary(g=>g.Key,g=>g.ToArray());
        var buckets=ReadBuckets(contributions,witness.Lines,witness.Demand);
        var electricity=ReadIndustrialElectricity(physical.IndustrialDemand,witness.Electrical);
        if(physical.MilitaryProcurement.Any(a=>a.Item==FoundationElectricityCommodity.Item))
        {
            var grid=(witness.Electrical??throw new InvalidOperationException("Missing military grid close."))
                .Close.Receipts.ToDictionary(r=>r.Demand.Demand.Site);
            foreach(var a in PhysicalMilitaryClaims(physical.MilitaryProcurement).Where(a=>a.Item==FoundationElectricityCommodity.Item))
            {
                var r=grid[new FoundationElectricalEndpoint(a.Owner,a.Node)].Maintenance;
                if(r.DemandMicro<a.DemandMicro)throw new InvalidOperationException("Military power claim exceeds grid demand.");
                electricity.Add(new(new Asset(a.Owner,a.Node,a.Item,null,null,null,null,a.DemandMicro,MilitaryUnit:a.Unit),
                    r.DemandMicro,(BigInteger)a.DemandMicro*r.MaintainedMicro,
                    (BigInteger)a.DemandMicro*r.UnmetMicro,a.DemandMicro*r.BurdenScaled));
            }
        }
        return new(verified.Economic.Ordinal,buckets.AsReadOnly()){IndustrialElectricityShares=electricity.AsReadOnly(),MilitarySeaFreight=SuefMilitarySeaFreight.Read(verified,buckets)};
    }
}
