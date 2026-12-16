using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Shared deterministic command encoding for accepted turn digest and replay.
internal static class SuefElectricalOrderEncoding
{
    internal static void Write(BinaryWriter w,IReadOnlyList<SuefElectricalFundingOrder> funding,
        IReadOnlyList<SuefElectricalWorkOrder> work)
    {
        w.Write(funding.Count);
        foreach(var o in funding)
        {
            w.Write(o.Owner.Value);w.Write(o.Node?.FineStrategicCellId.Value??0UL);
            w.Write(o.Edge?.FineStrategicEdgeId.Value??0UL);w.Write((uint)(o.Family??0));w.Write(o.MoneyMicro);
        }
        w.Write(work.Count);
        foreach(var o in work)
        {w.Write(o.Worker.Value);w.Write(o.GeneratorId??0UL);w.Write(o.Edge?.FineStrategicEdgeId.Value??0UL);}
    }

    internal static (SuefElectricalFundingOrder[] Funding,SuefElectricalWorkOrder[] Work) Read(
        BinaryReader r,GoldbergParameters physical,Action<int> requireCount)
    {
        PhysicalTacticalTileId? Tile(ulong id)=>id==0UL?null:new PhysicalTacticalTileId(physical,new StrategicCellId(id));
        PhysicalTacticalEdgeId? Edge(ulong id)=>id==0UL?null:new PhysicalTacticalEdgeId(physical,new StrategicEdgeId(id));
        int count=r.ReadInt32();requireCount(count);
        var funding=new SuefElectricalFundingOrder[count];
        for(int i=0;i<count;i++)
        {
            var owner=new CivilizationId(r.ReadUInt64());var node=Tile(r.ReadUInt64());var edge=Edge(r.ReadUInt64());
            uint family=r.ReadUInt32();funding[i]=new(owner,node,edge,family==0U?null:(FoundationGeneratorFamily)family,r.ReadUInt64());
        }
        count=r.ReadInt32();requireCount(count);
        var work=new SuefElectricalWorkOrder[count];
        for(int i=0;i<count;i++)
        {
            var worker=new PhysicalWorkerId(r.ReadUInt64());ulong generator=r.ReadUInt64();
            work[i]=new(worker,generator==0UL?null:generator,Edge(r.ReadUInt64()));
        }
        return (funding,work);
    }
}
