namespace GlobalArena.World;

// Candidate only: preserve the sea datum and low relief. Above one GA
// unit use an unbounded square-root response with unit initial slope.
// Correct the floating-point root estimate with exact integer arithmetic
// so the fixed-point result is independent of platform rounding.
public static class SuefHighReliefCompression
{
    public const long OnsetRaw=1_000_000L;
    public const long ScaleRaw=250_000L;

    public static long Apply(long heightRaw,long seaRaw)
    {
        Int128 h=(Int128)heightRaw-seaRaw;
        if(h<=OnsetRaw)return heightRaw;
        Int128 radicand=4*(Int128)ScaleRaw*(ScaleRaw+h-OnsetRaw);
        Int128 root=(Int128)Math.Sqrt((double)radicand);
        while(root*root>radicand)root--;
        while((root+1)*(root+1)<=radicand)root++;
        return checked((long)((Int128)seaRaw+OnsetRaw+root-2*ScaleRaw));
    }
}
