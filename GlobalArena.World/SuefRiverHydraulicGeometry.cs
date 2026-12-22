using System.Numerics;
using System.Collections.ObjectModel;

namespace GlobalArena.World;

/// <summary>Canonical longitudinal river geometry. The hydraulic head is
/// the existing spill-level proxy, in doubled raw height units. Discharge
/// remains the solved runoff balance, not measured cubic metres/second.
/// WidthIndexMicro is the existing sqrt(Q/Qref) construction proxy;
/// it is dimensionless, not a measured channel width or depth.</summary>
public static class SuefRiverHydraulicGeometry
{
    public const long Scale=SuefGeometricCrossing.Scale;

    public readonly record struct Reading(int Link,StrategicEdgeId Edge,long LengthMicro,
        long FlowRaw,long HeadSumRaw,long UnitLengthHeadSumRaw,long WidthIndexMicro)
    {
        public long GradientMicro=>UnitLengthHeadSumRaw/2;
    }

    public static Reading Measure(int link,StrategicEdgeId edge,long lengthMicro,long flowRaw,long headSumRaw)
    {
        if(link<0||!edge.IsValid||lengthMicro<=0||flowRaw<=0||headSumRaw<0)
            throw new ArgumentException("Require positive reach length and flow, nonnegative head and actual identity.");
        long head=checked((long)(((BigInteger)headSumRaw*Scale+lengthMicro/2)/lengthMicro));
        BigInteger square=(BigInteger)flowRaw*Scale*Scale/FoundationSpillNavigation.NavigationReferenceFlowRaw;
        long width=checked((long)Math.Sqrt((double)square));
        while((BigInteger)(width+1)*(width+1)<=square)width++;
        while((BigInteger)width*width>square)width--;
        return new(link,edge,lengthMicro,flowRaw,headSumRaw,head,width);
    }

    // Measured transverse size envelope through the existing edge
    // midpoint, not the actual width of an incised river channel.
    public static long TransverseSpanMicro(StrategicTopology topology,StrategicSphericalGeometry geometry,StrategicEdgeId edge)
    {
        if(!edge.IsValid)throw new ArgumentException("Require physical edge.",nameof(edge));
        var e=topology.Edges[checked((int)edge.Value-1)];
        var u=geometry.GetVertex(e.IncidentVertexIds[0]).Position;
        var v=geometry.GetVertex(e.IncidentVertexIds[1]).Position;
        return e.IncidentCellIds.Sum(c=>SuefGeometricCrossing.RadialRunMicro(geometry.GetCell(c).Center,u,v,2));
    }

    public static IReadOnlyDictionary<int,Reading> Read(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefTierRiverMaterializationLab.Result rivers)
    {
        var result=new Dictionary<int,Reading>();
        foreach(var r in rivers.Rivers)
        {
            var f=r.Flow;
            var edge=topology.Edges[checked((int)r.Edge!.Value.Value-1)];
            long length=SuefGeometricCrossing.EdgeChordMicro(
                geometry.GetVertex(edge.IncidentVertexIds[0]).Position,
                geometry.GetVertex(edge.IncidentVertexIds[1]).Position);
            long head=checked(geography.Drainage.EscapeLevels[f.From]-geography.Drainage.EscapeLevels[f.To]);
            result.Add(f.Link,Measure(f.Link,edge.Id,length,f.Raw,head));
        }
        return new ReadOnlyDictionary<int,Reading>(result);
    }
}
