using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMilitaryRiverBankTransfer(FoundationAquaticBankAccess Access,
    FoundationLogisticsResourceProfile Profile,ulong DurationMicro,MilitaryUnitRuntimeState Arrival,bool Embarking);

// Frozen launch quality determines the uncongested transfer clock.
// The shared access profile may add physical work above one turn.
internal sealed class SuefMilitaryCoastalTransportPolicy
{
    internal ulong ReferencePortCapitalMicro {get;}
    internal uint MinimumDurationMicro {get;}
    internal SuefMilitaryCoastalTransportPolicy(ulong referencePortCapitalMicro,uint minimumDurationMicro)
    {
        if(referencePortCapitalMicro==0UL || minimumDurationMicro is 0U or >1_000_000U)
            throw new ArgumentException("Require positive bounded coastal transport parameters.");
        ReferencePortCapitalMicro=referencePortCapitalMicro;
        MinimumDurationMicro=minimumDurationMicro;
    }
    internal ulong DurationMicro(ulong survivingPortCapital)
    {
        if(survivingPortCapital<ReferencePortCapitalMicro)
            throw new InvalidOperationException("Surviving port capital below launch reference.");
        UInt128 numerator=(UInt128)ReferencePortCapitalMicro*1_000_000UL;
        ulong duration=checked((ulong)((numerator+survivingPortCapital-1UL)/survivingPortCapital));
        return Math.Max(duration,MinimumDurationMicro);
    }
    // Keep the individual burden and lagged shared pressure as alternative
    // floors for the same bottleneck. Never count both additively.
    internal ulong LoadedDurationMicro(ulong launchCapital,FoundationLogisticsResourceProfile access,
        ulong cargo,ulong laggedSurchargeHalfMicro)
    {
        if(access.Resource.Kind is not (FoundationLogisticsResourceKind.MaritimeAccess or FoundationLogisticsResourceKind.RiverBankAccess)||
            cargo==0UL||access.ForwardFreeHalfMicro==0UL||access.ForwardFreeHalfMicro!=access.ReverseFreeHalfMicro)
            throw new ArgumentException("Require a symmetric finite bank access and positive payload.");
        ulong capacity=access.ActivatedCapitalMoneyMicro==0UL?access.NaturalReferenceCargoMicro:
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(access.NaturalReferenceCargoMicro,
                access.ActivatedCapitalMoneyMicro,access.ReferenceConstructionMoneyMicro!.Value);
        ulong free=access.ForwardFreeHalfMicro;
        ulong individual=FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(free,cargo,capacity,
            access.PrimitiveSensitivityMicro,access.ActivatedCapitalMoneyMicro,access.ReferenceConstructionMoneyMicro);
        ulong effective=Math.Max(individual,checked(free+laggedSurchargeHalfMicro));
        UInt128 work=(UInt128)DurationMicro(launchCapital)*effective;
        return checked((ulong)(work/free+(work%free==0?0U:1U)));
    }

    // A detached preview for an already verified natural bank and stock.
    // Launch capability is frozen; landing may use a natural shore.
    // No permanent warship can turn into a land unit.
    internal SuefMilitaryRiverBankTransfer PreviewRiverBank(MilitaryUnitRuntimeState unit,
        SuefMilitaryMoveOrder order,FoundationAquaticBankAccess access,FoundationLogisticsResourceProfile profile,
        CivilizationId? assetOwner,StrategicCellId destinationProvince,ulong cargo,ulong laggedSurcharge,bool retainTransport=false)
    {
        var expected=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,
            access.Land.Value,access.Water.Ordinal);
        if(!unit.IsActiveSuefUnit||unit.IsAir||!WarfareRuntimeState.IsGroundFamily(unit.Family)||
            order.Owner!=unit.Owner||order.Unit!=unit.Id||unit.Position!=order.OriginPosition||
            !order.IsQualified||access.Water.Kind!=FoundationAquaticLocationKind.RiverEdge||
            profile.Resource!=expected)
            throw new InvalidOperationException("Require an active own passenger and verified river bank.");
        var land=SuefMilitaryPosition.AtTile(new PhysicalTacticalTileId(order.OriginPosition.Parameters,access.Land));
        var river=SuefMilitaryPosition.AtWater(order.OriginPosition.Parameters,access.Water);
        bool embarking=!unit.IsAtSea;
        if(embarking?(order.OriginPosition!=land||order.TargetPosition!=river):
            (order.OriginPosition!=river||order.TargetPosition!=land))
            throw new InvalidOperationException("River transfer must use its incident land and water positions.");
        var waiting=embarking&&retainTransport&&unit.WaitingTransport is { } retained&&retained.Position==river
            ?retained.Launch:null;
        if(embarking&&waiting is null&&assetOwner!=unit.Owner)
            throw new InvalidOperationException("River embarkation requires surviving own bank capital or retained vessel.");
        var launch=embarking?waiting??new SuefMilitaryEmbarkation(land.Tile!.Value,profile.ActivatedCapitalMoneyMicro):
            unit.Embarkation!;
        ulong duration=LoadedDurationMicro(launch.LaunchCapitalMicro,profile,cargo,laggedSurcharge);
        var arrival=unit.WithVerifiedPhysicalPosition(order.TargetPosition,
            embarking&&waiting is null?unit.StrategicCellId:destinationProvince,
            embarking?launch:null,waiting:!embarking&&retainTransport?new SuefWaitingTransport(river,launch):null,
            replaceWaiting:true);
        return new(access,profile,duration,arrival,embarking);
    }

    internal void WriteIdentity(BinaryWriter w)
    {w.Write(ReferencePortCapitalMicro);w.Write(MinimumDurationMicro);}
}
