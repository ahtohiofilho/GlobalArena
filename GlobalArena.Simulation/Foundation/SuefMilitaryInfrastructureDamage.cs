using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// One explicit abstract game action against a commissioned asset pool.
// No territory transfer, population casualties, new military resource or
// special congestion calculation. Ground-only in this laboratory increment.
internal sealed record SuefMilitaryInfrastructureOrder(CivilizationId Owner,MilitaryUnitId Unit,SuefCapitalAssetKey Asset);

internal static class SuefMilitaryInfrastructureDamage
{
    internal static void Validate(Session session,SuefMilitaryCombatPolicy? combat,
        IReadOnlyList<SuefMilitaryInfrastructureOrder> orders,IEnumerable<MilitaryUnitId> busyUnits,
        SuefMilitaryUnitPolicy? catalogue=null)
    {
        if(orders.Count==0)return;
        if(combat?.InfrastructureDamageMicro is null || !combat.UseRuntimeDiplomacy ||
            session.Current.SuefCapitalTracking is not { } ledger)
            throw new InvalidOperationException("Infrastructure damage requires canonical hostility and tracked capital.");
        var opening=session.Current;
        var commissioned=SuefSurvivingCapitalLedger.Commissioned(opening.Constructions,opening.ProductiveInfrastructure);
        var units=opening.Warfare.Units.Where(u=>u.IsActiveSuefUnit && !u.IsEmbarked &&
            u.Family is (SuefIndustrialFamily.Infantry or SuefIndustrialFamily.HeavyLand)).ToDictionary(u=>u.Id);
        var busy=busyUnits.ToHashSet();
        var targets=new HashSet<SuefCapitalAssetKey>();
        var known=new Dictionary<CivilizationId,IReadOnlyList<SuefPreparedLandCrossing>>();
        foreach(var o in orders)
        {
            if(o is null || !units.TryGetValue(o.Unit,out var u) || u.Owner!=o.Owner ||
                !u.TacticalTile.HasValue || catalogue?.CanAttackGroundAsset(u)==false || !o.Asset.IsValid || o.Asset.RiverBank.HasValue ||
                o.Owner==o.Asset.Owner ||
                opening.Diplomacy.GetRelation(o.Owner,o.Asset.Owner)!=BaselineDiplomacyRelationKind.Enemy ||
                !busy.Add(o.Unit) || !targets.Add(o.Asset) ||
                !commissioned.TryGetValue(o.Asset,out ulong gross) || ledger.Read(o.Asset,gross).SurvivingMoneyMicro==0UL)
                throw new InvalidOperationException("Require own stationary active ground unit and a unique surviving hostile asset.");
            var at=u.TacticalTile.Value;
            if(!known.TryGetValue(o.Owner,out var crossings))
                known.Add(o.Owner,crossings=session.KnownLand(o.Owner).Crossings);
            // Provisional single-neighbor abstract scope; no discovery or
            // access grant. An edge target must be a known ground crossing.
            bool local=o.Asset.Target is { } t
                ? t.Node==at || crossings.Any(c=>(c.A==at && c.B==t.Node)||(c.B==at && c.A==t.Node))
                : crossings.Any(c=>c.Edge==o.Asset.Edge && (c.A==at || c.B==at));
            if(!local)throw new InvalidOperationException("Asset outside known local ground scope.");
        }
    }

    internal static SuefSurvivingCapitalLedger Apply(WorldState opening,SuefSurvivingCapitalLedger maintained,
        SuefMilitaryCombatPolicy? combat,IReadOnlyList<SuefMilitaryInfrastructureOrder> validated)
    {
        if(validated.Count==0)return maintained;
        uint rate=combat?.InfrastructureDamageMicro??throw new InvalidOperationException("Missing infrastructure damage policy.");
        if(maintained.SourceCycle!=checked(opening.Revision+1UL))
            throw new InvalidOperationException("Infrastructure damage requires the exact maintained cycle.");
        var gross=SuefSurvivingCapitalLedger.Commissioned(opening.Constructions,opening.ProductiveInfrastructure);
        var units=opening.Warfare.Units.ToDictionary(u=>u.Id);
        var losses=new Dictionary<SuefCapitalAssetKey,ulong>();
        foreach(var o in validated)
        {
            ulong remaining=maintained.Read(o.Asset,gross[o.Asset]).SurvivingMoneyMicro;
            // Bounded fraction of remaining opening stock, scaled by
            // opening integrity. Round positive loss up by one money micro.
            UInt128 numerator=(UInt128)remaining*units[o.Unit].IntegrityMicro*rate;
            ulong loss=checked((ulong)((numerator+999_999_999_999UL)/1_000_000_000_000UL));
            losses.Add(o.Asset,loss);
        }
        return maintained.ApplyAdditionalLoss(gross,losses);
    }

    internal static void WriteOrders(BinaryWriter w,IReadOnlyList<SuefMilitaryInfrastructureOrder> orders)
    {
        w.Write(orders.Count);
        foreach(var o in orders)
        {
            w.Write(o.Owner.Value);w.Write(o.Unit.Value);w.Write(o.Asset.Owner.Value);
            w.Write(o.Asset.Target.HasValue);
            if(o.Asset.Target is { } t)
            {w.Write(t.Node.FineStrategicCellId.Value);w.Write((uint)t.Activity);w.Write((uint)(t.Mineral??0));}
            else w.Write(o.Asset.Edge!.Value.FineStrategicEdgeId.Value);
        }
    }

    internal static SuefMilitaryInfrastructureOrder[] ReadOrders(BinaryReader r,GoldbergParameters physical,Action<int> requireCount)
    {
        int count=r.ReadInt32();requireCount(count);
        var rows=new SuefMilitaryInfrastructureOrder[count];
        for(int i=0;i<count;i++)
        {
            var owner=new CivilizationId(r.ReadUInt64());var unit=new MilitaryUnitId(r.ReadUInt64());
            var targetOwner=new CivilizationId(r.ReadUInt64());byte kind=r.ReadByte();
            SuefCapitalAssetKey asset;
            if(kind==1)
            {
                var node=new PhysicalTacticalTileId(physical,new StrategicCellId(r.ReadUInt64()));
                var activity=(FoundationProductiveActivity)r.ReadUInt32();uint mineral=r.ReadUInt32();
                asset=new(targetOwner,new FoundationProductiveTarget(node,activity,mineral==0U?null:(FoundationMineralId)mineral),null,null);
            }
            else if(kind==0)asset=new(targetOwner,null,new PhysicalTacticalEdgeId(physical,new StrategicEdgeId(r.ReadUInt64())),null);
            else throw new InvalidDataException("Invalid infrastructure target kind.");
            rows[i]=new(owner,unit,asset);
        }
        return rows;
    }
}
