using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMilitaryEngagementOrder(CivilizationId Owner,MilitaryUnitId Attacker,MilitaryUnitId Defender);
internal sealed record SuefMilitaryHostilePair(CivilizationId A,CivilizationId B);

// Explicit experimental game rule, not a declaration of war. The same
// abstract exchange coefficient applies to both units until a catalogue
// supplies differentiated balance. No terrain or weapon modifiers yet.
internal sealed class SuefMilitaryCombatPolicy
{
    internal uint ExchangeMicro {get;}
    internal IReadOnlyList<SuefMilitaryHostilePair> HostilePairs {get;}
    private readonly HashSet<(CivilizationId,CivilizationId)> _hostile;

    internal SuefMilitaryCombatPolicy(uint exchangeMicro,IEnumerable<SuefMilitaryHostilePair> hostilePairs)
    {
        if(exchangeMicro is 0U or >1_000_000U)throw new ArgumentException("Require a positive bounded exchange coefficient.");
        ArgumentNullException.ThrowIfNull(hostilePairs);
        var pairs=hostilePairs.ToArray();
        if(pairs.Any(p=>p is null || !p.A.IsValid || !p.B.IsValid || p.A==p.B))
            throw new ArgumentException("Require distinct valid hostile owners.");
        _hostile=pairs.Select(p=>Key(p.A,p.B)).ToHashSet();
        if(_hostile.Count!=pairs.Length)throw new ArgumentException("Duplicate hostile pair.");
        HostilePairs=Array.AsReadOnly(_hostile.OrderBy(p=>p.Item1.Value).ThenBy(p=>p.Item2.Value)
            .Select(p=>new SuefMilitaryHostilePair(p.Item1,p.Item2)).ToArray());
        ExchangeMicro=exchangeMicro;
    }
    private static (CivilizationId,CivilizationId) Key(CivilizationId a,CivilizationId b)
        =>a.Value<b.Value?(a,b):(b,a);

    internal void RequireRoster(IEnumerable<CivilizationId> roster)
    {
        var owners=roster.ToHashSet();
        if(HostilePairs.Any(p=>!owners.Contains(p.A)||!owners.Contains(p.B)))
            throw new InvalidOperationException("Hostility must refer to the configured civilization roster.");
    }

    private static bool Ground(MilitaryUnitRuntimeState u)=>u.IsActiveSuefUnit &&
        u.TacticalTile.HasValue && u.Family is (SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand);

    // Validate from opening units, before purchases, movement or economy.
    // One engagement per participant, no moving combatants, no friendly
    // attacks or unconfigured hostility. Caller supplies owner-known edges.
    internal void Validate(IReadOnlyList<MilitaryUnitRuntimeState> units,
        IReadOnlyList<SuefMilitaryEngagementOrder> orders,IEnumerable<MilitaryUnitId> moving,
        Func<CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId,bool> knownAdjacent)
    {
        if(orders.Count==0)return;
        var active=units.Where(Ground).ToDictionary(u=>u.Id);
        var busy=moving.ToHashSet();
        foreach(var order in orders)
        {
            if(order is null || !active.TryGetValue(order.Attacker,out var a) ||
                !active.TryGetValue(order.Defender,out var b) || a.Owner!=order.Owner ||
                a.Owner==b.Owner || !_hostile.Contains(Key(a.Owner,b.Owner)) ||
                a.TacticalTile==b.TacticalTile || !busy.Add(a.Id) || !busy.Add(b.Id) ||
                !knownAdjacent(a.Owner,a.TacticalTile!.Value,b.TacticalTile!.Value))
                throw new InvalidOperationException("Require own stationary active ground unit, authorized opponent and a known adjacent crossing.");
        }
    }

    // Both losses read the same post-maintenance snapshot. A unit already
    // inactive due to lack of supply does not exchange damage. No treasury
    // effect, movement, repair, population conversion or extra HP ledger.
    internal IReadOnlyList<MilitaryUnitRuntimeState> Resolve(IReadOnlyList<MilitaryUnitRuntimeState> units,
        IReadOnlyList<SuefMilitaryEngagementOrder> validated)
    {
        if(validated.Count==0)return units;
        var census=units.ToDictionary(u=>u.Id);
        var changed=new Dictionary<MilitaryUnitId,MilitaryUnitRuntimeState>();
        foreach(var o in validated)
        {
            var a=census[o.Attacker];var b=census[o.Defender];
            if(!Ground(a)||!Ground(b))continue;
            changed.Add(a.Id,Apply(a,b.IntegrityMicro));
            changed.Add(b.Id,Apply(b,a.IntegrityMicro));
        }
        return Array.AsReadOnly(units.Select(u=>changed.GetValueOrDefault(u.Id,u)).ToArray());
    }

    private MilitaryUnitRuntimeState Apply(MilitaryUnitRuntimeState unit,ulong otherIntegrity)
    {
        // Round up to avoid a positive exchange stalling at one micro-point.
        ulong loss=checked((ulong)(((UInt128)otherIntegrity*ExchangeMicro+999_999UL)/1_000_000UL));
        ulong next=unit.IntegrityMicro-Math.Min(unit.IntegrityMicro,loss);
        return unit.WithVerifiedIntegrity(next,next==0UL?BigInteger.Zero:unit.IntegrityResidual);
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write(ExchangeMicro);w.Write(HostilePairs.Count);
        foreach(var p in HostilePairs){w.Write(p.A.Value);w.Write(p.B.Value);}
    }
    internal static void WriteOrders(BinaryWriter w,IReadOnlyList<SuefMilitaryEngagementOrder> orders)
    {
        w.Write(orders.Count);
        foreach(var o in orders){w.Write(o.Owner.Value);w.Write(o.Attacker.Value);w.Write(o.Defender.Value);}
    }
    internal static SuefMilitaryEngagementOrder[] ReadOrders(BinaryReader r,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var orders=new SuefMilitaryEngagementOrder[count];
        for(int i=0;i<count;i++)orders[i]=new(new CivilizationId(r.ReadUInt64()),new MilitaryUnitId(r.ReadUInt64()),new MilitaryUnitId(r.ReadUInt64()));
        return orders;
    }
}
