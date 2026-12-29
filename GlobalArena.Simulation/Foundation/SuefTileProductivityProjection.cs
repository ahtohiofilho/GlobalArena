using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Actual primary work from the verified calendar. N is shared
/// physical occupation of the tile; only the capital title holder benefits
/// from its K. Nutrition scales effective work once, never occupation.
/// No legacy pressure, dilution or industrial multiplier.</summary>
internal static class SuefTileProductivityProjection
{
    internal static FoundationTemporalPhysicalProduction[] Project(WorldState opening,
        SuefPrimaryProduction primary,IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> people,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline)
        =>ProjectCore(opening,primary,people,timeline,null,false);

    // Explicit candidate boundary for the future calendar. Reject a
    // producing slice without the corresponding opening infrastructure;
    // do not silently classify it as collection or leave phantom effort
    // in N. The calendar must first classify all remaining time correctly.
    // Legacy projection and forecasts continue to use their old profile.
    internal static FoundationTemporalPhysicalProduction[] ProjectInstalled(WorldState opening,
        SuefPrimaryProduction primary,IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> people,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline)
        =>ProjectCore(opening,primary,people,timeline,null,true);

    // Detached next-close forecast only. Never replace the canonical H
    // ledger or apply projected diets to the turn that generated them.
    internal static FoundationTemporalPhysicalProduction[] ProjectForecast(WorldState opening,
        SuefPrimaryProduction primary,IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> people,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,IReadOnlyDictionary<PhysicalWorkerId,BigInteger> forecastH)
    {
        if(forecastH.Count!=people.Count||people.Keys.Any(id=>!forecastH.TryGetValue(id,out var h)||h.Sign<0))
            throw new ArgumentException("Require complete nonnegative forecast efficiency census.");
        return ProjectCore(opening,primary,people,timeline,forecastH,false);
    }

    private static FoundationTemporalPhysicalProduction[] ProjectCore(WorldState opening,
        SuefPrimaryProduction primary,IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> people,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline,IReadOnlyDictionary<PhysicalWorkerId,BigInteger>? forecastH,
        bool requireInstalled)
    {
        var result=new List<FoundationTemporalPhysicalProduction>();
        var groups=timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Producing)
            .GroupBy(s=>s.Node).OrderBy(g=>g.Key.FineStrategicCellId.Value);
        foreach(var tile in groups)
        {
            var uses=tile.GroupBy(s=>s.Worker).Select(g=>{
                var worker=people[g.Key];
                var occupation=g.First().Occupation;
                if(g.Any(s=>s.Occupation!=occupation||s.Crop.HasValue||s.Mineral.HasValue))
                    throw new InvalidOperationException("Require one native primary occupation per worker/tile.");
                ulong effort=g.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro));
                BigInteger h=forecastH is not null?forecastH[worker.Id]:
                    opening.HumanEfficiency is {AppliesToProduction:true} ledger?
                    ledger.ReadProductionEfficiency(worker,opening.Treasury.LastSettledEconomicCycleOrdinal):
                    FoundationTileProductivityLaw.Whole;
                return (Worker:worker,Occupation:occupation,Effort:effort,Work:effort*h);
            }).OrderBy(u=>u.Worker.Id.Value).ToArray();
            var first=uses[0];
            if(uses.Any(u=>u.Worker.Commodity!=first.Worker.Commodity||u.Occupation!=first.Occupation))
                throw new InvalidOperationException("Mixed permanent commodities on a physical tile.");
            BigInteger n=uses.Aggregate(BigInteger.Zero,(sum,u)=>sum+u.Effort);
            foreach(var owner in uses.GroupBy(u=>u.Worker.Owner))
            {
                var input=primary.TileProductivityInputs(opening,owner.Key,tile.Key,first.Occupation,first.Worker.Commodity);
                if(requireInstalled&&!SuefProductiveInfrastructureAdmission.Allows(input))
                    throw new InvalidOperationException("Ordinary production requires viable natural output and surviving owned opening infrastructure.");
                var team=owner.ToArray();
                var work=team.Aggregate(BigInteger.Zero,(sum,u)=>sum+u.Work);
                var goods=FoundationTileProductivityLaw.EffectiveOutputMicro(input.Natural,n,input.Surviving,input.Reference,work);
                // Allocate the exact owner total by effective work. Largest
                // remainder, stable worker ID only for indivisible microgoods.
                var amounts=new BigInteger[team.Length];
                var remainders=new BigInteger[team.Length];
                BigInteger assigned=0;
                if(work>0)
                {
                    for(int i=0;i<team.Length;i++)
                    {
                        amounts[i]=BigInteger.DivRem(goods*team[i].Work,work,out remainders[i]);
                        assigned+=amounts[i];
                    }
                    int residual=checked((int)(goods-assigned));
                    foreach(int i in Enumerable.Range(0,team.Length).OrderByDescending(i=>remainders[i])
                        .ThenBy(i=>team[i].Worker.Id.Value).Take(residual))amounts[i]++;
                }
                for(int i=0;i<team.Length;i++)
                    result.Add(new(team[i].Worker.Id,owner.Key,tile.Key,first.Worker.Commodity,
                        checked((uint)team[i].Effort),checked((ulong)amounts[i]),first.Occupation));
            }
        }
        return result.OrderBy(r=>r.Worker.Value).ThenBy(r=>r.Node.FineStrategicCellId.Value).ToArray();
    }
}
