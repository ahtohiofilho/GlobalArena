using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Environmental modifiers are policy parameters, not extra unit attributes.
// Productive sites are not fortifications. Only commissioned surviving own
// ground crossing capital improves travel on that particular crossing.
internal sealed record SuefTerrainProtection(SuefTerrainKind Terrain,uint MultiplierMicro);

internal sealed class SuefMilitaryEnvironmentPolicy
{
    internal const uint Scale=1_000_000U;
    internal IReadOnlyList<SuefTerrainProtection> TerrainProtection {get;}
    private readonly IReadOnlyDictionary<SuefTerrainKind,uint> _cover;
    internal ulong GroundCapitalReferenceMicro {get;}
    internal uint MaxTravelReductionMicro {get;}

    internal SuefMilitaryEnvironmentPolicy(IEnumerable<SuefTerrainProtection> cover,
        ulong groundCapitalReferenceMicro,uint maxTravelReductionMicro)
    {
        ArgumentNullException.ThrowIfNull(cover);
        var rows=cover.ToArray();
        if(rows.Any(r=>r is null || !Enum.IsDefined(r.Terrain) || r.MultiplierMicro is <Scale or >2*Scale) ||
            rows.Select(r=>r.Terrain).Distinct().Count()!=rows.Length ||
            groundCapitalReferenceMicro==0UL || maxTravelReductionMicro>Scale/2U)
            throw new ArgumentException("Require unique bounded cover and positive ground capital reference.");
        TerrainProtection=Array.AsReadOnly(rows.OrderBy(r=>r.Terrain).ToArray());
        _cover=rows.ToDictionary(r=>r.Terrain,r=>r.MultiplierMicro);
        GroundCapitalReferenceMicro=groundCapitalReferenceMicro;
        MaxTravelReductionMicro=maxTravelReductionMicro;
    }

    internal uint Cover(SuefTerrainKind terrain)=>_cover.GetValueOrDefault(terrain,Scale);

    internal ulong DurationMicro(int naturalEffort,uint speed,ulong survivingCapitalMicro)
    {
        if(naturalEffort<=0 || speed==0U)throw new ArgumentException("Positive effort and mobility required.");
        uint reduction=checked((uint)((UInt128)Math.Min(survivingCapitalMicro,GroundCapitalReferenceMicro)*
            MaxTravelReductionMicro/GroundCapitalReferenceMicro));
        UInt128 numerator=(UInt128)(uint)naturalEffort*(Scale-reduction);
        return checked((ulong)((numerator+speed-1U)/speed));
    }

    internal static IReadOnlyDictionary<SuefCapitalAssetKey,ulong> OwnGroundCapital(WorldState opening)
        =>opening.Constructions.Projects.Where(p=>p.IsActivated && !p.SuefRiverBank.HasValue)
            .GroupBy(p=>new SuefCapitalAssetKey(p.Investor,null,p.Edge,null))
            .ToDictionary(g=>g.Key,g=>SuefCapitalRead.Surviving(opening,g.Key,
                g.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro))));

    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write(GroundCapitalReferenceMicro);w.Write(MaxTravelReductionMicro);
        w.Write(TerrainProtection.Count);
        foreach(var row in TerrainProtection){w.Write((uint)row.Terrain);w.Write(row.MultiplierMicro);}
    }
}
