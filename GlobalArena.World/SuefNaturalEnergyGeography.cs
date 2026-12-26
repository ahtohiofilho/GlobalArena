using System.Numerics;

namespace GlobalArena.World;

/// <summary>Dimensionless natural-resource indices, not power, capacity
/// factors measured in nature, or a financial quote. Null geothermal means
/// that the historical world recipe has no volcanic field.</summary>
public readonly record struct SuefNaturalEnergySite(int SolarMicro,int WindMicro,int? GeothermalMicro);
public readonly record struct SuefHydroelectricSite(StrategicEdgeId Edge,long FlowRaw,long HeadRaw,int PotentialMicro);

/// <summary>One immutable derived resource atlas per prepared world.
/// Uses the actual post-retention surface and physical river edges.
/// No runtime weather simulation, dispatch, construction or market policy.</summary>
public sealed class SuefNaturalEnergyGeography
{
    public const int AlgorithmVersion=1;
    public const int RecomposedAlgorithmVersion=3;
    public const int Scale=1_000_000;
    public GoldbergParameters Physical {get;}
    public IReadOnlyList<SuefNaturalEnergySite> Tiles {get;}
    public IReadOnlyList<SuefHydroelectricSite> Rivers {get;}
    private readonly IReadOnlyDictionary<StrategicEdgeId,SuefHydroelectricSite> _rivers;

    private SuefNaturalEnergyGeography(GoldbergParameters physical,SuefNaturalEnergySite[] tiles,SuefHydroelectricSite[] rivers)
    {
        Physical=physical;Tiles=Array.AsReadOnly(tiles);Rivers=Array.AsReadOnly(rivers);
        _rivers=rivers.ToDictionary(r=>r.Edge);
    }

    public SuefNaturalEnergySite At(PhysicalTacticalTileId tile)
    {
        if(!tile.IsValid || tile.FineGoldbergParameters!=Physical || tile.FineStrategicCellId.Value>(ulong)Tiles.Count)
            throw new ArgumentException("Require a tile of this physical world.",nameof(tile));
        return Tiles[checked((int)tile.FineStrategicCellId.Value-1)];
    }
    public SuefHydroelectricSite? RiverAt(PhysicalTacticalEdgeId edge)
    {
        if(!edge.IsValid || edge.FineGoldbergParameters!=Physical || edge.FineStrategicEdgeId.Value>Physical.StrategicEdgeCount)
            throw new ArgumentException("Require an edge of this physical world.",nameof(edge));
        return _rivers.TryGetValue(edge.FineStrategicEdgeId,out var r)?r:null;
    }

    internal static SuefNaturalEnergyGeography Generate(SuefRetentionIntegratedCandidate surface,StrategicSphericalGeometry geometry)
    {
        var world=surface.Source.World;
        var topology=world.PhysicalTopology;
        if(geometry.Cells.Count!=world.Tiles.Count)throw new ArgumentException("Require matching fine geometry.");
        int index(StrategicCellId id)=>checked((int)id.Value-1);
        var tiles=ReadTiles(topology,geometry,world.Seed,world.SeaLevelRaw,
            i=>(world.Tiles[i].ElevationRaw,world.Tiles[i].MoistureRaw,world.Tiles[i].TemperatureRaw),
            surface.SurfaceAt,surface.TerrainAt,
            id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater&&!surface.IsProposedLake(id),
            world.Volcanism?.GeothermalMicro);

        // Head is the positive raw elevation difference between physical
        // river vertices, not a difference between the two banks or an
        // artificial spill-fill depth. Actual residual flow after retention
        // is the runoff proxy. G48 normalization is by cell count, not m3/s.
        var heights=world.CalibratedRelief?surface.Source.SharedRelief!.VertexElevationRaw:topology.Vertices.Select(v=>
            v.IncidentCellIds.Sum(id=>world.Tiles[index(id)].ElevationRaw)/v.IncidentCellIds.Count).ToArray();
        var rivers=new List<SuefHydroelectricSite>();
        foreach(var row in surface.GameplayRivers.OrderBy(r=>r.Residual.Edge.Value))
        {
            var r=row.Residual;
            var edge=topology.Edges[checked((int)r.Edge.Value-1)];
            if(!edge.IncidentCellIds.All(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land))continue;
            long head=Math.Max(0L,heights[checked((int)r.From.Value-1)]-heights[checked((int)r.To.Value-1)]);
            if(head==0L)continue;
            int potential=HydroPotential(r.FlowRaw,head,world.Tiles.Count);
            if(potential>0)rivers.Add(new(r.Edge,r.FlowRaw,head,potential));
        }
        return new(topology.Parameters,tiles,rivers.ToArray());
    }

    // Separate geography binding. Preserve historical recipe/atlas behavior.
    // Atmospheric moisture remains the cloud proxy, not irrigated soil.
    internal static SuefNaturalEnergyGeography GenerateRecomposed(SuefPreparedFaultWorld world)
    {
        var topology=world.Topology;var geo=world.Geography;
        var donor=world.Donor.Surface.Source.World;
        var tiles=ReadTiles(topology,world.Geometry,donor.Seed,geo.SeaLevelRaw,
            i=>(geo.Tiles[i].ElevationRaw,geo.Tiles[i].MoistureRaw,geo.Tiles[i].TemperatureRaw),
            world.SurfaceAt,id=>world.Soil[checked((int)id.Value-1)].Terrain,
            id=>geo.Ocean.Contains(id)&&world.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater,
            donor.Volcanism?.GeothermalMicro);
        var rivers=new List<SuefHydroelectricSite>();
        // Only unique, terrestrial, longitudinal reaches. Do not merge
        // independent fault banks into one hydro reservation identity.
        var exposed=world.ConservedLakes?.RiverReview.Reaches
            .Where(r=>r.Exposed.Count==1&&r.Exposed[0].Start==0m&&r.Exposed[0].End==1m)
            .Select(r=>r.Link).ToHashSet();
        foreach(var group in world.Rivers.Rivers.Where(r=>r.Edge.HasValue)
            .GroupBy(r=>r.Edge!.Value).OrderBy(g=>g.Key.Value))
        {
            if(group.Count()!=1)continue;
            var reach=group.Single();var flow=reach.Flow;
            var edge=topology.Edges[checked((int)group.Key.Value-1)];
            if(!reach.IsRiver||!edge.IncidentCellIds.All(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land)||
                (exposed is not null&&!exposed.Contains(flow.Link)))continue;
            var link=geo.Graph.Links[flow.Link];
            if(link.Edge!=edge.Id||link.SeaContact||flow.Raw<=0||
                !((link.A==flow.From&&link.B==flow.To)||(link.B==flow.From&&link.A==flow.To)))continue;
            var from=geo.Graph.Nodes[flow.From];var to=geo.Graph.Nodes[flow.To];
            if(from.Vertex==to.Vertex||!edge.IncidentVertexIds.Contains(from.Vertex)||
                !edge.IncidentVertexIds.Contains(to.Vertex))continue;
            // Same signed raw floor drop as ENERGY-09, on the actual
            // routed bank tier, not the spill stage or opposite bank.
            long head=Math.Max(0L,checked(from.FloorSumRaw-to.FloorSumRaw)/2L);
            if(head==0L)continue;
            int potential=RecomposedHydroPotential(flow.Raw,head,topology.Cells.Count);
            if(potential>0)rivers.Add(new(edge.Id,flow.Raw,head,potential));
        }
        return new(topology.Parameters,tiles,rivers.ToArray());
    }

    /// <summary>Continuous bounded response to raw flow times signed positive
    /// head. Keep the historical reference product as the half-response,
    /// not a planet maximum. Floor only at the final fixed-point boundary.
    /// No clipping of high-potential sites at a finite physical threshold.</summary>
    public static int RecomposedHydroPotential(long flow,long head,int count)
    {
        if(flow<0L||head<0L||count<=0)throw new ArgumentOutOfRangeException(nameof(flow),
            "Require nonnegative flow and head and positive physical cell count.");
        const long referenceTiles=23_042L;
        const long referenceProduct=1_000_000L*100_000L;
        BigInteger physical=(BigInteger)flow*head*referenceTiles;
        BigInteger reference=(BigInteger)count*referenceProduct;
        return checked((int)(physical*Scale/(reference+physical)));
    }

    // Historical replay recipes retain their original numerical response.
    private static int HydroPotential(long flow,long head,int count)
    {
        const long referenceTiles=23_042L;
        const long referenceProduct=1_000_000L*100_000L;
        Int128 p=(Int128)flow*head*referenceTiles*Scale/((Int128)count*referenceProduct);
        return p>=Scale?Scale:(int)p;
    }

    // One shared numerical law, two explicit physical input adapters.
    private static SuefNaturalEnergySite[] ReadTiles(StrategicTopology topology,
        StrategicSphericalGeometry geometry,ulong seed,long sea,
        Func<int,(long ElevationRaw,long MoistureRaw,long TemperatureRaw)> read,
        Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,
        Func<StrategicCellId,SuefTerrainKind> terrainAt,Func<StrategicCellId,bool> openOcean,
        IReadOnlyList<int>? geothermal)
    {
        int index(StrategicCellId id)=>checked((int)id.Value-1);
        long Clamp(long v)=>Math.Clamp(v,0L,Scale);
        long Mul(long a,long b)=>a*b/Scale;
        long Band(long latitude,long center,long width)=>Clamp(Scale-Math.Abs(latitude-center)*Scale/width);
        // Independent, seed-stable coefficients of a continuous spherical
        // polynomial field. No per-tile dice and no use of volcanic RNG.
        var weights=new long[9];
        ulong stream=seed^0x9FBC4921E7C8A651UL;
        for(int j=0;j<weights.Length;j++)
        {
            unchecked
            {
                stream+=0x9E3779B97F4A7C15UL;
                ulong v=stream;
                v=(v^(v>>30))*0xBF58476D1CE4E5B9UL;
                v=(v^(v>>27))*0x94D049BB133111EBUL;
                v^=v>>31;
                weights[j]=(long)(v%2_000_001UL)-Scale;
            }
        }
        var tiles=new SuefNaturalEnergySite[topology.Cells.Count];
        for(int i=0;i<tiles.Length;i++)
        {
            var row=read(i);
            var cell=topology.Cells[i];
            if(surfaceAt(cell.Id)!=FoundationFineSurfaceKind.Land)
            {
                tiles[i]=new(0,0,geothermal is null?null:0);
                continue;
            }
            var c=geometry.Cells[i].Center;
            long x=(long)Math.Round(c.X*Scale,MidpointRounding.AwayFromZero),
                 y=(long)Math.Round(c.Y*Scale,MidpointRounding.AwayFromZero),
                 z=(long)Math.Round(c.Z*Scale,MidpointRounding.AwayFromZero);
            long latitude=Math.Min(Scale,Math.Abs(z));
            // Insolation proxy declines poleward; moisture stands in for
            // cloud cover; hot panels and snow receive separate derates.
            long insolation=Scale-650_000L*latitude/Scale;
            long sky=Scale-450_000L*Clamp(row.MoistureRaw)/Scale;
            long temperature=Scale-200_000L*Math.Max(0L,row.TemperatureRaw-300_000L)/700_000L;
            long snow=Scale-800_000L*FoundationLandClimateResponse.SnowCoverageMicro(row.TemperatureRaw)/Scale;
            int solar=(int)Clamp(Mul(Mul(insolation,sky),Mul(temperature,snow)));

            long circulation=Math.Max(Band(latitude,300_000,280_000),
                Math.Max(Band(latitude,700_000,250_000),Band(latitude,950_000,160_000)));
            long regional=(weights[0]*x+weights[1]*y+weights[2]*z+
                weights[3]*Mul(x,y)+weights[4]*Mul(x,z)+weights[5]*Mul(y,z)+
                weights[6]*Mul(x,x)+weights[7]*Mul(y,y)+weights[8]*Mul(z,z))/(9L*Scale);
            // Exposed elevation and positive local prominence help; forest
            // cover slows near-surface winds. Only ocean shores qualify for
            // the coastal proxy, not the newly retained inland lakes.
            long localMean=cell.AdjacentCellIds.Select(id=>read(index(id)).ElevationRaw).DefaultIfEmpty(row.ElevationRaw).Sum()/
                Math.Max(1,cell.AdjacentCellIds.Count);
            long prominence=Clamp((row.ElevationRaw-localMean)*4L);
            long altitude=Clamp(row.ElevationRaw-sea);
            bool coast=cell.AdjacentCellIds.Any(id=>openOcean(id));
            long drag=terrainAt(cell.Id) is SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill?130_000L:0L;
            long windIndex=200_000L+300_000L*circulation/Scale+regional*450_000L/Scale+
                180_000L*altitude/Scale+170_000L*prominence/Scale+(coast?140_000L:0L)-drag;
            int wind=(int)Clamp(windIndex);
            tiles[i]=new(solar,wind,geothermal?[i]);
        }

        return tiles;
    }
}
