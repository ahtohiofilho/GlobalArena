namespace GlobalArena.World;

/// <summary>Detached one-pass incision sensitivity experiment, not a
/// calibrated landscape evolution or sediment transport model.</summary>
public static class SuefErosionAudit
{
    private readonly record struct Focus(SphericalPoint3 Point,double Power);

    public static SuefEdgeDrainageCandidate Generate(StrategicTopology topology,ulong seed,long maximumIncisionRaw)
    {
        if(maximumIncisionRaw<0||maximumIncisionRaw>200_000)
            throw new ArgumentOutOfRangeException(nameof(maximumIncisionRaw));
        var world=SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,smoothRange:true,broadMacro:true);
        var baseline=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world,
            FoundationThermalRunoffProfile.SnowTransitionAudit,gradientRunoff:true);
        return Apply(baseline,maximumIncisionRaw);
    }

    // One feedback pass on the explicit 10C reference (macro 1.5, medium 2,
    // micro 3, gradient supply). Not iterative, not a public game recipe.
    public static SuefEdgeDrainageCandidate Apply(SuefEdgeDrainageCandidate baseline,long maximumIncisionRaw)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        if(maximumIncisionRaw<0||maximumIncisionRaw>200_000)
            throw new ArgumentOutOfRangeException(nameof(maximumIncisionRaw));
        var world=baseline.World;
        var topology=world.PhysicalTopology;
        var geometry=StrategicSphericalGeometryGenerator.Generate(topology);
        var original=TacticalIndependentScaleGenerator.CreateSampler(1.5,2,3,world.Seed,true,true);
        var field=baseline.SharedRelief??throw new ArgumentException("Shared relief required.",nameof(baseline));
        if(baseline.ThermalProfile!=FoundationThermalRunoffProfile.SnowTransitionAudit||
            !baseline.UsesGradientRunoff||baseline.PrefersDownhill||
            !geometry.Cells.Select(c=>original(c.Center)).SequenceEqual(world.Tiles.Select(t=>t.ElevationRaw))||
            !geometry.Vertices.Select(v=>original(v.Position)).SequenceEqual(field.VertexElevationRaw))
            throw new ArgumentException("Incision audit requires the unmodified continuous reference.",nameof(baseline));
        if(maximumIncisionRaw==0)return baseline;

        // Chord-radius footprint proportional to mean mesh spacing. This
        // spreads the response across the terrain, not just river edges.
        // No minimum displayed river flow or independent random foci.
        double radius=1.5*Math.Sqrt(4*Math.PI/topology.Cells.Count);
        double radiusSquared=radius*radius;
        (int X,int Y,int Z) Key(SphericalPoint3 p)=>
            ((int)Math.Floor(p.X/radius),(int)Math.Floor(p.Y/radius),(int)Math.Floor(p.Z/radius));
        var buckets=new Dictionary<(int,int,int),List<Focus>>();
        int I(ulong id)=>checked((int)id-1);
        foreach(var row in baseline.Edges)
        {
            var flow=row.Flow;
            int a=I(flow.From.Value),b=I(flow.To.Value);
            long drop=field.VertexElevationRaw[a]-field.VertexElevationRaw[b];
            if(flow.FlowRaw<=0||drop<=0)continue;
            var p=geometry.Vertices[a].Position;var q=geometry.Vertices[b].Position;
            double angle=Math.Acos(Math.Clamp(p.X*q.X+p.Y*q.Y+p.Z*q.Z,-1.0,1.0));
            double power=Math.Sqrt(flow.FlowRaw/1_000_000.0)*(drop/angle/1_000_000.0);
            var point=new SphericalPoint3(p.X+q.X,p.Y+q.Y,p.Z+q.Z);
            var key=Key(point);
            if(!buckets.TryGetValue(key,out var list))buckets.Add(key,list=new());
            list.Add(new(point,power));
        }

        long Sample(SphericalPoint3 p)
        {
            long h=original(p);
            var k=Key(p);
            double sum=0;
            for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)
            {
                if(!buckets.TryGetValue((k.X+x,k.Y+y,k.Z+z),out var nearby))continue;
                foreach(var f in nearby)
                {
                    double dx=p.X-f.Point.X,dy=p.Y-f.Point.Y,dz=p.Z-f.Point.Z;
                    double t=1-(dx*dx+dy*dy+dz*dz)/radiusSquared;
                    if(t>0)sum+=f.Power*t*t;
                }
            }
            // Continuous bounded depth; also approach the signed index
            // lower limit smoothly rather than clipping a plateau.
            double depth=maximumIncisionRaw*sum/(1+sum);
            double room=h+1_000_000.0;
            double bounded=room<=0?0:depth*room/(room+depth);
            return h-(long)Math.Round(bounded,MidpointRounding.AwayFromZero);
        }

        var eroded=SuefPhysicalReliefProjection.Sample(topology,geometry,Sample);
        var recomposed=SuefFineTerrainCandidate.RecomposeForAudit(world,geometry,
            Array.AsReadOnly(eroded.Tiles.Select(t=>t.CenterRaw).ToArray()));
        return SuefEdgeDrainageCandidate.GenerateWithSharedReliefForAudit(recomposed,eroded,
            baseline.ThermalProfile,gradientRunoff:true,preferDownhill:false);
    }
}
