namespace GlobalArena.World;

/// <summary>Detached physical witnesses for existing logistics consumers.
/// No new movement penalty, impassability rule or navigation permission.
/// Select one measured path, never independently minimize its legs.</summary>
public static class SuefFaultCrossingLogisticsLab
{
    public sealed record GroundReading(long VariationRaw,long WithoutWallVariationRaw,long MinimumWallRaw);
    public sealed record CoastReading(long ApproachRaw,long DryBankApproachRaw,long WallToWaterRaw,int Sample);

    public static GroundReading Ground(SuefFaultBankRelief.Profile a,SuefFaultBankRelief.Profile b,
        long centerA,long centerB)
    {
        var rows=Enumerable.Range(1,3).Select(i=>(
            Legs:checked(Math.Abs(a.At(i)-centerA)+Math.Abs(centerB-b.At(i))),
            Wall:Math.Abs(b.At(i)-a.At(i)))).ToArray();
        return new(rows.Min(r=>checked(r.Legs+r.Wall)),rows.Min(r=>r.Legs),rows.Min(r=>r.Wall));
    }

    // At an actual sampled ocean-side contact, the land approach
    // reaches the dry bank then the water surface (not seabed).
    // If no sample has ocean-side ground below datum, report unresolved,
    // not an invented impassable route or a prohibitive quote.
    public static CoastReading? Coast(SuefFaultBankRelief.Profile dry,SuefFaultBankRelief.Profile wet,
        long landCenter,long sea)
    {
        return Enumerable.Range(1,3).Where(i=>wet.At(i)<=sea)
            .Select(i=>{
                long approach=Math.Abs(dry.At(i)-landCenter);
                long wall=Math.Max(0L,dry.At(i)-sea);
                return new CoastReading(checked(approach+wall),approach,wall,i);
            }).OrderBy(r=>r.ApproachRaw).ThenBy(r=>r.Sample).FirstOrDefault();
    }
}
