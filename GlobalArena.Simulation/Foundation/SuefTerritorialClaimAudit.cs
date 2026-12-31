using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached bridge from canonical opening stock and verified productive
// slices. The accepted calendar still admits only one commodity per tile.
// Do not mutate it or silently admit hypothetical mixed occupations.
internal static class SuefTerritorialClaimAudit
{
    internal sealed record Stock(CivilizationId Owner,FoundationProductiveTarget Target,
        ulong Commissioned,ulong Surviving,ulong Reference);
    internal sealed record Use(PhysicalWorkerId Worker,CivilizationId Owner,FoundationProductiveTarget Target,
        PhysicalWorkerOccupation Occupation,CommodityId Item,ulong Effort,BigInteger Work,ulong Natural);
    internal sealed record Group(Stock Asset,CommodityId? Item,
        FoundationSharedSurfaceProductivity.Claim Claim);
    internal sealed record Tile(PhysicalTacticalTileId Node,BigInteger Dry,
        IReadOnlyList<Group> Groups,FoundationSharedSurfaceProductivity.Reading? Gradual,
        FoundationSharedSurfaceProductivity.Reading? Scarcity);

    internal sealed record Team(Stock Asset,IReadOnlyList<Use> Uses);

    internal static IReadOnlyList<Tile> Read(SuefPhysicalCalendar calendar,SuefRecomposedCalendarProvider provider,
        SuefTerritorialTrialCalibration profile)
    {
        var inputs=ReadInputs(calendar,provider);
        return Evaluate(profile,inputs.Stocks,inputs.Uses,
            node=>SuefSharedSurfaceGeography.Read(provider.World,node.FineStrategicCellId).Dry);
    }

    internal static (IReadOnlyList<Stock> Stocks,IReadOnlyList<Use> Uses) ReadInputs(
        SuefPhysicalCalendar calendar,SuefRecomposedCalendarProvider provider)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(provider);
        return ReadInputs(calendar.Beginning,provider,calendar.ProductionWorkers.ToDictionary(w=>w.Id),calendar.Timeline);
    }

    internal static (IReadOnlyList<Stock> Stocks,IReadOnlyList<Use> Uses) ReadInputs(
        WorldState opening,SuefRecomposedCalendarProvider provider,
        IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> people,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline)
    {
        if(opening.WorldBinding!=provider.Binding||!provider.ExplicitProductionAdmission)
            throw new ArgumentException("Require bound explicit installed-primary calendar.");
        var stock=new List<Stock>();
        foreach(var g in opening.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated).GroupBy(p=>p.Target))
        {
            var asset=opening.ProductiveInfrastructure.Read(g.Key);
            if(asset.ReservedOwner is not { } owner||g.Any(p=>p.Investor!=owner))
                throw new InvalidOperationException("Inconsistent installed productive title.");
            stock.Add(new(owner,g.Key,asset.ActivatedCapitalMoneyMicro,SuefCapitalRead.Productive(opening,asset),
                asset.ReferenceMoneyMicro));
        }
        var uses=new List<Use>();
        foreach(var slice in timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Producing))
        {
            var worker=people[slice.Worker];
            if(slice.Crop.HasValue||slice.Mineral.HasValue)
                throw new ArgumentException("Require native primary slices.");
            var target=FoundationTerritorialProductionPolicy.Target(slice.Node,slice.Occupation,worker.Commodity);
            var input=provider.Primary.TileProductivityInputs(opening,worker.Owner,slice.Node,slice.Occupation,worker.Commodity);
            if(!SuefProductiveInfrastructureAdmission.Allows(input))
                throw new InvalidOperationException("Missing admitted surviving capital.");
            BigInteger h=opening.HumanEfficiency is {AppliesToProduction:true} ledger?
                ledger.ReadProductionEfficiency(worker,opening.Treasury.LastSettledEconomicCycleOrdinal):
                FoundationTileProductivityLaw.Whole;
            uses.Add(new(worker.Id,worker.Owner,target,slice.Occupation,worker.Commodity,slice.DurationMicro,
                slice.DurationMicro*h,input.Natural));
        }
        return (stock.AsReadOnly(),uses.AsReadOnly());
    }

    // Same grouping boundary for detached mixed-asset tests. All stock is
    // opening commissioned stock; pending projects are not passed here.
    // One group per physical target; crops share the agricultural target.
    // Simultaneous different crops and mineral surface extent are not
    // yet qualified; fail explicitly rather than duplicating footprints.
    internal static IReadOnlyList<Team> GroupInputs(IEnumerable<Stock> stocks,IEnumerable<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(stocks);
        ArgumentNullException.ThrowIfNull(uses);
        var assets=stocks.ToArray();
        var rows=uses.ToArray();
        if(assets.Any(a=>!a.Owner.IsValid||!a.Target.IsValid||a.Target.Mineral.HasValue||
            a.Commissioned==0||a.Surviving>a.Commissioned||a.Reference==0)||
            assets.Select(a=>a.Target).Distinct().Count()!=assets.Length)
            throw new ArgumentException("Require unique installed surface assets, excluding mineral deposits.");
        var byTarget=assets.ToDictionary(a=>a.Target);
        if(rows.Any(r=>!r.Worker.IsValid||r.Effort==0||r.Work.Sign<0||r.Natural==0||
            !byTarget.TryGetValue(r.Target,out var a)||a.Owner!=r.Owner||a.Surviving==0||
            FoundationTerritorialProductionPolicy.Target(r.Target.Node,r.Occupation,r.Item)!=r.Target)||
            rows.GroupBy(r=>r.Worker).Any(g=>g.Aggregate(BigInteger.Zero,(s,r)=>s+r.Effort)>FoundationTileProductivityLaw.Whole||
                g.Select(r=>r.Owner).Distinct().Count()!=1))
            throw new ArgumentException("Require admitted productive effort and matching asset title.");
        var work=rows.ToLookup(r=>r.Target);
        var teams=new List<Team>();
        foreach(var asset in assets.OrderBy(a=>a.Target.Node.FineStrategicCellId.Value).ThenBy(a=>a.Target.Activity))
        {
            var team=work[asset.Target].ToArray();
            if(team.Select(r=>(r.Item,r.Occupation,r.Natural)).Distinct().Count()>1)
                throw new ArgumentException("Mixed commodities sharing one physical asset require a separate production law.");
            teams.Add(new(asset,Array.AsReadOnly(team)));
        }
        return teams.AsReadOnly();
    }

    internal static IReadOnlyList<Tile> Evaluate(SuefTerritorialTrialCalibration profile,
        IEnumerable<Stock> stocks,IEnumerable<Use> uses,Func<PhysicalTacticalTileId,BigInteger> dryAt)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(dryAt);
        var result=new List<Tile>();
        foreach(var tile in GroupInputs(stocks,uses).GroupBy(a=>a.Asset.Target.Node))
        {
            var groups=new List<Group>();
            ulong ordinal=0;
            foreach(var entry in tile)
            {
                var asset=entry.Asset;
                var team=entry.Uses;
                var effort=team.Aggregate(BigInteger.Zero,(s,r)=>s+r.Effort);
                var effective=team.Aggregate(BigInteger.Zero,(s,r)=>s+r.Work);
                var claim=profile.Project(++ordinal,asset.Commissioned,asset.Surviving,asset.Reference,
                    effort,effective,team.Count==0?0UL:team[0].Natural);
                groups.Add(new(asset,team.Count==0?null:team[0].Item,claim));
            }
            var dry=dryAt(tile.Key);
            if(dry.Sign<0)throw new ArgumentException("Negative physical surface.");
            var claims=groups.Select(g=>g.Claim).ToArray();
            // An existing opening is never rejected because this trial
            // footprint model does not fit. Record the audit conflict.
            bool fits=dry>0&&claims.Aggregate(BigInteger.Zero,(s,c)=>s+c.InstalledArea)<=dry;
            result.Add(new(tile.Key,dry,Array.AsReadOnly(groups.ToArray()),
                fits?FoundationSharedSurfaceProductivity.Evaluate(dry,claims):null,
                fits?FoundationSharedSurfaceProductivity.EvaluateScarcityReference(dry,claims):null));
        }
        return Array.AsReadOnly(result.ToArray());
    }
}
