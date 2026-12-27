using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record FoundationElectricalLineReference(ulong CapitalMoneyMicro,ulong CapacityMicro,
    ulong MoneyMicroPerWholeWork,uint RetentionMicro);
internal sealed record FoundationElectricalLineProject(FoundationElectricalLine Line,
    FoundationConstructionProgress Progress,bool Activated=false);

// One immutable installation slice. Funding uses the existing treasury and
// construction-effort policy. No parallel cash ledger; the caller must retain
// BOTH returned snapshots. Not yet a persisted WorldState or worker order.
internal sealed class FoundationElectricalInstallation
{
    private readonly StrategicTopology _topology;
    private readonly CivilizationId[] _owners;
    internal FoundationGeneratorFleet Fleet { get; }
    internal IReadOnlyList<FoundationElectricalLineProject> LineProjects { get; }

    internal FoundationElectricalInstallation(StrategicTopology topology,
        IEnumerable<CivilizationId> owners,IEnumerable<FoundationGeneratorReference> references)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(owners);
        _topology=topology;_owners=owners.OrderBy(o=>o.Value).ToArray();
        _=new FoundationElectricalNetwork(topology,_owners,Array.Empty<FoundationElectricalLine>());
        Fleet=new FoundationGeneratorFleet(topology.Parameters,references);
        LineProjects=Array.Empty<FoundationElectricalLineProject>();
    }

    private FoundationElectricalInstallation(FoundationElectricalInstallation prior,
        FoundationGeneratorFleet fleet,IEnumerable<FoundationElectricalLineProject> lines)
    {
        _topology=prior._topology;_owners=prior._owners;Fleet=fleet;
        LineProjects=Array.AsReadOnly(lines.OrderBy(p=>p.Line.Edge.FineStrategicEdgeId.Value).ToArray());
    }

    internal FoundationElectricalInstallation WithGeneratorOwners(IReadOnlyDictionary<ulong,CivilizationId> owners)
    {
        if(owners.Count==0)return this;
        if(owners.Any(p=>!_owners.Contains(p.Value) || !Fleet.Projects.Any(g=>g.Id==p.Key)))
            throw new InvalidOperationException("Require known generator and owner.");
        return new(this,Fleet.WithOwners(owners),LineProjects);
    }

    internal FoundationElectricalInstallation WithLineOwners(IReadOnlyDictionary<PhysicalTacticalEdgeId,CivilizationId> owners)
    {
        if(owners.Count==0)return this;
        if(owners.Any(p=>!_owners.Contains(p.Value) || !LineProjects.Any(l=>l.Line.Edge==p.Key)))
            throw new InvalidOperationException("Require known transmission line and owner.");
        return new(this,Fleet,LineProjects.Select(p=>p with {Line=p.Line with {Owner=owners.GetValueOrDefault(p.Line.Edge,p.Line.Owner)}}));
    }

    private void RequireTreasury(CivilizationTreasuryRuntimeState treasury)
    {
        ArgumentNullException.ThrowIfNull(treasury);
        if(!treasury.IsInitialized || !_owners.ToHashSet().SetEquals(treasury.Accounts.Select(a=>a.Civilization)))
            throw new ArgumentException("Require the existing complete civilization treasury.");
    }

    internal (FoundationElectricalInstallation Installation,CivilizationTreasuryRuntimeState Treasury)
        FundGenerator(CivilizationTreasuryRuntimeState treasury,CivilizationId owner,PhysicalTacticalTileId node,
            FoundationGeneratorFamily family,ulong capital,PhysicalTacticalEdgeId? hydroEdge=null)
    {
        RequireTreasury(treasury);
        Network().RequireEndpoint(owner,node);
        var next=Fleet.Reserve(owner,node,family,capital,hydroEdge);
        return (new(this,next,LineProjects),treasury.DebitConstruction(owner,capital));
    }

    internal (FoundationElectricalInstallation Installation,CivilizationTreasuryRuntimeState Treasury)
        FundLine(CivilizationTreasuryRuntimeState treasury,CivilizationId owner,PhysicalTacticalEdgeId edge,
            ulong capital,FoundationElectricalLineReference reference)
    {
        RequireTreasury(treasury);
        ArgumentNullException.ThrowIfNull(reference);
        if(reference.CapitalMoneyMicro==0UL || reference.CapacityMicro==0UL)
            throw new ArgumentException("Require positive electrical line sizing reference.");
        ulong capacity=checked((ulong)((BigInteger)capital*reference.CapacityMicro/reference.CapitalMoneyMicro));
        var line=new FoundationElectricalLine(edge,owner,capacity,reference.RetentionMicro);
        // Validate actual incidence, ownership, retention and uniqueness against
        // ALL commitments, not only the commissioned subset.
        _=new FoundationElectricalNetwork(_topology,_owners,LineProjects.Select(p=>p.Line).Append(line));
        var progress=FoundationConstructionWorkPolicy.Quote(capital,reference.MoneyMicroPerWholeWork);
        return (new(this,Fleet,LineProjects.Append(new(line,progress))),treasury.DebitConstruction(owner,capital));
    }

    internal (FoundationElectricalInstallation Installation,ulong UsedWorkMicro,ulong UnusedWorkMicro)
        WorkGenerator(CivilizationId owner,ulong id,ulong offered)
    {
        var work=Fleet.ApplyWork(owner,id,offered);
        return (new(this,work.Fleet,LineProjects),work.UsedWorkMicro,work.UnusedWorkMicro);
    }

    internal FoundationElectricalInstallation ActivateGenerator(CivilizationId owner,ulong id)
        =>new(this,Fleet.Activate(owner,id),LineProjects);

    private FoundationElectricalLineProject PendingLine(CivilizationId owner,PhysicalTacticalEdgeId edge)
        =>LineProjects.SingleOrDefault(p=>p.Line.Owner==owner && p.Line.Edge==edge && !p.Activated)
            ??throw new InvalidOperationException("Require own pending electrical line.");

    private FoundationElectricalInstallation Replace(FoundationElectricalLineProject line)
        =>new(this,Fleet,LineProjects.Select(p=>p.Line.Edge==line.Line.Edge?line:p));

    internal (FoundationElectricalInstallation Installation,ulong UsedWorkMicro,ulong UnusedWorkMicro)
        WorkLine(CivilizationId owner,PhysicalTacticalEdgeId edge,ulong offered)
    {
        var line=PendingLine(owner,edge);
        if(offered==0UL || line.Progress.IsComplete)
            throw new InvalidOperationException("Require unfinished electrical line and positive work.");
        var work=line.Progress.Apply(offered);
        return (Replace(line with {Progress=work.Progress}),work.UsedEffortMicro,work.UnusedEffortMicro);
    }

    internal FoundationElectricalInstallation ActivateLine(CivilizationId owner,PhysicalTacticalEdgeId edge)
    {
        var line=PendingLine(owner,edge);
        if(!line.Progress.IsComplete)
            throw new InvalidOperationException("Only completed lines can commission.");
        return Replace(line with {Activated=true});
    }

    internal FoundationElectricalNetwork Network(IEnumerable<FoundationElectricalAccessGrant>? grants=null,
        Func<FoundationElectricalLine,bool>? lineAccess=null,Func<FoundationElectricalLine,ulong>? lineCapacity=null)
        =>new(_topology,_owners,LineProjects.Where(p=>p.Activated && (lineAccess?.Invoke(p.Line)??true))
            .Select(p=>lineCapacity is null?p.Line:p.Line with {CapacityMicroPerTurn=lineCapacity(p.Line)})
            .Where(l=>l.CapacityMicroPerTurn>0UL),grants);

    // No externally fabricated supply: derive it exclusively from commissioned
    // installations. Explicit demand and full nameplate availability are
    // provisional inputs until bound to native activity and availability.
    internal FoundationElectricalClose Close(IEnumerable<FoundationElectricalDemand> demand,
        IReadOnlyDictionary<CivilizationId,uint> taxes,int maxRounds,long maxPairChecks,
        IEnumerable<FoundationElectricalAccessGrant>? grants=null,Func<FoundationGeneratorProject,ulong>? availableCapacity=null,Func<FoundationElectricalLine,bool>? lineAccess=null,
        Func<FoundationElectricalLine,ulong>? lineCapacity=null)
    {
        ArgumentNullException.ThrowIfNull(taxes);
        if(!_owners.ToHashSet().SetEquals(taxes.Keys) || taxes.Values.Any(t=>t>10_000U))
            throw new ArgumentException("Require complete native revenue-tax roster.");
        var supply=Fleet.Projects.Where(p=>p.IsActivated).GroupBy(p=>new FoundationElectricalEndpoint(p.Owner,p.Node))
            .Select(g=>new FoundationElectricalSupply(g.Key,g.Aggregate(0UL,(sum,p)=>checked(sum+(availableCapacity?.Invoke(p)??Fleet.RatedCapacity(p))))));
        var balance=FoundationElectricalBalancing.Dispatch(Network(grants,lineAccess,lineCapacity),supply,demand,maxRounds,maxPairChecks);
        return FoundationElectricalClose.FromDispatch(balance,taxes);
    }
}

internal sealed record FoundationElectricalReceipt(FoundationElectricalDemandBalance Demand,
    ulong? PriceMicro,FoundationRealizedMaintenanceReading Maintenance);
internal sealed record FoundationElectricalSale(FoundationElectricalDispatch Dispatch,
    ulong PriceMicro,BigInteger GrossScaled,BigInteger TaxScaled)
{
    internal BigInteger SellerNetScaled=>GrossScaled-TaxScaled;
}
internal sealed record FoundationElectricalFinance(CivilizationId Owner,BigInteger SellerNetScaled,
    BigInteger TaxScaled,BigInteger BurdenScaled)
{
    internal BigInteger CreditScaled=>SellerNetScaled+TaxScaled;
    internal BigInteger OperatingResultScaled=>CreditScaled-BurdenScaled;
}

internal sealed record FoundationElectricalClose(FoundationElectricalBalance Balance,
    IReadOnlyList<FoundationElectricalReceipt> Receipts,IReadOnlyList<FoundationElectricalSale> Sales,
    IReadOnlyList<FoundationElectricalFinance> Finances)
{
    internal static FoundationElectricalClose FromDispatch(FoundationElectricalBalance balance,
        IReadOnlyDictionary<CivilizationId,uint> taxes)
    {
        // Same universal normalization and destination-wide price as native
        // commodity settlement. Losses and unused capacity are never billed.
        var unit=(BigInteger)FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit;
        var prices=balance.Demand.GroupBy(d=>d.Demand.Site.Node).ToDictionary(g=>g.Key,g=>
        {
            var d=g.Aggregate(BigInteger.Zero,(s,r)=>s+r.Demand.RequestedMicro);
            var q=g.Aggregate(BigInteger.Zero,(s,r)=>s+r.DeliveredMicro);
            return q.IsZero?(ulong?)null:checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(d*unit*unit/q));
        });
        var sales=balance.Dispatch.Select(d=>
        {
            ulong price=prices[d.Buyer.Node]!.Value;
            var value=(BigInteger)d.Transfer.DeliveredMicro*price;
            return new FoundationElectricalSale(d,price,value*FoundationPhysicalEconomicAccountingProposal.BasisPoints,
                value*taxes[d.Seller.Owner]);
        }).ToArray();
        var receipts=balance.Demand.Select(d=>new FoundationElectricalReceipt(d,prices[d.Demand.Site.Node],
            FoundationRealizedMaintenance.Evaluate(d.Demand.RequestedMicro,d.DeliveredMicro,prices[d.Demand.Site.Node]))).ToArray();
        var ownSales=sales.ToLookup(s=>s.Dispatch.Seller.Owner);
        var ownReceipts=receipts.ToLookup(r=>r.Demand.Demand.Site.Owner);
        var finances=taxes.Keys.OrderBy(o=>o.Value).Select(o=>new FoundationElectricalFinance(o,
            ownSales[o].Aggregate(BigInteger.Zero,(s,r)=>s+r.SellerNetScaled),
            ownSales[o].Aggregate(BigInteger.Zero,(s,r)=>s+r.TaxScaled),
            ownReceipts[o].Aggregate(BigInteger.Zero,(s,r)=>s+r.Maintenance.BurdenScaled))).ToArray();
        if(finances.Aggregate(BigInteger.Zero,(s,r)=>s+r.OperatingResultScaled)!=BigInteger.Zero ||
            sales.Aggregate(BigInteger.Zero,(s,r)=>s+r.GrossScaled)!=finances.Aggregate(BigInteger.Zero,(s,r)=>s+r.BurdenScaled))
            throw new InvalidOperationException("Electrical monetary transfers must reconcile exactly.");
        return new(balance,Array.AsReadOnly(receipts),Array.AsReadOnly(sales),Array.AsReadOnly(finances));
    }

    // Feed the same two native monetary channels, without a separate
    // electricity treasury, a new credit API or a second turn ordinal.
    // The actual authoritative publisher must independently verify and bind
    // this slice to its witness before using these combined amounts.
    internal (IReadOnlyDictionary<CivilizationId,BigInteger> Credits,IReadOnlyDictionary<CivilizationId,BigInteger> Burdens)
        CombineWithPrimary(IReadOnlyDictionary<CivilizationId,BigInteger> credits,
            IReadOnlyDictionary<CivilizationId,BigInteger> burdens)
    {
        if(!Finances.Select(f=>f.Owner).ToHashSet().SetEquals(credits.Keys) ||
            !Finances.Select(f=>f.Owner).ToHashSet().SetEquals(burdens.Keys) ||
            credits.Values.Any(v=>v.Sign<0) || burdens.Values.Any(v=>v.Sign<0))
            throw new ArgumentException("Require complete native primary settlement amounts.");
        return (new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,BigInteger>(
                    Finances.ToDictionary(f=>f.Owner,f=>credits[f.Owner]+f.CreditScaled)),
                new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,BigInteger>(
                    Finances.ToDictionary(f=>f.Owner,f=>burdens[f.Owner]+f.BurdenScaled)));
    }
}
