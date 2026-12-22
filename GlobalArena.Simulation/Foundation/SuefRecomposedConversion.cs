using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileConversionNomination(PhysicalTacticalTileId Node,
    PhysicalWorkerOccupation Occupation,CommodityId Commodity);

internal sealed partial class SuefRecomposedFirstPublication
{
    // A conversion is a whole-tile change in productive intent, not a
    // new production recipe or a transfer of installed capital.
    internal SuefLocalOccupationOrder[] PrepareCollectiveConversion(CivilizationId owner,
        SuefTileConversionNomination nomination)
    {
        ArgumentNullException.ThrowIfNull(nomination);
        if(!State.Civilizations.Civilizations.Contains(owner)||!nomination.Node.IsValid||
            State.EdgeTravels.Pending.Count!=0||State.Constructions.Projects.Any(p=>!p.IsActivated)||
            State.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            throw new ArgumentException("Require an accepted stationary opening and valid owner/site.");
        var people=State.Workers.Workers.Where(w=>w.TacticalTileId==nomination.Node).ToArray();
        if(people.Length==0||people.Any(w=>w.Owner!=owner||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))||
            !people.Any(w=>w.Activity==PhysicalWorkerActivity.Producing))
            throw new ArgumentException("Require own stationary running specialization.");
        var prior=Specialization.Read(nomination.Node);
        if(prior is null||prior.Item==nomination.Commodity&&prior.Occupation==nomination.Occupation||
            !_settlement.Demand.Commodities.Contains(nomination.Commodity))
            throw new ArgumentException("Require a different configured specialization.");
        // Quote only after the site and owner are verified. A zero natural
        // output is not a viable conversion even if old capital exists.
        if(_provider.Primary.Quote(nomination.Node,nomination.Occupation,nomination.Commodity).WholeTurnOutput==0UL)
            throw new ArgumentException("Require viable local primary output.");
        return people.Where(w=>w.Activity!=PhysicalWorkerActivity.Producing||
            w.Occupation!=nomination.Occupation||w.Commodity!=nomination.Commodity)
            .OrderBy(w=>w.Id.Value).Select(w=>new SuefLocalOccupationOrder(owner,w.Id,nomination.Node,
                nomination.Occupation,nomination.Commodity)).ToArray();
    }

    // Enumerate technically viable alternatives, not simulated returns.
    // Preserve all viable choices in the finite sweep; stable order is
    // scheduling only, never a surrogate for the native economic score.
    internal SuefTileConversionNomination[] DiscoverConversionFinalists(
        CivilizationId owner,BigInteger minimumCashScaled)
    {
        if(!State.Civilizations.Civilizations.Contains(owner)||minimumCashScaled.Sign<0)
            throw new ArgumentException("Require actual owner and nonnegative reserve.");
        if(State.Treasury.Get(owner).CashScaled<minimumCashScaled||
            State.EdgeTravels.Pending.Count!=0||State.Constructions.Projects.Any(p=>!p.IsActivated)||
            State.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            return Array.Empty<SuefTileConversionNomination>();
        var primary=_provider.Primary;
        var options=SuefTileOrdinaryAllocation.PrimaryOptions(primary)
            .Where(o=>_settlement.Demand.Commodities.Contains(o.Item))
            .OrderBy(o=>o.Role).ThenBy(o=>o.Item.Value).ToArray();
        var result=new List<SuefTileConversionNomination>();
        foreach(var group in State.Workers.Workers.Where(w=>w.TacticalTileId.HasValue)
            .GroupBy(w=>w.TacticalTileId!.Value).OrderBy(g=>g.Key.FineStrategicCellId.Value))
        {
            if(group.Any(w=>w.Owner!=owner||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))||
                !group.Any(w=>w.Activity==PhysicalWorkerActivity.Producing))continue;
            var prior=Specialization.Read(group.Key);
            if(prior is null)continue;
            foreach(var option in options)
                if((prior.Item!=option.Item||prior.Occupation!=option.Role)&&
                    primary.Quote(group.Key,option.Role,option.Item).WholeTurnOutput>0UL)
                    result.Add(new(group.Key,option.Role,option.Item));
        }
        return result.ToArray();
    }

    private void RequireCollectiveConversion(IReadOnlyList<SuefLocalOccupationOrder> orders)
    {
        if(orders.Count==0||orders.Any(o=>o is null))throw new ArgumentException("Require explicit conversion orders.");
        var first=orders[0];
        var expected=PrepareCollectiveConversion(first.Owner,new(first.Node,first.Occupation,first.Commodity));
        if(expected.Length==0||!expected.SequenceEqual(orders.OrderBy(o=>o.Worker.Value)))
            throw new ArgumentException("Require the complete authorized collective conversion.");
    }
}
