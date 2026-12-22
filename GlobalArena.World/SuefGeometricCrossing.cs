using System.Numerics;

namespace GlobalArena.World;

/// <summary>Actual sampled center-bank-bank-center geometry. No unit
/// mobility policy, new passability threshold or transport authority.</summary>
public static class SuefGeometricCrossing
{
    public const long Scale=1_000_000L;
    public readonly record struct Leg(long RunMicro,long DeltaRaw)
    {
        public long GradeMicro=>checked((long)((Int128)Math.Abs(DeltaRaw)*Scale/RunMicro));
        public long LengthMicro=>Root((BigInteger)RunMicro*RunMicro+(BigInteger)DeltaRaw*DeltaRaw);
        public Leg Reverse()=>new(RunMicro,checked(-DeltaRaw));
    }

    public readonly record struct Reading(int Sample,Leg First,long JumpRaw,Leg Second)
    {
        public long WallRaw=>Math.Abs(JumpRaw);
        public long AscentRaw=>checked(Math.Max(0L,First.DeltaRaw)+Math.Max(0L,JumpRaw)+Math.Max(0L,Second.DeltaRaw));
        public long DescentRaw=>checked(Math.Max(0L,-First.DeltaRaw)+Math.Max(0L,-JumpRaw)+Math.Max(0L,-Second.DeltaRaw));
        public long PathLengthMicro=>checked(First.LengthMicro+WallRaw+Second.LengthMicro);
        // One existing logical edge has two half approaches. Average
        // their dimensionless grades, then retain the actual wall height
        // in the existing normalized relief unit.
        public long GradeIndexRaw=>checked((First.GradeMicro+Second.GradeMicro)/2);
        public long ConstructionIndexRaw=>checked(GradeIndexRaw+WallRaw);
        public long ResistanceRaw(long referenceRaw)=>checked(ConstructionIndexRaw+
            SuefFaultQuadraticResistance.Extra(WallRaw,referenceRaw));
        public Reading Reverse()=>new(Sample,Second.Reverse(),checked(-JumpRaw),First.Reverse());
    }

    private readonly record struct V(BigInteger X,BigInteger Y,BigInteger Z)
    {
        private static long Q(double d)=>checked((long)Math.Round(d*SuefGeometricProductiveArea.CoordinateScale,MidpointRounding.ToEven));
        internal static V From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,int k)=>new(a.X*k,a.Y*k,a.Z*k);
        internal BigInteger Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
    }

    // Integer sqrt after the common coordinate quantization; the estimate
    // is corrected exactly so platform floating differences cannot change
    // the result for the same quantized coordinates.
    private static long Root(BigInteger square)
    {
        if(square.Sign<0)throw new ArgumentOutOfRangeException(nameof(square));
        long root=checked((long)Math.Sqrt((double)square));
        while((BigInteger)(root+1)*(root+1)<=square)root++;
        while((BigInteger)root*root>square)root--;
        return root;
    }

    private static long Run(V a,V point4)
    {
        var d=point4-a*4;
        var aa=a.Dot(a);var da=d.Dot(a);
        var projected=d.Dot(d)*aa-da*da;
        var n=(BigInteger)480*Scale;
        var den=(BigInteger)11*4*SuefGeometricProductiveArea.CoordinateScale;
        long run=Root(projected*n*n/(aa*den*den));
        if(run<=0L)throw new InvalidOperationException("Degenerate geometric crossing leg.");
        return run;
    }

    // Shared fixed physical length primitives for water fan cuts.
    internal static long RadialRunMicro(SphericalPoint3 center,SphericalPoint3 u,SphericalPoint3 v,int sample)
    {
        if(sample is <0 or >4)throw new ArgumentOutOfRangeException(nameof(sample));
        return Run(V.From(center),V.From(u)*(4-sample)+V.From(v)*sample);
    }

    internal static long EdgeChordMicro(SphericalPoint3 u,SphericalPoint3 v)
    {
        var d=V.From(v)-V.From(u);
        var n=(BigInteger)480*Scale;
        var den=(BigInteger)11*SuefGeometricProductiveArea.CoordinateScale;
        return Root(d.Dot(d)*n*n/(den*den));
    }

    public static IReadOnlyList<Reading> Samples(SphericalPoint3 a,SphericalPoint3 b,SphericalPoint3 u,SphericalPoint3 v,
        long centerA,long centerB,SuefFaultBankRelief.Profile first,SuefFaultBankRelief.Profile second)
    {
        var ca=V.From(a);var cb=V.From(b);var from=V.From(u);var to=V.From(v);
        var rows=new Reading[3];
        for(int i=1;i<=3;i++)
        {
            var point=from*(4-i)+to*i;
            rows[i-1]=new(i,new(Run(ca,point),checked(first.At(i)-centerA)),
                checked(second.At(i)-first.At(i)),new(Run(cb,point),checked(centerB-second.At(i))));
        }
        return Array.AsReadOnly(rows);
    }

    public static Reading Select(IReadOnlyList<Reading> rows,long referenceRaw)
    {
        if(referenceRaw<=0L||rows.Count==0)throw new ArgumentException("Require crossing samples and positive wall reference.");
        return rows.OrderBy(r=>r.ResistanceRaw(referenceRaw)).ThenBy(r=>r.Sample).First();
    }

    public static Reading Ground(StrategicSphericalGeometry geometry,SuefFaultBankRelief relief,
        StrategicCellId a,StrategicCellId b,StrategicEdgeId edge,StrategicVertexId u,StrategicVertexId v,long referenceRaw)
        =>Select(Samples(geometry.GetCell(a).Center,geometry.GetCell(b).Center,
            geometry.GetVertex(u).Position,geometry.GetVertex(v).Position,relief.Center(a),relief.Center(b),
            relief.Bank(edge,a),relief.Bank(edge,b)),referenceRaw);
}
