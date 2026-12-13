namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit immutable diagnostic policy. Binding it to a provider
/// commits the coefficients to replay identity. Only explicit experimental
/// activation permits verified canonical material loss.</summary>
internal sealed class SuefCapitalLossPreviewPolicy
{
    internal IReadOnlyList<SuefCapitalLossAudit.Weight> Weights { get; }
    internal SuefCapitalDegradationResponse.Inertia Inertia { get; }
    internal bool ApplyExperimentalLoss { get; }

    internal SuefCapitalLossPreviewPolicy(IEnumerable<SuefCapitalLossAudit.Weight> weights,
        SuefCapitalDegradationResponse.Inertia inertia,bool applyExperimentalLoss=false)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(inertia);
        if(inertia.Numerator==0UL || inertia.Denominator==0UL || inertia.Numerator>inertia.Denominator)
            throw new ArgumentException("Explicit bounded positive inertia required.",nameof(inertia));
        var rows=weights.ToArray();
        if(rows.Length==0 || rows.Any(w=>w is null || !Enum.IsDefined(w.Source) || !w.Item.IsValid || w.Value==0UL) ||
            rows.Select(w=>(w.Source,w.Item)).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Unique positive source/commodity weights required.",nameof(weights));
        Weights=Array.AsReadOnly(rows.OrderBy(w=>w.Source).ThenBy(w=>w.Item.Value).ToArray());
        Inertia=inertia;
        ApplyExperimentalLoss=applyExperimentalLoss;
    }

    internal void RequireBasket(FoundationInventoryDemandPolicy inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var expected=inventory.Coefficients.Select(r=>(r.Source,r.Commodity))
            .Concat(inventory.Transitions.Select(r=>(r.Source,r.Commodity))).ToHashSet();
        if(!expected.SetEquals(Weights.Select(w=>(w.Source,w.Item))))
            throw new ArgumentException("Loss weights must cover exactly every primitive and maturity installed-demand link.");
    }
}
