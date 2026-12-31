using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Read-only density-one projection from verified opening stock and
// productive time. The old area-allocation experiment is not consulted.
internal static class SuefContinuousTerritorialClaimAudit
{
    internal sealed record Group(SuefTerritorialClaimAudit.Stock Stock,CommodityId? Item,
        FoundationContinuousTerritorialProductivity.Use Use);
    internal sealed record Tile(PhysicalTacticalTileId Node,BigInteger Dry,
        IReadOnlyList<Group> Groups,FoundationContinuousTerritorialProductivity.Reading Response,
        IReadOnlyList<SuefLevelTerritorialClaimAudit.WorkerOutput> Workers);

    internal static IReadOnlyList<Tile> Read(SuefPhysicalCalendar calendar,SuefRecomposedCalendarProvider provider,
        FoundationCapitalInvestmentLadder ladder,BigInteger referenceArea,FoundationTerritorialProductionPolicy intensity)
    {
        var inputs=SuefTerritorialClaimAudit.ReadInputs(calendar,provider);
        return Evaluate(ladder,referenceArea,intensity,inputs.Stocks,inputs.Uses,
            node=>SuefSharedSurfaceGeography.Read(provider.World,node.FineStrategicCellId).Dry);
    }

    // Opt-in calendar projection, before market formation. Actual opening
    // inventory and verified productive slices, never caller-provided goods.
    internal static FoundationTemporalPhysicalProduction[] Project(WorldState opening,
        SuefRecomposedCalendarProvider provider,IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> people,
        IReadOnlyList<FoundationPersistentWorkerSlice> timeline)
    {
        if(!provider.ContinuousTerritorialExperiment)throw new ArgumentException("Require explicit experiment.");
        var inputs=SuefTerritorialClaimAudit.ReadInputs(opening,provider,people,timeline);
        return Evaluate(provider.AgriculturalLadder!,provider.TerritorialReferenceArea,provider.TerritorialIntensity!,
            inputs.Stocks,inputs.Uses,node=>SuefSharedSurfaceGeography.Read(provider.World,node.FineStrategicCellId).Dry)
            .SelectMany(t=>t.Workers).Select(w=>new FoundationTemporalPhysicalProduction(w.Worker,w.Owner,w.Node,w.Item,
                checked((uint)w.Effort),checked((ulong)w.Goods),w.Occupation))
            .OrderBy(r=>r.Worker.Value).ThenBy(r=>r.Node.FineStrategicCellId.Value).ToArray();
    }

    internal static IReadOnlyList<Tile> Evaluate(FoundationCapitalInvestmentLadder ladder,BigInteger referenceArea,
        FoundationTerritorialProductionPolicy intensity,IEnumerable<SuefTerritorialClaimAudit.Stock> stocks,
        IEnumerable<SuefTerritorialClaimAudit.Use> uses,Func<PhysicalTacticalTileId,BigInteger> dryAt)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(intensity);
        ArgumentNullException.ThrowIfNull(dryAt);
        if(referenceArea.Sign<=0)throw new ArgumentOutOfRangeException(nameof(referenceArea));
        var teams=SuefTerritorialClaimAudit.GroupInputs(stocks,uses);
        var result=new List<Tile>();
        foreach(var tile in teams.GroupBy(t=>t.Asset.Target.Node))
        {
            var entries=tile.ToArray();
            var groups=new List<Group>();
            for(int i=0;i<entries.Length;i++)
            {
                var entry=entries[i];
                var stock=entry.Asset;
                CommodityId? item=entry.Uses.Count==0?null:entry.Uses[0].Item;
                // All crops sharing the same agricultural capital must
                // have a common contribution/exposure in this experiment,
                // including idle assets with no assigned crop.
                var profile=Profile(intensity,stock.Target,item);
                var asset=new FoundationLevelTerritorialProductivity.Asset((ulong)i+1,
                    stock.Commissioned,stock.Surviving,stock.Reference,
                    entry.Uses.Count==0?0UL:entry.Uses[0].Natural,
                    entry.Uses.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Effort),
                    entry.Uses.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Work));
                groups.Add(new(stock,item,new(asset,profile.ContributionMicro,profile.ExposureMicro)));
            }
            var dry=dryAt(tile.Key);
            var response=FoundationContinuousTerritorialProductivity.Evaluate(ladder,referenceArea,dry,
                groups.Select(g=>g.Use));
            var workers=new List<SuefLevelTerritorialClaimAudit.WorkerOutput>();
            for(int i=0;i<entries.Length;i++)
                SuefLevelTerritorialClaimAudit.Attribute(entries[i],response.Sites[i].Output,workers);
            result.Add(new(tile.Key,dry,groups.AsReadOnly(),response,workers.AsReadOnly()));
        }
        return result.AsReadOnly();
    }

    private static FoundationTerritorialActivityProfile Profile(FoundationTerritorialProductionPolicy intensity,
        FoundationProductiveTarget target,CommodityId? item)
    {
        if(target.Activity==FoundationProductiveActivity.Agriculture)
        {
            var common=intensity.For(new CommodityId(3U));
            if(Enumerable.Range(4,5).Select(i=>intensity.For(new CommodityId((uint)i)))
                .Any(p=>p.ContributionMicro!=common.ContributionMicro||p.ExposureMicro!=common.ExposureMicro))
                throw new ArgumentException("Shared agricultural stock requires common crop intensity.");
            return common;
        }
        // GroupInputs has already excluded mineral deposits and
        // invalid occupation/commodity pairs. Idle wood and stone
        // retain their physical profile without inventing an item use.
        return intensity.For(item??new CommodityId(target.Activity==FoundationProductiveActivity.Forestry?1U:2U));
    }
}
