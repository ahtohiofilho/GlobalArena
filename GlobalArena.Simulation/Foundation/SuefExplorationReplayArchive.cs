using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Versioned laboratory replay archive, not a production save
/// container or an authenticated journal. Caller prepares the exact SUEF
/// geography separately. Only genesis and accepted steps are serialized;
/// all positions and observations are reconstructed through runtime replay.
/// Streams stay open. Single-threaded capture/replay only.</summary>
public static class SuefExplorationReplayArchive
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFR1");
    public const uint FormatVersion=1U;
    public const uint NutritionFormatVersion=2U;
    public const uint MandatoryWarRingFormatVersion=3U;
    // Defensive archive reader/writer limit, not a game population or turn rule.
    private const int MaxRows=1_000_000;

    public static void Write(Stream destination,Session session)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(session);
        var genesis=session.Genesis;
        var current=session.Current;
        if (current.Treasury.IsInitialized || current.EdgeTravels.IsInitialized)
            throw new InvalidOperationException("Exploration archive cannot encode economic publications.");
        if(!genesis.Diplomacy.HasSameRingLifecycle(current.Diplomacy)||
            genesis.Diplomacy.EliminatedCivilizations.Count!=0||
            !genesis.Diplomacy.Relations.SequenceEqual(current.Diplomacy.Relations)||
            genesis.Diplomacy.Relations.Any(r=>!genesis.Diplomacy.IsMandatoryWar(r.First,r.Second)))
            throw new InvalidOperationException("Exploration archive only admits original founding diplomacy.");
        bool hasRing=genesis.Diplomacy.MandatoryWarRing.Count!=0;
        var steps=session.AcceptedSteps;
        var binding=genesis.WorldBinding!;
        var hasher=new CanonicalWorldStateHasher();
        RequireCount(genesis.Civilizations.Records.Count);
        RequireCount(genesis.Workers.Workers.Count);
        RequireCount(steps.Count);
        using var writer=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        writer.Write(Magic);
        writer.Write(hasRing?MandatoryWarRingFormatVersion:genesis.HumanEfficiency is null?FormatVersion:NutritionFormatVersion);
        writer.Write(SuefExplorationRuntimeState.PolicyVersion);
        writer.Write(binding.WorldSignatureFormatVersion);
        writer.Write(Convert.FromHexString(binding.WorldSignatureSha256Hex));
        WriteHash(writer,hasher.Compute(genesis));
        if(hasRing)writer.Write(genesis.HumanEfficiency is not null);
        if(genesis.HumanEfficiency is { } nutrition)
        {
            writer.Write(nutrition.SubsistenceMicroPerWholeGood);
            writer.Write(nutrition.BetaNumerator); writer.Write(nutrition.BetaDenominator);
        }
        writer.Write(genesis.Civilizations.Records.Count);
        foreach(var row in genesis.Civilizations.Records)
        {
            writer.Write(row.Id.Value);
            writer.Write(row.StartCellId?.Value ?? 0UL);
        }
        if(hasRing)
        {
            RequireCount(genesis.Diplomacy.MandatoryWarRing.Count);
            writer.Write(genesis.Diplomacy.MandatoryWarRing.Count);
            foreach(var member in genesis.Diplomacy.MandatoryWarRing)writer.Write(member.Value);
        }
        writer.Write(genesis.Workers.Workers.Count);
        foreach(var worker in genesis.Workers.Workers)
        {
            writer.Write(worker.Id.Value);
            writer.Write(worker.Owner.Value);
            writer.Write(worker.CellId.Value);
            writer.Write(worker.Commodity.Value);
            writer.Write(worker.OutputMicroPerTurn);
            writer.Write((uint)worker.Activity);
            writer.Write(worker.DemandMultiplierMicro);
            writer.Write(worker.TacticalTileId!.Value.FineStrategicCellId.Value);
            writer.Write((uint)worker.Occupation!.Value);
            writer.Write(worker.NatalNode?.FineStrategicCellId.Value ?? 0UL);
            writer.Write(worker.BirthWaitTurns ?? ulong.MaxValue);
        }
        writer.Write(steps.Count);
        foreach(var step in steps)
        {
            writer.Write(step.Owner.Value);
            writer.Write(step.Worker.Value);
            writer.Write(step.Origin.FineStrategicCellId.Value);
            writer.Write(step.Target.FineStrategicCellId.Value);
        }
        WriteHash(writer,hasher.Compute(current));
    }

    public static Session Read(Stream source,SuefPreparedWorldGeography geography)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(geography);
        using var reader=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            if(!ReadExact(reader,Magic.Length).SequenceEqual(Magic))
                throw new InvalidDataException("Invalid SUEF archive magic.");
            uint format=reader.ReadUInt32();
            if ((format!=FormatVersion && format!=NutritionFormatVersion && format!=MandatoryWarRingFormatVersion) ||
                reader.ReadUInt32()!=SuefExplorationRuntimeState.PolicyVersion ||
                reader.ReadInt32()!=SuefPreparedWorldGeography.SignatureFormatVersion ||
                !ReadExact(reader,32).SequenceEqual(Convert.FromHexString(geography.Sha256Hex)))
                throw new InvalidDataException("Archive does not match SUEF format, policy or exact geography.");
            var expectedGenesis=ReadHash(reader);
            bool hasRing=format==MandatoryWarRingFormatVersion;
            bool hasNutrition=format==NutritionFormatVersion;
            if(hasRing)
            {
                byte flag=reader.ReadByte();
                if(flag>1)throw new InvalidDataException("Invalid opening nutrition flag.");
                hasNutrition=flag==1;
            }
            var nutrition=hasNutrition?new SuefNutritionPolicy(reader.ReadUInt64(),reader.ReadUInt64(),reader.ReadUInt64()):null;
            var civilizationCount=ReadCount(reader);
            var civilizations=new List<CivilizationRuntimeRecord>();
            for(int i=0;i<civilizationCount;i++)
            {
                var id=new CivilizationId(reader.ReadUInt64());
                var start=reader.ReadUInt64();
                civilizations.Add(start==0UL?new CivilizationRuntimeRecord(id):
                    new CivilizationRuntimeRecord(id,new StrategicCellId(start)));
            }
            BaselineDiplomacyRuntimeState? diplomacy=null;
            if(hasRing)
            {
                int ringCount=ReadCount(reader);
                if(ringCount==0||ringCount!=civilizationCount)throw new InvalidDataException("Incomplete founding ring.");
                var order=new CivilizationId[ringCount];
                for(int i=0;i<ringCount;i++)order[i]=new CivilizationId(reader.ReadUInt64());
                diplomacy=BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(order);
                if(!order.SequenceEqual(diplomacy.MandatoryWarRing))throw new InvalidDataException("Noncanonical founding ring order.");
            }
            var workerCount=ReadCount(reader);
            var workers=new List<PhysicalWorkerRuntimeRecord>();
            PhysicalTacticalTileId Tile(ulong id)=>new(geography.PhysicalIdentity.PhysicalParameters,new StrategicCellId(id));
            for(int i=0;i<workerCount;i++)
            {
                var id=new PhysicalWorkerId(reader.ReadUInt64());
                var owner=new CivilizationId(reader.ReadUInt64());
                var region=new StrategicCellId(reader.ReadUInt64());
                var commodity=new CommodityId(reader.ReadUInt32());
                var output=reader.ReadUInt64();
                var activity=(PhysicalWorkerActivity)reader.ReadUInt32();
                var demand=reader.ReadUInt32();
                var tile=Tile(reader.ReadUInt64());
                var occupation=(PhysicalWorkerOccupation)reader.ReadUInt32();
                var natal=reader.ReadUInt64();
                var birth=reader.ReadUInt64();
                workers.Add(new(id,owner,region,commodity,output,activity,demand,tile,occupation,
                    natalNode:natal==0UL?null:Tile(natal),
                    birthWaitTurns:birth==ulong.MaxValue?null:birth));
            }
            var session=Session.Create(geography,new CivilizationRuntimeState(civilizations),
                new PhysicalWorkerRuntimeState(workers,true,true),nutrition,diplomacy);
            var hasher=new CanonicalWorldStateHasher();
            if (hasher.Compute(session.Genesis)!=expectedGenesis)
                throw new InvalidDataException("Archive genesis hash mismatch.");
            var stepCount=ReadCount(reader);
            for(int i=0;i<stepCount;i++)
            {
                var step=new SuefFounderStep(new CivilizationId(reader.ReadUInt64()),
                    new PhysicalWorkerId(reader.ReadUInt64()),Tile(reader.ReadUInt64()),Tile(reader.ReadUInt64()));
                if (session.TryStep(step)!=SuefExplorationStepResult.Moved)
                    throw new InvalidDataException("Archive contains rejected physical movement.");
            }
            if (hasher.Compute(session.Current)!=ReadHash(reader))
                throw new InvalidDataException("Archive final state hash mismatch.");
            if (reader.BaseStream.ReadByte()!=-1)
                throw new InvalidDataException("Unexpected data after replay archive.");
            return session;
        }
        catch(Exception ex) when (ex is EndOfStreamException or ArgumentException or InvalidOperationException or OverflowException)
        {
            throw new InvalidDataException("Invalid or truncated SUEF replay archive.",ex);
        }
    }

    private static void RequireCount(int count)
    {
        if (count<0 || count>MaxRows) throw new InvalidDataException("Archive row count outside laboratory limit.");
    }

    private static int ReadCount(BinaryReader reader)
    {
        var count=reader.ReadInt32();
        RequireCount(count);
        return count;
    }

    private static byte[] ReadExact(BinaryReader reader,int length)
    {
        var bytes=reader.ReadBytes(length);
        if (bytes.Length!=length) throw new EndOfStreamException();
        return bytes;
    }

    private static void WriteHash(BinaryWriter writer,WorldStateHash hash)
    {
        writer.Write(hash.FormatVersion);
        writer.Write(Convert.FromHexString(hash.HexDigest));
    }

    private static WorldStateHash ReadHash(BinaryReader reader)
        => new(reader.ReadUInt32(),Convert.ToHexString(ReadExact(reader,32)));
}
