namespace GlobalArena.World;

/// <summary>
/// Detached two-sided relief experiment. The normal edge has one
/// shared height at every sample. Only a regional fault may introduce
/// a signed jump between the two incident banks. No canonical physical
/// signature, navigation, drainage or viewer activation yet.
/// </summary>
public sealed class SuefRegionalFaultLab
{
    public sealed record Bank(StrategicCellId Cell,long CenterRaw,long StartRaw,
        long QuarterRaw,long MidpointRaw,long ThreeQuarterRaw,long EndRaw);

    public sealed record Boundary(StrategicEdgeId Edge,Bank First,Bank Second)
    {
        public long MidpointJumpRaw=>Second.MidpointRaw-First.MidpointRaw;
        public long MaximumJumpRaw=>Math.Max(Math.Abs(MidpointJumpRaw),
            Math.Max(Math.Max(Math.Abs(Second.StartRaw-First.StartRaw),Math.Abs(Second.QuarterRaw-First.QuarterRaw)),
                Math.Max(Math.Abs(Second.ThreeQuarterRaw-First.ThreeQuarterRaw),Math.Abs(Second.EndRaw-First.EndRaw))));
        public bool IsDiscontinuous=>MaximumJumpRaw!=0;
        private long Variation(long a,long b)=>checked(Math.Abs(a-First.CenterRaw)+Math.Abs(b-a)+Math.Abs(Second.CenterRaw-b));
        public long MinimumSampledVariationRaw=>Math.Min(Variation(First.QuarterRaw,Second.QuarterRaw),
            Math.Min(Variation(First.MidpointRaw,Second.MidpointRaw),Variation(First.ThreeQuarterRaw,Second.ThreeQuarterRaw)));
    }

    public IReadOnlyList<long> CenterElevationRaw {get;}
    public IReadOnlyList<Boundary> Boundaries {get;}
    public int RegionalFaultCount {get;}
    public IReadOnlyList<SuefGeologicalHistory.Era> FaultEras {get;}

    private SuefRegionalFaultLab(long[] centers,Boundary[] boundaries,int count,SuefGeologicalHistory.Era[] eras)
    {
        CenterElevationRaw=Array.AsReadOnly(centers);Boundaries=Array.AsReadOnly(boundaries);RegionalFaultCount=count;FaultEras=Array.AsReadOnly(eras);
    }

    private readonly record struct Fault(SuefSphericalEllipse Shape,long HalfHeightRaw,double Residual,double InverseWidth);

    // Shared physical sampling of the exact competing parent, before
    // sea selection, volcanism and drainage. Compare faults on/off on
    // this same immutable baseline, not independently randomized worlds.
    public static SuefPhysicalReliefProjection SampleParent(StrategicTopology topology,
        StrategicSphericalGeometry geometry,ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var raw=SuefPlanetMorphologyLab.CreateSampler(seed,model);
        return SuefPhysicalReliefProjection.Sample(topology,geometry,p=>
        {
            double h=raw(p);
            return (long)Math.Round(h/Math.Sqrt(1+h*h)*1_000_000.0,MidpointRounding.AwayFromZero);
        });
    }

    public static SuefRegionalFaultLab Project(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefPhysicalReliefProjection field,ulong seed,bool enableFaults,bool geologicalHistory=false,int faultAmplitudePercent=100)
    {
        if(faultAmplitudePercent is not (100 or 200 or 300)||(!geologicalHistory&&faultAmplitudePercent!=100))
            throw new ArgumentOutOfRangeException(nameof(faultAmplitudePercent));
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(field);
        if(field.Tiles.Count!=topology.Cells.Count||field.Boundaries.Count!=topology.Edges.Count||
            field.VertexElevationRaw.Count!=topology.Vertices.Count||geometry.Cells.Count!=topology.Cells.Count||
            geometry.Vertices.Count!=topology.Vertices.Count)
            throw new ArgumentException("Require complete matching spherical samples.");
        ulong state=seed^0x74C96A582DAEF4B3UL;
        // A few finite regional fault segments, in an independent seed
        // domain. No random edge decisions, no target count of cliffs.
        int count=enableFaults?1+(int)(4*SuefPlanetMorphologyLab.Next(ref state)):0;
        var faults=new Fault[count];
        var eras=new SuefGeologicalHistory.Era[count];
        for(int i=0;i<count;i++)
        {
            var center=SuefPlanetMorphologyLab.Point(ref state);
            double orientation=2*Math.PI*SuefPlanetMorphologyLab.Next(ref state);
            double length=0.24+0.36*SuefPlanetMorphologyLab.Next(ref state);
            double width=length*(0.22+0.20*SuefPlanetMorphologyLab.Next(ref state));
            long height=60_000L+(long)(140_000*SuefPlanetMorphologyLab.Next(ref state));
            eras[i]=geologicalHistory?SuefGeologicalHistory.EraAt(seed^0x2A47C13FB8D09465UL,i):
                SuefGeologicalHistory.Era.Recent;
            // Scale the complete signed geological displacement, including the
            // aged continuous fold. Never create an isolated vertical seam.
            height=checked(height*faultAmplitudePercent/100L);
            faults[i]=new(new(center,orientation,length,width),height,SuefGeologicalHistory.FaultResidual(eras[i]),1d/Math.Sin(width));
        }
        int I(ulong id)=>checked((int)id-1);
        var side=new bool[topology.Cells.Count,count];
        for(int i=0;i<topology.Cells.Count;i++)
            for(int j=0;j<count;j++)side[i,j]=faults[j].Shape.PositiveSide(geometry.Cells[i].Center);
        long Height(int bank,SphericalPoint3 p,long original)
        {
            double offset=0;
            for(int j=0;j<count;j++)
            {
                var f=faults[j];
                double sign=side[bank,j]?1d:-1d;
                if(f.Residual!=1d)
                {
                    // The continuous part has the same value on both
                    // banks. Only the surviving step contributes to a
                    // discontinuity. Existing shape sets transition scale.
                    double x=Math.Clamp(SuefSphericalEllipse.Dot(f.Shape.Minor,p)*f.InverseWidth,-1d,1d);
                    double relaxed=x*(3d-x*x)*.5d;
                    sign=f.Residual*sign+(1d-f.Residual)*relaxed;
                }
                offset+=sign*f.HalfHeightRaw*f.Shape.Weight(p);
            }
            return checked(original+(long)Math.Round(offset,MidpointRounding.AwayFromZero));
        }
        var centers=field.Tiles.Select((row,i)=>Height(i,geometry.Cells[i].Center,row.CenterRaw)).ToArray();
        var boundaries=new Boundary[topology.Edges.Count];
        static SphericalPoint3 At(SphericalPoint3 a,SphericalPoint3 b,double t)
            =>new(a.X*(1-t)+b.X*t,a.Y*(1-t)+b.Y*t,a.Z*(1-t)+b.Z*t);
        for(int i=0;i<boundaries.Length;i++)
        {
            var edge=topology.Edges[i];var original=field.Boundaries[i];
            int v=I(edge.IncidentVertexIds[0].Value),w=I(edge.IncidentVertexIds[1].Value);
            var p=geometry.Vertices[v].Position;var q=geometry.Vertices[w].Position;
            var quarter=At(p,q,0.25);var mid=At(p,q,0.5);var threeQuarter=At(p,q,0.75);
            Bank Read(StrategicCellId id)
            {
                int bank=I(id.Value);
                return new(id,centers[bank],Height(bank,p,field.VertexElevationRaw[v]),
                    Height(bank,quarter,original.Quarter.HeightRaw),Height(bank,mid,original.Midpoint.HeightRaw),
                    Height(bank,threeQuarter,original.ThreeQuarter.HeightRaw),Height(bank,q,field.VertexElevationRaw[w]));
            }
            boundaries[i]=new(edge.Id,Read(edge.IncidentCellIds[0]),Read(edge.IncidentCellIds[1]));
        }
        return new(centers,boundaries,count,eras);
    }
}
