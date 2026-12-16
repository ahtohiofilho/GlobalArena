using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A configurable local processing capability, not a commodity or recipe.
// No family-to-good mapping or numerical balance is implicit.
internal sealed record SuefIndustrialBenefit(SuefIndustrialFamily Family,CommodityId Item,
    ulong ReferenceCapitalMicro,uint MaximumBonusMicro);

internal sealed class SuefIndustrialEffectsPolicy
{
    internal IReadOnlyList<SuefIndustrialBenefit> Benefits {get;}
    internal SuefCapitalDegradationResponse.Inertia Inertia {get;}

    internal SuefIndustrialEffectsPolicy(IEnumerable<SuefIndustrialBenefit> benefits,
        SuefCapitalDegradationResponse.Inertia inertia,bool maintenanceOnly=false)
    {
        ArgumentNullException.ThrowIfNull(benefits);
        ArgumentNullException.ThrowIfNull(inertia);
        var rows=benefits.ToArray();
        if(maintenanceOnly!=(rows.Length==0) || rows.Any(r=>r is null || !SuefIndustrialFamilies.Civilian.Contains(r.Family) ||
            r.Item.Value is <1U or >20U || r.ReferenceCapitalMicro==0UL || r.MaximumBonusMicro is 0U or >1_000_000U) ||
            rows.Select(r=>(r.Family,r.Item)).Distinct().Count()!=rows.Length ||
            inertia.Numerator==0UL || inertia.Denominator==0UL || inertia.Numerator>inertia.Denominator)
            throw new ArgumentException("Require explicit industrial benefit mapping and bounded loss inertia.");
        Benefits=Array.AsReadOnly(rows.OrderBy(r=>r.Family).ThenBy(r=>r.Item.Value).ToArray());
        Inertia=inertia;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CivilizationTreasuryRuntimeState,
        IReadOnlyDictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item),uint>> _openingBonuses=new();

    internal ulong Apply(CivilizationTreasuryRuntimeState opening,CivilizationId owner,PhysicalTacticalTileId node,
        CommodityId item,ulong output)
    {
        if(output==0UL || opening.SuefIndustrialProjects.Count==0)return output;
        uint bonus=Project(opening).GetValueOrDefault((owner,node,item));
        return checked((ulong)((UInt128)output*(1_000_000U+bonus)/1_000_000U));
    }

    // One sparse opening atlas. The bounded diminishing return applies
    // to the existing technical output, before time and human efficiency.
    internal IReadOnlyDictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item),uint>
        Project(CivilizationTreasuryRuntimeState opening)=>_openingBonuses.GetValue(opening,Build);

    private IReadOnlyDictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item),uint>
        Build(CivilizationTreasuryRuntimeState opening)
    {
        var result=new Dictionary<(CivilizationId,PhysicalTacticalTileId,CommodityId),uint>();
        var links=Benefits.ToLookup(r=>r.Family);
        foreach(var group in opening.SuefIndustrialProjects.Where(p=>p.Activated && p.SurvivingMoneyMicro>0UL)
            .GroupBy(p=>(p.Owner,p.Node,p.Family)))
        {
            BigInteger capital=group.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.SurvivingMoneyMicro);
            foreach(var link in links[group.Key.Family])
            {
                uint bonus=checked((uint)(capital*link.MaximumBonusMicro/(capital+link.ReferenceCapitalMicro)));
                var key=(group.Key.Owner,group.Key.Node,link.Item);
                result[key]=Math.Min(1_000_000U,checked(result.GetValueOrDefault(key)+bonus));
            }
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId,CommodityId),uint>(result);
    }

    // Equal weights across positive actual needs are a provisional policy
    // choice, not summation of unlike physical quantities. Reuse existing
    // root loss response and exact fractional carry, on surviving stock.
    // Newly completed projects are not part of the opening demand.
    internal SuefIndustrialCapitalProject[] Close(WorldState opening,WorldState ending,
        IEnumerable<SuefSustainabilityPressure.Material> materials)
    {
        var byPool=materials.Where(m=>m.Asset.Industry.HasValue)
            .ToLookup(m=>(m.Asset.Owner,m.Asset.IndustrialNode!.Value,m.Asset.Industry!.Value));
        var previous=opening.Treasury.SuefIndustrialProjects.ToDictionary(p=>p.Id);
        var responses=new Dictionary<(CivilizationId,PhysicalTacticalTileId,SuefIndustrialFamily),SuefCapitalDegradationResponse.Response>();
        foreach(var group in opening.Treasury.SuefIndustrialProjects.Where(p=>p.Activated && p.SurvivingMoneyMicro>0UL)
            .GroupBy(p=>(p.Owner,p.Node,p.Family)))
        {
            var rows=byPool[group.Key].ToArray();
            responses[group.Key]=SuefCapitalDegradationResponse.Evaluate(rows,
                rows.Select(r=>new SuefCapitalDegradationResponse.Weight(r.Item,1UL)));
        }
        var denominator=SuefCapitalDegradationResponse.Scale*Inertia.Denominator;
        return ending.Treasury.SuefIndustrialProjects.Select(p=>
        {
            if(!previous.TryGetValue(p.Id,out var prior) || !prior.Activated || prior.SurvivingMoneyMicro==0UL)
                return p;
            var response=responses[(p.Owner,p.Node,p.Family)];
            var step=SuefCapitalDegradationResponse.Advance(prior.SurvivingMoneyMicro,response,Inertia,
                new SuefCapitalDegradationResponse.Carry(prior.LossResidual,denominator));
            return p with {LostMoneyMicro=checked(prior.LostMoneyMicro+step.LostCapitalMicro),LossResidual=step.Residual.Numerator};
        }).ToArray();
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        w.Write("GA-SUEF-INDUSTRIAL-EFFECTS-V1");w.Write(Inertia.Numerator);w.Write(Inertia.Denominator);
        w.Write(Benefits.Count);
        foreach(var r in Benefits)
        {w.Write((uint)r.Family);w.Write(r.Item.Value);w.Write(r.ReferenceCapitalMicro);w.Write(r.MaximumBonusMicro);}
    }
}
