namespace GlobalArena.World;

// Lengths are GA geometric units, NOT km or metres. Reuse the calibrated
// G48 viewer's 48/1.1 horizontal conversion and 1e6 raw height conversion,
// but keep that reference fixed when the tessellation resolution changes.
public static class SuefGeometricTerrain
{
    public const double PlanetRadius=480d/11d;
    public const long HeightRawPerUnit=1_000_000L;
    // Terrestrial rock begins at tan(30 degrees), quantized to micro
    // gradient, and reaches full coverage at tan(45 degrees)=1.
    // Visual only: productivity uses the separate continuous fourth power.
    public const int RockOnsetGradientMicro=577_350;
    public const int RockFullGradientMicro=1_000_000;

    public readonly record struct TriangleReading(double Gradient,double HorizontalArea,double SurfaceArea)
    {
        public double AngleDegrees=>Math.Atan(Gradient)*180d/Math.PI;
        public double RockCoverage=>Coverage(Gradient);
        public double SlopeLoss=>ProductiveLoss(Gradient);
    }

    public readonly record struct TileReading(StrategicCellId Cell,double HorizontalArea,double SurfaceArea,
        double MeanGradient,double MaximumGradient,double RockFraction)
    {
        public double MaximumAngleDegrees=>Math.Atan(MaximumGradient)*180d/Math.PI;
        public double SlopeLossFraction {get;init;}
    }

    public static double Coverage(double gradient)
    {
        if(double.IsNaN(gradient)||gradient<0d)throw new ArgumentOutOfRangeException(nameof(gradient));
        double t=Math.Clamp((gradient*1_000_000d-RockOnsetGradientMicro)/
            (RockFullGradientMicro-RockOnsetGradientMicro),0d,1d);
        return t*t*(3d-2d*t);
    }

    // Continuous loss of productive horizontal area. No visual onset.
    // A unit gradient (45 degrees) exhausts the local productive face.
    public static double ProductiveLoss(double gradient)
    {
        if(double.IsNaN(gradient)||gradient<0d)throw new ArgumentOutOfRangeException(nameof(gradient));
        if(gradient>=1d)return 1d;
        double square=gradient*gradient;
        return square*square;
    }

    // Same tangent-plane normal calculation as the previously homologated
    // exposed-shore material. Coordinates already use common GA units.
    // Chord interpolation is deliberate: it matches the actual bank fan.
    public static TriangleReading Measure(double ax,double ay,double az,double ah,
        double bx,double by,double bz,double bh,double cx,double cy,double cz,double ch)
    {
        double length=Math.Sqrt(ax*ax+ay*ay+az*az);
        if(length<=0d||!double.IsFinite(length))throw new ArgumentException("Require nonzero globe position.");
        double nx=ax/length,ny=ay/length,nz=az/length;
        (double X,double Y,double Z) Leg(double x,double y,double z,double h)
        {
            x-=ax;y-=ay;z-=az;
            double normal=x*nx+y*ny+z*nz;
            return (x+(h-ah-normal)*nx,y+(h-ah-normal)*ny,z+(h-ah-normal)*nz);
        }
        var b=Leg(bx,by,bz,bh);var c=Leg(cx,cy,cz,ch);
        double x=b.Y*c.Z-b.Z*c.Y,y=b.Z*c.X-b.X*c.Z,z=b.X*c.Y-b.Y*c.X;
        double vertical=x*nx+y*ny+z*nz;
        double total=x*x+y*y+z*z;
        double horizontalSquared=Math.Max(0d,total-vertical*vertical);
        double gradient=horizontalSquared==0d?0d:vertical==0d?double.PositiveInfinity:
            Math.Sqrt(horizontalSquared)/Math.Abs(vertical);
        return new(gradient,Math.Abs(vertical)*0.5d,Math.Sqrt(total)*0.5d);
    }

    // Four triangles per edge. Additional intersections inserted for
    // fault-wall rendering subdivide the same planes without changing them.
    // A wall is a separate crossing obstacle, not horizontal cultivable area.
    public static TriangleReading Face(StrategicSphericalGeometry geometry,SuefFaultBankRelief relief,
        StrategicCellId cell,StrategicEdgeId edge,StrategicVertexId from,StrategicVertexId to,int segment)
    {
        return Face(geometry.GetCell(cell).Center,geometry.GetVertex(from).Position,
            geometry.GetVertex(to).Position,relief.Center(cell),relief.Bank(edge,cell),segment);
    }

    // The same primitive is available to a scoped player projection
    // without granting access to the prepared world's hidden banks.
    public static TriangleReading Face(SphericalPoint3 a,SphericalPoint3 u,SphericalPoint3 v,
        long centerRaw,SuefFaultBankRelief.Profile bank,int segment)
    {
        if(segment is <0 or >3)throw new ArgumentOutOfRangeException(nameof(segment));
        double f=segment/4d,g=(segment+1)/4d;
        return Measure(a.X*PlanetRadius,a.Y*PlanetRadius,a.Z*PlanetRadius,0d,
            (u.X+(v.X-u.X)*f)*PlanetRadius,(u.Y+(v.Y-u.Y)*f)*PlanetRadius,
            (u.Z+(v.Z-u.Z)*f)*PlanetRadius,(bank.At(segment)-centerRaw)/(double)HeightRawPerUnit,
            (u.X+(v.X-u.X)*g)*PlanetRadius,(u.Y+(v.Y-u.Y)*g)*PlanetRadius,
            (u.Z+(v.Z-u.Z)*g)*PlanetRadius,(bank.At(segment+1)-centerRaw)/(double)HeightRawPerUnit);
    }

    // Only compact area-weighted summaries are retained per tile. All
    // individual faces remain exactly reconstructible from bound banks.
    public static IReadOnlyList<TileReading> Read(StrategicTopology topology,StrategicSphericalGeometry geometry,SuefFaultBankRelief relief)
    {
        var result=new TileReading[topology.Cells.Count];
        foreach(var cell in topology.Cells)
        {
            double area=0d,surface=0d,gradient=0d,maximum=0d,rock=0d,loss=0d;
            foreach(var id in cell.IncidentEdgeIds.OrderBy(e=>e.Value))
            {
                var e=topology.Edges[checked((int)id.Value-1)];
                for(int i=0;i<4;i++)
                {
                    var face=Face(geometry,relief,cell.Id,id,e.IncidentVertexIds[0],e.IncidentVertexIds[1],i);
                    if(face.HorizontalArea<=0d||!double.IsFinite(face.Gradient))
                        throw new InvalidOperationException("Degenerate canonical terrain fan.");
                    area+=face.HorizontalArea;surface+=face.SurfaceArea;
                    gradient+=face.Gradient*face.HorizontalArea;
                    maximum=Math.Max(maximum,face.Gradient);
                    rock+=face.RockCoverage*face.HorizontalArea;
                    loss+=face.SlopeLoss*face.HorizontalArea;
                }
            }
            if(area<=0d)throw new InvalidOperationException("Empty canonical terrain fan.");
            result[checked((int)cell.Id.Value-1)]=new(cell.Id,area,surface,gradient/area,maximum,Math.Clamp(rock/area,0d,1d)){SlopeLossFraction=Math.Clamp(loss/area,0d,1d)};
        }
        return Array.AsReadOnly(result);
    }
}
