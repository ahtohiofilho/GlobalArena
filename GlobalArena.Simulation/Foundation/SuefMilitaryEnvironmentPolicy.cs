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
    internal bool ContinuousGroundCapital {get;}
    internal bool PhysicalGroundEffort {get;}
    internal bool PhysicalCover {get;}

    internal SuefMilitaryEnvironmentPolicy(IEnumerable<SuefTerrainProtection> cover,
        ulong groundCapitalReferenceMicro,uint maxTravelReductionMicro,bool continuousGroundCapital=false,bool physicalGroundEffort=false,bool physicalCover=false)
    {
        ArgumentNullException.ThrowIfNull(cover);
        var rows=cover.ToArray();
        if(rows.Any(r=>r is null || !Enum.IsDefined(r.Terrain) || r.MultiplierMicro is <Scale or >2*Scale) ||
            rows.Select(r=>r.Terrain).Distinct().Count()!=rows.Length ||
            groundCapitalReferenceMicro==0UL || maxTravelReductionMicro>Scale/2U ||
            (continuousGroundCapital && maxTravelReductionMicro!=0U) || (physicalGroundEffort&&!continuousGroundCapital) || (physicalCover&&rows.Length!=0))
            throw new ArgumentException("Require unique bounded cover and positive ground capital reference.");
        TerrainProtection=Array.AsReadOnly(rows.OrderBy(r=>r.Terrain).ToArray());
        _cover=rows.ToDictionary(r=>r.Terrain,r=>r.MultiplierMicro);
        GroundCapitalReferenceMicro=groundCapitalReferenceMicro;
        MaxTravelReductionMicro=maxTravelReductionMicro;
        ContinuousGroundCapital=continuousGroundCapital;
        PhysicalGroundEffort=physicalGroundEffort;
        PhysicalCover=physicalCover;
    }

    internal uint Cover(SuefTerrainKind terrain)=>_cover.GetValueOrDefault(terrain,Scale);

    // Natural cover is a protection multiplier, not an additional unit
    // attribute. Local relief saturates smoothly; absolute altitude and
    // representative tree count do not enter this law.
    internal static uint PhysicalCoverMicro(long localReliefRaw,int forestMicro)
    {
        if(localReliefRaw<0||forestMicro<0||forestMicro>Scale)
            throw new ArgumentOutOfRangeException(nameof(localReliefRaw));
        const uint forestMaximum=250_000U,reliefMaximum=750_000U,reliefReference=100_000U;
        uint woods=checked((uint)((ulong)forestMaximum*(uint)forestMicro/Scale));
        uint relief=checked((uint)((UInt128)reliefMaximum*(ulong)localReliefRaw/
            ((UInt128)(ulong)localReliefRaw+reliefReference)));
        return Scale+woods+relief;
    }

    internal uint Cover(SuefRetentionIntegratedCandidate surface,PhysicalTacticalTileId tile)
    {
        if(!PhysicalCover)throw new InvalidOperationException("Physical cover not enabled.");
        var world=surface.Source.World;
        if(!tile.IsValid||tile.FineGoldbergParameters!=world.PhysicalTopology.Parameters||
            tile.FineStrategicCellId.Value>(ulong)world.Tiles.Count||
            surface.SurfaceAt(tile.FineStrategicCellId)!=FoundationFineSurfaceKind.Land)
            throw new ArgumentException("Physical cover requires a bound land tile.");
        var shared=surface.Source.SharedRelief??throw new InvalidOperationException("Physical cover requires shared relief.");
        int i=checked((int)tile.FineStrategicCellId.Value-1);
        var raw=world.Tiles[i];
        return PhysicalCoverMicro(shared.Tiles[i].ReliefRaw,
            FoundationLandClimateResponse.ForestryFactorMicro(raw.TemperatureRaw,surface.EffectiveMoistureAt(tile.FineStrategicCellId)));
    }

    // One flat ground edge is one effort unit. Reuse the prepared
    // non-channel physical freight resistance as a relative index, not
    // monetary cost or congestion. Full snow at both endpoints adds one
    // further effort. Legacy canonical rivers retain one fixed effort;
    // the physical crossing candidate instead normalizes the existing
    // natural transverse resistance by the same flat-land reference.
    internal static ulong NaturalPhysicalEffortMicro(ulong nonChannelRate,ulong landBase,
        int snowA,int snowB,bool river)
        =>NaturalPhysicalEffortMicro(nonChannelRate,landBase,snowA,snowB,river?(ulong)Scale:0UL);

    internal static ulong ChannelEffortMicro(ulong transverse,ulong landBase)
    {
        if(landBase==0UL)throw new ArgumentOutOfRangeException(nameof(landBase));
        return checked((ulong)((UInt128)transverse*Scale/landBase));
    }

    internal static ulong NaturalPhysicalEffortMicro(ulong nonChannelRate,ulong landBase,int snowA,int snowB,ulong channelEffortMicro)
    {
        if(landBase==0UL||nonChannelRate<landBase||snowA<0||snowB<0||snowA>Scale||snowB>Scale)
            throw new ArgumentException("Require valid natural resistance and snow.");
        return checked((ulong)((UInt128)nonChannelRate*Scale/landBase)
            +(ulong)(snowA+snowB)/2+channelEffortMicro);
    }

    internal ulong PhysicalDurationMicro(ulong naturalEffortMicro,uint speed,ulong survivingCapitalMicro)
    {
        if(!PhysicalGroundEffort||naturalEffortMicro==0UL||speed==0U)
            throw new ArgumentException("Require enabled physical travel and positive effort/speed.");
        UInt128 n=(UInt128)naturalEffortMicro*GroundCapitalReferenceMicro;
        UInt128 d=(UInt128)speed*((UInt128)GroundCapitalReferenceMicro+survivingCapitalMicro);
        return checked((ulong)(n/d+(n%d==0?0U:1U)));
    }

    internal ulong DurationMicro(int naturalEffort,uint speed,ulong survivingCapitalMicro)
    {
        if(naturalEffort<=0 || speed==0U)throw new ArgumentException("Positive effort and mobility required.");
        // A reference amount halves natural travel time, not a maximum
        // benefit. More surviving capital keeps reducing time with
        // diminishing marginal returns; the calendar rounds up to one tick.
        if(ContinuousGroundCapital)
        {
            UInt128 n=(UInt128)(uint)naturalEffort*Scale*GroundCapitalReferenceMicro;
            UInt128 d=(UInt128)speed*((UInt128)GroundCapitalReferenceMicro+survivingCapitalMicro);
            return checked((ulong)((n+d-1U)/d));
        }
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
        if(ContinuousGroundCapital)w.Write("GA-SUEF-CONTINUOUS-GROUND-TRAVEL-V1");
        if(PhysicalGroundEffort)w.Write("GA-SUEF-PHYSICAL-GROUND-EFFORT-01");
        if(PhysicalCover)w.Write("GA-SUEF-PHYSICAL-COVER-01");
    }
}
