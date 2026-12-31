using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Detached single-commodity comparison. A site is a distinct physical
// tile, not an artificial subdivision. No market or monetary settlement.
internal static class FoundationMatchedTerritorialTrial
{
    internal sealed record Site(ulong Tile,BigInteger Dry,CommodityId Item,
        FoundationLevelTerritorialProductivity.Asset Asset);
    internal sealed record Budget(CommodityId Item,ulong Reference,BigInteger Commissioned,
        BigInteger Surviving,BigInteger Effort,BigInteger Work);
    internal sealed record Layout(Budget Budget,int Tiles,int FootprintConflicts,
        int OperationalShortages,BigInteger Installed,BigInteger Requested,BigInteger? Output);
    internal sealed record Reading(Layout Concentrated,Layout Dispersed);

    private static Budget ReadBudget(IReadOnlyList<Site> sites)
    {
        if(sites.Count==0||sites.Any(s=>s.Tile==0||s.Dry.Sign<0||!s.Item.IsValid||
            s.Asset.Activity==0||s.Asset.Reference==0||s.Asset.Surviving>s.Asset.Commissioned||
            s.Asset.Effort.Sign<0||s.Asset.Work.Sign<0||s.Asset.Effort.IsZero&&!s.Asset.Work.IsZero)||
            sites.Select(s=>s.Tile).Distinct().Count()!=sites.Count||
            sites.Select(s=>(s.Item,s.Asset.Reference)).Distinct().Count()!=1)
            throw new ArgumentException("Require distinct physical tiles and one comparable commodity and technical reference.");
        return new(sites[0].Item,sites[0].Asset.Reference,
            sites.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.Asset.Commissioned),
            sites.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.Asset.Surviving),
            sites.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.Asset.Effort),
            sites.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.Asset.Work));
    }

    private static Layout Project(FoundationCapitalInvestmentLadder ladder,BigInteger workerArea,
        uint extent,IReadOnlyList<Site> sites,Budget budget)
    {
        BigInteger installed=0,requested=0,output=0;
        int conflicts=0,shortages=0;
        foreach(var site in sites.OrderBy(s=>s.Tile))
        {
            var claim=FoundationLevelTerritorialProductivity.Claim(ladder,workerArea,extent,site.Asset);
            installed+=claim.InstalledArea;
            var need=claim.InstalledArea+claim.AdditionalOperatingArea;
            requested+=need;
            if(site.Dry.IsZero||claim.InstalledArea>site.Dry)
            {
                conflicts++;
                continue;
            }
            if(need>site.Dry)shortages++;
            var reading=FoundationLevelTerritorialProductivity.EvaluateMonotone(ladder,workerArea,
                extent,site.Dry,new[]{site.Asset});
            output+=reading.Sites[0].Output;
        }
        // Infeasible is not zero production or a partial budget total.
        return new(budget,sites.Count,conflicts,shortages,installed,requested,
            conflicts==0?output:null);
    }

    internal static Reading Compare(FoundationCapitalInvestmentLadder ladder,BigInteger workerArea,
        uint extent,IEnumerable<Site> concentrated,IEnumerable<Site> dispersed)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(concentrated);
        ArgumentNullException.ThrowIfNull(dispersed);
        var a=concentrated.ToArray();
        var b=dispersed.ToArray();
        var budget=ReadBudget(a);
        if(budget!=ReadBudget(b))throw new ArgumentException("Require equal capital, work, commodity and technical reference.");
        if(a.Length>=b.Length)throw new ArgumentException("Require fewer concentrated than dispersed sites.");
        return new(Project(ladder,workerArea,extent,a,budget),Project(ladder,workerArea,extent,b,budget));
    }
}
