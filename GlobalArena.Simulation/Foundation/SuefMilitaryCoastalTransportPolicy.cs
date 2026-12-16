namespace GlobalArena.Simulation.Foundation;

// The completed coastal hop has no persistent vessel identity yet.
// Reference capital is the minimum launch capability; stronger ports
// reduce duration with a bounded inverse response, not another attribute.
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
    internal void WriteIdentity(BinaryWriter w)
    {w.Write(ReferencePortCapitalMicro);w.Write(MinimumDurationMicro);}
}
