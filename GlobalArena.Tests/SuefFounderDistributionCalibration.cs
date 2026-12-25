using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Runs against the exact recomposed world and real founder placement.
// The map is a compact diagnostic projection, not the game renderer.
internal static class SuefFounderDistributionCalibration
{
    internal static void Read(ulong seed,SuefPlanetMorphologyLab.Model model,SuefPreparedFaultConsumers consumers,ulong minimum)
    {
        var world=consumers.World;
        var cells=world.Topology.Cells;
        int n=cells.Count;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var land=cells.Select(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        var ocean=cells.Select(c=>world.Geography.Ocean.Contains(c.Id)).ToArray();
        var neighbors=cells.Select(c=>c.AdjacentCellIds.Select(I).ToArray()).ToArray();
        var crop=consumers.Production.Select(p=>p.Crops.Max()).ToArray();
        double meanCrop=Enumerable.Range(0,n).Where(i=>land[i]&&crop[i]>0).Average(i=>(double)crop[i]);
        var components=Enumerable.Repeat(-1,n).ToArray();
        var sizes=new List<int>();
        for(int i=0;i<n;i++)
        {
            if(!land[i]||components[i]>=0)continue;
            int id=sizes.Count,size=0;
            var queue=new Queue<int>();queue.Enqueue(i);components[i]=id;
            while(queue.TryDequeue(out int at))
            {
                size++;
                foreach(int next in neighbors[at])
                    if(land[next]&&components[next]<0){components[next]=id;queue.Enqueue(next);}
            }
            sizes.Add(size);
        }
        int totalLand=sizes.Sum();
        int largest=sizes.Max();
        var coast=Enumerable.Repeat(-1,n).ToArray();
        var frontier=new Queue<int>();
        for(int i=0;i<n;i++)
            if(land[i]&&neighbors[i].Any(j=>ocean[j])){coast[i]=0;frontier.Enqueue(i);}
        while(frontier.TryDequeue(out int at))
            foreach(int next in neighbors[at])
                if(land[next]&&coast[next]<0){coast[next]=coast[at]+1;frontier.Enqueue(next);}

        const int width=72,height=36;
        (int X,int Y) Pixel(SphericalPoint3 p)
        {
            double lon=Math.Atan2(p.Z,p.X),lat=Math.Asin(Math.Clamp(p.Y,-1d,1d));
            return (Math.Clamp((int)((lon/Math.PI+1)*width/2),0,width-1),
                Math.Clamp((int)((.5-lat/Math.PI)*height),0,height-1));
        }
        var positions=world.Geometry.Cells.Select(c=>c.Center).ToArray();
        var pixels=positions.Select(Pixel).ToArray();
        // Majority of sampled tile centres in each coarse bin. 0 = ocean,
        // 1 = other nonland, 2/3/4/5 = increasing natural crop potential.
        var votes=new int[width*height,6];
        for(int i=0;i<n;i++)
        {
            int code=!land[i]?(ocean[i]?0:1):crop[i]<meanCrop*.25?2:crop[i]<meanCrop*.75?3:crop[i]<meanCrop*1.25?4:5;
            votes[pixels[i].Y*width+pixels[i].X,code]++;
        }
        var map=new char[width*height];
        for(int i=0;i<map.Length;i++)
        {
            int best=0;
            for(int j=1;j<6;j++)if(votes[i,j]>votes[i,best])best=j;
            map[i]=votes[i,best]==0?'?':(char)('0'+best);
        }
        Console.WriteLine($"GA_FOUNDER_MAP seed={seed} model={model} width={width} height={height} cells={new string(map)}");
        Console.WriteLine(FormattableString.Invariant($"GA_FOUNDER_WORLD seed={seed} model={model} tiles={n} land={totalLand} components={sizes.Count} largest={largest} crop_mean={meanCrop:F2} minimum={minimum}"));

        const int capacity=96;
        var roster=new CivilizationRuntimeState(Enumerable.Range(1,capacity).Select(i=>new CivilizationId((ulong)i)).ToArray());
        var seven=new CivilizationRuntimeState(Enumerable.Range(1,7).Select(i=>new CivilizationId((ulong)i)).ToArray());
        var signatures=new HashSet<string>();
        foreach(var profile in SuefFounderDistributionProfile.CalibrationCandidates)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var placement=SuefNewGame.PlaceFaultFounders(consumers,roster,true,minimum,profile);
            long elapsed=clock.ElapsedMilliseconds;
            placement.Require(consumers);
            var workers=placement.Workers.ToArray();
            var sites=workers.Select(w=>I(w.TacticalTileId!.Value.FineStrategicCellId)).ToArray();
            Assert.Equal(capacity,sites.Length);
            Assert.Equal(capacity,sites.Distinct().Count());
            foreach(var w in workers)
            {
                var id=w.TacticalTileId!.Value.FineStrategicCellId;
                Assert.True(land[I(id)]);
                Assert.Equal(PhysicalWorkerOccupation.Agriculture,w.Occupation);
                Assert.True(w.OutputMicroPerTurn>0&&w.OutputMicroPerTurn>=minimum);
                Assert.Contains(id,world.Donor.Boards[w.CellId]);
                Assert.Equal(crop[I(id)],w.OutputMicroPerTurn);
            }
            if(model==SuefPlanetMorphologyLab.Model.CurrentParent)
            {
                var prefix=SuefNewGame.PlaceFaultFounders(consumers,seven,true,minimum,profile);
                Assert.True(workers.Take(7).SequenceEqual(prefix.Workers));
            }
            signatures.Add(string.Join(",",sites));
            var angles=new double[capacity,capacity];
            for(int a=0;a<capacity;a++)
                for(int b=a+1;b<capacity;b++)
                {
                    var p=positions[sites[a]];var q=positions[sites[b]];
                    angles[a,b]=angles[b,a]=Math.Acos(Math.Clamp(p.X*q.X+p.Y*q.Y+p.Z*q.Z,-1d,1d))*180/Math.PI;
                }
            SuefFounderRingCalibration.Read(seed,model,profile,neighbors,sites,angles);
            foreach(int count in new[]{7,24,48,96})
            {
                var subset=sites.Take(count).ToArray();
                var nearest=Enumerable.Range(0,count).Select(a=>Enumerable.Range(0,count).Where(b=>a!=b).Min(b=>angles[a,b])).ToArray();
                int occupied=subset.Select(i=>components[i]).Distinct().Count();
                int main=subset.Count(i=>sizes[components[i]]==largest);
                int small=subset.Count(i=>sizes[components[i]]*100L<totalLand);
                int coastal=subset.Count(i=>coast[i]==0);
                int inland=subset.Count(i=>coast[i]>0);
                int unconnected=subset.Count(i=>coast[i]<0);
                double coastMean=subset.Where(i=>coast[i]>=0).Select(i=>(double)coast[i]).DefaultIfEmpty(-1).Average();
                Console.WriteLine(FormattableString.Invariant($"GA_FOUNDER_CAL seed={seed} model={model} marine={profile.MarineMilli} barrier={profile.CoastBarrierMilli} count={count} occupied={occupied} largest={main} small={small} coastal={coastal} inland={inland} no_ocean_path={unconnected} coast_mean={coastMean:F2} crop_min={workers.Take(count).Min(w=>w.OutputMicroPerTurn)/meanCrop:F3} crop_mean={workers.Take(count).Average(w=>(double)w.OutputMicroPerTurn)/meanCrop:F3} nearest_min_deg={nearest.Min():F3} nearest_mean_deg={nearest.Average():F3} nearest_max_deg={nearest.Max():F3} full96_ms={elapsed}"));
            }
            Console.WriteLine($"GA_FOUNDER_SITES seed={seed} model={model} marine={profile.MarineMilli} barrier={profile.CoastBarrierMilli} sites={string.Join(";",sites.Select(i=>$"{i+1},{pixels[i].X},{pixels[i].Y}"))}");
        }
        Console.WriteLine($"GA_FOUNDER_DIVERSITY seed={seed} model={model} distinct_orders={signatures.Count} profiles={SuefFounderDistributionProfile.CalibrationCandidates.Count}");
    }
}
