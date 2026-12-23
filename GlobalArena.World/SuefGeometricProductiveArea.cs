using System.Numerics;

namespace GlobalArena.World;

// Integer counterpart of the tangent-plane fan metric. Quantize globe
// coordinates once at 1e-9 radius, not the floating-point slope or angle.
// The existing 1/8..3/8 smoothstep is evaluated in the economic micro scale.
public static class SuefGeometricProductiveArea
{
    public const long CoordinateScale=1_000_000_000L;
    public const int Scale=1_000_000;
    // Quantized unit-sphere positions, chord legs and their triple
    // products fit Int128. Use checked arithmetic, not a narrower
    // floating approximation. Only the unbounded squared slope ratio
    // needs arbitrary-precision intermediates.
    private readonly record struct V(Int128 X,Int128 Y,Int128 Z)
    {
        internal static V From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        private static long Q(double d)=>checked((long)Math.Round(d*CoordinateScale,MidpointRounding.ToEven));
        public static V operator +(V a,V b)=>new(checked(a.X+b.X),checked(a.Y+b.Y),checked(a.Z+b.Z));
        public static V operator -(V a,V b)=>new(checked(a.X-b.X),checked(a.Y-b.Y),checked(a.Z-b.Z));
        public static V operator *(V a,long k)=>new(checked(a.X*k),checked(a.Y*k),checked(a.Z*k));
        internal Int128 Dot(V b)=>checked(X*b.X+Y*b.Y+Z*b.Z);
        internal V Cross(V b)=>new(checked(Y*b.Z-Z*b.Y),checked(Z*b.X-X*b.Z),checked(X*b.Y-Y*b.X));
    }

    private static readonly BigInteger SlopeScaleSquared=BigInteger.Pow((BigInteger)4*CoordinateScale*11,2);
    private static readonly BigInteger LengthSquared=BigInteger.Pow((BigInteger)480*SuefGeometricTerrain.HeightRawPerUnit,2);

    private static BigInteger SquaredCross(V u,V v,long h1,long h2)
    {
        // Lagrange identity: |l|²|a|²-(l·a)²=|l×a|².
        // u and v already are the corresponding leg cross products.
        // Most physical relief products fit inline. Preserve the full
        // old domain even if a pathological height needs wider products.
        try
        {
            var w=u*h1-v*h2;
            // 3*(7e18)^2 fits signed Int128. Check first: ordinary
            // physical slopes can exceed this bound, so never use
            // exceptions as the normal squared-magnitude dispatch.
            const long bound=7_000_000_000_000_000_000L;
            if(w.X>=-bound&&w.X<=bound&&w.Y>=-bound&&w.Y<=bound&&w.Z>=-bound&&w.Z<=bound)
                return (BigInteger)w.Dot(w);
            BigInteger x=(BigInteger)w.X,y=(BigInteger)w.Y,z=(BigInteger)w.Z;
            return x*x+y*y+z*z;
        }
        catch(OverflowException)
        {
            BigInteger x=(BigInteger)u.X*h1-(BigInteger)v.X*h2;
            BigInteger y=(BigInteger)u.Y*h1-(BigInteger)v.Y*h2;
            BigInteger z=(BigInteger)u.Z*h1-(BigInteger)v.Z*h2;
            return x*x+y*y+z*z;
        }
    }

    public static int CoverageMicro(int gradientMicro)
    {
        if(gradientMicro<0)throw new ArgumentOutOfRangeException(nameof(gradientMicro));
        const long width=250_000;
        long d=Math.Clamp((long)gradientMicro-125_000,0L,width);
        return checked((int)((Int128)d*d*(3*width-2*d)*Scale/((Int128)width*width*width)));
    }

    private static (Int128 Area,int Rock) Face(V a,V d1,V d2,long h1,long h2)
    {
        Int128 signed=a.Dot(d1.Cross(d2));
        Int128 area=checked(signed<0?-signed:signed);
        if(area==0)throw new InvalidOperationException("Degenerate quantized terrain fan.");
        var numerator=SquaredCross(d2.Cross(a),d1.Cross(a),h1,h2)*SlopeScaleSquared;
        BigInteger exactArea=(BigInteger)area;
        var denominator=exactArea*exactArea*LengthSquared;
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
            Int128 area=0,rock=0;
            foreach(var eid in cell.IncidentEdgeIds)
            {
                var e=topology.Edges[checked((int)eid.Value-1)];
                var u=vertices[checked((int)e.IncidentVertexIds[0].Value-1)];
                var v=vertices[checked((int)e.IncidentVertexIds[1].Value-1)];
                var bank=relief.Bank(eid,cell.Id);
                // Increment the same integer chord points instead of
                // rebuilding both endpoints of every quarter.
                var d1=(u-a)*4;var step=v-u;
                long h1=checked(bank.At(0)-center);
                for(int i=0;i<4;i++)
                {
                    var d2=d1+step;
                    long h2=checked(bank.At(i+1)-center);
                    var face=Face(a,d1,d2,h1,h2);
                    area=checked(area+face.Area);rock=checked(rock+face.Area*face.Rock);
                    d1=d2;h1=h2;
                }
            }
            result[checked((int)cell.Id.Value-1)]=checked((int)(checked(rock+area/2)/area));
        }
        return Array.AsReadOnly(result);
    }
}
