using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// External trusted prepared genesis and rules are required, as in the
// native replay archive. Never import monetary amounts or admitted routes.
// This is a civilian command archive, not a standalone recipe/player save.
internal static class SuefExactCivilianReplayArchive
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFX1");
    internal const uint LegacyFormatVersion=1U;
    internal const uint FormatVersion=2U;
    internal const uint ElectricalFormatVersion=3U;
    internal const uint IndustrialFormatVersion=4U;
    // Same structural row budget as the native economic replay. It is
    // an archive resource guard, not a cap on any economic magnitude.
    private const int MaxRows=1_000_000;
    internal sealed record Batch(IReadOnlyList<SuefFounderStep> Moves,
        IReadOnlyList<SuefProductiveFundingOrder> Funding,IReadOnlyList<FoundationProductiveWorkerAssignment> Work,
        IReadOnlyList<SuefEdgeFundingOrder> Roads,IReadOnlyList<FoundationConstructionWorkerAssignment> RoadWork,
        IReadOnlyList<SuefGrowthPurchaseOrder> Purchases,IReadOnlyList<SuefLocalOccupationOrder> Occupations)
    {
        internal IReadOnlyList<SuefElectricalFundingOrder> ElectricalFunding {get;init;}=Array.Empty<SuefElectricalFundingOrder>();
        internal IReadOnlyList<SuefElectricalWorkOrder> ElectricalWork {get;init;}=Array.Empty<SuefElectricalWorkOrder>();
        internal IReadOnlyList<SuefIndustrialFundingOrder> IndustrialFunding {get;init;}=Array.Empty<SuefIndustrialFundingOrder>();
        internal IReadOnlyList<SuefIndustrialWorkOrder> IndustrialWork {get;init;}=Array.Empty<SuefIndustrialWorkOrder>();
    }
    internal sealed record Entry(Entry? Previous,WorldStateHash Before,WorldStateHash After,Batch Orders);

    private static void WriteHash(BinaryWriter w,WorldStateHash hash)
    {
        byte[] bytes=Convert.FromHexString(hash.HexDigest);
        if(bytes.Length!=32)throw new InvalidDataException("Invalid accepted world hash.");
        w.Write(hash.FormatVersion);w.Write(bytes);
    }
    private static byte[] Exact(BinaryReader r,int length)
    {
        byte[] bytes=r.ReadBytes(length);
        if(bytes.Length!=length)throw new EndOfStreamException();
        return bytes;
    }
    private static WorldStateHash ReadHash(BinaryReader r)=>new(r.ReadUInt32(),Convert.ToHexString(Exact(r,32)));
    private static int Count(int n)
    {
        if(n<0||n>MaxRows)throw new InvalidDataException("Civilian replay row limit exceeded.");
        return n;
    }

    internal static void Save(string path,SuefRecomposedFirstPublication publication)
        =>SuefCandidateSaveFile.WriteAtomic(path,stream=>Write(stream,publication));

    internal static void Write(Stream destination,SuefRecomposedFirstPublication publication)
    {
        ArgumentNullException.ThrowIfNull(destination);ArgumentNullException.ThrowIfNull(publication);
        if(!publication.Close.Economic.Policy.ExactCivilianMarket||publication.ReplayTail is null)
            throw new InvalidDataException("Only accepted exact civilian command branches are replayable.");
        var entries=new Stack<Entry>();
        for(var row=publication.ReplayTail;row is not null;row=row.Previous)
        { Count(entries.Count+1);entries.Push(row); }
        if((ulong)entries.Count!=publication.State.Revision||entries.Count==0||publication.ReplayTail.After!=publication.Hash)
            throw new InvalidDataException("Incomplete accepted civilian journal.");
        using var w=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        var physical=publication.State.WorldBinding!.SuefPhysicalParameters!.Value;
        bool electrical=publication.ElectricalConstructionEnabled;
        bool industrial=publication.IndustrialConstructionEnabled;
        w.Write(Magic);w.Write(industrial?IndustrialFormatVersion:electrical?ElectricalFormatVersion:FormatVersion);w.Write(physical.M);w.Write(physical.N);
        WriteHash(w,entries.Peek().Before);
        SuefNamingReplayCommitment.WriteVersions(w);
        w.Write(entries.Count);
        int total=0;
        void Rows<T>(IReadOnlyList<T> rows,Action<T> write)
        {
            total=Count(checked(total+rows.Count));w.Write(rows.Count);
            foreach(var row in rows)write(row);
        }
        void Tile(PhysicalTacticalTileId tile)
        {
            if(!tile.IsValid||tile.FineGoldbergParameters!=physical||tile.FineStrategicCellId.Value>physical.StrategicCellCount)
                throw new InvalidDataException("Foreign civilian replay tile.");
            w.Write(tile.FineStrategicCellId.Value);
        }
        var expected=entries.Peek().Before;
        foreach(var entry in entries)
        {
            if(entry.Before!=expected)throw new InvalidDataException("Discontinuous civilian replay journal.");
            var b=entry.Orders;
            Rows(b.Moves,o=>{w.Write(o.Owner.Value);w.Write(o.Worker.Value);Tile(o.Origin);Tile(o.Target);});
            Rows(b.Funding,o=>{w.Write(o.Investor.Value);Tile(o.Target.Node);w.Write((uint)o.Target.Activity);
                w.Write((uint)(o.Target.Mineral??0));w.Write(o.MoneyMicro);});
            Rows(b.Work,o=>{w.Write(o.Worker.Value);w.Write(o.ProjectId);});
            Rows(b.Roads,o=>{
                if(!o.Edge.IsValid||o.Edge.FineGoldbergParameters!=physical||
                    o.Edge.FineStrategicEdgeId.Value>physical.StrategicEdgeCount)
                    throw new InvalidDataException("Foreign civilian replay edge.");
                w.Write(o.Investor.Value);w.Write(o.Edge.FineStrategicEdgeId.Value);w.Write(o.MoneyMicro);w.Write(o.RiverBank?.Value??0UL);
            });
            Rows(b.RoadWork,o=>{w.Write(o.Worker.Value);w.Write(o.ProjectId);});
            Rows(b.Purchases,o=>{w.Write(o.Owner.Value);w.Write(o.Quantity);});
            Rows(b.Occupations,o=>{w.Write(o.Owner.Value);w.Write(o.Worker.Value);Tile(o.Node);w.Write((uint)o.Occupation);w.Write(o.Commodity.Value);});
            if(electrical)
            {
                total=Count(checked(total+b.ElectricalFunding.Count+b.ElectricalWork.Count));
                SuefElectricalOrderEncoding.Write(w,b.ElectricalFunding,b.ElectricalWork);
            }
            else if(b.ElectricalFunding.Count!=0||b.ElectricalWork.Count!=0)
                throw new InvalidDataException("Electrical commands require the electrical replay format.");
            if(industrial)
            {
                total=Count(checked(total+b.IndustrialFunding.Count+b.IndustrialWork.Count));
                SuefIndustrialOrderEncoding.Write(w,b.IndustrialFunding,b.IndustrialWork);
            }
            else if(b.IndustrialFunding.Count!=0||b.IndustrialWork.Count!=0)
                throw new InvalidDataException("Industrial commands require industrial replay format.");
            WriteHash(w,entry.After);expected=entry.After;
        }
        w.Write(SuefNamingReplayCommitment.Compute(publication));
    }

    internal static SuefRecomposedFirstPublication Load(string path,Session genesis,SuefPhysicalCalendarPolicy time,
        SuefRecomposedCalendarProvider provider,FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy)
    {
        using var file=File.OpenRead(path);
        return Read(file,genesis,time,provider,settlement,policy);
    }

    internal static SuefRecomposedFirstPublication Read(Stream source,Session genesis,SuefPhysicalCalendarPolicy time,
        SuefRecomposedCalendarProvider provider,FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(source);ArgumentNullException.ThrowIfNull(genesis);
        ArgumentNullException.ThrowIfNull(provider);ArgumentNullException.ThrowIfNull(settlement);ArgumentNullException.ThrowIfNull(policy);
        var beginning=genesis.Current;
        if(!policy.ExactCivilianMarket||beginning.Revision!=0UL||beginning.WorldBinding!=provider.Binding)
            throw new ArgumentException("Exact civilian replay requires trusted matching genesis and explicit policy.");
        policy.RequireValid();
        var physical=provider.World.Topology.Parameters;
        using var r=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            if(!Exact(r,Magic.Length).SequenceEqual(Magic))
                throw new InvalidDataException("Foreign exact civilian replay magic.");
            uint version=r.ReadUInt32();
            if((version!=LegacyFormatVersion&&version!=FormatVersion&&version!=ElectricalFormatVersion&&version!=IndustrialFormatVersion)||
                (version>=ElectricalFormatVersion)!=(provider.ElectricalConstruction is not null)||
                (version==IndustrialFormatVersion)!=(provider.IndustrialConstructionRate is not null)||
                r.ReadInt32()!=physical.M||r.ReadInt32()!=physical.N||
                ReadHash(r)!=new CanonicalWorldStateHasher().Compute(beginning))
                throw new InvalidDataException("Foreign exact civilian replay genesis or format.");
            // V1 predates naming commitments: replay with current rules,
            // without claiming historic display-name compatibility.
            if(version>=FormatVersion)SuefNamingReplayCommitment.RequireVersions(r);
            int turns=Count(r.ReadInt32()),total=0;
            if(turns==0)throw new InvalidDataException("No accepted civilian publication.");
            T[] Rows<T>(Func<T> read)
            {
                int count=Count(r.ReadInt32());total=Count(checked(total+count));
                var rows=new T[count];for(int i=0;i<count;i++)rows[i]=read();return rows;
            }
            ulong Positive()
            {
                ulong value=r.ReadUInt64();
                return value!=0UL?value:throw new InvalidDataException("Invalid zero replay identity or amount.");
            }
            CivilizationId Owner()=>new(Positive());
            PhysicalWorkerId Worker()=>new(Positive());
            PhysicalTacticalTileId Tile()
            {
                ulong id=Positive();
                if(id>physical.StrategicCellCount)throw new InvalidDataException("Replay tile outside world.");
                return new(physical,new StrategicCellId(id));
            }
            PhysicalTacticalEdgeId Edge()
            {
                ulong id=Positive();
                if(id>physical.StrategicEdgeCount)throw new InvalidDataException("Replay edge outside world.");
                return new(physical,new StrategicEdgeId(id));
            }
            StrategicCellId? Bank()
            {
                ulong id=r.ReadUInt64();
                if(id>physical.StrategicCellCount)throw new InvalidDataException("Replay river bank outside world.");
                return id==0UL?null:new StrategicCellId(id);
            }
            SuefRecomposedFirstPublication? accepted=null;
            for(int turn=0;turn<turns;turn++)
            {
                var moves=Rows(()=>new SuefFounderStep(Owner(),Worker(),Tile(),Tile()));
                var funding=Rows(()=>{
                    var owner=Owner();var node=Tile();var activity=(FoundationProductiveActivity)r.ReadUInt32();
                    uint mineral=r.ReadUInt32();
                    if(!Enum.IsDefined(activity)||(mineral!=0U&&!Enum.IsDefined((FoundationMineralId)mineral)))
                        throw new InvalidDataException("Invalid productive target.");
                    return new SuefProductiveFundingOrder(owner,new(node,activity,mineral==0U?null:(FoundationMineralId)mineral),Positive());
                });
                var work=Rows(()=>new FoundationProductiveWorkerAssignment(Worker(),Positive()));
                var roads=Rows(()=>new SuefEdgeFundingOrder(Owner(),Edge(),Positive()){RiverBank=Bank()});
                var roadWork=Rows(()=>new FoundationConstructionWorkerAssignment(Worker(),Positive()));
                var purchases=Rows(()=>new SuefGrowthPurchaseOrder(Owner(),Positive()));
                var occupations=Rows(()=>{
                    var owner=Owner();var worker=Worker();var node=Tile();var role=(PhysicalWorkerOccupation)r.ReadUInt32();
                    uint item=r.ReadUInt32();
                    if(!Enum.IsDefined(role)||item==0U)throw new InvalidDataException("Invalid replay occupation.");
                    return new SuefLocalOccupationOrder(owner,worker,node,role,new CommodityId(item));
                });
                var (energyFunding,energyWork)=version>=ElectricalFormatVersion?
                    SuefElectricalOrderEncoding.Read(r,physical,n=>{total=Count(checked(total+Count(n)));}):
                    (Array.Empty<SuefElectricalFundingOrder>(),Array.Empty<SuefElectricalWorkOrder>());
                var (factoryFunding,factoryWork)=version==IndustrialFormatVersion?
                    SuefIndustrialOrderEncoding.Read(r,physical,n=>{total=Count(checked(total+Count(n)));}):
                    (Array.Empty<SuefIndustrialFundingOrder>(),Array.Empty<SuefIndustrialWorkOrder>());
                var expected=ReadHash(r);
                if(accepted is null)
                {
                    if(funding.Length+work.Length+roads.Length+roadWork.Length+purchases.Length+occupations.Length+energyFunding.Length+energyWork.Length+factoryFunding.Length+factoryWork.Length!=0)
                        throw new InvalidDataException("First publication accepts only movement orders.");
                    accepted=SuefRecomposedFirstPublication.Publish(genesis.Fork(),moves,time,provider,settlement,policy);
                }
                else accepted=accepted.Advance(moves,funding,work,roads,roadWork,purchases,occupations,energyFunding,energyWork,factoryFunding,factoryWork);
                if(accepted.Hash!=expected||accepted.State.Revision!=(ulong)turn+1UL)
                    throw new InvalidDataException("Exact civilian replay diverged from accepted publication.");
            }
            if(version>=FormatVersion&&!Exact(r,SuefNamingReplayCommitment.DigestLength)
                .SequenceEqual(SuefNamingReplayCommitment.Compute(accepted!)))
                throw new InvalidDataException("Exact civilian replay diverged from committed names or knowledge.");
            if(source.ReadByte()!=-1||!ReferenceEquals(genesis.Current,beginning))
                throw new InvalidDataException("Trailing replay bytes or changed genesis.");
            return accepted!;
        }
        catch(Exception ex) when(ex is EndOfStreamException or ArgumentException or OverflowException or InvalidOperationException)
        {throw new InvalidDataException("Invalid or divergent exact civilian replay.",ex);}
    }
}
