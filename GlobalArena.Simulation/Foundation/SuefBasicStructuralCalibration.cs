using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Approved absolute monetary scale. Planetary RB remains a measured
// diagnostic, never a price index. Levels and genesis work duration
// remain explicit caller choices; no automatic host activation.
internal static class SuefBasicStructuralCalibration
{
    internal const ulong MonetaryReferenceMicro=1_000_000UL;
    internal const ulong GroundTechnicalReferenceMicro=1_000_000UL;

    internal static SuefNaturalOpeningPolicy GroundReference(SuefNaturalOpeningPolicy policy)
        =>policy with {GroundCapitalReferenceMoneyMicro=GroundTechnicalReferenceMicro};

    internal static FoundationCapitalInvestmentLadder Ladder(int levels)
    {
        if(levels<=0)throw new ArgumentOutOfRangeException(nameof(levels));
        var amounts=new ulong[levels];
        amounts[0]=MonetaryReferenceMicro;
        for(int i=1;i<levels;i++)amounts[i]=checked(2UL*amounts[i-1]);
        return new(amounts);
    }

    internal static SuefRecomposedCalendarProvider CreateProvider(SuefPreparedFaultConsumers consumers,
        int levels,ulong firstCultivationWorkMicro)
    {
        if(consumers.LogisticsPolicy.GroundCapitalReferenceMoneyMicro!=GroundTechnicalReferenceMicro)
            throw new ArgumentException("Require prepared approved ground technical reference.");
        var ladder=Ladder(levels);
        return new(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(MonetaryReferenceMicro,firstCultivationWorkMicro),
            agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>
            {{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}});
    }
}
