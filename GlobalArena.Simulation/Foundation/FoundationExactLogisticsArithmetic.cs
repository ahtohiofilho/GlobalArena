using System.Numerics;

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

// Canonical unsigned monetary magnitude. Small and medium arithmetic
// uses value types without allocating big integers. The wide tier is
// only entered when needed and automatically demotes after subtraction
// or division. No infinity or sentinel; zero is the default value.
// This primitive does not yet replace persisted or routed ulong money.
internal readonly struct FoundationWideMoney : IComparable<FoundationWideMoney>, IEquatable<FoundationWideMoney>
{
    private readonly ulong _small;
    private readonly UInt128 _medium;
    private readonly BigInteger _large;
    internal byte Tier {get;}
    internal FoundationWideMoney(ulong value){_small=value;_medium=UInt128.Zero;_large=default;Tier=0;}
    private FoundationWideMoney(UInt128 value)
    {
        _small=value<=ulong.MaxValue?(ulong)value:0UL;
        _medium=value>ulong.MaxValue?value:UInt128.Zero;
        _large=default;Tier=value>ulong.MaxValue?(byte)1:(byte)0;
    }
    private FoundationWideMoney(BigInteger value)
    {
        if(value.Sign<0)throw new ArgumentOutOfRangeException(nameof(value));
        if(value<=(BigInteger)UInt128.MaxValue){this=new FoundationWideMoney((UInt128)value);return;}
        _small=0;_medium=0;_large=value;Tier=2;
    }
    internal static FoundationWideMoney From(BigInteger value)
    {
        var result=new FoundationWideMoney(value);
        FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Import,result.Tier,result.Tier);
        return result;
    }
    internal BigInteger Exact=>Tier switch {0=>new BigInteger(_small),1=>(BigInteger)_medium,_=>_large};
    private UInt128 Compact=>Tier==0?_small:_medium;
    internal ulong ToUInt64()=>Tier==0?_small:throw new OverflowException("Money exceeds legacy micro-unit domain.");
    public int CompareTo(FoundationWideMoney other)
    {
        byte tier=Math.Max(Tier,other.Tier);
        FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Compare,tier,tier);
        return Tier!=other.Tier?Tier.CompareTo(other.Tier):
            Tier==2?_large.CompareTo(other._large):Compact.CompareTo(other.Compact);
    }
    public bool Equals(FoundationWideMoney other)=>CompareTo(other)==0;
    public override bool Equals(object? obj)=>obj is FoundationWideMoney value&&Equals(value);
    public override int GetHashCode()=>Tier switch {0=>HashCode.Combine(Tier,_small),1=>HashCode.Combine(Tier,_medium),_=>HashCode.Combine(Tier,_large)};
    public static bool operator ==(FoundationWideMoney a,FoundationWideMoney b)=>a.Equals(b);
    public static bool operator !=(FoundationWideMoney a,FoundationWideMoney b)=>!a.Equals(b);
    public static bool operator <(FoundationWideMoney a,FoundationWideMoney b)=>a.CompareTo(b)<0;
    public static bool operator >(FoundationWideMoney a,FoundationWideMoney b)=>a.CompareTo(b)>0;
    public static FoundationWideMoney operator +(FoundationWideMoney a,FoundationWideMoney b)
    {
        FoundationWideMoney result;
        if(a.Tier==0&&b.Tier==0&&ulong.MaxValue-a._small>=b._small)result=new(a._small+b._small);
        else if(a.Tier<2&&b.Tier<2&&UInt128.MaxValue-a.Compact>=b.Compact)result=new(a.Compact+b.Compact);
        else result=new(a.Exact+b.Exact);
        FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Add,Math.Max(a.Tier,b.Tier),result.Tier);
        return result;
    }
    public static FoundationWideMoney operator -(FoundationWideMoney a,FoundationWideMoney b)
    {
        if(a<b)throw new ArgumentOutOfRangeException(nameof(b),"Unsigned money cannot be negative.");
        var result=a.Tier<2?new FoundationWideMoney(a.Compact-b.Compact):new FoundationWideMoney(a.Exact-b.Exact);
        FoundationAdaptiveMoneyDiagnostics.Observe(FoundationAdaptiveMoneyDiagnostics.Operation.Subtract,Math.Max(a.Tier,b.Tier),result.Tier);
        return result;
    }
    internal FoundationWideMoney CeilingDivide(uint divisor)
    {
        if(divisor==0)throw new ArgumentOutOfRangeException(nameof(divisor));
        FoundationWideMoney result;
        if(Tier<2)result=new(Compact/divisor+(Compact%divisor==0?0U:1U));
        else
        {
            BigInteger q=BigInteger.DivRem(_large,divisor,out var remainder);
            result=new(q+(remainder.IsZero?BigInteger.Zero:BigInteger.One));
        }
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
