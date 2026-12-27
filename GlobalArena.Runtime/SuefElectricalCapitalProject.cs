using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

// Canonical financed electrical asset. Generator and physical line have
// disjoint identities; progress and commissioning are retained with funding.
internal sealed record SuefElectricalCapitalProject(CivilizationId Owner,ulong GeneratorId,
    PhysicalTacticalTileId? Node,PhysicalTacticalEdgeId? Edge,uint Family,
    ulong FundedMoneyMicro,ulong RequiredWorkMicro,ulong CompletedWorkMicro,bool Activated)
{
    internal CivilizationId? OriginalInvestor {get;init;}
    internal CivilizationId Investor=>OriginalInvestor??Owner;
    internal SuefElectricalCapitalProject WithConquestOwner(CivilizationId owner)
        =>owner==Owner?this:this with {Owner=owner,OriginalInvestor=owner==Investor?null:Investor};
    internal ulong LostMoneyMicro {get;init;}
    internal BigInteger LossResidual {get;init;}
    internal ulong SurvivingMoneyMicro=>FundedMoneyMicro-LostMoneyMicro;
    internal bool IsValid => LostMoneyMicro<=FundedMoneyMicro && LossResidual.Sign>=0 &&
        (Activated||(LostMoneyMicro==0UL&&LossResidual.IsZero)) &&
        (LostMoneyMicro<FundedMoneyMicro||LossResidual.IsZero) && Owner.IsValid && Investor.IsValid && (!OriginalInvestor.HasValue || OriginalInvestor.Value!=Owner) && FundedMoneyMicro>0UL && RequiredWorkMicro>0UL &&
        CompletedWorkMicro<=RequiredWorkMicro && Activated==(CompletedWorkMicro==RequiredWorkMicro) &&
        (GeneratorId>0UL
            ? Node is {IsValid:true} && Family is >=1U and <=6U &&
                (!Edge.HasValue || (Family==3U && Edge is {IsValid:true} && Edge.Value.FineGoldbergParameters==Node.Value.FineGoldbergParameters))
            : !Node.HasValue && Edge is {IsValid:true} && Family==0U);

    internal (ulong GeneratorId,PhysicalTacticalEdgeId? Edge) Key=>(GeneratorId,Edge);
}
