using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileLogisticsInvestmentNomination(SuefEdgeFundingOrder Funding,PhysicalWorkerId Builder);

internal sealed record SuefRecomposedFinalistRequest(CivilizationId Owner,int Turns,BigInteger MinimumCashScaled,
    BigInteger MarginScaled,SuefTileFinalistObjective Objective,int MaxNativeCloses,
    SuefFounderStep? Migration=null,SuefTileInvestmentNomination? Investment=null,bool EnableGrowth=true,
    SuefTileLogisticsInvestmentNomination? Logistics=null,SuefTileConversionNomination? Conversion=null);

internal sealed record SuefRecomposedFinalistReceipt(SuefRecomposedFirstPublication Publication,
    SuefTileFinalistCashChoice? Selected,IReadOnlyList<SuefTileFinalistCashChoice> Choices,
    IReadOnlyList<SuefTileFinalistDeferral> Deferred,int NativeCloseCount,int GrowthParentCount,int GrowthGroups);

// This is the bounded final decision, not a candidate discovery sweep.
// Each nominated family is reviewed against the identical accepted opening.
internal sealed partial class SuefRecomposedFirstPublication
{
    internal SuefRecomposedFinalistReceipt AdvanceWithFinalists(SuefRecomposedFinalistRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var opening=State;
        var owner=request.Owner;
        if(!opening.Civilizations.Civilizations.Contains(owner)||request.Turns<2||
            request.MinimumCashScaled.Sign<0||request.MarginScaled.Sign<0||
            request.MaxNativeCloses<=0||!Enum.IsDefined(request.Objective))
            throw new ArgumentException("Require owner, common horizon, objective and positive work budget.");
        if(!_provider.SettleMaintenance||Maintenance is null||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require accepted stationary civilian opening with settled maintenance.");

        var none=Array.Empty<SuefFounderStep>();
        var deferred=new List<SuefTileFinalistDeferral>();
        var candidates=new List<(SuefTileFinalistKind Kind,Func<SuefRecomposedFirstPublication> First)>();
        var cash=opening.Treasury.Get(owner).CashScaled;
        ulong horizon=checked((ulong)request.Turns*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn);
        var physical=Fork();
        if(request.Migration is { } move)
        {
            var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==move.Worker);
            if(move.Owner!=owner||worker is null||worker.Owner!=owner||worker.TacticalTileId!=move.Origin)
                throw new ArgumentException("Require own migrant at actual origin.");
            var crossing=physical.QuoteTimedStep(move,includeLegacyEffort:false);
            var delay=_time.DurationPhysicalMicro(_provider.GroundEffort(crossing.Edge));
            if(cash<request.MinimumCashScaled)
                deferred.Add(new(SuefTileFinalistKind.Migration,SuefTileFinalistDeferralReason.ReserveNotSatisfied));
            else if(delay>=horizon)
                deferred.Add(new(SuefTileFinalistKind.Migration,SuefTileFinalistDeferralReason.TravelBeyondHorizon));
            else candidates.Add((SuefTileFinalistKind.Migration,()=>Advance(new[]{move})));
        }
        if(request.Investment is { } investment)
        {
            var funding=investment.Funding;
            var builder=opening.Workers.Workers.SingleOrDefault(w=>w.Id==investment.Builder);
            var node=funding.Target.Node;
            var selection=Specialization.Read(node);
            if(funding.Investor!=owner||funding.MoneyMicro==0UL||builder is null||
                builder.Owner!=owner||builder.CellId!=investment.Province||builder.TacticalTileId!=node||
                selection is null||FoundationTerritorialProductionPolicy.Target(node,selection.Occupation,selection.Item)!=funding.Target||
                opening.Workers.Workers.Any(w=>w.TacticalTileId==node&&w.Owner!=owner)||
                _provider.ConstructionRate is not { } rate||
                FoundationConstructionWorkPolicy.RequiredWorkMicro(funding.MoneyMicro,rate)>FoundationTileProductivityLaw.Whole)
                throw new ArgumentException("Require own running specialization and one resident builder within one turn.");
            if(cash-GlobalArenaMoneyScale.FromMoneyMicro(funding.MoneyMicro)<request.MinimumCashScaled)
                deferred.Add(new(SuefTileFinalistKind.ProductiveCapital,SuefTileFinalistDeferralReason.ReserveNotSatisfied));
            else
            {
                // Native authorization on a discarded fork, not cash injection.
                _provider.ReserveProductive(physical,funding);
                var id=physical.Current.ProductiveInfrastructure.Projects.Max(p=>p.Id);
                candidates.Add((SuefTileFinalistKind.ProductiveCapital,()=>Advance(none,
                    productiveFunding:new[]{funding},
                    productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(investment.Builder,id)})));
            }
        }
        if(request.Logistics is { } logistics)
        {
            var funding=logistics.Funding;
            var builder=opening.Workers.Workers.SingleOrDefault(w=>w.Id==logistics.Builder);
            if(funding.Investor!=owner||funding.MoneyMicro==0UL||builder is null||builder.Owner!=owner||
                builder.TacticalTileId is not { } tile||
                !_accepted.IsKnownConstructionSite(owner,funding.Edge,tile,funding.RiverBank)||
                _provider.ConstructionRate is not { } rate||
                FoundationConstructionWorkPolicy.RequiredWorkMicro(funding.MoneyMicro,rate)>FoundationTileProductivityLaw.Whole)
                throw new ArgumentException("Require own resident builder at a known logistics site within one turn.");
            if(cash-GlobalArenaMoneyScale.FromMoneyMicro(funding.MoneyMicro)<request.MinimumCashScaled)
                deferred.Add(new(SuefTileFinalistKind.LogisticsCapital,SuefTileFinalistDeferralReason.ReserveNotSatisfied));
            else
            {
                // Each candidate gets a separate authorization fork.
                // Productive funding must not consume this arm's budget.
                var authorization=Fork();
                _provider.ReserveEdge(authorization,funding);
                var id=authorization.Current.Constructions.Projects.Max(p=>p.Id);
                candidates.Add((SuefTileFinalistKind.LogisticsCapital,()=>Advance(none,
                    edgeFunding:new[]{funding},
                    edgeConstruction:new[]{new FoundationConstructionWorkerAssignment(logistics.Builder,id)})));
            }
        }
        if(request.Conversion is { } conversion)
        {
            var orders=PrepareCollectiveConversion(owner,conversion);
            if(cash<request.MinimumCashScaled)
                deferred.Add(new(SuefTileFinalistKind.Specialization,SuefTileFinalistDeferralReason.ReserveNotSatisfied));
            else candidates.Add((SuefTileFinalistKind.Specialization,()=>Advance(none,occupationOrders:orders)));
        }
        var parents=Array.Empty<SuefGrowthParent>();
        BigInteger? price=null;
        if(request.EnableGrowth)
        {
            if(_provider.PurchasedGrowth is { } growth&&opening.PurchasedDemography.IsInitialized)
            {
                price=growth.QuoteBatchWithinBudget(opening.PurchasedDemography.Get(owner),1UL,
                    BigInteger.Max(BigInteger.Zero,cash-request.MinimumCashScaled)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
                if(price.HasValue)parents=SuefPurchasedGrowthAdmission.EligibleParentsRecomposed(opening,_provider.World,owner);
            }
            if(parents.Length==0)
                deferred.Add(new(SuefTileFinalistKind.DemographicGrowth,SuefTileFinalistDeferralReason.GrowthEvidenceIncomplete));
        }

        // Bound actual native solves before issuing a branch. Reserve one
        // additional close for the real lottery if growth wins.
        int minimum=checked(request.Turns*(1+candidates.Count+(parents.Length==0?0:1))+
            (parents.Length==0?0:1));
        if(minimum>request.MaxNativeCloses)
            throw new SuefTileShortlistBudgetExceededException("Recomposed finalist close budget exceeded.");
        var baselineFirst=Advance(none);
        var groups=parents.Length==0?Array.Empty<SuefTileBirthGroup>():
            SuefTileBirthEquivalence.Capture(baselineFirst.State,parents);
        if(groups.Sum(g=>g.ParentCount)!=parents.Length)
            throw new InvalidOperationException("Incomplete parent probability mass.");
        int required=checked(request.Turns*(1+candidates.Count+groups.Length)+(groups.Length==0?0:1));
        if(required>request.MaxNativeCloses)
            throw new SuefTileShortlistBudgetExceededException("Recomposed finalist grouped close budget exceeded.");

        int closes=1;
        bool capital=request.Objective==SuefTileFinalistObjective.CashAndSurvivingCapital;
        BigInteger Value(SuefRecomposedFirstPublication p)=>p.State.Treasury.Get(owner).CashScaled+
            (capital?SuefTileFinalistCapital.Read(p.State,owner):BigInteger.Zero);
        BigInteger Finish(SuefRecomposedFirstPublication first)
        {
            var branch=first;
            for(int i=1;i<request.Turns;i++)
            {branch=branch.Advance(none);closes++;}
            return Value(branch);
        }

        var baseline=Finish(baselineFirst);
        var choices=new List<SuefTileFinalistCashChoice>();
        var firstActions=new Dictionary<SuefTileFinalistKind,SuefRecomposedFirstPublication>();
        foreach(var candidate in candidates)
        {
            var first=candidate.First();closes++;
            firstActions.Add(candidate.Kind,first);
            choices.Add(new(candidate.Kind,Finish(first)-baseline,1));
        }
        if(groups.Length!=0)
        {
            var money=price!.Value;
            var debit=money*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
            BigInteger numerator=0;
            foreach(var group in groups)
            {
                // This private branch is never returned or installed.
                // Its parent representative is NOT the actual draw.
                var hypothetical=PublishCore(Fork(),none,_time,_provider,_settlement,_policy,this,
                    growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)},
                    hypotheticalParent:group.Representative.Worker);
                closes++;
                if(hypothetical.State.Treasury.Get(owner).CashScaled!=baselineFirst.State.Treasury.Get(owner).CashScaled-debit||
                    SuefTileFinalistCapital.Read(hypothetical.State,owner)!=SuefTileFinalistCapital.Read(baselineFirst.State,owner))
                    throw new InvalidOperationException("Hypothetical first close must differ only by growth debit and birth.");
                numerator+=group.ParentCount*(Finish(hypothetical)-baseline);
            }
            choices.Add(new(SuefTileFinalistKind.DemographicGrowth,numerator,parents.Length));
        }
        var selected=SuefTileFinalistCashDecision.Select(choices,request.MarginScaled);
        var publication=baselineFirst;
        if(selected?.Kind==SuefTileFinalistKind.DemographicGrowth)
        {
            publication=Advance(none,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
            closes++;
        }
        else if(selected is not null)publication=firstActions[selected.Kind];
        if(closes>required||!ReferenceEquals(opening,State)||publication.State.Revision!=checked(opening.Revision+1UL))
            throw new InvalidOperationException("Finalist review changed source or exceeded its native budget.");
        return new(publication,selected,Array.AsReadOnly(choices.ToArray()),Array.AsReadOnly(deferred.ToArray()),
            closes,parents.Length,groups.Length);
    }
}
