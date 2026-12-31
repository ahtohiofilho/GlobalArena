using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit revised experiment. Preserve #2093 grouping and title;
// replace the detached output only. Never modify the accepted calendar.
internal static class SuefLevelTerritorialClaimAudit
{
    internal const ulong TrialDensity=8;
    internal const uint TrialExtentMicro=500_000;

    internal sealed record WorkerOutput(PhysicalWorkerId Worker,CivilizationId Owner,
        PhysicalTacticalTileId Node,CommodityId Item,PhysicalWorkerOccupation Occupation,
        ulong Effort,BigInteger Work,BigInteger Goods);
    internal sealed record Group(SuefTerritorialClaimAudit.Stock Stock,CommodityId? Item,
        FoundationLevelTerritorialProductivity.Asset Asset,FoundationSharedSurfaceProductivity.Claim Claim);
    internal sealed record Tile(PhysicalTacticalTileId Node,BigInteger Dry,
        IReadOnlyList<Group> Groups,FoundationLevelTerritorialProductivity.Reading? Response,
        IReadOnlyList<WorkerOutput> Workers);

    internal static IReadOnlyList<Tile> Read(SuefPhysicalCalendar calendar,SuefRecomposedCalendarProvider provider,
        FoundationCapitalInvestmentLadder ladder,BigInteger referenceFullCellArea)
        =>ReadAtDensity(calendar,provider,ladder,referenceFullCellArea,TrialDensity,TrialExtentMicro);

    // Explicit experiment only; preserve the previous reference profile.
    internal static IReadOnlyList<Tile> ReadAtDensity(SuefPhysicalCalendar calendar,SuefRecomposedCalendarProvider provider,
        FoundationCapitalInvestmentLadder ladder,BigInteger referenceFullCellArea,ulong density,uint extent)
    {
        var inputs=SuefTerritorialClaimAudit.ReadInputs(calendar,provider);
        return Evaluate(ladder,FoundationTerritorialFootprintProxy.ReferenceWorkerArea(referenceFullCellArea,density),
            extent,inputs.Stocks,inputs.Uses,
            node=>SuefSharedSurfaceGeography.Read(provider.World,node.FineStrategicCellId).Dry);
    }

    internal static IReadOnlyList<Tile> Evaluate(FoundationCapitalInvestmentLadder ladder,
        BigInteger workerArea,uint extent,IEnumerable<SuefTerritorialClaimAudit.Stock> stocks,
        IEnumerable<SuefTerritorialClaimAudit.Use> uses,Func<PhysicalTacticalTileId,BigInteger> dryAt)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(dryAt);
        var teams=SuefTerritorialClaimAudit.GroupInputs(stocks,uses);
        var result=new List<Tile>();
        foreach(var tile in teams.GroupBy(t=>t.Asset.Target.Node))
        {
            var groups=new List<Group>();
            var workers=new List<WorkerOutput>();
            var entries=tile.ToArray();
            for(int i=0;i<entries.Length;i++)
            {
                var team=entries[i];
                var stock=team.Asset;
                var asset=new FoundationLevelTerritorialProductivity.Asset((ulong)i+1,
                    stock.Commissioned,stock.Surviving,stock.Reference,
                    team.Uses.Count==0?0UL:team.Uses[0].Natural,
                    team.Uses.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Effort),
                    team.Uses.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Work));
                groups.Add(new(stock,team.Uses.Count==0?null:team.Uses[0].Item,asset,
                    FoundationLevelTerritorialProductivity.Claim(ladder,workerArea,extent,asset)));
            }
            var dry=dryAt(tile.Key);
            if(dry.Sign<0)throw new ArgumentException("Negative physical surface.");
            // Conflicts are reported, never silently scaled or committed.
            bool fits=dry>0&&groups.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.Claim.InstalledArea)<=dry;
            var response=fits?FoundationLevelTerritorialProductivity.EvaluateMonotone(ladder,workerArea,
                extent,dry,groups.Select(g=>g.Asset)):null;
            if(response is not null)
            {
                for(int i=0;i<groups.Count;i++)
                {
                    Attribute(entries[i],response.Sites[i].Output,workers);
                }
            }
            result.Add(new(tile.Key,dry,groups.AsReadOnly(),response,workers.AsReadOnly()));
        }
        return result.AsReadOnly();
    }
    // Common exact attribution for both detached physical response laws.
    // The team has already been validated against opening title and work.
    internal static void Attribute(SuefTerritorialClaimAudit.Team entry,BigInteger total,List<WorkerOutput> workers)
    {
        var team=entry.Uses.GroupBy(r=>r.Worker).OrderBy(g=>g.Key.Value).Select(g=>
            (Worker:g.Key,Effort:g.Aggregate(0UL,(sum,r)=>checked(sum+r.Effort)),
                Work:g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Work))).ToArray();
        var work=entry.Uses.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Work);
        var goods=new BigInteger[team.Length];
        var remainder=new BigInteger[team.Length];
        BigInteger assigned=0;
        if(work>0)
        {
            for(int j=0;j<team.Length;j++)
            {
                goods[j]=BigInteger.DivRem(total*team[j].Work,work,out remainder[j]);
                assigned+=goods[j];
            }
            int left=checked((int)(total-assigned));
            foreach(int j in Enumerable.Range(0,team.Length).OrderByDescending(j=>remainder[j])
                .ThenBy(j=>team[j].Worker.Value).Take(left))goods[j]++;
        }
        for(int j=0;j<team.Length;j++)
            workers.Add(new(team[j].Worker,entry.Asset.Owner,entry.Asset.Target.Node,
                entry.Uses[0].Item,entry.Uses[0].Occupation,team[j].Effort,team[j].Work,goods[j]));
        if(goods.Aggregate(BigInteger.Zero,(sum,q)=>sum+q)!=total)
            throw new InvalidOperationException("Revised group output not conserved.");
    }
}
