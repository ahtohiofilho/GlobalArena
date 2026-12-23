using System.Diagnostics;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPlanetPreparationPerformanceTests
{
    private sealed record Run(string Donor,string World,WorldStateHash Genesis,long Elapsed,long Allocated,
        int Gc0,int Gc1,int Gc2,IReadOnlyList<SuefPreparationProfiler.Sample> Phases);

    [Fact]
    public void RepeatedPlanetPreparationSeparatesGeographyAndConsumerCosts()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        Run Prepare(bool calibrated,bool profile)
        {
            using var diagnostic=profile?SuefPreparationProfiler.Begin():null;
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            SuefPreparedWorldGeography donor;
            using(SuefPreparationProfiler.Measure("total.donor"))
                donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
                    SuefPlanetMorphologyLab.Model.CurrentParent);
            SuefPreparedFaultWorld world;
            using(SuefPreparationProfiler.Measure("total.fault"))
                world=SuefPreparedFaultWorld.Prepare(donor,true,calibrated?
                    new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL):null);
            SuefPreparedFaultConsumers consumers;
            using(SuefPreparationProfiler.Measure("total.consumers"))
                consumers=new(world,rules,100_000);
            WorldStateHash genesis;
            using(SuefPreparationProfiler.Measure("total.genesis"))
            {
                var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
                var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
                genesis=new CanonicalWorldStateHasher().Compute(source.Current);
            }
            using(SuefPreparationProfiler.Measure("total.calendar"))
                _=consumers.CreateCalendarProvider();
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            return new(donor.Sha256Hex,world.Sha256Hex,genesis,elapsed,allocated,
                GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2,
                diagnostic?.Read()??Array.Empty<SuefPreparationProfiler.Sample>());
        }
        void Equivalent(Run expected,Run actual)
        {
            Assert.Equal(expected.Donor,actual.Donor);
            Assert.Equal(expected.World,actual.World);
            Assert.Equal(expected.Genesis,actual.Genesis);
        }
        // Fresh immutable donor each time, not reusing a lazy geometry
        // already warmed by the other mode. Process/JIT is warmed once.
        var ordinary=Prepare(false,false);var calibrated=Prepare(true,false);
        Assert.Equal(ordinary.Donor,calibrated.Donor);
        Assert.NotEqual(ordinary.World,calibrated.World);
        var samples=new[]{new List<Run>(),new List<Run>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            var run=Prepare(mode==1,false);
            Equivalent(mode==1?calibrated:ordinary,run);
            samples[mode].Add(run);
            Console.WriteLine($"GA_PREPARATION_SAMPLE mode={(mode==1?"calibrated":"default")} sample={i+1} elapsed_us={run.Elapsed} thread_alloc_bytes={run.Allocated} gc0={run.Gc0} gc1={run.Gc1} gc2={run.Gc2}");
        }
        for(int mode=0;mode<2;mode++)
        {
            string label=mode==1?"calibrated":"default";
            var rows=samples[mode];
            long Median(IEnumerable<long> values)=>values.OrderBy(v=>v).ElementAt(1);
            Console.WriteLine($"GA_PREPARATION_TOTAL mode={label} samples=3 median_us={Median(rows.Select(r=>r.Elapsed))} min_us={rows.Min(r=>r.Elapsed)} max_us={rows.Max(r=>r.Elapsed)} median_thread_alloc_bytes={Median(rows.Select(r=>r.Allocated))} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture}");
            var profiled=Prepare(mode==1,true);
            Equivalent(mode==1?calibrated:ordinary,profiled);
            Assert.Contains(profiled.Phases,s=>s.Phase=="fault.water");
            Assert.Contains(profiled.Phases,s=>s.Phase=="donor.regional_boards");
            Assert.Equal(mode==1,profiled.Phases.Any(s=>s.Phase=="fault.river_sections"));
            foreach(var phase in profiled.Phases)
                Console.WriteLine($"GA_PREPARATION_PHASE mode={label} phase={phase.Phase} calls={phase.Calls} inclusive_us={phase.Microseconds} thread_alloc_bytes={phase.ThreadAllocatedBytes}");
            Console.WriteLine($"GA_PREPARATION_DIGEST mode={label} donor={profiled.Donor} world={profiled.World} genesis={profiled.Genesis.HexDigest} parity=true");
        }
    }
}
