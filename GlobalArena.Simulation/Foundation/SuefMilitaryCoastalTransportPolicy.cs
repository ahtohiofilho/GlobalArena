namespace GlobalArena.Simulation.Foundation;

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
        if(access.Resource.Kind!=FoundationLogisticsResourceKind.MaritimeAccess||
            cargo==0UL||access.ForwardFreeHalfMicro==0UL||access.ForwardFreeHalfMicro!=access.ReverseFreeHalfMicro)
            throw new ArgumentException("Require a symmetric finite coastal access and positive payload.");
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

    internal void WriteIdentity(BinaryWriter w)
    {w.Write(ReferencePortCapitalMicro);w.Write(MinimumDurationMicro);}
}
