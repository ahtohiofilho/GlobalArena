using System.Numerics;

namespace GlobalArena.World;

/// <summary>Detached longitudinal head accounting for a resolved exposed
/// ocean approach. Escape levels are proxies, not measured water surfaces.
/// Partition only where the physical corner lies between upstream escape
/// level and the receiving stage, and an actual ocean terminal is proven.
/// Never add the exposed drop a second time or rewrite drainage here.</summary>
public static class SuefRiverMouthHydraulicPartition
{
    public enum Status
    {
        DirectWater, Resolved, UnresolvedOceanPath, UnresolvedStage,
        UnresolvedHead, BelowRunResolution
    }
    public readonly record struct Partition(
        long EdgeRunMicro,long ExposedRunMicro,long OldEdgeHeadSumRaw,
        long ExistingTerminalHeadSumRaw,long EdgeHeadSumRaw,long MouthHeadSumRaw)
    {
        public long TotalRunMicro=>checked(EdgeRunMicro+ExposedRunMicro);
        public long TotalHeadSumRaw=>checked(OldEdgeHeadSumRaw+ExistingTerminalHeadSumRaw);
        private static long Normalize(long head,long run)=>
            checked((long)(((BigInteger)head*SuefGeometricCrossing.Scale+run/2)/run));
        public long EdgeUnitHeadSumRaw=>Normalize(EdgeHeadSumRaw,EdgeRunMicro);
        public long MouthUnitHeadSumRaw=>Normalize(MouthHeadSumRaw,ExposedRunMicro);
        public long TotalUnitHeadSumRaw=>Normalize(TotalHeadSumRaw,TotalRunMicro);
    }
    public readonly record struct Result(Status Kind,Partition? Geometry);

    // Stage and levels are doubled raw heights. Only the already solved
    // head from upstream to receiving stage may be redistributed.
    public static Result Measure(long edgeRunMicro,long upstream,long junctionEscape,
        long cornerFloor,long stage,SuefRiverMouthApproach.Reading approach)
    {
        if(edgeRunMicro<=0)throw new ArgumentOutOfRangeException(nameof(edgeRunMicro));
        if(!approach.HasPositiveWater)return new(Status.UnresolvedStage,null);
        if(!approach.RequiresContinuation)return new(Status.DirectWater,null);
        if(checked(stage-cornerFloor)!=approach.CornerDepthSumRaw)
            return new(Status.UnresolvedStage,null);
        if(upstream<cornerFloor||junctionEscape<stage||junctionEscape>cornerFloor)
            return new(Status.UnresolvedHead,null);
        if(approach.ExposedRunMicro is not long run||run<=0)
            return new(Status.BelowRunResolution,null);
        var p=new Partition(edgeRunMicro,run,checked(upstream-junctionEscape),
            checked(junctionEscape-stage),checked(upstream-cornerFloor),checked(cornerFloor-stage));
        if(checked(p.EdgeHeadSumRaw+p.MouthHeadSumRaw)!=p.TotalHeadSumRaw)
            throw new InvalidOperationException("Mouth head was lost or counted twice.");
        return new(Status.Resolved,p);
    }

    public static Result Read(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal)
    {
        ArgumentNullException.ThrowIfNull(world);ArgumentNullException.ThrowIfNull(terminal);
        if(!terminal.Approach.RequiresContinuation)return new(Status.DirectWater,null);
        // Lake tailwater and vertical tier chains need a separate
        // physical solution, not an assumed sea datum or a new waterfall.
        if(!world.Geography.Ocean.Contains(terminal.Water))
            return new(Status.UnresolvedOceanPath,null);
        var graph=world.Geography.Graph;
        var reach=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        var f=reach.Flow;
        if(reach.Edge!=terminal.Edge||graph.Nodes[f.To].Vertex!=terminal.Vertex||
            graph.CornerNodes![(terminal.Vertex,terminal.Water)]!=f.To)
            throw new ArgumentException("Require actual same-tier terminal.",nameof(terminal));
        long stage=world.WaterGeometry.Tiles[terminal.Water].LevelSumRaw;
        var levels=world.Geography.Drainage.EscapeLevels;
        if(graph.Nodes[f.To].Coast)
        {
            if(levels[f.To]!=stage)return new(Status.UnresolvedStage,null);
        }
        else
        {
            // A solved explicit SeaContact already carries part or all
            // of the drop. Validate that it ends at the actual sea stage.
            var outlets=world.Retention.Balance.Flows.Where(x=>x.From==f.To&&x.Raw>0&&
                graph.Links[x.Link].SeaContact&&graph.Nodes[x.To].Coast&&levels[x.To]==stage).ToArray();
            if(outlets.Length!=1)return new(Status.UnresolvedOceanPath,null);
        }
        var old=world.RiverGeometry[terminal.Link];
        if(old.HeadSumRaw!=checked(levels[f.From]-levels[f.To]))
            throw new InvalidOperationException("Existing reach head mismatch.");
        return Measure(old.LengthMicro,levels[f.From],levels[f.To],graph.Nodes[f.To].FloorSumRaw,
            stage,terminal.Approach);
    }
}
