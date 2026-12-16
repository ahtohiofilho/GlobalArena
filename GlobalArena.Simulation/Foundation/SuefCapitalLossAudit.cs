using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One-close, noncanonical loss audit from accepted material evidence.
/// No previous hypothetical loss is fed back into the actual economy.</summary>
internal static class SuefCapitalLossAudit
{
    internal sealed record Weight(FoundationInventoryDemandSource Source,CommodityId Item,ulong Value);
    internal sealed record AssetReading(SuefSustainabilityPressure.AssetKey Asset,
        FoundationInventoryDemandSource Source,bool HasPositiveDemand,
        SuefCapitalDegradationResponse.Response Response,SuefCapitalDegradationResponse.Step Step);
    internal sealed record Reading(ulong SourceCycle,IReadOnlyList<AssetReading> Assets);

    internal static Reading Read(SuefFirstEconomicPublication publication,IEnumerable<Weight> weights,
        SuefCapitalDegradationResponse.Inertia inertia)
    {
        ArgumentNullException.ThrowIfNull(publication);
        var installed=publication.OpeningInstalledDemand??
            throw new InvalidOperationException("No accepted installed demand evidence.");
        var pressure=publication.Sustainability??
            throw new InvalidOperationException("No accepted material evidence.");
        if(pressure.SourceCycle!=publication.Economic.Ordinal)
            throw new InvalidOperationException("Capital audit requires matching settlement cycle.");
        return ReadEvidence(installed,pressure.SourceCycle,pressure.Materials,weights,inertia);
    }

    // Same evidence arithmetic for the independently verified close before
    // publication; finance remains a separate shadow accounting reading.
    internal static Reading ReadEvidence(SuefInstalledDemand.Reading installed,ulong cycle,
        IEnumerable<SuefSustainabilityPressure.Material> materialRows,IEnumerable<Weight> weights,
        SuefCapitalDegradationResponse.Inertia inertia)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(inertia);
        if(inertia.Numerator==0UL || inertia.Denominator==0UL || inertia.Numerator>inertia.Denominator)
            throw new ArgumentException("Explicit bounded positive inertia required.");
        var basket=weights.ToArray();
        if(basket.Any(w=>w is null || !Enum.IsDefined(w.Source) || !w.Item.IsValid || w.Value==0UL) ||
            basket.Select(w=>(w.Source,w.Item)).Distinct().Count()!=basket.Length)
            throw new ArgumentException("Explicit unique positive source/commodity weights required.");
        var byItem=basket.ToDictionary(w=>(w.Source,w.Item),w=>w.Value);
        var materials=materialRows.Where(m=>!m.Asset.Worker.HasValue && !m.Asset.Industry.HasValue && !m.Asset.MilitaryUnit.HasValue)
            .ToLookup(m=>m.Asset);
        var assets=new List<AssetReading>();
        foreach(var group in installed.Contributions.GroupBy(a=>new SuefSustainabilityPressure.AssetKey(
            a.Owner,null,a.Target,a.Edge,a.RiverBank)))
        {
            var source=group.Select(a=>a.Source).Distinct().Single();
            ulong capital=group.Select(a=>a.InstalledMoneyMicro).Distinct().Single();
            var expected=group.Where(a=>a.DemandMicro>0UL).GroupBy(a=>a.Commodity)
                .ToDictionary(g=>g.Key,g=>g.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.DemandMicro));
            var rows=materials[group.Key].ToArray();
            if(expected.Count!=rows.Length || rows.Any(r=>!expected.TryGetValue(r.Item,out var d)||d!=r.DemandMicro))
                throw new InvalidOperationException("Material ratios must reconcile with exact opening asset demand.");
            var selected=rows.Select(r=>new SuefCapitalDegradationResponse.Weight(r.Item,
                byItem.TryGetValue((source,r.Item),out ulong weight)?weight:
                    throw new ArgumentException("Missing explicit asset-source commodity weight."))).ToArray();
            var response=SuefCapitalDegradationResponse.Evaluate(rows,selected);
            var step=SuefCapitalDegradationResponse.Advance(capital,response,inertia);
            assets.Add(new(group.Key,source,rows.Length>0,response,step));
        }
        if(!materials.Select(g=>g.Key).ToHashSet().IsSubsetOf(assets.Select(a=>a.Asset).ToHashSet()))
            throw new InvalidOperationException("Material evidence outside opening installed stock.");
        return new(cycle,assets.AsReadOnly());
    }
}
