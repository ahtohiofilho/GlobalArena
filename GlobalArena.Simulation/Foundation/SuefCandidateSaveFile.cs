using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Candidate-only persistence contract. Bump RecipeVersion when candidate
// world generation, fixed rules or AI planning configuration changes.
// No compatibility with arbitrary laboratory profiles is implied.
internal sealed record SuefCandidateRecipe(ulong Seed,int Physical,int Civilizations,
    uint Version=SuefCandidateSaveFile.RecipeVersion)
{
    internal SuefExperimentalStartConfiguration Compose()
        =>SuefCandidateSaveFile.IsElectricalRecipe(Version)
            ?SuefExperimentalStartup.ElectricalCandidate(Seed,Physical,Civilizations,volcanicGeography:Version is SuefCandidateSaveFile.VolcanicRecipeVersion or SuefCandidateSaveFile.NaturalGenerationRecipeVersion,
                naturalGeneration:Version==SuefCandidateSaveFile.NaturalGenerationRecipeVersion)
            :SuefCandidateSaveFile.IsTerritorialRecipe(Version)
            ?SuefExperimentalStartup.TerritorialCandidate(Seed,Physical,Civilizations,
                allocateArrivals:Version==SuefCandidateSaveFile.TerritorialArrivalRecipeVersion)
            :SuefExperimentalStartup.Candidate(Seed,Physical,Civilizations,Version);
}

// Retain the original recipe with the authoritative session. No viewer
// snapshots or caller-selected policies are accepted as a save source.
internal sealed class SuefCandidateGame
{
    internal SuefCandidateRecipe Recipe { get; }
    internal SuefNewGameSession Game { get; }
    private SuefCandidateGame(SuefCandidateRecipe recipe,SuefNewGameSession game)
    { Recipe=recipe; Game=game; }

    internal static SuefCandidateGame Start(SuefCandidateRecipe recipe)
        =>new(recipe,recipe.Compose().Start());

    internal void Save(string path)
    {
        using var replay=new MemoryStream();
        SuefEconomicReplayArchive.Write(replay,Game.Session);
        using var continuation=new MemoryStream();
        var physical=Recipe.Compose().World.Physical;
        var intent=Game.Player.CaptureContinuation();
        if(SuefCandidateSaveFile.IsElectricalRecipe(Recipe.Version))
            SuefElectricalContinuationEnvelope.Write(continuation,physical,intent);
        else if(SuefCandidateSaveFile.IsTerritorialRecipe(Recipe.Version))
            SuefTerritorialContinuationEnvelope.Write(continuation,physical,intent);
        else SuefPlayerContinuationArchive.Write(continuation,physical,intent);
        SuefCandidateSaveFile.WriteAtomic(path,stream=>SuefCandidateSaveFile.Write(stream,Recipe,
            replay.ToArray(),continuation.ToArray()));
    }

    internal static SuefCandidateGame Load(string path)
    {
        using var file=File.OpenRead(path);
        var payload=SuefCandidateSaveFile.Read(file);
        var config=payload.Recipe.Compose();
        using var continuation=new MemoryStream(payload.Continuation,writable:false);
        bool territorial=SuefCandidateSaveFile.IsTerritorialRecipe(payload.Recipe.Version);
        var intent=territorial?null:SuefPlayerContinuationArchive.Read(continuation,config.World.Physical);
        using var replay=new MemoryStream(payload.Replay,writable:false);
        // Generate independently from the saved recipe. The replay verifies
        // both the opening identity and every accepted economic close.
        var accepted=config.RestoreAccepted(replay);
        intent??=SuefCandidateSaveFile.IsElectricalRecipe(payload.Recipe.Version)
            ?SuefElectricalContinuationEnvelope.Read(continuation,config.World.Physical,accepted.Session)
            :SuefTerritorialContinuationEnvelope.Read(continuation,config.World.Physical,accepted.Session);
        var player=SuefPlayerSession.RestoreContinuation(accepted.Session,config.Human,config.Ai,intent);
        return new(payload.Recipe,new(accepted.Geography,accepted.Session,player));
    }
}

internal sealed record SuefCandidateSavePayload(SuefCandidateRecipe Recipe,byte[] Replay,byte[] Continuation);

internal static class SuefCandidateSaveFile
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFS1");
    internal const uint FormatVersion=1U;
    internal const uint RecipeVersion=3U;
    // Explicit opt-in recipe, not a replacement for the current default.
    internal const uint TerritorialRecipeVersion=5U;
    internal const uint TerritorialArrivalRecipeVersion=6U;
    internal const uint ElectricalRecipeVersion=7U;
    internal const uint VolcanicRecipeVersion=8U;
    internal const uint NaturalGenerationRecipeVersion=9U;
    internal static bool IsElectricalRecipe(uint version)=>version is ElectricalRecipeVersion or VolcanicRecipeVersion or NaturalGenerationRecipeVersion;
    internal static bool IsTerritorialRecipe(uint version)=>version is TerritorialRecipeVersion or TerritorialArrivalRecipeVersion or ElectricalRecipeVersion or VolcanicRecipeVersion or NaturalGenerationRecipeVersion;
    private const int MaxReplayBytes=256*1024*1024;
    private const int MaxContinuationBytes=8*1024*1024;
    private const int HeaderBytes=40;
    private const int DigestBytes=32;

    private static void RequireLengths(int replay,int continuation)
    {
        if(replay<=0 || replay>MaxReplayBytes || continuation<=0 || continuation>MaxContinuationBytes)
            throw new InvalidDataException("Save payload size outside supported limits.");
    }

    internal static void Write(Stream destination,SuefCandidateRecipe recipe,byte[] replay,byte[] continuation)
    {
        ArgumentNullException.ThrowIfNull(destination);
        recipe.Compose();
        RequireLengths(replay.Length,continuation.Length);
        using var header=new MemoryStream(HeaderBytes);
        using(var w=new BinaryWriter(header,Encoding.UTF8,leaveOpen:true))
        {
            w.Write(Magic);w.Write(FormatVersion);w.Write(recipe.Version);
            w.Write(recipe.Seed);w.Write(recipe.Physical);w.Write(recipe.Civilizations);
            w.Write(replay.Length);w.Write(continuation.Length);
        }
        var bytes=header.ToArray();
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(var part in new[]{bytes,replay,continuation})
        { digest.AppendData(part);destination.Write(part); }
        destination.Write(digest.GetHashAndReset());
    }

    internal static SuefCandidateSavePayload Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var r=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            byte[] Exact(int length)
            {
                var data=r.ReadBytes(length);
                if(data.Length!=length) throw new EndOfStreamException();
                return data;
            }
            var header=Exact(HeaderBytes);
            using var h=new BinaryReader(new MemoryStream(header,writable:false));
            if(!h.ReadBytes(Magic.Length).SequenceEqual(Magic) || h.ReadUInt32()!=FormatVersion)
                throw new InvalidDataException("Unsupported SUEF save format.");
            uint version=h.ReadUInt32();
            if(version is not (1U or 2U or 3U or 4U or TerritorialRecipeVersion or TerritorialArrivalRecipeVersion or ElectricalRecipeVersion or VolcanicRecipeVersion or NaturalGenerationRecipeVersion))
                throw new InvalidDataException("Unsupported SUEF candidate recipe version.");
            var recipe=new SuefCandidateRecipe(h.ReadUInt64(),h.ReadInt32(),h.ReadInt32(),version);
            int replayLength=h.ReadInt32(),continuationLength=h.ReadInt32();
            RequireLengths(replayLength,continuationLength);
            if(source.CanSeek && source.Length-source.Position!=(long)replayLength+continuationLength+DigestBytes)
                throw new InvalidDataException("Save length mismatch.");
            // Validate bounded recipe before expensive world generation.
            recipe.Compose();
            var replay=Exact(replayLength);
            var continuation=Exact(continuationLength);
            var expected=Exact(DigestBytes);
            using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            digest.AppendData(header);digest.AppendData(replay);digest.AppendData(continuation);
            if(!CryptographicOperations.FixedTimeEquals(expected,digest.GetHashAndReset()) || source.ReadByte()!=-1)
                throw new InvalidDataException("Save checksum or trailing data mismatch.");
            return new(recipe,replay,continuation);
        }
        catch(Exception ex) when(ex is EndOfStreamException or ArgumentException or OverflowException)
        { throw new InvalidDataException("Invalid or truncated SUEF save.",ex); }
    }

    // Same-directory temporary file, exclusive creation, durable content
    // flush, then overwrite rename. Do not delete the previous save first.
    // Single-writer local filesystem contract, not cloud synchronization.
    internal static void WriteAtomic(string path,Action<Stream> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        string target=Path.GetFullPath(path);
        string directory=Path.GetDirectoryName(target)??throw new ArgumentException("Save path needs a directory.");
        string temp=Path.Combine(directory,"."+Path.GetFileName(target)+"."+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                write(output);
                output.Flush(flushToDisk:true);
            }
            File.Move(temp,target,overwrite:true);
        }
        finally
        {
            // Cleanup must not mask the original failure.
            try { if(File.Exists(temp)) File.Delete(temp); }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }
    }
}

// Recipe 5 only: combine the existing continuation and strategic codecs.
// The outer save already binds both payloads to the recipe and replay.
// No changes to the historical continuation versions or strategic format.
internal static class SuefTerritorialContinuationEnvelope
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFT1");
    private const int MaxIntentBytes=8*1024*1024-1024;
    private const int MaxRouteBytes=548; // 4-byte length + 512 payload + 32 digest

    internal static void Write(Stream destination,GoldbergParameters physical,SuefPlayerContinuation intent)
    {
        using var local=new MemoryStream();
        SuefPlayerContinuationArchive.Write(local,physical,intent with {StrategicCommitment=null});
        using var route=new MemoryStream();
        ulong strategicOwner=0UL;
        if(intent.StrategicCommitment is { } identity)
        {
            strategicOwner=identity.Candidate.FirstStep.Owner.Value;
            if(strategicOwner==0UL)throw new InvalidDataException("Invalid strategic owner.");
            SuefStrategicCommitmentArchive.Write(route,physical,intent.OpeningHash,identity);
        }
        if(local.Length<=0 || local.Length>MaxIntentBytes || route.Length>MaxRouteBytes)
            throw new InvalidDataException("Territorial continuation exceeds bounds.");
        using var w=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        w.Write(Magic);w.Write((int)local.Length);w.Write(strategicOwner);w.Write((int)route.Length);
        w.Write(local.ToArray());w.Write(route.ToArray());
    }

    internal static SuefPlayerContinuation Read(Stream source,GoldbergParameters physical,
        SuefConsecutiveEconomicSession accepted)
    {
        using var r=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            byte[] Exact(int length)
            {
                var bytes=r.ReadBytes(length);
                if(bytes.Length!=length)throw new EndOfStreamException();
                return bytes;
            }
            if(!Exact(Magic.Length).SequenceEqual(Magic))throw new InvalidDataException("Invalid territorial continuation format.");
            int localLength=r.ReadInt32();ulong owner=r.ReadUInt64();int routeLength=r.ReadInt32();
            if(localLength<=0 || localLength>MaxIntentBytes || routeLength<0 || routeLength>MaxRouteBytes ||
                (owner==0UL)!=(routeLength==0))
                throw new InvalidDataException("Invalid territorial continuation lengths or owner.");
            var intent=SuefPlayerContinuationArchive.Read(new MemoryStream(Exact(localLength),writable:false),physical);
            if(intent.OpeningHash!=new GlobalArena.Simulation.CanonicalWorldStateHasher().Compute(accepted.Current))
                throw new InvalidDataException("Territorial continuation opening mismatch.");
            var route=Exact(routeLength);
            if(source.ReadByte()!=-1)throw new InvalidDataException("Trailing territorial continuation bytes.");
            if(owner==0UL)return intent;
            var identity=SuefStrategicCommitmentArchive.Read(new MemoryStream(route,writable:false),
                accepted,new CivilizationId(owner)).Commitment;
            return intent with {StrategicCommitment=identity};
        }
        catch(Exception ex) when(ex is EndOfStreamException or ArgumentException or OverflowException)
        { throw new InvalidDataException("Invalid or truncated territorial continuation.",ex); }
    }
}
