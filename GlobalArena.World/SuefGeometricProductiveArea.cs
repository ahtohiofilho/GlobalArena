using System.Numerics;

namespace GlobalArena.World;

// Integer counterpart of the tangent-plane fan metric. Quantize globe
// coordinates once at 1e-9 radius, not the floating-point slope or angle.
// The terrestrial 30..45 degree smoothstep shares canonical thresholds.
public static class SuefGeometricProductiveArea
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
        const long width=SuefGeometricTerrain.RockFullGradientMicro-SuefGeometricTerrain.RockOnsetGradientMicro;
        long d=Math.Clamp((long)gradientMicro-SuefGeometricTerrain.RockOnsetGradientMicro,0L,width);
        return checked((int)((Int128)d*d*(3*width-2*d)*Scale/((Int128)width*width*width)));
    }

    private static readonly BigInteger NumeratorScale=(BigInteger)4*CoordinateScale*11*4*CoordinateScale*11;
    private static readonly BigInteger Length=(BigInteger)480*SuefGeometricTerrain.HeightRawPerUnit;

    private static int Face(V a,BigInteger norm,V d1,V d2,BigInteger denominator,long center,SuefFaultBankRelief.Profile bank,int segment)
    {
        var l=d2*checked(bank.At(segment)-center)-d1*checked(bank.At(segment+1)-center);
        var dot=l.Dot(a);
        var numerator=l.Dot(l)*norm-dot*dot;
        // |h1 V - h2 U| / |U cross V|, with the common tangent
        // projection and 4*coordinateScale/(radius*heightRawPerUnit).
        // Radius 480/11; raw units 1e6. No trigonometry or float rounding
        // enters the response after the input coordinate quantization.
        numerator*=NumeratorScale;
        // Exact 45-degree upper bound. Reuse scaled squared gradient
        // for the lower gate and integer square root.
        if(numerator>=denominator)return Scale;
        var scaled=numerator*Scale*Scale;
        const long onset=SuefGeometricTerrain.RockOnsetGradientMicro;
        if(scaled<=denominator*(onset*onset))return 0;
        long square=(long)(scaled/denominator);
        // Bounded exact integer square root; correction makes the
        // floating estimate immaterial to the integer result.
        long root=(long)Math.Sqrt(square);
        while((root+1)*(root+1)<=square)root++;
        while(root*root>square)root--;
        return CoverageMicro((int)root);
    }

    public static IReadOnlyList<int> Read(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief)
    {
        var vertices=geometry.Vertices.Select(v=>V.From(v.Position)).ToArray();
        var result=new int[topology.Cells.Count];
        foreach(var cell in topology.Cells)
        {
            var a=V.From(geometry.GetCell(cell.Id).Center);
            var norm=a.Dot(a);
            long center=relief.Center(cell.Id);
            BigInteger area=0,rock=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=vertices[checked((int)e.IncidentVertexIds[0].Value-1)];
                var v=vertices[checked((int)e.IncidentVertexIds[1].Value-1)];
                var bank=relief.Bank(eid,cell.Id);
                // D(i)=4(u-a)+i(v-u). Every adjacent pair has
                // the same exact cross product D(0) x (v-u).
                // Reuse its weight and denominator without rounding.
                var d=u*4-a*4;
                var step=v-u;
                var weight=BigInteger.Abs(a.Dot(d.Cross(step)));
                if(weight.IsZero)throw new InvalidOperationException("Degenerate quantized terrain fan.");
                var denominator=weight*weight*Length*Length;
                int covered=0;
                for(int i=0;i<4;i++)
                {
                    var next=d+step;
                    covered+=Face(a,norm,d,next,denominator,center,bank,i);
                    d=next;
                }
                area+=weight*4;rock+=weight*covered;
            }
            result[checked((int)cell.Id.Value-1)]=checked((int)((rock+area/2)/area));
        }
        return Array.AsReadOnly(result);
    }
}
