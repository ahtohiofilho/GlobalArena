using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefProvinceNamingRequest(StrategicCellId Province,CivilizationId FirstOwner);
internal sealed record SuefAssignedProvinceName(StrategicCellId Province,CivilizationId FirstOwner,
    SuefLinguisticMatrix Matrix,string DisplayName);

// Detached append-only naming history. Requests are supplied only by the
// future verified lifecycle publisher; they do not establish territorial rights.
internal sealed class SuefProvinceNameAssignment
{
    internal const uint Version=1U;
    private const ulong ProvinceDomain=0x47414E5052560101UL;
    internal ulong WorldSeed {get;}
    internal ulong ProvinceCount {get;}
    internal IReadOnlyDictionary<StrategicCellId,SuefAssignedProvinceName> Names {get;}

    private SuefProvinceNameAssignment(ulong seed,ulong provinceCount,
        Dictionary<StrategicCellId,SuefAssignedProvinceName> names)
    {
        WorldSeed=seed;ProvinceCount=provinceCount;
        Names=new ReadOnlyDictionary<StrategicCellId,SuefAssignedProvinceName>(names);
    }

    internal static SuefProvinceNameAssignment Empty(ulong worldSeed,ulong provinceCount)
    {
        // Every canonical matrix must be sufficient even if all provinces
        // use it. Reject unsupported larger worlds before assigning names.
        if(provinceCount==0UL||provinceCount>(ulong)SuefToponymCatalogue.CompletedMatrices
            .Min(m=>RequireLexicon(m).Capacity))
            throw new ArgumentOutOfRangeException(nameof(provinceCount));
        return new(worldSeed,provinceCount,new());
    }

    internal SuefProvinceNameAssignment Append(IEnumerable<SuefProvinceNamingRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var batch=requests.ToArray();
        if(batch.Any(r=>r is null||!r.Province.IsValid||r.Province.Value>ProvinceCount||!r.FirstOwner.IsValid))
            throw new ArgumentException("Require valid province and first naming owner.",nameof(requests));
        // Existing names never change, including when the current owner
        // differs. A new province requires one unambiguous naming owner.
        var additions=batch.Where(r=>!Names.ContainsKey(r.Province))
            .GroupBy(r=>r.Province).OrderBy(g=>g.Key.Value)
            .Select(g=>{
                var owners=g.Select(r=>r.FirstOwner).Distinct().ToArray();
                if(owners.Length!=1)throw new ArgumentException("Conflicting first naming owners.",nameof(requests));
                return new SuefProvinceNamingRequest(g.Key,owners[0]);
            }).ToArray();
        if(additions.Length==0)return this;
        var next=Names.ToDictionary(p=>p.Key,p=>p.Value);
        var used=Names.Values.Select(n=>n.DisplayName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var r in additions)
        {
            var matrix=SuefPersonalNameAssignment.MatrixFor(WorldSeed,r.FirstOwner);
            var lexicon=RequireLexicon(matrix);
            var random=new DeterministicRandom(new SimulationSeed(Key(WorldSeed,r.Province.Value,r.FirstOwner.Value)));
            string name=ChooseAvailable(lexicon,used,random);
            if(!used.Add(name))throw new InvalidOperationException("Duplicate planetary name.");
            next.Add(r.Province,new(r.Province,r.FirstOwner,matrix,name));
        }
        return new(WorldSeed,ProvinceCount,next);
    }

    // Exact uniform index over the still-available forms, conditional on
    // the deterministic stream. No collision retry loop, invented suffix
    // or foreign-language fallback. Two bounded scans, no scratch array.
    internal static string ChooseAvailable(SuefToponymLexicon lexicon,
        IReadOnlySet<string> used,DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(used);
        ArgumentNullException.ThrowIfNull(random);
        int count=0;
        foreach(string name in lexicon.Forms)
            if(!used.Contains(name))count++;
        if(count==0)throw new InvalidOperationException("Province naming inventory exhausted.");
        ulong n=(ulong)count,threshold=unchecked(0UL-n)%n,value;
        do {value=random.NextUInt64();} while(value<threshold);
        int rank=(int)(value%n);
        foreach(string name in lexicon.Forms)
            if(!used.Contains(name)&&rank--==0)return name;
        throw new InvalidOperationException("Available naming inventory changed during selection.");
    }

    private static SuefToponymLexicon RequireLexicon(SuefLinguisticMatrix matrix)
        =>SuefToponymCatalogue.TryGet(matrix,out var lexicon)?lexicon!:
            throw new InvalidOperationException("Missing canonical province naming matrix.");

    private static ulong Key(ulong worldSeed,ulong province,ulong firstOwner)
    {
        Span<byte> input=stackalloc byte[32];
        BinaryPrimitives.WriteUInt64LittleEndian(input,ProvinceDomain);
        BinaryPrimitives.WriteUInt64LittleEndian(input[8..],worldSeed);
        BinaryPrimitives.WriteUInt64LittleEndian(input[16..],province);
        BinaryPrimitives.WriteUInt64LittleEndian(input[24..],firstOwner);
        Span<byte> hash=stackalloc byte[32];
        SHA256.HashData(input,hash);
        return BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }
}
