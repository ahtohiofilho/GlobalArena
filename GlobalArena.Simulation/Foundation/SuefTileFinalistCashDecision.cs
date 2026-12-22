using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Terminal incremental cash in exact treasury scale. A deterministic
// arm has denominator one; growth retains the complete lottery count.
internal sealed record SuefTileFinalistCashChoice(SuefTileFinalistKind Kind,BigInteger Numerator,int Denominator);
internal sealed record SuefTileFinalistExecutionReceipt(SuefFirstEconomicPublication Publication,
    bool DeferredForExplicitOrders,SuefTileFinalistCashChoice? Selected);

internal static class SuefTileFinalistCashDecision
{
    internal static SuefTileFinalistCashChoice? Select(IEnumerable<SuefTileFinalistCashChoice> choices,BigInteger marginScaled)
    {
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        var rows=choices.ToArray();
        if(rows.Any(c=>c.Denominator<=0||!Enum.IsDefined(c.Kind))||
            rows.Select(c=>c.Kind).Distinct().Count()!=rows.Length)
            throw new ArgumentException("Require unique finalist kinds and positive denominators.");
        SuefTileFinalistCashChoice? best=null;
        foreach(var row in rows)
        {
            if(row.Numerator<=marginScaled*row.Denominator)continue;
            if(best is null){best=row;continue;}
            int comparison=(row.Numerator*best.Denominator).CompareTo(best.Numerator*row.Denominator);
            if(comparison>0||(comparison==0&&row.Kind.CompareTo(best.Kind)<0))best=row;
        }
        return best;
    }
}
