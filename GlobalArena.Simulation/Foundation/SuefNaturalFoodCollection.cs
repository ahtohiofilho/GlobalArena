using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached collection witness. No permanent agricultural specialization,
// market receipt, cash, food intake or extra worker-time is implied.
internal sealed record SuefNaturalFoodCollectionReading(PhysicalWorkerId Worker,CivilizationId Owner,
    PhysicalTacticalTileId Node,CommodityId Commodity,uint StartMicro,uint DurationMicro,
    ulong NaturalWholeTurnOutputMicro,BigInteger EfficiencyMicro,ulong CollectedMicro);

internal static class SuefNaturalFoodCollection
{
    private const ulong U=1_000_000UL;

    // Half of the best natural crop, scaled linearly by actual available
    // time and prior H. No capital, ordinary N curve, or intermediate
    // half-yield rounding. No food manufactured at a barren location.
    internal static ulong Quantity(ulong natural,uint duration,BigInteger efficiency)
    {
        if(duration>U||efficiency.Sign<0)throw new ArgumentOutOfRangeException(nameof(duration));
        return checked((ulong)((BigInteger)natural*duration*efficiency/(2*(BigInteger)U*U)));
    }

    // Preview only: use the actual remaining producing interval of the
    // existing verified calendar as the candidate collection interval if
    // ordinary production would not be admitted. Do not repurpose travel,
    // construction, military, explicit idle or installed ordinary work.
    // Later calendar integration must decide collection vs ordinary work
    // before publishing supply; these are alternative goods, never additive
    // to the existing primitive-production control.
    internal static IReadOnlyList<SuefNaturalFoodCollectionReading> ReadUninstalledRemainder(
        SuefPhysicalCalendar physical,SuefPrimaryProduction primary)
    {
        var opening=physical.Beginning;
        if(opening.WorldBinding!=primary.Binding)throw new ArgumentException("Foreign collection geography.");
        var people=physical.ProductionWorkers.ToDictionary(w=>w.Id);
        var result=new List<SuefNaturalFoodCollectionReading>();
        foreach(var slice in physical.Timeline)
        {
            if(slice.Activity!=PhysicalWorkerActivity.Producing)continue;
            var worker=people[slice.Worker];
            if(SuefProductiveInfrastructureAdmission.Allows(opening,primary,worker.Owner,slice.Node,slice.Occupation,worker.Commodity))
                continue;
            // Existing recomposed tile calendar uses a single residual
            // productive interval per worker, after travel and typed work.
            if(slice.DurationMicro==0U||(ulong)slice.StartMicro+slice.DurationMicro!=U||
                slice.ProjectId.HasValue||slice.ProductiveProjectId.HasValue||
                slice.ElectricalGeneratorId.HasValue||slice.ElectricalLineEdge.HasValue||
                slice.IndustrialProjectId.HasValue||slice.Crop.HasValue||slice.Mineral.HasValue)
                throw new InvalidOperationException("Collection preview requires an ordinary final remainder.");
            CommodityId best=default;ulong natural=0;
            foreach(var crop in primary.Crops.Values.OrderBy(c=>c.Value))
            {
                ulong output=primary.Quote(slice.Node,PhysicalWorkerOccupation.Agriculture,crop).WholeTurnOutput;
                if(output>natural){natural=output;best=crop;}
            }
            if(natural==0UL)continue;
            var efficiency=opening.HumanEfficiency is {AppliesToProduction:true} ledger?
                ledger.ReadProductionEfficiency(worker,opening.Treasury.LastSettledEconomicCycleOrdinal):
                new BigInteger(U);
            result.Add(new(worker.Id,worker.Owner,slice.Node,best,slice.StartMicro,slice.DurationMicro,
                natural,efficiency,Quantity(natural,slice.DurationMicro,efficiency)));
        }
        return result.AsReadOnly();
    }
}
