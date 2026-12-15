using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// One trusted controller owns the immutable route. No saved economic
// forecast, cursor, cash balance or new funding authority is accepted.
internal sealed class SuefStrategicCommitmentController
{
    private readonly SuefConsecutiveEconomicSession _session;
    internal CivilizationId Owner { get; }
    internal SuefStrategicExpansionCommitment? Commitment { get; private set; }

    private SuefStrategicCommitmentController(SuefConsecutiveEconomicSession session,CivilizationId owner,
        SuefStrategicExpansionCommitment commitment)
    { _session=session;Owner=owner;Commitment=commitment; }

    internal static SuefStrategicCommitmentController Attach(SuefConsecutiveEconomicSession session,
        CivilizationId owner,SuefStrategicExpansionCommitment commitment)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(commitment);
        if(commitment.Candidate.FirstStep.Owner!=owner)
            throw new InvalidOperationException("Strategic commitment owner mismatch.");
        var frozen=commitment with {Candidate=commitment.Candidate with {
            Route=Array.AsReadOnly(commitment.Candidate.Route.ToArray())}};
        var opening=session.LatestAccepted??throw new InvalidOperationException("Missing accepted strategic opening.");
        _=session.PrepareStrategicExpansionContinuation(frozen,opening);
        return new(session,owner,frozen);
    }

    internal SuefStrategicContinuation Continue(bool manualCommitmentsPending=false)
    {
        if(Commitment is not { } identity)
            return new(SuefStrategicContinuationStatus.Complete,null);
        var opening=_session.LatestAccepted??throw new InvalidOperationException("Missing accepted strategic opening.");
        var result=_session.ContinueStrategicExpansion(identity,opening,manualCommitmentsPending);
        if(result.Status==SuefStrategicContinuationStatus.Complete)Commitment=null;
        return result;
    }

    internal void Write(Stream destination)
    {
        var identity=Commitment??throw new InvalidOperationException("No strategic commitment to save.");
        var opening=_session.LatestAccepted??throw new InvalidOperationException("Missing accepted strategic opening.");
        _=_session.PrepareStrategicExpansionContinuation(identity,opening);
        SuefStrategicCommitmentArchive.Write(destination,
            _session.CurrentProvider.Geography.Surface.Source.World.PhysicalTopology.Parameters,opening.Hash,identity);
    }
}

// Bounded auxiliary payload for a pending strategic commitment. Pair with
// the accepted economic replay; neither replaces the other. SHA256 detects
// accidental corruption, not adversarial modification or authorization.
internal static class SuefStrategicCommitmentArchive
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFST");
    internal const uint FormatVersion=1U;
    private const int MaxPayloadBytes=512;

    internal static void Write(Stream destination,GoldbergParameters physical,WorldStateHash openingHash,
        SuefStrategicExpansionCommitment identity)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(identity);
        if(!physical.IsValid)throw new ArgumentException("Invalid strategic geography.");
        var route=identity.Candidate;
        var first=route.FirstStep;
        if(route.Hops is <1 or >16 || route.Route.Distinct().Count()!=route.Route.Count ||
            route.Route[0]!=first.Origin || route.Route[1]!=first.Target)
            throw new InvalidDataException("Invalid strategic route shape.");
        using var payload=new MemoryStream();
        using(var w=new BinaryWriter(payload,Encoding.UTF8,leaveOpen:true))
        {
            void Hash(WorldStateHash hash)
            {
                var bytes=Convert.FromHexString(hash.HexDigest);
                if(bytes.Length!=32)throw new InvalidDataException("Invalid strategic hash.");
                w.Write(hash.FormatVersion);w.Write(bytes);
            }
            void Tile(PhysicalTacticalTileId tile)
            {
                ulong id=tile.FineStrategicCellId.Value;
                if(id==0UL || id>physical.StrategicCellCount ||
                    tile!=new PhysicalTacticalTileId(physical,new StrategicCellId(id)))
                    throw new InvalidDataException("Invalid strategic route tile.");
                w.Write(id);
            }
            w.Write(Magic);w.Write(FormatVersion);w.Write(physical.M);w.Write(physical.N);
            Hash(openingHash);Hash(identity.FirstCloseHash);
            w.Write(first.Owner.Value);w.Write(first.Worker.Value);
            w.Write(route.SourceProvince.Value);w.Write(route.DestinationProvince.Value);
            w.Write(route.FirstCrossingDurationMicro);
            w.Write(route.Route.Count);
            foreach(var node in route.Route)Tile(node);
            w.Write((int)identity.Strategy);w.Write(identity.GroundHop);
            w.Write(identity.Builder?.Value??0UL);w.Write(identity.GroundProjectId??0UL);
            w.Write(identity.ProductiveProjectId??0UL);
        }
        var data=payload.ToArray();
        if(data.Length>MaxPayloadBytes)throw new InvalidDataException("Strategic payload too large.");
        using var writer=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        writer.Write(data.Length);writer.Write(data);writer.Write(SHA256.HashData(data));
    }

    internal static SuefStrategicCommitmentController Read(Stream source,SuefConsecutiveEconomicSession session,
        CivilizationId owner)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(session);
        using var reader=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            int length=reader.ReadInt32();
            if(length<=0 || length>MaxPayloadBytes)throw new InvalidDataException("Strategic payload size invalid.");
            var data=reader.ReadBytes(length);var digest=reader.ReadBytes(32);
            if(data.Length!=length || digest.Length!=32 ||
                !CryptographicOperations.FixedTimeEquals(digest,SHA256.HashData(data)) || source.ReadByte()!=-1)
                throw new InvalidDataException("Strategic payload checksum or length mismatch.");
            using var r=new BinaryReader(new MemoryStream(data,writable:false));
            var physical=session.CurrentProvider.Geography.Surface.Source.World.PhysicalTopology.Parameters;
            if(!r.ReadBytes(Magic.Length).SequenceEqual(Magic) || r.ReadUInt32()!=FormatVersion ||
                r.ReadInt32()!=physical.M || r.ReadInt32()!=physical.N)
                throw new InvalidDataException("Strategic payload version or geography mismatch.");
            WorldStateHash Hash()=>new(r.ReadUInt32(),Convert.ToHexString(r.ReadBytes(32)));
            ulong Positive()
            {
                ulong n=r.ReadUInt64();
                if(n==0UL)throw new InvalidDataException("Zero strategic identity.");
                return n;
            }
            StrategicCellId Cell()
            {
                ulong id=Positive();
                if(id>physical.StrategicCellCount)throw new InvalidDataException("Strategic tile outside world.");
                return new(id);
            }
            var openingHash=Hash();var firstHash=Hash();
            if(session.LatestAccepted?.Hash!=openingHash)
                throw new InvalidDataException("Strategic archive does not match current replay opening.");
            var savedOwner=new CivilizationId(Positive());
            if(savedOwner!=owner)throw new InvalidDataException("Strategic archive owner mismatch.");
            var worker=new PhysicalWorkerId(Positive());
            var sourceProvince=Cell();var destinationProvince=Cell();
            ulong duration=Positive();
            int count=r.ReadInt32();
            if(count is <2 or >17)throw new InvalidDataException("Strategic route count invalid.");
            var tiles=new PhysicalTacticalTileId[count];
            for(int i=0;i<count;i++)tiles[i]=new(physical,Cell());
            var strategy=(SuefProvincialExpansionStrategy)r.ReadInt32();int hop=r.ReadInt32();
            ulong builder=r.ReadUInt64(),ground=r.ReadUInt64(),productive=r.ReadUInt64();
            if(r.BaseStream.ReadByte()!=-1)throw new InvalidDataException("Trailing strategic payload bytes.");
            var candidate=new SuefStrategicExpansionCandidate(new(owner,worker,tiles[0],tiles[1]),
                sourceProvince,destinationProvince,Array.AsReadOnly(tiles),duration);
            var identity=new SuefStrategicExpansionCommitment(candidate,firstHash,strategy,hop,
                builder==0UL?null:new PhysicalWorkerId(builder),ground==0UL?null:ground,
                productive==0UL?null:productive);
            return SuefStrategicCommitmentController.Attach(session,owner,identity);
        }
        catch(Exception ex) when(ex is EndOfStreamException or ArgumentException or OverflowException or InvalidOperationException)
        { throw new InvalidDataException("Invalid or truncated strategic commitment.",ex); }
    }
}
