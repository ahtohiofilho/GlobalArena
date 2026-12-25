using System.Globalization;

namespace GlobalArena.Simulation.Foundation;

// Presentation only. Names never enter commands, ownership, state hashes
// or the simulation RNG. The numeric physical identity remains visible.
internal static class SuefWorkerDisplayName
{
    private static readonly string[] First={"Al","Ar","Bel","Cal","Dar","El","Fen","Gal","Hal","Ilan","Jar","Kel","Lor","Mar","Nel","Or","Pal","Ren","Sal","Tal","Ulan","Val","Wen","Zan"};
    private static readonly string[] Middle={"a","e","i","o","u","ai","ea","io"};
    private static readonly string[] Last={"dan","del","en","eth","in","is","lan","len","lis","mar","mir","mon","nar","nel","nis","or","ran","ren","ril","ron","sar","sel","tan","ven"};

    internal static string Read(ulong seed,ulong worker)
    {
        if(worker==0)throw new ArgumentOutOfRangeException(nameof(worker));
        ulong x;
        unchecked
        {
            x=seed^(worker*0x9E3779B97F4A7C15UL)^0xA17E43B92D6C50F1UL;
            x=(x^(x>>30))*0xBF58476D1CE4E5B9UL;
            x=(x^(x>>27))*0x94D049BB133111EBUL;
            x^=x>>31;
        }
        int first=(int)(x%(ulong)First.Length);x/=(ulong)First.Length;
        int middle=(int)(x%(ulong)Middle.Length);x/=(ulong)Middle.Length;
        int last=(int)(x%(ulong)Last.Length);
        return First[first]+Middle[middle]+Last[last];
    }

    internal static string Label(ulong seed,ulong worker)
        =>Read(seed,worker)+" (#"+worker.ToString(CultureInfo.InvariantCulture)+")";
}
