using System.Buffers.Binary;
using System.Security.Cryptography;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached presentation identity. Not a new character or gameplay trait.
internal sealed record SuefAssignedPersonalName(SuefLinguisticMatrix Matrix,
    SuefPersonalNameForm Form,string DisplayName);

// Derive immutable naming keys from linguistic origin, never current
// location, activity, color, roster position, current owner or turn.
// V1 is a proposed assignment policy; publication/persistence follows.
internal static class SuefPersonalNameAssignment
{
    internal const uint Version=1U;
    // Stable, separate binary domains. Never reuse or renumber these tags.
    private const ulong MatrixDomain=0x47414E4D41540101UL;
    private const ulong WorkerDomain=0x47414E574F520101UL;
    private const ulong CommanderDomain=0x47414E434D440101UL;

    internal static SuefLinguisticMatrix MatrixFor(ulong worldSeed,CivilizationId civilization)
    {
        if(!civilization.IsValid)throw new ArgumentException("Require valid civilization identity.",nameof(civilization));
        var random=new DeterministicRandom(new SimulationSeed(Key(MatrixDomain,worldSeed,civilization.Value,0UL)));
        var matrices=SuefPersonalNameCatalogue.Matrices;
        return matrices[Draw(random,matrices.Count)];
    }

    internal static SuefAssignedPersonalName Worker(ulong worldSeed,PhysicalWorkerId worker,CivilizationId linguisticOriginOwner)
    {
        if(!worker.IsValid)throw new ArgumentException("Require valid worker identity.",nameof(worker));
        return Assign(WorkerDomain,worldSeed,linguisticOriginOwner,worker.Value);
    }

    // Inherited linguistic origin survives capture and later generations.
    // Acquisition owner remains a separate economic accounting fact.
    internal static SuefAssignedPersonalName Worker(ulong worldSeed,SuefExplorationRuntimeState.Observation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return Worker(worldSeed,observation.Worker,observation.LinguisticOriginOwner);
    }

    // Read-only projection of an accepted physical census. The seed
    // comes from its actual prepared planet, not caller-supplied metadata.
    internal static IReadOnlyDictionary<PhysicalWorkerId,SuefAssignedPersonalName> Workers(
        WorldState state,SuefPreparedFaultWorld world)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(world);
        if(state.WorldBinding!=RuntimeWorldBinding.FromRecomposedSuef(world)||
            state.SuefExploration is not { } exploration)
            throw new ArgumentException("Require matching recomposed world and worker observations.");
        exploration.RequireMatches(state.Workers);
        ulong seed=world.Donor.PhysicalIdentity.Seed;
        return new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalWorkerId,SuefAssignedPersonalName>(
            exploration.Observations.ToDictionary(o=>o.Worker,o=>Worker(seed,o)));
    }

    // Future presentation adapter only. No military acquisition or
    // commander runtime state is created by this function.
    internal static SuefAssignedPersonalName Commander(ulong worldSeed,MilitaryUnitId unit,CivilizationId acquisitionOwner)
    {
        if(!unit.IsValid)throw new ArgumentException("Require valid military identity.",nameof(unit));
        return Assign(CommanderDomain,worldSeed,acquisitionOwner,unit.Value);
    }

    private static SuefAssignedPersonalName Assign(ulong domain,ulong worldSeed,CivilizationId owner,ulong id)
    {
        var matrix=MatrixFor(worldSeed,owner);
        var random=new DeterministicRandom(new SimulationSeed(Key(domain,worldSeed,owner.Value,id)));
        // Provisional equal grammatical-form sampling, independent of
        // occupation or unit type. No actual sex/demographic state.
        var form=(random.NextUInt64()&1UL)==0UL?SuefPersonalNameForm.Masculine:SuefPersonalNameForm.Feminine;
        return new(matrix,form,SuefPersonalNameGrammar.Generate(matrix,form,random.NextUInt64()));
    }

    private static int Draw(DeterministicRandom random,int count)
    {
        ulong n=checked((ulong)count),threshold=unchecked(0UL-n)%n;
        ulong value;
        do {value=random.NextUInt64();} while(value<threshold);
        return checked((int)(value%n));
    }

    private static ulong Key(ulong domain,ulong worldSeed,ulong owner,ulong entity)
    {
        Span<byte> input=stackalloc byte[32];
        BinaryPrimitives.WriteUInt64LittleEndian(input,domain);
        BinaryPrimitives.WriteUInt64LittleEndian(input[8..],worldSeed);
        BinaryPrimitives.WriteUInt64LittleEndian(input[16..],owner);
        BinaryPrimitives.WriteUInt64LittleEndian(input[24..],entity);
        Span<byte> hash=stackalloc byte[32];
        SHA256.HashData(input,hash);
        return BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }
}
