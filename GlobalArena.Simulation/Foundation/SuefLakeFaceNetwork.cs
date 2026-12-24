using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Sparse, detached natural liquid-face graph. A positive cut is an
// adjacency witness, not a capacity allocation or a new cargo resource.
internal static class SuefLakeFaceNetwork
{
    internal readonly record struct Cut(int First,int Second,long WidthPico,bool Border);
    internal sealed record Border(StrategicEdgeId Edge,StrategicCellId First,StrategicCellId Second,
        int Quarters,long WidthPico,int Components,bool NominalWaterPair,ulong ReferenceCargo,
        bool SharesSelectedRiverEdge);
    internal sealed record Component(int Id,int Basin,int Faces,int NominalWaterFaces,int LandFaces);
    internal sealed record Reading(IReadOnlyList<SuefRetainedLakeFringe.LakeFace> Faces,
        IReadOnlyList<int> ComponentIds,IReadOnlyList<Cut> Cuts,IReadOnlyList<Component> Components,
        IReadOnlyList<Border> Borders,int NominalComponentsJoined,int FrozenFaces);

    // Stable minimum index root; no traversal of a dry or zero-width cut.
    internal static int[] ComponentsOf(int count,IEnumerable<Cut> cuts,IReadOnlyList<bool> admitted)
    {
        if(admitted.Count!=count)throw new ArgumentException("Mismatched face inventory.");
        var parent=Enumerable.Range(0,count).Select(i=>admitted[i]?i:-1).ToArray();
        int Root(int i)
        {
            while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}
            return i;
        }
        foreach(var cut in cuts)
        {
            if(cut.First<0||cut.First>=count||cut.Second<0||cut.Second>=count||cut.First==cut.Second||cut.WidthPico<0)
                throw new ArgumentException("Invalid face cut.");
            if(cut.WidthPico==0||parent[cut.First]<0||parent[cut.Second]<0)continue;
            int a=Root(cut.First),b=Root(cut.Second);
            if(a!=b)parent[Math.Max(a,b)]=Math.Min(a,b);
        }
        for(int i=0;i<count;i++)if(parent[i]>=0)parent[i]=Root(i);
        return parent;
    }

    internal static Reading Read(SuefPreparedFaultWorld world,SuefLakeFaceHypsometry.Comparison candidate,
        SuefLakeWetFaceGeometry.Reading geometry,SuefLakeNavigationDomain.Reading navigation)
    {
        var calibration=world.CalibratedAquatic??throw new ArgumentException("Require calibrated wet geometry.");
        var wet=candidate.Support.WetFaces;
        var keys=geometry.Faces.Keys.OrderBy(k=>k.Cell.Value).ThenBy(k=>k.Edge.Value).ThenBy(k=>k.Quarter).ToArray();
        var index=keys.Select((k,i)=>(k,i)).ToDictionary(p=>p.k,p=>p.i);
        var liquid=keys.Select(k=>!geometry.Faces[k].Frozen).ToArray();
        FoundationFineSurfaceKind Surface(StrategicCellId c)=>SuefTerrainClassifier.Surface(
            candidate.Consumers.Soil[checked((int)c.Value-1)].Terrain);
        var nominal=keys.Select((k,i)=>liquid[i]&&Surface(k.Cell)==FoundationFineSurfaceKind.OpenWater).ToArray();
        var cuts=new List<Cut>();
        long Width(SuefGeometricWater.Section s)=>s.EffectiveWidthPico??
            throw new InvalidOperationException("Uncalibrated face cut.");
        void Add(int a,int b,long width,bool border)
        {
            if(width<=0||!liquid[a]||!liquid[b])return;
            var first=wet[keys[a]];var second=wet[keys[b]];
            if(first.Basin!=second.Basin||first.LevelSumRaw!=second.LevelSumRaw)return;
            cuts.Add(new(Math.Min(a,b),Math.Max(a,b),width,border));
        }

        // Within a tile, each geometric radial side has one key.
        // Adjacent quarters meet on the same ray; the two sector ends
        // meet on the same actual corner. Never join merely at a point.
        var rays=new Dictionary<(StrategicCellId Cell,ulong Vertex,ulong Edge,int Sample),
            List<(int Index,long Width)>>();
        for(int i=0;i<keys.Length;i++)
        {
            var key=keys[i];var f=geometry.Faces[key];
            var edge=world.Topology.Edges[checked((int)key.Edge.Value-1)];
            void Ray(int sample,SuefGeometricWater.Section cut)
            {
                var id=sample==0?(key.Cell,edge.IncidentVertexIds[0].Value,0UL,0):
                    sample==4?(key.Cell,edge.IncidentVertexIds[1].Value,0UL,0):
                    (key.Cell,0UL,key.Edge.Value,sample);
                if(!rays.TryGetValue(id,out var rows))rays.Add(id,rows=new());
                rows.Add((i,Width(cut)));
            }
            Ray(key.Quarter,f.RadialStart);Ray(key.Quarter+1,f.RadialEnd);
        }
        foreach(var ray in rays.Values)
        {
            if(ray.Count>2)throw new InvalidOperationException("Duplicate physical radial side.");
            if(ray.Count==2)Add(ray[0].Index,ray[1].Index,Math.Min(ray[0].Width,ray[1].Width),false);
        }

        var positive=navigation.LakeCuts.Where(c=>c.ReferenceCargo.HasValue).ToArray();
        foreach(var c in positive)
        {
            var contact=c.Contact;
            Add(index[new(contact.First,contact.Edge,contact.Quarter)],
                index[new(contact.Second,contact.Edge,contact.Quarter)],c.WidthPico!.Value,true);
        }
        var ordered=cuts.OrderBy(c=>c.First).ThenBy(c=>c.Second).ToArray();
        if(ordered.Select(c=>(c.First,c.Second)).Distinct().Count()!=ordered.Length)
            throw new InvalidOperationException("Duplicate physical face connection.");
        var roots=ComponentsOf(keys.Length,ordered,liquid);
        var oldRoots=ComponentsOf(keys.Length,ordered,nominal);
        int joined=0;
        var components=new List<Component>();
        foreach(var group in Enumerable.Range(0,keys.Length).Where(i=>liquid[i]).GroupBy(i=>roots[i]).OrderBy(g=>g.Key))
        {
            int n=group.Count(i=>nominal[i]);
            int basin=wet[keys[group.Key]].Basin;
            if(group.Any(i=>wet[keys[i]].Basin!=basin))throw new InvalidOperationException("Cross-basin liquid component.");
            joined+=Math.Max(0,group.Where(i=>nominal[i]).Select(i=>oldRoots[i]).Distinct().Count()-1);
            components.Add(new(group.Key,basin,group.Count(),n,group.Count(i=>Surface(keys[i].Cell)==FoundationFineSurfaceKind.Land)));
        }

        // Quarter cuts share their physical border identity. Sum precise
        // widths before rounding cargo, never create four rounded resources.
        var riverEdges=candidate.Consumers.Rivers.Rivers.Select(r=>r.Edge!.Value).ToHashSet();
        var borders=new List<Border>();
        foreach(var group in positive.GroupBy(c=>c.Contact.Edge).OrderBy(g=>g.Key.Value))
        {
            var first=group.First().Contact;
            if(group.Any(c=>c.Contact.First!=first.First||c.Contact.Second!=first.Second)||
                group.Select(c=>c.Contact.Quarter).Distinct().Count()!=group.Count())
                throw new InvalidOperationException("Duplicate or inconsistent physical border quarter.");
            var sum=group.Sum(c=>c.WidthPico!.Value);
            var componentIds=group.Select(c=>roots[index[new(c.Contact.First,c.Contact.Edge,c.Contact.Quarter)]]).Distinct().ToArray();
            if(componentIds.Any(id=>id<0))throw new InvalidOperationException("Nonliquid border admitted.");
            borders.Add(new(group.Key,first.First,first.Second,group.Count(),sum,componentIds.Length,
                group.All(c=>c.NominalWaterPair),
                SuefAquaticWidthCapacity.ForQuanta(sum,SuefGeometricWater.EffectiveScale,calibration.CargoPerGaWidth),
                riverEdges.Contains(group.Key)));
        }
        return new(Array.AsReadOnly(keys),Array.AsReadOnly(roots),Array.AsReadOnly(ordered),
            components.AsReadOnly(),borders.AsReadOnly(),joined,liquid.Count(v=>!v));
    }
}
