using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Explicit, opt-in single installation scenario, not an automatic gameplay
// investment policy. It is part of the externally bound replay policy.
internal sealed record SuefElectricalLinePlan(PhysicalTacticalEdgeId Edge,ulong Capital,
    FoundationElectricalLineReference Reference);
internal sealed class SuefElectricalPolicy
{
    internal CivilizationId Owner { get; }
    internal PhysicalTacticalTileId Node { get; }
    internal FoundationGeneratorFamily Family { get; }
    internal ulong Capital { get; }
    internal IReadOnlyList<FoundationGeneratorReference> References { get; }
    internal SuefElectricalLinePlan? Line { get; }
    internal ulong DemandPerProducingWorkerMicro { get; }
    internal int MaxRounds { get; }
    internal long MaxPairChecks { get; }
    internal bool ManualOrders { get; }
    internal bool NaturalGeneration { get; }
    internal GoldbergParameters Physical { get; }
    internal FoundationElectricalLineReference? ManualLineReference { get; }

    internal SuefElectricalPolicy(CivilizationId owner,PhysicalTacticalTileId node,
        FoundationGeneratorFamily family,ulong capital,IEnumerable<FoundationGeneratorReference> references,
        ulong demandPerProducingWorkerMicro,int maxRounds,long maxPairChecks,SuefElectricalLinePlan? line=null)
    {
        ArgumentNullException.ThrowIfNull(references);
        var rows=references.ToArray();
        if(!owner.IsValid || !node.IsValid || !Enum.IsDefined(family) || capital==0UL ||
            demandPerProducingWorkerMicro==0UL || maxRounds is <1 or >8 || maxPairChecks<0L ||
            (line is not null && (!line.Edge.IsValid || line.Edge.FineGoldbergParameters!=node.FineGoldbergParameters ||
                line.Capital==0UL || line.Reference is null || line.Reference.CapitalMoneyMicro==0UL ||
                line.Reference.CapacityMicro==0UL || line.Reference.MoneyMicroPerWholeWork==0UL ||
                line.Reference.RetentionMicro is 0U or >1_000_000U)))
            throw new ArgumentException("Require explicit valid electrical scenario and work/demand limits.");
        _=new FoundationGeneratorFleet(node.FineGoldbergParameters,rows);
        Owner=owner;Node=node;Family=family;Capital=capital;Physical=node.FineGoldbergParameters;
        References=Array.AsReadOnly(rows.OrderBy(r=>r.Family).ToArray());
        Line=line;DemandPerProducingWorkerMicro=demandPerProducingWorkerMicro;
        MaxRounds=maxRounds;MaxPairChecks=maxPairChecks;
    }

    // General explicit order policy; no predetermined owner, site or project.
    internal SuefElectricalPolicy(GoldbergParameters physical,
        IEnumerable<FoundationGeneratorReference> references,FoundationElectricalLineReference lineReference,
        ulong demandPerProducingWorkerMicro,int maxRounds,long maxPairChecks,bool naturalGeneration=false)
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(lineReference);
        var rows=references.ToArray();
        if(!physical.IsValid || demandPerProducingWorkerMicro==0UL || maxRounds is <1 or >8 || maxPairChecks<0L ||
            lineReference.CapitalMoneyMicro==0UL || lineReference.CapacityMicro==0UL ||
            lineReference.MoneyMicroPerWholeWork==0UL || lineReference.RetentionMicro is 0U or >1_000_000U)
            throw new ArgumentException("Require explicit electrical references and bounded dispatch.");
        _=new FoundationGeneratorFleet(physical,rows);
        ManualOrders=true;NaturalGeneration=naturalGeneration;Physical=physical;ManualLineReference=lineReference;
        References=Array.AsReadOnly(rows.OrderBy(r=>r.Family).ToArray());
        DemandPerProducingWorkerMicro=demandPerProducingWorkerMicro;MaxRounds=maxRounds;MaxPairChecks=maxPairChecks;
    }

    internal void WriteIdentity(BinaryWriter w)
    {
        if(ManualOrders)
        {
            w.Write(NaturalGeneration?"GA-SUEF-ELECTRICAL-ORDERS-V2":"GA-SUEF-ELECTRICAL-ORDERS-V1");
            if(NaturalGeneration)w.Write(SuefNaturalEnergyGeography.AlgorithmVersion);w.Write(Physical.M);w.Write(Physical.N);
            w.Write(References.Count);
            foreach(var r in References)
            {w.Write((uint)r.Family);w.Write(r.ReferenceCapitalMoneyMicro);w.Write(r.ReferenceCapacityMicroPerTurn);w.Write(r.MoneyMicroPerWholeWork);}
            var lineReference=ManualLineReference!;
            w.Write(lineReference.CapitalMoneyMicro);w.Write(lineReference.CapacityMicro);
            w.Write(lineReference.MoneyMicroPerWholeWork);w.Write(lineReference.RetentionMicro);
            w.Write(DemandPerProducingWorkerMicro);w.Write(MaxRounds);w.Write(MaxPairChecks);
            return;
        }
        w.Write("GA-SUEF-ELECTRICAL-POLICY-V1");
        w.Write(Owner.Value);w.Write(Node.FineGoldbergParameters.M);w.Write(Node.FineGoldbergParameters.N);
        w.Write(Node.FineStrategicCellId.Value);w.Write((uint)Family);w.Write(Capital);
        w.Write(References.Count);
        foreach(var r in References)
        {w.Write((uint)r.Family);w.Write(r.ReferenceCapitalMoneyMicro);w.Write(r.ReferenceCapacityMicroPerTurn);w.Write(r.MoneyMicroPerWholeWork);}
        w.Write(Line is not null);
        if(Line is { } l)
        {
            w.Write(l.Edge.FineStrategicEdgeId.Value);w.Write(l.Capital);
            w.Write(l.Reference.CapitalMoneyMicro);w.Write(l.Reference.CapacityMicro);
            w.Write(l.Reference.MoneyMicroPerWholeWork);w.Write(l.Reference.RetentionMicro);
        }
        w.Write(DemandPerProducingWorkerMicro);w.Write(MaxRounds);w.Write(MaxPairChecks);
    }
}

internal sealed record SuefElectricalTurn(FoundationElectricalInstallation Installation,
    FoundationElectricalClose Close,CivilizationId Owner,ulong FundedMoneyMicro,ulong UsedIdleWorkMicro)
{
    internal static SuefElectricalCapitalProject[] CapitalProjects(FoundationElectricalInstallation installation,
        CivilizationTreasuryRuntimeState? treasury=null)
    {
        var history=treasury?.SuefElectricalProjects.ToDictionary(p=>p.Key);
        return installation.Fleet.Projects.Select(p=>new SuefElectricalCapitalProject(p.Owner,p.Id,p.Node,p.HydroEdge,
            (uint)p.Family,p.Progress.FundedMoneyMicro,p.Progress.RequiredEffortMicro,p.Progress.CompletedEffortMicro,p.IsActivated))
            .Concat(installation.LineProjects.Select(p=>new SuefElectricalCapitalProject(p.Line.Owner,0UL,null,p.Line.Edge,
                0U,p.Progress.FundedMoneyMicro,p.Progress.RequiredEffortMicro,p.Progress.CompletedEffortMicro,p.Activated)))
            .Select(p=>history?.GetValueOrDefault(p.Key) is { } old?p with {OriginalInvestor=old.OriginalInvestor,
                LostMoneyMicro=old.LostMoneyMicro,LossResidual=old.LossResidual}:p).ToArray();
    }

    internal static FoundationElectricalInstallation RebindOpening(FoundationElectricalInstallation installation,CivilizationTreasuryRuntimeState treasury)
    {
        var current=treasury.SuefElectricalProjects.Where(p=>p.GeneratorId!=0UL).ToDictionary(p=>p.GeneratorId);
        var owners=installation.Fleet.Projects.Where(p=>current.TryGetValue(p.Id,out var q) && p.Owner!=q.Owner)
            .ToDictionary(p=>p.Id,p=>current[p.Id].Owner);
        var currentLines=treasury.SuefElectricalProjects.Where(p=>p.GeneratorId==0UL && p.Edge.HasValue)
            .ToDictionary(p=>p.Edge!.Value);
        var lineOwners=installation.LineProjects.Where(p=>currentLines.TryGetValue(p.Line.Edge,out var q) && p.Line.Owner!=q.Owner)
            .ToDictionary(p=>p.Line.Edge,p=>currentLines[p.Line.Edge].Owner);
        return installation.WithGeneratorOwners(owners).WithLineOwners(lineOwners);
    }

    // The accepted close digest commits every pending/active asset and
    // actual transfer. Replay reconstructs this rather than deserializing money.
    internal byte[] Digest()
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        w.Write("GA-SUEF-ELECTRICAL-TURN-V1");w.Write(Owner.IsValid?Owner.Value:0UL);
        w.Write(FundedMoneyMicro);w.Write(UsedIdleWorkMicro);
        void Progress(FoundationConstructionProgress p)
        {w.Write(p.FundedMoneyMicro);w.Write(p.RequiredEffortMicro);w.Write(p.CompletedEffortMicro);}
        void Endpoint(FoundationElectricalEndpoint p)
        {w.Write(p.Owner.Value);w.Write(p.Node.FineStrategicCellId.Value);}
        void Money(BigInteger n){var bytes=n.ToByteArray();w.Write(bytes.Length);w.Write(bytes);}
        w.Write(Installation.Fleet.Projects.Count);
        foreach(var p in Installation.Fleet.Projects)
        {w.Write(p.Id);w.Write(p.Owner.Value);w.Write(p.Node.FineStrategicCellId.Value);w.Write((uint)p.Family);Progress(p.Progress);w.Write(p.IsActivated);}
        // Optional trailing hydro identity domain preserves old digests when absent.
        if(Installation.Fleet.Projects.Any(p=>p.HydroEdge.HasValue))
        {
            w.Write("GA-HYDRO-SITES-V1");
            var sites=Installation.Fleet.Projects.Where(p=>p.HydroEdge.HasValue).ToArray();w.Write(sites.Length);
            foreach(var p in sites){w.Write(p.Id);w.Write(p.HydroEdge!.Value.FineStrategicEdgeId.Value);}
        }
        w.Write(Installation.LineProjects.Count);
        foreach(var p in Installation.LineProjects)
        {
            w.Write(p.Line.Edge.FineStrategicEdgeId.Value);w.Write(p.Line.Owner.Value);
            w.Write(p.Line.CapacityMicroPerTurn);w.Write(p.Line.RetentionMicro);Progress(p.Progress);w.Write(p.Activated);
        }
        w.Write(Close.Balance.Supply.Count);
        foreach(var s in Close.Balance.Supply){Endpoint(s.Supply.Site);w.Write(s.Supply.AvailableMicro);w.Write(s.InjectedMicro);}
        w.Write(Close.Receipts.Count);
        foreach(var d in Close.Receipts)
        {
            Endpoint(d.Demand.Demand.Site);w.Write(d.Demand.Demand.RequestedMicro);w.Write(d.Demand.DeliveredMicro);
            w.Write(d.PriceMicro.HasValue);if(d.PriceMicro is { } price)w.Write(price);
            Money(d.Maintenance.BurdenScaled);
        }
        w.Write(Close.Sales.Count);
        foreach(var sale in Close.Sales)
        {
            var d=sale.Dispatch;Endpoint(d.Seller);Endpoint(d.Buyer);
            w.Write(d.Transfer.InjectedMicro);w.Write(d.Transfer.DeliveredMicro);
            w.Write(d.Transfer.Legs.Count);
            foreach(var leg in d.Transfer.Legs)
            {
                w.Write(leg.Crossing.Line.Edge.FineStrategicEdgeId.Value);
                w.Write(leg.Crossing.From.FineStrategicCellId.Value);w.Write(leg.Crossing.To.FineStrategicCellId.Value);
                w.Write(leg.InputMicro);w.Write(leg.OutputMicro);
            }
            w.Write(sale.PriceMicro);Money(sale.GrossScaled);Money(sale.TaxScaled);
        }
        w.Write(Close.Balance.Lines.Count);
        foreach(var l in Close.Balance.Lines){w.Write(l.Line.Edge.FineStrategicEdgeId.Value);w.Write(l.UsedMicro);}
        w.Write(Close.Balance.Rounds);w.Write(Close.Balance.PairChecks);
        w.Write(Close.Finances.Count);
        foreach(var f in Close.Finances){w.Write(f.Owner.Value);Money(f.SellerNetScaled);Money(f.TaxScaled);Money(f.BurdenScaled);}
        w.Flush();return SHA256.HashData(stream.ToArray());
    }

    private static FoundationElectricalDemand[] DemandFromCalendar(SuefPhysicalCalendar physical,SuefElectricalPolicy policy)
    {
        var owners=physical.Beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        return physical.Timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Producing)
            .GroupBy(s=>new FoundationElectricalEndpoint(owners[s.Worker],s.Node))
            .Select(g=>new FoundationElectricalDemand(g.Key,checked((ulong)(g.Aggregate(BigInteger.Zero,
                (sum,s)=>sum+(BigInteger)s.DurationMicro*policy.DemandPerProducingWorkerMicro)/1_000_000UL))))
            .Where(d=>d.RequestedMicro>0UL).ToArray();
    }

    // The recomposed calendar has already booked actual construction.
    // Dispatch only from the exact preceding commissioned installation;
    // ending progress is retained but cannot produce or carry power yet.
    internal static SuefElectricalTurn EvaluateRecomposed(SuefPhysicalCalendar physical,
        SuefRecomposedCalendarProvider provider,SuefElectricalTurn? prior,
        IReadOnlyDictionary<CivilizationId,uint> taxes,SuefRealizedMaintenance.Reading? priorMaintenance=null)
    {
        var policy=provider.ElectricalConstruction??throw new InvalidOperationException("Missing electrical policy.");
        if(!provider.ElectricalOperation||physical.Beginning.WorldBinding!=provider.Binding||
            (physical.Beginning.Revision==0UL)!=(prior is null))
            throw new InvalidOperationException("Require actual consecutive recomposed electrical operation.");
        var opening=RebindOpening(prior?.Installation??new FoundationElectricalInstallation(
            provider.World.Topology,taxes.Keys,policy.References),physical.Beginning.Treasury);
        var ending=physical.ElectricalInstallation??throw new InvalidOperationException("Missing recomposed electrical calendar.");
        if(!CapitalProjects(opening,physical.Beginning.Treasury).SequenceEqual(physical.Beginning.Treasury.SuefElectricalProjects)||
            !CapitalProjects(ending,physical.Ending.Treasury).SequenceEqual(physical.Ending.Treasury.SuefElectricalProjects))
            throw new InvalidOperationException("Electrical installations must match the actual opening and ending ledgers.");
        var demand=DemandFromCalendar(physical,policy);
        if(physical.IndustrialDemand is {Electricity.Count:>0} industry)
            demand=demand.Concat(industry.Electricity).GroupBy(d=>d.Site)
                .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value)
                .Select(g=>new FoundationElectricalDemand(g.Key,g.Aggregate(0UL,(sum,d)=>checked(sum+d.RequestedMicro)))).ToArray();
        var fuel=provider.ElectricalFuel;
        if(fuel is not null&&physical.Beginning.Revision!=0UL&&priorMaintenance?.SourceCycle!=physical.Beginning.Revision)
            throw new InvalidOperationException("Fuel needs the preceding accepted procurement receipts.");
        var capital=physical.Beginning.Treasury.SuefElectricalProjects.ToDictionary(p=>p.Key);
        var supplied=priorMaintenance?.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.FuelGeneratorId.HasValue)
            .ToDictionary(s=>s.Asset.FuelGeneratorId!.Value);
        return new(ending,opening.Close(demand,taxes,policy.MaxRounds,policy.MaxPairChecks,
            availableCapacity:p=>
            {
                var natural=SuefNaturalGeneration.Available(opening.Fleet,p,provider.World.NaturalEnergy);
                natural=SuefElectricalMaintenancePolicy.ScaleCapacity(natural,capital[(p.Id,p.HydroEdge)]);
                var cooling=provider.ElectricalCooling;
                if(cooling is not null)natural=cooling.Available(p.Family,p.Node,natural);
                return fuel is null?natural:fuel.Available(p,natural,supplied?.GetValueOrDefault(p.Id));
            },lineCapacity:l=>SuefElectricalMaintenancePolicy.ScaleCapacity(l.CapacityMicroPerTurn,capital[(0UL,l.Edge)])),default,0UL,0UL);
    }

    internal static SuefElectricalTurn Evaluate(Session session,SuefPhysicalCalendar physical,
        SuefBoundNaturalLogistics provider,SuefElectricalTurn? prior,
        IReadOnlyDictionary<CivilizationId,uint> taxes,BigInteger reservedGrowthScaled)
    {
        var policy=provider.Electrical??throw new InvalidOperationException("Electrical policy missing.");
        var world=provider.Geography.Surface.Source.World;
        if(policy.ManualOrders)
        {
            var opening=RebindOpening(prior?.Installation??new FoundationElectricalInstallation(world.PhysicalTopology,taxes.Keys,policy.References),physical.Beginning.Treasury);
            var ending=physical.ElectricalInstallation??throw new InvalidOperationException("Missing electrical calendar.");
            if(!CapitalProjects(opening,physical.Beginning.Treasury).SequenceEqual(physical.Beginning.Treasury.SuefElectricalProjects) ||
                !CapitalProjects(ending,physical.Ending.Treasury).SequenceEqual(physical.Ending.Treasury.SuefElectricalProjects))
                throw new InvalidOperationException("Electrical calendar differs from canonical project ledger.");
            var manualDemand=DemandFromCalendar(physical,policy);
            if(physical.IndustrialDemand is {Electricity.Count:>0} || physical.MilitaryProcurement.Any(d=>d.Item==FoundationElectricityCommodity.Item))
                manualDemand=manualDemand.Concat(physical.IndustrialDemand?.Electricity??Array.Empty<FoundationElectricalDemand>())
                    .Concat(physical.MilitaryProcurement.Where(d=>d.Item==FoundationElectricityCommodity.Item)
                        .Select(d=>new FoundationElectricalDemand(new FoundationElectricalEndpoint(d.Owner,d.Node),d.DemandMicro)))
                    .GroupBy(d=>d.Site)
                    .OrderBy(g=>g.Key.Owner.Value).ThenBy(g=>g.Key.Node.FineStrategicCellId.Value)
                    .Select(g=>new FoundationElectricalDemand(g.Key,g.Aggregate(0UL,(sum,d)=>checked(sum+d.RequestedMicro)))).ToArray();
            var access=provider.MilitaryUnits?.HostileBorderAccess==true
                ?new SuefOperationalAccess(provider.Geography,physical.Beginning.Warfare.ConquestTitles,physical.Ending.Diplomacy):null;
            return new(ending,opening.Close(manualDemand,taxes,policy.MaxRounds,policy.MaxPairChecks,
                availableCapacity:policy.NaturalGeneration?p=>SuefNaturalGeneration.Available(opening.Fleet,p,provider.Geography.NaturalEnergy):null,
                lineAccess:access is null?null:l=>access.Edge(l.Owner,l.Owner,l.Edge)),default,0UL,0UL);
        }
        if(policy.Node.FineGoldbergParameters!=world.PhysicalTopology.Parameters ||
            !taxes.ContainsKey(policy.Owner) || !session.KnownLand(policy.Owner).Land.Contains(policy.Node))
            throw new InvalidOperationException("Electrical installation must use an actual known land site.");
        if(policy.Line is { } line &&
            !session.IsKnownConstructionSite(policy.Owner,line.Edge,policy.Node))
            throw new InvalidOperationException("Electrical line must be an admitted known incident crossing.");
        if(policy.Line is { } landLine)
        {
            var e=world.PhysicalTopology.Edges[checked((int)landLine.Edge.FineStrategicEdgeId.Value-1)];
            if(e.IncidentCellIds.Any(n=>provider.Geography.Surface.SurfaceAt(n)!=FoundationFineSurfaceKind.Land))
                throw new InvalidOperationException("Electrical scenario supports land lines only.");
        }
        var installation=prior?.Installation??new FoundationElectricalInstallation(world.PhysicalTopology,taxes.Keys,policy.References);
        if(!CapitalProjects(installation).SequenceEqual(physical.Beginning.Treasury.SuefElectricalProjects))
            throw new InvalidOperationException("Electrical replay assets differ from canonical funded projects.");
        var owners=physical.Beginning.Workers.Workers.ToDictionary(w=>w.Id,w=>w.Owner);
        var demand=DemandFromCalendar(physical,policy);
        // Freeze the opening commissioned stock for this turn. Construction
        // completed now supplies electricity only from the next cycle.
        var close=installation.Close(demand,taxes,policy.MaxRounds,policy.MaxPairChecks);
        ulong availableWork=physical.Timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Other &&
                s.Node==policy.Node && owners[s.Worker]==policy.Owner)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro));
        ulong remaining=availableWork,funded=0UL;
        var treasury=physical.Ending.Treasury;
        bool CanFund(ulong money)=>treasury.IsInitialized && treasury.Get(policy.Owner).CashScaled-reservedGrowthScaled>=
            GlobalArenaMoneyScale.FromMoneyMicro(money);
        // No productive/travel/construction slice can be reused. The idle
        // pool is consumed once, generator before its optional line.
        if(remaining>0UL && installation.Fleet.Projects.Count==0 && CanFund(policy.Capital))
        {
            var next=installation.FundGenerator(treasury,policy.Owner,policy.Node,policy.Family,policy.Capital);
            installation=next.Installation;treasury=next.Treasury;funded=policy.Capital;
        }
        if(remaining>0UL && installation.Fleet.Projects.SingleOrDefault() is {IsActivated:false} p)
        {
            var work=installation.WorkGenerator(policy.Owner,p.Id,remaining);
            installation=work.Installation;remaining=work.UnusedWorkMicro;
            if(installation.Fleet.Projects.Single().Progress.IsComplete)
                installation=installation.ActivateGenerator(policy.Owner,p.Id);
        }
        if(remaining>0UL && installation.Fleet.Projects.SingleOrDefault() is {IsActivated:true} &&
            policy.Line is { } plan)
        {
            if(installation.LineProjects.Count==0 && CanFund(plan.Capital))
            {
                var next=installation.FundLine(treasury,policy.Owner,plan.Edge,plan.Capital,plan.Reference);
                installation=next.Installation;treasury=next.Treasury;funded=checked(funded+plan.Capital);
            }
            if(installation.LineProjects.SingleOrDefault() is {Activated:false})
            {
                var work=installation.WorkLine(policy.Owner,plan.Edge,remaining);
                installation=work.Installation;remaining=work.UnusedWorkMicro;
                if(installation.LineProjects.Single().Progress.IsComplete)
                    installation=installation.ActivateLine(policy.Owner,plan.Edge);
            }
        }
        return new(installation,close,policy.Owner,funded,availableWork-remaining);
    }
}
