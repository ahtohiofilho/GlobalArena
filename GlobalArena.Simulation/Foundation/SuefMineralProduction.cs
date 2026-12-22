using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Opt-in immutable geology on the exact SUEF physical surface.
/// Reuse the established focus field, polygon projection and primitive
/// technical response. Area is evidence, not an extra yield multiplier.
/// No depletion, prospecting visibility, capital or allocation policy.</summary>
internal sealed class SuefMineralProduction
{
     private readonly FoundationPlanetaryMineralTileProjection _projection;
    internal RuntimeWorldBinding Binding { get; }
    internal ulong BaseWholeTurnOutputMicro { get; }
    internal string Digest { get; }

    internal SuefMineralProduction(SuefPreparedWorldGeography geography,ulong baseWholeTurnOutputMicro)
        :this(RuntimeWorldBinding.FromSuef(geography),geography.PhysicalIdentity.Seed,
            geography.PhysicalIdentity.Sha256Hex,baseWholeTurnOutputMicro,
            field=>FoundationPlanetaryMineralTileProjection.BuildForSuef(field,geography))
    { }

    internal static SuefMineralProduction FromPreparedFault(SuefPreparedFaultWorld world,ulong baseWholeTurnOutputMicro)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new(RuntimeWorldBinding.FromRecomposedSuef(world),world.Donor.PhysicalIdentity.Seed,
            world.Sha256Hex,baseWholeTurnOutputMicro,
            field=>FoundationPlanetaryMineralTileProjection.BuildForRecomposedSuef(field,world));
    }

    private SuefMineralProduction(RuntimeWorldBinding binding,ulong seed,string physicalDigest,
        ulong baseWholeTurnOutputMicro,Func<FoundationPlanetaryMineralField,FoundationPlanetaryMineralTileProjection> project)
    {
        if(baseWholeTurnOutputMicro==0UL) throw new ArgumentOutOfRangeException(nameof(baseWholeTurnOutputMicro));
        Binding=binding;BaseWholeTurnOutputMicro=baseWholeTurnOutputMicro;
        var field=FoundationPlanetaryMineralField.Generate(seed);
        _projection=project(field);
        // Bind actual projection contributions, not merely a seed or algorithm
        // version. The physical digest already commits the final access mask.
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        w.Write(binding.IsRecomposedSuefWorld?"GA-SUEF-RECOMPOSED-MINERALS-V1":"GA-SUEF-MINERALS-V1");
        w.Write(physicalDigest);
        w.Write(FoundationPlanetaryMineralField.AlgorithmVersion);
        w.Write(FoundationPlanetaryMineralTileProjection.ProjectionVersion);
        w.Write(BaseWholeTurnOutputMicro); w.Write(field.Foci.Count);
        foreach(var f in field.Foci)
        {
            w.Write((int)f.Mineral); w.Write(f.Ordinal); w.Write(f.X); w.Write(f.Y); w.Write(f.Z);
            w.Write(f.EnvelopeAreaMicro); w.Write(f.PeakGradeMicro); w.Write(f.ShapeSeed);
        }
        w.Write(_projection.Contributions.Count);
        foreach(var c in _projection.Contributions)
        { w.Write((int)c.Mineral); w.Write(c.FocusOrdinal); w.Write(c.NodeIndex);
          w.Write(c.AreaPico); w.Write(c.PeakGradeMicro); }
        w.Flush(); Digest=Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private int Index(PhysicalTacticalTileId node)
    {
        if(!node.IsValid || node.FineGoldbergParameters!=Binding.SuefPhysicalParameters ||
            node.FineStrategicCellId.Value>(ulong)_projection.NodeCount)
            throw new ArgumentException("Foreign SUEF mineral node.",nameof(node));
        return checked((int)node.FineStrategicCellId.Value-1);
    }

    internal FoundationMineralTilePotential Geological(PhysicalTacticalTileId node,FoundationMineralId mineral)=>
        _projection.GetGeological(Index(node),mineral);
    internal FoundationMineralTilePotential Terrestrial(PhysicalTacticalTileId node,FoundationMineralId mineral)=>
        _projection.GetTerrestrial(Index(node),mineral);

    internal ulong GeographicOutput(PhysicalTacticalTileId node,FoundationMineralId mineral)
    {
        var potential=Terrestrial(node,mineral);
        return checked((ulong)((UInt128)BaseWholeTurnOutputMicro*(uint)potential.PeakGradeMicro/
            FoundationPlanetaryMineralField.Scale));
    }

    internal (CommodityId Commodity,ulong WholeTurnOutput) Quote(PhysicalTacticalTileId node,FoundationMineralId mineral,ulong activatedCapitalMoneyMicro=0UL)
    {
        var commodity=FoundationMineralCommodityCatalog.CommodityFor(mineral);
        return (commodity,FoundationTechnicalProductionCatalog.For(commodity).Output(GeographicOutput(node,mineral),activatedCapitalMoneyMicro));
    }
}
