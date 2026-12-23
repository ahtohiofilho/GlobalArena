using System.Numerics;
using System.Runtime.CompilerServices;

namespace GlobalArena.Simulation.Foundation;

// A finite, strictly positive rational cargo capacity in cargo micro
// units. Canonical reduction makes profile equality independent of the
// chosen fraction representation. No sentinel and no physical floor.
internal readonly record struct FoundationFractionalCargo
{
    internal UInt128 Numerator {get;}
    internal ulong Denominator {get;}
    internal FoundationFractionalCargo(UInt128 numerator,ulong denominator)
    {
        if(numerator==0||denominator==0)throw new ArgumentOutOfRangeException(nameof(numerator));
        ulong a=denominator,b=(ulong)(numerator%denominator);
        while(b!=0){ulong r=a%b;a=b;b=r;}
        Numerator=numerator/a;Denominator=denominator/a;
    }

    internal ulong Ceiling()
    {
        if(Denominator==0||Numerator==0)throw new InvalidOperationException("Uninitialized fractional capacity.");
        UInt128 n=Numerator/Denominator+(Numerator%Denominator==0?0U:1U);
        if(n>=ulong.MaxValue)throw new OverflowException("Finite capacity exceeds legacy cargo projection.");
        return (ulong)n;
    }
}

// Canonical unsigned magnitude. Two inline limbs share the small and
// medium representations. Only the exceptional arbitrary tier owns a
// reference to an immutable magnitude. No sentinel, ceiling or loss of
// precision. Default is zero; the stored tier follows from these fields.
internal readonly struct FoundationWideMoney : IComparable<FoundationWideMoney>, IEquatable<FoundationWideMoney>
{
    private readonly ulong _low;
    private readonly ulong _high;
    private readonly LargeMagnitude? _large;
    private sealed class LargeMagnitude
    {
        internal readonly BigInteger Value;
        internal LargeMagnitude(BigInteger value)=>Value=value;
    }
    internal byte Tier=>_large is not null?(byte)2:_high!=0?(byte)1:(byte)0;
    internal FoundationWideMoney(ulong value){_low=value;_high=0;_large=null;}
    private FoundationWideMoney(UInt128 value)
    {
        _low=unchecked((ulong)value);_high=(ulong)(value>>64);_large=null;
    }
    private FoundationWideMoney(BigInteger value)
    {
        if(value.Sign<0)throw new ArgumentOutOfRangeException(nameof(value));
        if(value<=(BigInteger)UInt128.MaxValue){this=new FoundationWideMoney((UInt128)value);return;}
        _low=0;_high=0;_large=new LargeMagnitude(value);
    }
    internal static FoundationWideMoney From(BigInteger value)
    {
        var result=new FoundationWideMoney(value);
        if(FoundationAdaptiveMoneyDiagnostics.Enabled)
            FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Import,result.Tier,result.Tier);
        return result;
    }
    internal BigInteger Exact=>_large is { } large?large.Value:
        _high==0?new BigInteger(_low):(BigInteger)Compact;
    private UInt128 Compact=>((UInt128)_high<<64)|_low;
    internal ulong ToUInt64()=>_large is null&&_high==0?_low:
        throw new OverflowException("Money exceeds legacy micro-unit domain.");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(FoundationWideMoney other)
    {
        if(FoundationAdaptiveMoneyDiagnostics.Enabled)
        {
            byte tier=Math.Max(Tier,other.Tier);
            FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Compare,tier,tier);
        }
        if(_large is null&&other._large is null)
        {
            int high=_high.CompareTo(other._high);
            return high!=0?high:_low.CompareTo(other._low);
        }
        return CompareLarge(other);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int CompareLarge(FoundationWideMoney other)
        =>_large is null?-1:other._large is null?1:_large.Value.CompareTo(other._large.Value);
    public bool Equals(FoundationWideMoney other)=>CompareTo(other)==0;
    public override bool Equals(object? obj)=>obj is FoundationWideMoney value&&Equals(value);
    public override int GetHashCode()=>Tier switch {0=>HashCode.Combine(Tier,_low),1=>HashCode.Combine(Tier,Compact),_=>HashCode.Combine(Tier,_large!.Value)};
    public static bool operator ==(FoundationWideMoney a,FoundationWideMoney b)=>a.Equals(b);
    public static bool operator !=(FoundationWideMoney a,FoundationWideMoney b)=>!a.Equals(b);
    public static bool operator <(FoundationWideMoney a,FoundationWideMoney b)=>a.CompareTo(b)<0;
    public static bool operator >(FoundationWideMoney a,FoundationWideMoney b)=>a.CompareTo(b)>0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FoundationWideMoney operator +(FoundationWideMoney a,FoundationWideMoney b)
    {
        FoundationWideMoney result;
        if(a._large is null&&b._large is null&&(a._high|b._high)==0&&ulong.MaxValue-a._low>=b._low)
            result=new(a._low+b._low);
        else result=AddBeyondSmall(a,b);
        if(FoundationAdaptiveMoneyDiagnostics.Enabled)
            FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Add,Math.Max(a.Tier,b.Tier),result.Tier);
        return result;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FoundationWideMoney AddBeyondSmall(FoundationWideMoney a,FoundationWideMoney b)
    {
        if(a._large is null&&b._large is null&&UInt128.MaxValue-a.Compact>=b.Compact)
            return new(a.Compact+b.Compact);
        return new(a.Exact+b.Exact);
    }
    public static FoundationWideMoney operator -(FoundationWideMoney a,FoundationWideMoney b)
    {
        if(a<b)throw new ArgumentOutOfRangeException(nameof(b),"Unsigned money cannot be negative.");
        FoundationWideMoney result;
        if(a._large is not null)result=new(a.Exact-b.Exact);
        else if(a._high==0)result=new(a._low-b._low);
        else result=new(a.Compact-b.Compact);
        if(FoundationAdaptiveMoneyDiagnostics.Enabled)
            FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Subtract,Math.Max(a.Tier,b.Tier),result.Tier);
        return result;
    }
    internal FoundationWideMoney CeilingDivide(uint divisor)
    {
        if(divisor==0)throw new ArgumentOutOfRangeException(nameof(divisor));
        FoundationWideMoney result;
        if(_large is { } large)
        {
            BigInteger q=BigInteger.DivRem(large.Value,divisor,out var remainder);
            result=new(q+(remainder.IsZero?BigInteger.Zero:BigInteger.One));
        }
        else if(_high==0)result=new(_low/divisor+(_low%divisor==0?0UL:1UL));
        else result=new(Compact/divisor+(Compact%divisor==0?0U:1U));
        if(FoundationAdaptiveMoneyDiagnostics.Enabled)
            FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Divide,Tier,result.Tier);
        return result;
    }
    internal static FoundationWideMoney Relax(FoundationWideMoney current,FoundationWideMoney target,uint divisor)
    {
        if(divisor==0)throw new ArgumentOutOfRangeException(nameof(divisor));
        return current==target?current:current<target?
            current+(target-current).CeilingDivide(divisor):current-(current-target).CeilingDivide(divisor);
    }
}
