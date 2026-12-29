namespace GlobalArena.Simulation.Foundation;

// Detached structural upgrade quote. The nominal structural amount is not
// cash on hand, surviving capital, productive output or a work completion.
// No admission/ownership authority and no default gameplay calibration.
internal sealed record FoundationCapitalUpgradeQuote(int CurrentLevel,int NextLevel,
    ulong CurrentNominalMicro,ulong NextNominalMicro,ulong AdditionalMoneyMicro);

internal sealed class FoundationCapitalInvestmentLadder
{
    private readonly ulong[] _levels;
    internal IReadOnlyList<ulong> Levels {get;}

    // The caller supplies cumulative positive levels in canonical ascending
    // order. No implicit scaling, sorting, rounding, or generated terminal
    // tier: a finite candidate catalog can be independently evaluated.
    internal FoundationCapitalInvestmentLadder(IEnumerable<ulong> cumulativeLevels)
    {
        ArgumentNullException.ThrowIfNull(cumulativeLevels);
        _levels=cumulativeLevels.ToArray();
        if(_levels.Length==0||_levels[0]==0UL)
            throw new ArgumentException("Require positive structural levels.",nameof(cumulativeLevels));
        for(int i=1;i<_levels.Length;i++)
            if(_levels[i]<=_levels[i-1])
                throw new ArgumentException("Require strictly ascending cumulative structural levels.",nameof(cumulativeLevels));
        Levels=Array.AsReadOnly(_levels);
    }

    // Zero is the natural unbuilt tier. Reject off-ladder existing stock
    // rather than silently snapping it or manufacturing an upgrade. The
    // caller must deliberately choose a new-world profile or migration.
    internal FoundationCapitalUpgradeQuote? QuoteNext(ulong commissionedNominalMicro,
        ulong pendingUpgradeMoneyMicro=0UL)
    {
        int current=commissionedNominalMicro==0UL?0:FindLevel(commissionedNominalMicro);
        if(current==_levels.Length)
        {
            if(pendingUpgradeMoneyMicro!=0UL)
                throw new ArgumentException("No upgrade beyond the configured terminal level.",nameof(pendingUpgradeMoneyMicro));
            return null;
        }
        ulong next=_levels[current];
        ulong additional=next-commissionedNominalMicro;
        if(pendingUpgradeMoneyMicro!=0UL)
        {
            if(pendingUpgradeMoneyMicro!=additional)
                throw new ArgumentException("Pending upgrade differs from the next structural increment.",nameof(pendingUpgradeMoneyMicro));
            return null; // no second upgrade while this one is uncommissioned
        }
        return new(current,current+1,commissionedNominalMicro,next,additional);
    }

    private int FindLevel(ulong nominal)
    {
        int index=Array.BinarySearch(_levels,nominal);
        if(index<0)
            throw new ArgumentException("Commissioned nominal amount is outside the selected structural ladder.",nameof(nominal));
        return index+1;
    }
}
