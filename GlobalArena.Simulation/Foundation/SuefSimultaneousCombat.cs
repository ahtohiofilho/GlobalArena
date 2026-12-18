using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// One discrete unit-combat phase from a common post-maintenance snapshot.
// Contacts and explicit engagements share one outgoing budget per unit.
internal static class SuefSimultaneousCombat
{
    internal static IReadOnlyList<MilitaryUnitRuntimeState> Resolve(
        IReadOnlyList<MilitaryUnitRuntimeState> units,IReadOnlyList<MilitaryUnitRuntimeState> opening,
        IReadOnlyList<SuefMilitaryEngagementOrder> engagements,IReadOnlyList<SuefMilitaryMovementContact> contacts,
        IEnumerable<MilitaryUnitId> infrastructureAttackers,SuefMilitaryUnitPolicy catalogue,
        IReadOnlyList<SuefMilitaryEngagementOrder>? verifiedRetaliations=null,
        Func<PhysicalTacticalTileId,SuefTerrainKind>? terrainAt=null,
        Func<PhysicalTacticalTileId,uint>? physicalCoverAt=null)
    {
        if(!catalogue.SimultaneousCombat || catalogue.Combat is not { } combat)
            throw new InvalidOperationException("Require enabled simultaneous combat.");
        if(catalogue.Environment is { } env && (env.PhysicalCover?physicalCoverAt is null:terrainAt is null))
            throw new InvalidOperationException("Environmental combat needs bound terrain or physical cover.");
        var eligible=opening.Where(u=>u.IsActiveSuefUnit).Select(u=>u.Id).ToHashSet();
        var active=units.Where(u=>eligible.Contains(u.Id) && catalogue.CanParticipateInCombat(u)).ToDictionary(u=>u.Id);
        var reserved=infrastructureAttackers.ToHashSet();
        var outgoing=new Dictionary<MilitaryUnitId,HashSet<MilitaryUnitId>>();
        void Add(MilitaryUnitId a,MilitaryUnitId b)
        {
            if(a==b || reserved.Contains(a) || !active.TryGetValue(a,out var source) ||
                !active.TryGetValue(b,out var target) || source.Owner==target.Owner || !catalogue.CanEngage(source,target))
                return;
            if(!outgoing.TryGetValue(a,out var targets))outgoing.Add(a,targets=new());
            targets.Add(b);
        }
        void Pair(MilitaryUnitId a,MilitaryUnitId b){Add(a,b);Add(b,a);}
        if(catalogue.GroundRangeEnabled && verifiedRetaliations is null)
            throw new InvalidOperationException("Ranged combat requires opening retaliation evidence.");
        foreach(var o in engagements)
        {
            Add(o.Attacker,o.Defender);
            if(!catalogue.GroundRangeEnabled)Add(o.Defender,o.Attacker);
        }
        if(catalogue.GroundRangeEnabled)
            foreach(var o in verifiedRetaliations!)Add(o.Attacker,o.Defender);
        foreach(var c in contacts)Pair(c.First,c.Second);
        if(outgoing.Count==0)return units;
        if(catalogue.SingleCombatTarget)
        {
            var chosen=SuefMilitaryTargetSelection.Select(active,outgoing,engagements,
                catalogue.GroundRangeEnabled?verifiedRetaliations!:engagements.Select(o=>
                    new SuefMilitaryEngagementOrder(active.TryGetValue(o.Defender,out var defender)?defender.Owner:default,o.Defender,o.Attacker)));
            outgoing=chosen.ToDictionary(p=>p.Key,p=>new HashSet<MilitaryUnitId>{p.Value});
        }

        var losses=new Dictionary<MilitaryUnitId,ulong>();
        foreach(var (id,targets) in outgoing)
        {
            var source=active[id];
            var attack=catalogue.ProfileFor(source)!.Attack;
            foreach(var targetId in targets)
            {
                var target=active[targetId];
                var protection=catalogue.ProfileFor(target)!.Protection;
                // Equal attack/protection preserves the reference exchange
                // magnitude. The multiplier is bounded in [0,2). Each unit
                // divides its single phase budget equally over selected targets
                // (exactly one under the opt-in single-target contract).
                // Floor per contribution, then saturate at target integrity.
                uint cover=!target.IsAtSea && !target.IsAir && catalogue.Environment is { } environment
                    ? (environment.PhysicalCover?physicalCoverAt!(target.TacticalTile!.Value):
                        environment.Cover(terrainAt!(target.TacticalTile!.Value))):SuefMilitaryEnvironmentPolicy.Scale;
                UInt128 numerator=(UInt128)source.IntegrityMicro*combat.ExchangeMicro*2U*attack*SuefMilitaryEnvironmentPolicy.Scale;
                UInt128 denominator=(UInt128)1_000_000U*((ulong)attack*SuefMilitaryEnvironmentPolicy.Scale+
                    (ulong)protection*cover)*(uint)targets.Count;
                ulong contribution=checked((ulong)(numerator/denominator));
                ulong prior=losses.GetValueOrDefault(targetId);
                losses[targetId]=prior+Math.Min(target.IntegrityMicro-prior,contribution);
            }
        }
        return Array.AsReadOnly(units.Select(u=>
        {
            ulong loss=losses.GetValueOrDefault(u.Id);
            if(loss==0UL)return u;
            ulong remaining=u.IntegrityMicro-loss;
            return u.WithVerifiedIntegrity(remaining,remaining==0UL?BigInteger.Zero:u.IntegrityResidual);
        }).ToArray());
    }
}
