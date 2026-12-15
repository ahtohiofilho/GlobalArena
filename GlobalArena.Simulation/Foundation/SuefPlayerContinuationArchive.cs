using System.Text;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Separate, versioned payload for unpublished player intent. The enclosing
// save will bind this to the world recipe, policy and accepted replay.
// Decoding does not admit orders: RestoreContinuation must do that.
internal static class SuefPlayerContinuationArchive
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFP1");
    internal const uint FormatVersion=2U;
    private const uint LegacyVersion=1U;
    private const int MaxMarginBytes=256;
    private const int MaxRows=100_000;

    internal static void Write(Stream destination,GoldbergParameters physical,SuefPlayerContinuation value)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(value);
        if(!physical.IsValid) throw new ArgumentException("Invalid continuation geography.");
        using var w=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        int total=0;
        void Rows<T>(IReadOnlyList<T> rows,Action<T> write)
        {
            total=checked(total+rows.Count);
            if(total>MaxRows) throw new InvalidDataException("Continuation row limit exceeded.");
            w.Write(rows.Count);
            foreach(var row in rows) write(row);
        }
        void Tile(PhysicalTacticalTileId tile)
        {
            ulong id=tile.FineStrategicCellId.Value;
            if(id==0UL || id>physical.StrategicCellCount || tile!=new PhysicalTacticalTileId(physical,new StrategicCellId(id)))
                throw new InvalidDataException("Invalid continuation tile.");
            w.Write(id);
        }
        void Edge(PhysicalTacticalEdgeId edge)
        {
            ulong id=edge.FineStrategicEdgeId.Value;
            if(id==0UL || id>physical.StrategicEdgeCount || edge!=new PhysicalTacticalEdgeId(physical,new StrategicEdgeId(id)))
                throw new InvalidDataException("Invalid continuation edge.");
            w.Write(id);
        }
        void Target(FoundationProductiveTarget target)
        {
            Tile(target.Node); w.Write((uint)target.Activity); w.Write((uint)(target.Mineral??0));
        }
        byte[] hash=Convert.FromHexString(value.OpeningHash.HexDigest);
        if(hash.Length!=32) throw new InvalidDataException("Invalid continuation opening hash.");
        w.Write(Magic); w.Write(value.Expansion is null?LegacyVersion:FormatVersion); w.Write(physical.M); w.Write(physical.N);
        w.Write(value.OpeningHash.FormatVersion); w.Write(hash);
        w.Write(value.Owner.Value); w.Write(value.PendingPurchases);
        Rows(value.Moves,o=>{w.Write(o.Owner.Value);w.Write(o.Worker.Value);Tile(o.Origin);Tile(o.Target);});
        Rows(value.Production,o=>{w.Write(o.Owner.Value);w.Write(o.Worker.Value);Tile(o.Node);w.Write((uint)o.Occupation);w.Write(o.Commodity.Value);});
        Rows(value.ProductiveFunding,o=>{w.Write(o.Investor.Value);Target(o.Target);w.Write(o.MoneyMicro);});
        Rows(value.ProductiveWork,o=>{w.Write(o.Worker.Value);Target(o.Target);});
        Rows(value.GroundFunding,o=>{w.Write(o.Investor.Value);Edge(o.Edge);w.Write(o.MoneyMicro);w.Write(o.RiverBank?.Value??0UL);});
        Rows(value.GroundWork,o=>{w.Write(o.Worker.Value);Edge(o.Edge);w.Write(o.RiverBank?.Value??0UL);});
        w.Write(value.Ai.HasPriorRequests);
        Rows(value.Ai.DeferredOwners,o=>w.Write(o.Value));
        if(value.Expansion is { } expansion)
        {
            var request=expansion.Request;
            var policy=request.Policy;
            void Step(SuefFounderStep step)
            { w.Write(step.Owner.Value);w.Write(step.Worker.Value);Tile(step.Origin);Tile(step.Target); }
            w.Write(policy.Owner.Value);w.Write(policy.Province.Value);w.Write(policy.HorizonTurns);
            if(policy.MarginScaled.Sign<0)throw new InvalidDataException("Negative expansion margin.");
            var margin=policy.MarginScaled.ToByteArray(isUnsigned:true,isBigEndian:true);
            if(margin.Length>MaxMarginBytes)throw new InvalidDataException("Expansion margin too large.");
            w.Write(margin.Length);w.Write(margin);
            w.Write(request.Permission.Province.Value);w.Write((byte)request.Permission.Mode);
            w.Write(request.MaxCandidates);w.Write(request.MaxEvaluations);w.Write(request.MaxQuotes);
            w.Write(request.MaxBuyerChecks);w.Write(request.MaxOrigins);w.Write(request.MaxPairs);w.Write(request.MaxGraphLocations);
            w.Write(request.InvestmentPolicy is not null);
            if(request.InvestmentPolicy is { } investment)
            {
                w.Write(investment.Owner.Value);w.Write(investment.MaxMoneyMicro);w.Write(investment.MinimumCashReserveMoneyMicro);
                Rows(investment.Provinces,o=>{w.Write(o.Province.Value);w.Write(o.AllowProductive);w.Write(o.AllowLogistics);w.Write(o.MaxMoneyMicro);});
            }
            w.Write(request.InvestmentPlan is not null);
            if(request.InvestmentPlan is { } plan)
            { Step(plan.Candidate);w.Write(plan.Builder.Value);Target(plan.Target);w.Write(plan.LogisticsMoneyMicro);w.Write(plan.ProductiveMoneyMicro);w.Write(plan.MaxDetachedCloses); }
            w.Write(request.InvestmentSizes is not null);
            if(request.InvestmentSizes is { } sizes)
            { w.Write(sizes.LogisticsMoneyMicro);w.Write(sizes.ProductiveMoneyMicro);w.Write(sizes.MaxDetachedCloses); }
            w.Write(expansion.Commitment is not null);
            if(expansion.Commitment is { } identity)
            {
                var fundingHash=Convert.FromHexString(identity.FundingHash.HexDigest);
                if(fundingHash.Length!=32)throw new InvalidDataException("Invalid expansion funding hash.");
                w.Write(identity.FundingHash.FormatVersion);w.Write(fundingHash);Step(identity.Step);
                w.Write(identity.GroundBuilder?.Value??0UL);w.Write(identity.GroundProjectId??0UL);w.Write(identity.ProductiveProjectId??0UL);
            }
        }
    }

    internal static SuefPlayerContinuation Read(Stream source,GoldbergParameters physical)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(!physical.IsValid) throw new ArgumentException("Invalid continuation geography.");
        using var r=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            byte[] Exact(int length)
            {
                var bytes=r.ReadBytes(length);
                if(bytes.Length!=length) throw new EndOfStreamException();
                return bytes;
            }
            if(!Exact(Magic.Length).SequenceEqual(Magic))
                throw new InvalidDataException("Invalid continuation magic.");
            uint version=r.ReadUInt32();
            if(version is not (LegacyVersion or FormatVersion) ||
                r.ReadInt32()!=physical.M || r.ReadInt32()!=physical.N)
                throw new InvalidDataException("Continuation format or physical resolution mismatch.");
            var hash=new WorldStateHash(r.ReadUInt32(),Convert.ToHexString(Exact(32)));
            ulong Positive()
            {
                ulong n=r.ReadUInt64();
                if(n==0UL) throw new InvalidDataException("Zero continuation identity or amount.");
                return n;
            }
            CivilizationId Owner()=>new(Positive());
            PhysicalWorkerId Worker()=>new(Positive());
            PhysicalTacticalTileId Tile()
            {
                ulong id=Positive();
                if(id>physical.StrategicCellCount) throw new InvalidDataException("Continuation tile outside world.");
                return new(physical,new StrategicCellId(id));
            }
            PhysicalTacticalEdgeId Edge()
            {
                ulong id=Positive();
                if(id>physical.StrategicEdgeCount) throw new InvalidDataException("Continuation edge outside world.");
                return new(physical,new StrategicEdgeId(id));
            }
            StrategicCellId? Bank()
            {
                ulong id=r.ReadUInt64();
                if(id>physical.StrategicCellCount) throw new InvalidDataException("Continuation river bank outside world.");
                return id==0UL?null:new StrategicCellId(id);
            }
            FoundationProductiveTarget Target()
            {
                var node=Tile();
                var activity=(FoundationProductiveActivity)r.ReadUInt32();
                uint mineral=r.ReadUInt32();
                if(!Enum.IsDefined(activity) || (mineral!=0U && !Enum.IsDefined((FoundationMineralId)mineral)))
                    throw new InvalidDataException("Invalid continuation productive target.");
                return new(node,activity,mineral==0U?null:(FoundationMineralId)mineral);
            }
            int total=0;
            IReadOnlyList<T> Rows<T>(Func<T> read)
            {
                int count=r.ReadInt32();
                if(count<0 || count>MaxRows-total) throw new InvalidDataException("Continuation row limit exceeded.");
                total+=count;
                var rows=new T[count];
                for(int i=0;i<count;i++) rows[i]=read();
                return Array.AsReadOnly(rows);
            }
            var owner=Owner();
            ulong purchases=r.ReadUInt64();
            var moves=Rows(()=>new SuefFounderStep(Owner(),Worker(),Tile(),Tile()));
            var production=Rows(()=>{
                var civ=Owner(); var worker=Worker(); var tile=Tile();
                var occupation=(PhysicalWorkerOccupation)r.ReadUInt32(); uint commodity=r.ReadUInt32();
                if(!Enum.IsDefined(occupation) || commodity==0U) throw new InvalidDataException("Invalid continuation occupation.");
                return new SuefLocalOccupationOrder(civ,worker,tile,occupation,new CommodityId(commodity));
            });
            var funding=Rows(()=>new SuefProductiveFundingOrder(Owner(),Target(),Positive()));
            var work=Rows(()=>new SuefPlayerProductiveWork(Worker(),Target()));
            var ground=Rows(()=>new SuefEdgeFundingOrder(Owner(),Edge(),Positive()){RiverBank=Bank()});
            var groundWork=Rows(()=>new SuefPlayerGroundWork(Worker(),Edge(),Bank()));
            byte prior=r.ReadByte();
            if(prior>1) throw new InvalidDataException("Invalid continuation AI flag.");
            var deferred=Rows(Owner);
            SuefProvincialExpansionSavedState? expansion=null;
            if(version==FormatVersion)
            {
                bool Flag()
                {
                    byte flag=r.ReadByte();
                    if(flag>1)throw new InvalidDataException("Invalid expansion flag.");
                    return flag==1;
                }
                StrategicCellId Province()
                {
                    ulong id=Positive();
                    if(id>physical.StrategicCellCount)throw new InvalidDataException("Expansion province outside world.");
                    return new(id);
                }
                SuefFounderStep Step()=>new(Owner(),Worker(),Tile(),Tile());
                var expansionOwner=Owner();var province=Province();int horizon=r.ReadInt32();
                int marginLength=r.ReadInt32();
                if(marginLength<=0 || marginLength>MaxMarginBytes)throw new InvalidDataException("Invalid expansion margin length.");
                var margin=new BigInteger(Exact(marginLength),isUnsigned:true,isBigEndian:true);
                var policy=new SuefProvincialEconomicExpansionPolicy(expansionOwner,province,horizon,margin);
                var permissionProvince=Province();var mode=(SuefProvincialExpansionMode)r.ReadByte();
                if(!Enum.IsDefined(mode))throw new InvalidDataException("Invalid expansion mode.");
                var permission=new SuefProvincialExpansionPermission(permissionProvince,mode);
                int candidates=r.ReadInt32(),evaluations=r.ReadInt32(),quotes=r.ReadInt32();
                long checks=r.ReadInt64();int origins=r.ReadInt32();long pairs=r.ReadInt64(),locations=r.ReadInt64();
                SuefProvincialInvestmentPolicy? investment=null;
                if(Flag())
                {
                    var investor=Owner();ulong max=r.ReadUInt64(),reserve=r.ReadUInt64();
                    var permissions=Rows(()=>new SuefProvincialInvestmentPermission(Province(),Flag(),Flag(),r.ReadUInt64()));
                    investment=new(investor,permissions,max,reserve);
                }
                SuefProvincialExpansionInvestmentPlan? plan=Flag()?new(Step(),Worker(),Target(),r.ReadUInt64(),r.ReadUInt64(),r.ReadInt32()):null;
                SuefProvincialExpansionInvestmentSizes? sizes=Flag()?new(r.ReadUInt64(),r.ReadUInt64(),r.ReadInt32()):null;
                SuefProvincialExpansionCommitmentIdentity? identity=null;
                if(Flag())
                {
                    var fundingHash=new WorldStateHash(r.ReadUInt32(),Convert.ToHexString(Exact(32)));
                    var step=Step();ulong builder=r.ReadUInt64(),g=r.ReadUInt64(),p=r.ReadUInt64();
                    if((g==0UL)!=(builder==0UL) || (g==0UL && p==0UL))
                        throw new InvalidDataException("Invalid expansion commitment projects.");
                    identity=new(fundingHash,step,builder==0UL?null:new PhysicalWorkerId(builder),g==0UL?null:g,p==0UL?null:p);
                }
                expansion=new(new(policy,permission,candidates,evaluations,quotes,checks,origins,pairs,locations,investment,plan,sizes),identity);
            }
            if(r.BaseStream.ReadByte()!=-1) throw new InvalidDataException("Trailing continuation bytes.");
            return new(hash,owner,purchases,moves,production,funding,work,ground,groundWork,new(prior==1,deferred))
            {Expansion=expansion};
        }
        catch(Exception ex) when(ex is EndOfStreamException or ArgumentException or OverflowException or InvalidOperationException)
        { throw new InvalidDataException("Invalid or truncated player continuation.",ex); }
    }
}
