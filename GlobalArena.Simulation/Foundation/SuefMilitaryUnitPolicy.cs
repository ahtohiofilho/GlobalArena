using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMilitaryUnitNeed(CommodityId Item,ulong PerTurnMicro);
internal sealed record SuefMilitaryUnitDefinition(uint Id,SuefIndustrialFamily Family,ulong PriceMoneyMicro,
    ulong RequiredIndustryMoneyMicro,IReadOnlyList<SuefMilitaryUnitNeed> Needs);
internal sealed record SuefMilitaryPurchaseOrder(CivilizationId Owner,PhysicalTacticalTileId Node,StrategicCellId Province,uint Type);
internal sealed record SuefMilitaryUnitDemand(MilitaryUnitId Unit,CivilizationId Owner,PhysicalTacticalTileId Node,
    StrategicCellId Province,CommodityId Item,ulong DemandMicro);

// Trusted parameterized catalogue. No default game unit, balance, or worker conversion.
internal sealed class SuefMilitaryUnitPolicy
{
    internal IReadOnlyList<SuefMilitaryUnitDefinition> Definitions {get;}
    private readonly IReadOnlyDictionary<uint,SuefMilitaryUnitDefinition> _types;
    internal SuefMilitaryUnitPolicy(IEnumerable<SuefMilitaryUnitDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var rows=definitions.ToArray();
        if(rows.Length==0 || rows.Any(d=>d is null || d.Id==0U || !SuefIndustrialFamilies.IsMilitary(d.Family) ||
            d.PriceMoneyMicro==0UL || d.RequiredIndustryMoneyMicro==0UL || d.Needs is null ||
            d.Needs.Count==0 || d.Needs.Any(n=>n is null || n.Item.Value is <1U or >21U || n.PerTurnMicro==0UL) ||
            d.Needs.Select(n=>n.Item).Distinct().Count()!=d.Needs.Count) ||
            rows.Select(d=>d.Id).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique military definitions and explicit positive acquisition and maintenance parameters.");
        Definitions=Array.AsReadOnly(rows.OrderBy(d=>d.Id).Select(d=>d with {
            Needs=Array.AsReadOnly(d.Needs.OrderBy(n=>n.Item.Value).ToArray())}).ToArray());
        _types=Definitions.ToDictionary(d=>d.Id);
    }

    internal void Purchase(Session fork,WorldState opening,IReadOnlyList<SuefMilitaryPurchaseOrder> orders)
    {
        var capacities=orders.Select(o=>o.Owner).Distinct().ToDictionary(o=>o,o=>SuefMilitaryIndustry.Read(opening.Treasury,o));
        foreach(var o in orders)
        {
            if(!_types.TryGetValue(o.Type,out var type) || !capacities[o.Owner].Any(c=>c.Node==o.Node &&
                c.Family==type.Family && c.SurvivingMoneyMicro>=type.RequiredIndustryMoneyMicro))
                throw new InvalidOperationException("Require matching commissioned opening military industrial capacity.");
            fork.ApplyVerifiedMilitaryPurchase(o.Owner,o.Node,o.Province,type.Id,type.Family,type.PriceMoneyMicro);
        }
    }

    // Opening unit demand retains one physical destination and exactly one
    // administrative province even when the tile belongs to multiple boards.
    // The same immutable opening rows drive native demand and receipt attribution.
    internal IReadOnlyList<SuefMilitaryUnitDemand> Project(WorldState opening)
        =>Array.AsReadOnly(opening.Warfare.Units.Where(u=>u.UnitType!=0U).SelectMany(u=>
        {
            if(!_types.TryGetValue(u.UnitType,out var type) || type.Family!=u.Family)
                throw new InvalidOperationException("Military unit differs from configured catalogue.");
            return type.Needs.Select(n=>new SuefMilitaryUnitDemand(u.Id,u.Owner,u.TacticalTile!.Value,
                u.StrategicCellId,n.Item,n.PerTurnMicro));
        }).ToArray());

    internal static IReadOnlyList<FoundationPhysicalPresenceDemand> MergeCargo(
        IReadOnlyList<FoundationPhysicalPresenceDemand> existing,IReadOnlyList<SuefMilitaryUnitDemand> military)
    {
        if(!military.Any(d=>d.Item!=FoundationElectricityCommodity.Item))return existing;
        return Array.AsReadOnly(existing.Concat(military.Where(d=>d.Item!=FoundationElectricityCommodity.Item)
                .Select(d=>new FoundationPhysicalPresenceDemand(d.Owner,d.Node,d.Item,d.DemandMicro)))
            .GroupBy(d=>(d.Owner,d.Node,d.Commodity))
            .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.Commodity.Value)
            .Select(g=>new FoundationPhysicalPresenceDemand(g.Key.Owner,g.Key.Node,g.Key.Commodity,
                g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)))).ToArray());
    }

    // Food delivery includes any excess under the all-output-sold law.
    // Divide raw crop receipts between the two consumer classes by actual
    // demand at the same owner/node/item. Keep exact integer conservation,
    // then apply the historical within-civilian presence attribution.
    // Fractional remainder belongs to the civilian class unless absent.
    internal static FoundationWorkerFoodIntake[] AttributeCivilianFood(
        IReadOnlyList<PhysicalWorkerRuntimeRecord> census,
        IEnumerable<(PhysicalWorkerId Worker,PhysicalTacticalTileId Node,ulong PresenceMicro)> slices,
        IEnumerable<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro)> deliveries,
        IReadOnlyCollection<CommodityId> foods,Func<CommodityId,ulong> produced,
        IReadOnlyList<FoundationPhysicalCommodityDemandLine> marketDemand,IReadOnlyList<SuefMilitaryUnitDemand> military)
    {
        if(!military.Any(d=>foods.Contains(d.Item)))
            return FoundationSettledFoodIntake.AttributeByPresence(census,slices,deliveries,foods,produced);
        var claims=military.Where(d=>foods.Contains(d.Item)).GroupBy(d=>(d.Owner,d.Node,d.Item))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        var totals=marketDemand.Where(d=>foods.Contains(d.Commodity)).ToDictionary(d=>(d.Owner,d.Tile,d.Commodity),d=>d.DemandMicro);
        if(claims.Any(p=>!totals.TryGetValue(p.Key,out var total) || p.Value>total))
            throw new InvalidOperationException("Military food claim exceeds admitted demand.");
        var civilian=new List<(CivilizationId Buyer,PhysicalTacticalTileId BuyerTile,CommodityId Commodity,ulong GoodsMicro)>();
        var militaryFood=new Dictionary<CommodityId,ulong>();
        foreach(var g in deliveries.Where(d=>foods.Contains(d.Commodity)).GroupBy(d=>(d.Buyer,d.BuyerTile,d.Commodity)))
        {
            ulong q=g.Aggregate(0UL,(sum,d)=>checked(sum+d.GoodsMicro));
            ulong m=claims.GetValueOrDefault(g.Key);
            if(!totals.TryGetValue(g.Key,out var total) || total==0UL)
                throw new InvalidOperationException("Food receipt without admitted demand.");
            ulong used=checked((ulong)((UInt128)q*m/total));
            militaryFood[g.Key.Commodity]=checked(militaryFood.GetValueOrDefault(g.Key.Commodity)+used);
            if(q>used)civilian.Add((g.Key.Buyer,g.Key.BuyerTile,g.Key.Commodity,q-used));
        }
        return FoundationSettledFoodIntake.AttributeByPresence(census,slices,civilian,foods,
            food=>checked(produced(food)-militaryFood.GetValueOrDefault(food)));
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write("GA-SUEF-INDEPENDENT-MILITARY-V2");w.Write(Definitions.Count);
        foreach(var d in Definitions)
        {
            w.Write(d.Id);w.Write((uint)d.Family);w.Write(d.PriceMoneyMicro);w.Write(d.RequiredIndustryMoneyMicro);
            w.Write(d.Needs.Count);
            foreach(var n in d.Needs){w.Write(n.Item.Value);w.Write(n.PerTurnMicro);}
        }
    }

    internal static void WriteOrders(BinaryWriter w,IReadOnlyList<SuefMilitaryPurchaseOrder> orders)
    {
        w.Write(orders.Count);
        foreach(var o in orders)
        {w.Write(o.Owner.Value);w.Write(o.Node.FineStrategicCellId.Value);w.Write(o.Province.Value);w.Write(o.Type);}
    }
    internal static SuefMilitaryPurchaseOrder[] ReadOrders(BinaryReader r,GoldbergParameters physical,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var rows=new SuefMilitaryPurchaseOrder[count];
        for(int i=0;i<count;i++)rows[i]=new(new CivilizationId(r.ReadUInt64()),
            new PhysicalTacticalTileId(physical,new StrategicCellId(r.ReadUInt64())),new StrategicCellId(r.ReadUInt64()),r.ReadUInt32());
        return rows;
    }
}
