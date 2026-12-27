using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// One explicit common material reference for the installed electrical
// inventory. No default rate, fabricated consumer, or fuel double count.
internal sealed class SuefElectricalMaintenancePolicy
{
    internal CommodityId Item {get;}
    internal ulong MicroGoodsPerWholeCapital {get;}
    internal SuefCapitalDegradationResponse.Inertia Inertia {get;}
    internal SuefElectricalMaintenancePolicy(CommodityId item,ulong rate,SuefCapitalDegradationResponse.Inertia inertia)
    {
        if(item.Value is not (1U or 2U or >=9U and <=20U)||rate==0UL||
            inertia.Numerator==0UL||inertia.Denominator==0UL||inertia.Numerator>inertia.Denominator)
            throw new ArgumentException("Require explicit material rate and bounded loss inertia.");
        Item=item;MicroGoodsPerWholeCapital=rate;Inertia=inertia;
    }

    internal static ulong ScaleCapacity(ulong gross,SuefElectricalCapitalProject project)
        =>checked((ulong)((UInt128)gross*project.SurvivingMoneyMicro/project.FundedMoneyMicro));

    internal SuefRealizedMaintenance.Asset[] Project(CivilizationTreasuryRuntimeState opening,StrategicTopology topology)
    {
        var result=new List<SuefRealizedMaintenance.Asset>();
        foreach(var p in opening.SuefElectricalProjects.Where(p=>p.Activated&&p.SurvivingMoneyMicro>0UL))
        {
            ulong need=checked((ulong)(((BigInteger)p.SurvivingMoneyMicro*MicroGoodsPerWholeCapital+999_999UL)/1_000_000UL));
            void Add(PhysicalTacticalTileId node,ulong quantity)
            {
                if(quantity>0UL)result.Add(new(p.Owner,node,Item,null,null,null,null,quantity,ElectricalCapital:p.Key));
            }
            if(p.Node is { } node)Add(node,need);
            else
            {
                var edge=p.Edge!.Value;
                var endpoints=topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds.OrderBy(n=>n.Value).ToArray();
                if(endpoints.Length!=2)throw new InvalidOperationException("Require two actual electrical line endpoints.");
                Add(new(topology.Parameters,endpoints[0]),need/2UL+need%2UL);
                Add(new(topology.Parameters,endpoints[1]),need/2UL);
            }
        }
        return result.ToArray();
    }

    internal SuefElectricalCapitalProject[] Close(CivilizationTreasuryRuntimeState opening,CivilizationTreasuryRuntimeState ending,
        SuefRealizedMaintenance.Reading receipts)
    {
        var previous=opening.SuefElectricalProjects.ToDictionary(p=>p.Key);
        var shares=receipts.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.ElectricalCapital.HasValue)
            .ToLookup(s=>s.Asset.ElectricalCapital!.Value);
        var denominator=SuefCapitalDegradationResponse.Scale*Inertia.Denominator;
        return ending.SuefElectricalProjects.Select(p=>
        {
            if(!previous.TryGetValue(p.Key,out var prior)||!prior.Activated||prior.SurvivingMoneyMicro==0UL)return p;
            var rows=shares[p.Key].ToArray();
            BigInteger n=0,d=1,need=0;
            foreach(var s in rows)
            {
                if(s.Asset.Owner!=prior.Owner||s.Asset.Item!=Item||s.Denominator==0UL||
                    s.MaintainedNumerator<0||s.UnmetNumerator<0||
                    s.MaintainedNumerator+s.UnmetNumerator!=(BigInteger)s.Asset.DemandMicro*s.Denominator)
                    throw new InvalidOperationException("Invalid electrical capital maintenance receipt.");
                n=n*s.Denominator+s.MaintainedNumerator*d;d*=s.Denominator;need+=s.Asset.DemandMicro;
            }
            var required=((BigInteger)prior.SurvivingMoneyMicro*MicroGoodsPerWholeCapital+999_999UL)/1_000_000UL;
            if(need!=required)throw new InvalidOperationException("Missing electrical capital maintenance demand.");
            var response=SuefCapitalDegradationResponse.FromFulfillment(n,d*need);
            var step=SuefCapitalDegradationResponse.Advance(prior.SurvivingMoneyMicro,response,Inertia,
                new SuefCapitalDegradationResponse.Carry(prior.LossResidual,denominator));
            return p with {LostMoneyMicro=checked(prior.LostMoneyMicro+step.LostCapitalMicro),LossResidual=step.Residual.Numerator};
        }).ToArray();
    }

    internal void WriteIdentity(BinaryWriter w)
    {w.Write("GA-SUEF-RECOMPOSED-ELECTRICAL-MAINTENANCE-V1");w.Write(Item.Value);w.Write(MicroGoodsPerWholeCapital);w.Write(Inertia.Numerator);w.Write(Inertia.Denominator);}
}
