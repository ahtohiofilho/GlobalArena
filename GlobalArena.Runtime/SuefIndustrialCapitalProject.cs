using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Runtime;

// Industrial processing families are asset identities, not commodities.
// The existing twenty primary goods and electricity remain unchanged.
internal enum SuefIndustrialFamily : uint
{
    Metallurgy=1U, Mechanical=2U, Chemical=3U, Electronics=4U, EnergyStorage=5U,
    Infantry=101U, HeavyLand=102U, Naval=103U, Aeronautics=104U
}

internal static class SuefIndustrialFamilies
{
    internal static bool IsMilitary(SuefIndustrialFamily family)=>family is
        SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand or
        SuefIndustrialFamily.Naval or SuefIndustrialFamily.Aeronautics;
    internal static IReadOnlyList<SuefIndustrialFamily> Civilian {get;}=
        Array.AsReadOnly(Enum.GetValues<SuefIndustrialFamily>().Where(f=>!IsMilitary(f)).ToArray());
    internal static IReadOnlyList<SuefIndustrialFamily> Military {get;}=
        Array.AsReadOnly(Enum.GetValues<SuefIndustrialFamily>().Where(IsMilitary).ToArray());
}

internal sealed record SuefIndustrialCapitalProject(CivilizationId Owner,ulong Id,
    PhysicalTacticalTileId Node,SuefIndustrialFamily Family,ulong FundedMoneyMicro,
    ulong RequiredWorkMicro,ulong CompletedWorkMicro,bool Activated)
{
    // Null is the historical default: the operating owner funded the project.
    internal CivilizationId? OriginalInvestor {get;init;}
    internal CivilizationId Investor=>OriginalInvestor??Owner;
    internal SuefIndustrialCapitalProject WithConquestOwner(CivilizationId owner)
        =>owner==Owner?this:this with {Owner=owner,OriginalInvestor=owner==Investor?null:Investor};
    internal ulong LostMoneyMicro {get;init;}
    internal BigInteger LossResidual {get;init;}
    internal ulong SurvivingMoneyMicro=>FundedMoneyMicro-LostMoneyMicro;
    internal bool IsValid=>Owner.IsValid && Investor.IsValid && (!OriginalInvestor.HasValue || OriginalInvestor.Value!=Owner) && Id>0UL && Node.IsValid &&
        Node.FineStrategicCellId.Value<=Node.FineGoldbergParameters.StrategicCellCount &&
        Enum.IsDefined(Family) && FundedMoneyMicro>0UL && RequiredWorkMicro>0UL &&
        CompletedWorkMicro<=RequiredWorkMicro && Activated==(CompletedWorkMicro==RequiredWorkMicro) &&
        LostMoneyMicro<=FundedMoneyMicro && LossResidual.Sign>=0 &&
        (Activated || (LostMoneyMicro==0UL && LossResidual.IsZero)) &&
        (LostMoneyMicro<FundedMoneyMicro || LossResidual.IsZero);
}
