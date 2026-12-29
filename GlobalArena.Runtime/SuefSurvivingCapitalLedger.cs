using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

/// <summary>Stable SUEF capital identity. A bank is not its transverse edge;
/// productive mineral targets retain their independent capital pools.</summary>
internal readonly record struct SuefCapitalAssetKey(CivilizationId Owner,
    FoundationProductiveTarget? Target,PhysicalTacticalEdgeId? Edge,StrategicCellId? RiverBank)
{
    internal bool IsValid=>Owner.IsValid && Target.HasValue!=Edge.HasValue &&
        (!Target.HasValue || Target.Value.IsValid) && (!Edge.HasValue || Edge.Value.IsValid) &&
        (!RiverBank.HasValue || (Edge.HasValue && RiverBank.Value.IsValid &&
            RiverBank.Value.Value<=Edge.Value.FineGoldbergParameters.StrategicCellCount));
}

/// <summary>Detached immutable runtime ledger. Historical commissioning is
/// still derived from projects; only cumulative losses and fractional carry
/// are retained here. Not yet attached to WorldState or an authority API.</summary>
internal sealed class SuefSurvivingCapitalLedger
{
    internal sealed record Loss(SuefCapitalAssetKey Asset,ulong LostMoneyMicro,BigInteger ResidualNumerator);
    internal sealed record Entry(SuefCapitalAssetKey Asset,ulong CumulativeLossMoneyMicro,BigInteger ResidualNumerator);
    internal sealed record Stock(SuefCapitalAssetKey Asset,ulong CommissionedMoneyMicro,
        ulong CumulativeLossMoneyMicro,ulong SurvivingMoneyMicro,BigInteger ResidualNumerator);
    internal ulong SourceCycle { get; }
    internal BigInteger ResidualDenominator { get; }
    internal IReadOnlyList<Entry> Entries { get; }
    private readonly IReadOnlyDictionary<SuefCapitalAssetKey,Entry> _entries;

    private SuefSurvivingCapitalLedger(ulong cycle,BigInteger denominator,IEnumerable<Entry> entries)
    {
        if(denominator.Sign<=0) throw new ArgumentOutOfRangeException(nameof(denominator));
        var rows=entries.ToArray();
        if(rows.Any(r=>!r.Asset.IsValid || r.ResidualNumerator.Sign<0 || r.ResidualNumerator>=denominator ||
            (r.CumulativeLossMoneyMicro==0UL && r.ResidualNumerator.IsZero)) ||
            rows.Select(r=>r.Asset).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Invalid sparse capital loss entries.");
        SourceCycle=cycle; ResidualDenominator=denominator;
        Entries=Array.AsReadOnly(rows.OrderBy(r=>r.Asset.Owner.Value)
            .ThenBy(r=>r.Asset.Target?.Node.FineGoldbergParameters.M)
            .ThenBy(r=>r.Asset.Target?.Node.FineGoldbergParameters.N)
            .ThenBy(r=>r.Asset.Target?.Node.FineStrategicCellId.Value??0UL)
            .ThenBy(r=>r.Asset.Target?.Activity).ThenBy(r=>r.Asset.Target?.Mineral)
            .ThenBy(r=>r.Asset.Edge?.FineGoldbergParameters.M)
            .ThenBy(r=>r.Asset.Edge?.FineGoldbergParameters.N)
            .ThenBy(r=>r.Asset.Edge?.FineStrategicEdgeId.Value??0UL)
            .ThenBy(r=>r.Asset.RiverBank?.Value??0UL).ToArray());
        _entries=Entries.ToDictionary(r=>r.Asset);
    }

    internal static SuefSurvivingCapitalLedger Create(BigInteger denominator)=>
        new(0UL,denominator,Array.Empty<Entry>());

    // Project sums are gross historical commissioning, never a second
    // surviving-capital balance. Pending projects do not enter the stock.
    internal static IReadOnlyDictionary<SuefCapitalAssetKey,ulong> Commissioned(
        FoundationConstructionRuntimeState logistics,FoundationProductiveInfrastructureRuntimeState productive)
    {
        ArgumentNullException.ThrowIfNull(logistics);
        ArgumentNullException.ThrowIfNull(productive);
        var rows=logistics.Projects.Where(p=>p.IsActivated).Select(p=>
            (Asset:new SuefCapitalAssetKey(p.Investor,null,p.Edge,p.SuefRiverBank),Money:p.FundedMoneyMicro))
            .Concat(productive.Projects.Where(p=>p.IsActivated).Select(p=>
                (Asset:new SuefCapitalAssetKey(p.Investor,p.Target,null,null),Money:p.StructuralCapitalMoneyMicro)));
        var map=rows.GroupBy(p=>p.Asset).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,p)=>checked(sum+p.Money)));
        if(map.Keys.Any(k=>!k.IsValid) || map.Keys.GroupBy(k=>(k.Target,k.Edge,k.RiverBank)).Any(g=>g.Count()!=1))
            throw new InvalidOperationException("Commissioned stock requires valid exclusive asset title.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<SuefCapitalAssetKey,ulong>(map);
    }

    internal Stock Read(SuefCapitalAssetKey asset,ulong commissioned)
    {
        if(!asset.IsValid) throw new ArgumentException("Invalid capital identity.");
        var prior=_entries.GetValueOrDefault(asset);
        ulong lost=prior?.CumulativeLossMoneyMicro??0UL;
        BigInteger residual=prior?.ResidualNumerator??BigInteger.Zero;
        if(lost>commissioned || (lost==commissioned && !residual.IsZero))
            throw new InvalidOperationException("Historical loss exceeds stock or carries residue on destroyed stock.");
        return new(asset,commissioned,lost,commissioned-lost,residual);
    }

    // Transfer a whole physical capital pool, including its loss and
    // residual; never merge losses across unrelated pools or reset them.
    internal SuefSurvivingCapitalLedger AfterProductiveConquest(
        IReadOnlyDictionary<FoundationProductiveTarget,CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        var rows=Entries.Select(e=>e.Asset.Target is { } target && transfers.TryGetValue(target,out var owner)
            ?e with {Asset=e.Asset with {Owner=owner}}:e).ToArray();
        return rows.SequenceEqual(Entries)?this:new(SourceCycle,ResidualDenominator,rows);
    }

    internal SuefSurvivingCapitalLedger AfterEdgeConquest(
        IReadOnlyDictionary<(PhysicalTacticalEdgeId Edge,StrategicCellId? Bank),CivilizationId> transfers)
    {
        if(transfers.Count==0)return this;
        var rows=Entries.Select(e=>e.Asset.Edge is { } edge && transfers.TryGetValue((edge,e.Asset.RiverBank),out var owner)
            ?e with {Asset=e.Asset with {Owner=owner}}:e).ToArray();
        return rows.SequenceEqual(Entries)?this:new(SourceCycle,ResidualDenominator,rows);
    }

    // Attach an independently verified additional loss to the same close.
    // Use opening gross stock, never this cycle's new commissioning.
    // Existing material loss and historical cost remain intact.
    internal SuefSurvivingCapitalLedger ApplyAdditionalLoss(
        IReadOnlyDictionary<SuefCapitalAssetKey,ulong> openingGross,
        IReadOnlyDictionary<SuefCapitalAssetKey,ulong> losses)
    {
        if(SourceCycle==0UL)throw new InvalidOperationException("Additional loss requires a closed capital cycle.");
        if(losses.Count==0)return this;
        var next=_entries.ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var p in losses)
        {
            if(!openingGross.TryGetValue(p.Key,out ulong gross) || gross==0UL)
                throw new InvalidOperationException("Additional loss must target opening commissioned stock.");
            var stock=Read(p.Key,gross);
            if(p.Value>stock.SurvivingMoneyMicro)
                throw new InvalidOperationException("Additional loss exceeds surviving opening stock.");
            if(p.Value==0UL)continue;
            next[p.Key]=new(p.Key,checked(stock.CumulativeLossMoneyMicro+p.Value),
                p.Value==stock.SurvivingMoneyMicro?BigInteger.Zero:stock.ResidualNumerator);
        }
        return new(SourceCycle,ResidualDenominator,next.Values);
    }

    // Only a detached transition: the caller must later bind the exact
    // verified economic response, policy, history and publication authority.
    // Loss applies to opening surviving stock; new commissioning is exempt.
    internal SuefSurvivingCapitalLedger Advance(ulong cycle,
        IReadOnlyDictionary<SuefCapitalAssetKey,ulong> opening,
        IReadOnlyDictionary<SuefCapitalAssetKey,ulong> closing,IEnumerable<Loss> losses)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(closing);
        ArgumentNullException.ThrowIfNull(losses);
        if(cycle!=checked(SourceCycle+1UL) ||
            opening.Any(p=>!p.Key.IsValid || p.Value==0UL) ||
            closing.Any(p=>!p.Key.IsValid || p.Value==0UL) ||
            closing.Keys.GroupBy(k=>(k.Target,k.Edge,k.RiverBank)).Any(g=>g.Count()!=1) ||
            opening.Any(p=>!closing.TryGetValue(p.Key,out ulong total)||total<p.Value) ||
            Entries.Any(e=>!opening.ContainsKey(e.Asset)))
            throw new InvalidOperationException("Capital transition requires consecutive cycle and preserved gross commissioning.");
        var before=opening.ToDictionary(p=>p.Key,p=>Read(p.Key,p.Value));
        var rows=losses.ToArray();
        if(rows.Any(r=>r is null || !before.TryGetValue(r.Asset,out var stock) ||
            stock.SurvivingMoneyMicro==0UL || r.LostMoneyMicro>stock.SurvivingMoneyMicro ||
            r.ResidualNumerator.Sign<0 || r.ResidualNumerator>=ResidualDenominator ||
            (r.LostMoneyMicro==stock.SurvivingMoneyMicro && !r.ResidualNumerator.IsZero)) ||
            rows.Select(r=>r.Asset).Distinct().Count()!=rows.Length ||
            !rows.Select(r=>r.Asset).ToHashSet().SetEquals(before.Values
                .Where(s=>s.SurvivingMoneyMicro>0UL).Select(s=>s.Asset)))
            throw new InvalidOperationException("One bounded loss proposal per surviving opening asset required.");
        var next=_entries.ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var r in rows)
        {
            var cumulative=checked(before[r.Asset].CumulativeLossMoneyMicro+r.LostMoneyMicro);
            if(cumulative==0UL && r.ResidualNumerator.IsZero) next.Remove(r.Asset);
            else next[r.Asset]=new(r.Asset,cumulative,r.ResidualNumerator);
        }
        return new(cycle,ResidualDenominator,next.Values);
    }
}
