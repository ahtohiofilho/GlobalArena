using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Optional geographic cooling proxy. Water is neither a new market good
// nor an abstract consumer. Only actual thermal/nuclear generation is
// derated; dry cooling remains possible. No new terrain or river routing.
internal sealed class SuefElectricalCooling
{
    private readonly SuefPreparedFaultWorld _world;
    private readonly long _flowReference;
    internal uint DryFactorMicro {get;}
    internal SuefElectricalCooling(SuefPreparedFaultWorld world,uint dryFactorMicro)
    {
        if(dryFactorMicro is 0U or >=1_000_000U)throw new ArgumentOutOfRangeException(nameof(dryFactorMicro));
        _world=world;DryFactorMicro=dryFactorMicro;
        _flowReference=SuefRetentionIntegratedCandidate.ScaleCutoff(SuefEffectiveSoilMoisture.ReferenceFlowRaw,
            23_042,world.Topology.Cells.Count);
    }

    // Reuse the resolution-normalized hydrology reference, not river
    // head or a planet maximum. Open water is a proximity proxy, not a
    // promise of unlimited physical cooling withdrawals.
    internal static uint Response(uint dry,long flow,long reference,bool openWater)
    {
        if(dry is 0U or >=1_000_000U||flow<0L||reference<=0L)
            throw new ArgumentOutOfRangeException(nameof(flow));
        if(openWater)return 1_000_000U;
        return checked(dry+(uint)((BigInteger)(1_000_000U-dry)*flow/((BigInteger)reference+flow)));
    }

    internal uint Factor(PhysicalTacticalTileId node)
    {
        if(!node.IsValid||node.FineGoldbergParameters!=_world.Topology.Parameters||
            node.FineStrategicCellId.Value>(ulong)_world.Topology.Cells.Count)
            throw new ArgumentException("Require a site of the bound physical world.");
        var cell=_world.Topology.Cells[checked((int)node.FineStrategicCellId.Value-1)];
        if(_world.SurfaceAt(cell.Id)!=FoundationFineSurfaceKind.Land)
            throw new ArgumentException("Cooling is evaluated only for a terrestrial installation.");
        bool open=cell.AdjacentCellIds.Any(n=>_world.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater);
        return Response(DryFactorMicro,_world.Soil[checked((int)cell.Id.Value-1)].IncidentFlowRaw,_flowReference,open);
    }

    internal ulong Available(FoundationGeneratorFamily family,PhysicalTacticalTileId node,ulong natural)
        =>family is FoundationGeneratorFamily.Thermal or FoundationGeneratorFamily.Nuclear?
            checked((ulong)((UInt128)natural*Factor(node)/1_000_000U)):natural;

    internal void WriteIdentity(BinaryWriter w)
    {w.Write("GA-SUEF-RECOMPOSED-ELECTRICAL-COOLING-V1");w.Write(DryFactorMicro);}
}
