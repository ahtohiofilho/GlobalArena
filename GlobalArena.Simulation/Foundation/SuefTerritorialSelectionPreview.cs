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
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        if(evidence.Options.Count==0 || evidence.Options.Select(o=>o.Item).Distinct().Count()!=evidence.Options.Count)
            throw new ArgumentException("Require unique alternatives and unchanged incumbent.");
        var incumbent=evidence.Options[0];
        Dictionary<PhysicalWorkerId,BigInteger> Diets(SuefTerritorialBilateralClose close)
        {
            var h=close.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            if(h.Count==0 || h.Values.Any(v=>v.Sign<0))
                throw new ArgumentException("Require nonnegative resident nutrition evidence.");
            return h;
        }
        var oldFirst=Diets(incumbent.First);
        var oldSecond=Diets(incumbent.Second);
        if(!oldFirst.Keys.ToHashSet().SetEquals(oldSecond.Keys))
            throw new ArgumentException("Require matched two-close census.");
        bool NewZero(Dictionary<PhysicalWorkerId,BigInteger> old,SuefTerritorialBilateralClose close)
        {
            var next=Diets(close);
            if(!old.Keys.ToHashSet().SetEquals(next.Keys))
                throw new ArgumentException("Require matched alternative census.");
            return old.Any(p=>p.Value.Sign>0 && next[p.Key].IsZero);
        }
        var rows=evidence.Options.Select(o=>
        {
            var gain=o.TwoCloseResultScaled-incumbent.TwoCloseResultScaled;
            // Evaluate both even when the first already finds a violation.
            bool first=NewZero(oldFirst,o.First);
            bool second=NewZero(oldSecond,o.Second);
            return new SuefTerritorialSelectionAlternative(o.Item,gain,first||second,gain>marginScaled);
        }).ToArray();
        var best=rows.Skip(1).Where(r=>r.Item.HasValue && !r.IntroducesZeroH && r.ClearsMargin)
            .OrderByDescending(r=>r.GainScaled).ThenBy(r=>r.Item!.Value.Value).FirstOrDefault();
        return new(evidence.SourceCycle,best is null?SuefTerritorialSelectionStatus.Retain:
            SuefTerritorialSelectionStatus.ConditionalSwitch,incumbent.Item,best?.Item??incumbent.Item,
            best?.GainScaled??BigInteger.Zero,Array.AsReadOnly(rows),evidence.QuoteCount,evidence.Lots);
    }
}
