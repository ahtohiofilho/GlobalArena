using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefTerritorialSelectionStatus
{
    Retain, ConditionalSwitch
}
internal sealed record SuefTerritorialSelectionAlternative(CommodityId? Item,BigInteger GainScaled,
    bool IntroducesZeroH,bool ClearsMargin);
internal sealed record SuefTerritorialSelectionReading(ulong SourceCycle,SuefTerritorialSelectionStatus Status,
    CommodityId? Incumbent,CommodityId? Candidate,BigInteger GainScaled,
    IReadOnlyList<SuefTerritorialSelectionAlternative> Alternatives,int QuoteCount,long Lots);

// Experimental recommendation only. No automatic orders or spending.
// Two-close collective money already captures next-output nutrition effects;
// avoid a new zero-H resident separately, without a local food quota.
// Margin is explicit and caller supplied, not a calibrated error bound.
internal static class SuefTerritorialSelectionPreview
{
    internal static SuefTerritorialSelectionReading Compare(SuefConsecutiveEconomicSession session,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxLots,
        BigInteger marginScaled)
    {
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        return Select(SuefTerritorialBilateralPreview.Compare(session,owner,node,worker,maxQuotes,maxLots),marginScaled);
    }

    internal static SuefTerritorialSelectionReading Select(SuefTerritorialBilateralReading evidence,BigInteger marginScaled)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return SelectCore(evidence.SourceCycle,evidence.Options.Select(o=>
            new SelectionInput(o.Item,o.TwoCloseResultScaled,o.First.Diets,o.Second.Diets)).ToArray(),
            evidence.QuoteCount,evidence.Lots,marginScaled);
    }

    internal static SuefTerritorialSelectionReading Select(SuefTerritorialNetworkReading evidence,BigInteger marginScaled)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return SelectCore(evidence.SourceCycle,evidence.Options.Select(o=>
            new SelectionInput(o.Item,o.TwoCloseResultScaled,o.First.Diets,o.Second.Diets)).ToArray(),
            evidence.QuoteCount,evidence.Lots,marginScaled);
    }

    private sealed record SelectionInput(CommodityId? Item,BigInteger TwoCloseResultScaled,
        IReadOnlyList<SuefLocalGrowthDiet> First,IReadOnlyList<SuefLocalGrowthDiet> Second);

    private static SuefTerritorialSelectionReading SelectCore(ulong cycle,IReadOnlyList<SelectionInput> options,
        int quotes,long lots,BigInteger marginScaled)
    {
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        if(options.Count==0 || options.Select(o=>o.Item).Distinct().Count()!=options.Count)
            throw new ArgumentException("Require unique alternatives and unchanged incumbent.");
        var incumbent=options[0];
        Dictionary<PhysicalWorkerId,BigInteger> Diets(IReadOnlyList<SuefLocalGrowthDiet> close)
        {
            var h=close.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            if(h.Count==0 || h.Values.Any(v=>v.Sign<0))
                throw new ArgumentException("Require nonnegative resident nutrition evidence.");
            return h;
        }
        var oldFirst=Diets(incumbent.First);
        var oldSecond=Diets(incumbent.Second);
        if(!oldFirst.Keys.ToHashSet().SetEquals(oldSecond.Keys))
            throw new ArgumentException("Require matched two-close census.");
        bool NewZero(Dictionary<PhysicalWorkerId,BigInteger> old,IReadOnlyList<SuefLocalGrowthDiet> close)
        {
            var next=Diets(close);
            if(!old.Keys.ToHashSet().SetEquals(next.Keys))
                throw new ArgumentException("Require matched alternative census.");
            return old.Any(p=>p.Value.Sign>0 && next[p.Key].IsZero);
        }
        var rows=options.Select(o=>
        {
            var gain=o.TwoCloseResultScaled-incumbent.TwoCloseResultScaled;
            // Evaluate both even when the first already finds a violation.
            bool first=NewZero(oldFirst,o.First);
            bool second=NewZero(oldSecond,o.Second);
            return new SuefTerritorialSelectionAlternative(o.Item,gain,first||second,gain>marginScaled);
        }).ToArray();
        var best=rows.Skip(1).Where(r=>r.Item.HasValue && !r.IntroducesZeroH && r.ClearsMargin)
            .OrderByDescending(r=>r.GainScaled).ThenBy(r=>r.Item!.Value.Value).FirstOrDefault();
        return new(cycle,best is null?SuefTerritorialSelectionStatus.Retain:
            SuefTerritorialSelectionStatus.ConditionalSwitch,incumbent.Item,best?.Item??incumbent.Item,
            best?.GainScaled??BigInteger.Zero,Array.AsReadOnly(rows),quotes,lots);
    }
}
