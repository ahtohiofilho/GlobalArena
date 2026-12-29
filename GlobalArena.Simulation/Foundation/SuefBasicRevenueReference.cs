using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached immutable planetary reference, not settlement, cash, or income.
// Quantities use existing micro-good and micro-money coordinates.
// Retain the mean as a rational until the final square root.
internal sealed class SuefBasicRevenueReference
{
    internal BigInteger CropOutputSumMicro {get;}
    internal int ProductiveLandTiles {get;}
    internal ulong BasalDemandMicro {get;}
    internal ulong RevenueMicro {get;}

    private SuefBasicRevenueReference(BigInteger sum,int count,ulong demand)
    {
        if(sum.Sign<=0||count<=0||demand==0UL)
            throw new ArgumentException("Require positive terrestrial productivity and basal crop demand.");
        CropOutputSumMicro=sum;ProductiveLandTiles=count;BasalDemandMicro=demand;
        RevenueMicro=checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(sum*demand/count));
        if(RevenueMicro==0UL)throw new InvalidOperationException("Basic revenue is below monetary resolution.");
    }

    // Use the same natural best crop and positive land population as the
    // weighted founder metric, without filtering on founder eligibility,
    // chosen founder positions, visibility, stock or civilization count.
    internal static SuefBasicRevenueReference Read(SuefPreparedFaultConsumers consumers,
        FoundationActivityCommodityDemandPolicy demand)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        ArgumentNullException.ThrowIfNull(demand);
        // Canonical crop identities match SuefPrimaryProduction. Current
        // profile has equal crop intensities. Do not invent a blended price
        // if a future profile distinguishes the six crop demands.
        var cropItems=Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i));
        var intensities=cropItems.Select(item=>demand.IntensityMicroPerWorker(
            FoundationPhysicalDemandProfile.AgricultureProduction,item)).Distinct().ToArray();
        if(intensities.Length!=1)throw new ArgumentException("Basic revenue requires an explicit common basal crop demand.");
        var cells=consumers.World.Topology.Cells;
        if(cells.Count!=consumers.Production.Count)
            throw new InvalidOperationException("Incomplete natural production reference.");
        BigInteger sum=0;int count=0;
        for(int i=0;i<cells.Count;i++)
        {
            if(consumers.World.SurfaceAt(cells[i].Id)!=FoundationFineSurfaceKind.Land)continue;
            ulong best=consumers.Production[i].Crops.Max();
            if(best==0UL)continue;
            sum+=best;count++;
        }
        return new(sum,count,intensities[0]);
    }

    // Detached matched arithmetic fixture with identical sampling rules.
    internal static SuefBasicRevenueReference FromNaturalCropField(
        IReadOnlyList<bool> land,IReadOnlyList<ulong> bestCropMicro,ulong basalDemandMicro)
    {
        if(land.Count!=bestCropMicro.Count)throw new ArgumentException("Mismatched natural reference fields.");
        BigInteger sum=0;int count=0;
        for(int i=0;i<land.Count;i++)
            if(land[i]&&bestCropMicro[i]>0UL){sum+=bestCropMicro[i];count++;}
        return new(sum,count,basalDemandMicro);
    }

    // Explicit ratio and family scale. Begin with factor two, but no
    // implicit default, terminal tier, technology unlock or price table.
    // Round each cumulative level directly from the frozen RB, never from
    // the previously rounded tier. Exact rational family coefficient.
    internal FoundationCapitalInvestmentLadder CreateLadder(uint factor,int levelCount,
        ulong scaleNumerator,ulong scaleDenominator)
    {
        if(factor<2U||levelCount<=0||scaleNumerator==0UL||scaleDenominator==0UL)
            throw new ArgumentOutOfRangeException(nameof(factor),"Require explicit growth, levels and positive scale.");
        BigInteger numerator=(BigInteger)RevenueMicro*scaleNumerator;
        var levels=new List<ulong>();
        for(int i=0;i<levelCount;i++)
        {
            ulong amount=checked((ulong)(numerator/scaleDenominator));
            if(amount==0UL)throw new InvalidOperationException("Structural level is below monetary resolution.");
            levels.Add(amount);
            numerator*=factor;
        }
        return new(levels);
    }
}
