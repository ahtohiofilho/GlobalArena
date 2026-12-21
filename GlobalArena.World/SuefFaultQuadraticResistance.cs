namespace GlobalArena.World;

/// <summary>Detached continuous resistance index for a vertical step.
/// Raw elevations are normalized GA height units, not metres.
/// No passability threshold, unit attribute, or canonical activation.</summary>
public static class SuefFaultQuadraticResistance
{
    public readonly record struct Reading(int Sample,long LinearRaw,long WallRaw,long QuadraticExtraRaw)
    {
        public long ResistanceRaw=>checked(LinearRaw+QuadraticExtraRaw);
    }

    public static long Extra(long wallRaw,long referenceRaw)
    {
        if(wallRaw<0||referenceRaw<=0)throw new ArgumentOutOfRangeException(nameof(wallRaw));
        return checked((long)((Int128)wallRaw*wallRaw/referenceRaw));
    }

    private static Reading Sample(int i,long legs,long wall,long reference)
        =>new(i,checked(legs+wall),wall,Extra(wall,reference));

    public static Reading Ground(SuefFaultBankRelief.Profile a,SuefFaultBankRelief.Profile b,
        long centerA,long centerB,long referenceRaw)
    {
        if(referenceRaw<=0)throw new ArgumentOutOfRangeException(nameof(referenceRaw));
        return Enumerable.Range(1,3).Select(i=>Sample(i,
            checked(Math.Abs(a.At(i)-centerA)+Math.Abs(centerB-b.At(i))),
            Math.Abs(b.At(i)-a.At(i)),referenceRaw))
            .OrderBy(r=>r.ResistanceRaw).ThenBy(r=>r.Sample).First();
    }

    public static Reading? Coast(SuefFaultBankRelief.Profile dry,SuefFaultBankRelief.Profile wet,
        long landCenter,long sea,long referenceRaw)
    {
        if(referenceRaw<=0)throw new ArgumentOutOfRangeException(nameof(referenceRaw));
        return Enumerable.Range(1,3).Where(i=>wet.At(i)<=sea)
            .Select(i=>Sample(i,Math.Abs(dry.At(i)-landCenter),
                Math.Max(0L,dry.At(i)-sea),referenceRaw))
            .OrderBy(r=>r.ResistanceRaw).ThenBy(r=>r.Sample)
            .Select(r=>(Reading?)r).FirstOrDefault();
    }
}
