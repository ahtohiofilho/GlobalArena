// Frozen test-only exact arithmetic oracle from #1733 f118972.
using System.Numerics;

using GlobalArena.World;

namespace GlobalArena.Tests;

// Integer counterpart of the tangent-plane fan metric. Quantize globe
// coordinates once at 1e-9 radius, not the floating-point slope or angle.
// The existing 1/8..3/8 smoothstep is evaluated in the economic micro scale.
internal static class HistoricalBigIntegerProductiveArea
{
    public const long CoordinateScale=1_000_000_000L;
    public const int Scale=1_000_000;
    private readonly record struct V(BigInteger X,BigInteger Y,BigInteger Z)
    {
        internal static V From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        private static long Q(double d)=>checked((long)Math.Round(d*CoordinateScale,MidpointRounding.ToEven));
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,long k)=>new(a.X*k,a.Y*k,a.Z*k);
        internal BigInteger Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
        internal V Cross(V b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
    }

    public static int CoverageMicro(int gradientMicro)
    {
        if(gradientMicro<0)throw new ArgumentOutOfRangeException(nameof(gradientMicro));
        const long width=250_000;
        long d=Math.Clamp((long)gradientMicro-125_000,0L,width);
        return checked((int)((Int128)d*d*(3*width-2*d)*Scale/((Int128)width*width*width)));
    }

    private static (BigInteger Area,int Rock) Face(V a,V u,V v,long center,SuefFaultBankRelief.Profile bank,int segment)
    {
        // D = four times the quantized chord leg. For a projected
        // triangle, area weights within one tile are proportional to
        // |a dot (D1 cross D2)|; the shared radial norm cancels.
        var d1=u*(4-segment)+v*segment-a*4;
        var d2=u*(3-segment)+v*(segment+1)-a*4;
        var area=BigInteger.Abs(a.Dot(d1.Cross(d2)));
        if(area.IsZero)throw new InvalidOperationException("Degenerate quantized terrain fan.");
        var l=d2*checked(bank.At(segment)-center)-d1*checked(bank.At(segment+1)-center);
        var dot=l.Dot(a);
        var numerator=l.Dot(l)*a.Dot(a)-dot*dot;
        // |h1 V - h2 U| / |U cross V|, with the common tangent
        // projection and 4*coordinateScale/(radius*heightRawPerUnit).
        // Radius 480/11; raw units 1e6. No trigonometry or float rounding
        // enters the response after the input coordinate quantization.
        numerator*= (BigInteger)4*CoordinateScale*11*4*CoordinateScale*11;
        var length=(BigInteger)480*SuefGeometricTerrain.HeightRawPerUnit;
        var denominator=area*area*length*length;
        if(numerator*64<=denominator)return (area,0);
        if(numerator*64>=denominator*9)return (area,Scale);
        long square=(long)(numerator*Scale*Scale/denominator);
        // Bounded exact integer square root; correction makes the
        // floating estimate immaterial to the integer result.
        long root=(long)Math.Sqrt(square);
        while((root+1)*(root+1)<=square)root++;
        while(root*root>square)root--;
        return (area,CoverageMicro((int)root));
    }

    public static IReadOnlyList<int> Read(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief)
    {
        var vertices=geometry.Vertices.Select(v=>V.From(v.Position)).ToArray();
        var result=new int[topology.Cells.Count];
        foreach(var cell in topology.Cells)
        {
            var a=V.From(geometry.GetCell(cell.Id).Center);
            long center=relief.Center(cell.Id);
            BigInteger area=0,rock=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=vertices[checked((int)e.IncidentVertexIds[0].Value-1)];
                var v=vertices[checked((int)e.IncidentVertexIds[1].Value-1)];
                var bank=relief.Bank(eid,cell.Id);
                for(int i=0;i<4;i++)
                {
                    var face=Face(a,u,v,center,bank,i);
                    area+=face.Area;rock+=face.Area*face.Rock;
                }
            }
            result[checked((int)cell.Id.Value-1)]=checked((int)((rock+area/2)/area));
        }
        return Array.AsReadOnly(result);
    }
}
