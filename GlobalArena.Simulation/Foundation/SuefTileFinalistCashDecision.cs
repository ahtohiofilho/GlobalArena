using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefTileFinalistObjective { CashOnly,CashAndSurvivingCapital }

// Terminal incremental value in exact treasury scale, according to the
// explicit objective. Deterministic denominator one, growth full count.
internal sealed record SuefTileFinalistCashChoice(SuefTileFinalistKind Kind,BigInteger Numerator,int Denominator);
internal sealed record SuefTileFinalistExecutionReceipt(SuefFirstEconomicPublication Publication,
    bool DeferredForExplicitOrders,SuefTileFinalistCashChoice? Selected,
    SuefTileFinalistObjective Objective=SuefTileFinalistObjective.CashOnly);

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
