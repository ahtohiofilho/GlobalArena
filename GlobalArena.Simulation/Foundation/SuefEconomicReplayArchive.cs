using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Versioned laboratory economic replay archive. Keep the exact
/// prepared geography and explicit policy configuration external; verify
/// their identities even for zero-turn saves. Reconstruct all cash, observed
/// geography and sparse logistics history from commands and per-turn hashes,
/// never deserialize caller-selected balances or a prior checkpoint.
/// Single-writer use; not an authenticated, atomic or optimized game save.</summary>
internal static class SuefEconomicReplayArchive
{
    private static readonly byte[] Magic=Encoding.ASCII.GetBytes("GASUEFE1");
    internal const uint FormatVersion=24U; // authoritative purchased growth
    internal const uint QualifiedMilitaryOrdersFormatVersion=33U;
    internal const uint SpecializationFormatVersion=34U;
    internal const uint NamingFormatVersion=35U;
    private const int MaxRows=1_000_000;
    private const int MaxOpeningBytes=128*1024*1024;

    internal static byte[] PolicyDigest(SuefPhysicalCalendarPolicy time,SuefBoundNaturalLogistics provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy cycle,bool specializeTiles=false,bool tileProductivity=false)
    {
        if (time.EffortUnitsPerTurn==0U || !ReferenceEquals(settlement.Cargo,cycle.Cargo))
            throw new ArgumentException("Invalid replay policy.");
        cycle.RequireValid();
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        w.Write("GA-SUEF-ECONOMIC-POLICY-V24"); w.Write(time.EffortUnitsPerTurn);
        var p=provider.Policy; var o=p.Operating; var c=p.Construction;
        w.Write(o.LandBaseMicro); w.Write(o.ReliefMicro); w.Write(o.ClimateMicro);
        w.Write(o.DrainageMicro); w.Write(o.TransferMicro); w.Write(o.ProgressiveDrainage);
        w.Write(c.LandBaseCostMoneyMicro); w.Write(c.CoastBaseCostMoneyMicro);
        w.Write(c.SeaBaseCostMoneyMicro); w.Write(c.LandHeightSquaredCostMoneyMicro);
        w.Write(c.IncludeRiverConstructionWidth);
        void Sensitivity(FoundationLogisticsSensitivityReferences s)
        { w.Write(s.GroundMicro); w.Write(s.PortMicro); w.Write(s.RiverMicro); }
        w.Write(p.GroundCargo); w.Write(p.CoastCargo); w.Write(p.SeaRate);
        w.Write(p.ConstructionMoneyMicroPerWholeWork.HasValue);
        if (p.ConstructionMoneyMicroPerWholeWork.HasValue) w.Write(p.ConstructionMoneyMicroPerWholeWork.Value);
        w.Write(provider.PaidTerminalGrants.Count);
        foreach(var grant in provider.PaidTerminalGrants)
        { w.Write(grant.Owner.Value); w.Write(grant.Seller.Value); w.Write(grant.TariffMicroPerWholeCargoUnit); }
        w.Write(provider.PaidGroundGrants.Count);
        foreach(var grant in provider.PaidGroundGrants)
        { w.Write(grant.Owner.Value); w.Write(grant.Seller.Value); w.Write(grant.TariffMicroPerWholeCargoUnit); }
        w.Write(provider.AutomaticIdleAllocation);
        w.Write(provider.AutomaticLocalEvents);
        w.Write(provider.MarketEventThresholdBasisPoints.HasValue);
        if(provider.MarketEventThresholdBasisPoints is { } threshold) w.Write(threshold);
        w.Write(provider.AutomaticMigration is not null);
        if(provider.AutomaticMigration is { } migration)
        { w.Write(migration.Owner.Value); w.Write(migration.HorizonMicro); w.Write(migration.MinimumCashMoneyMicro); w.Write(migration.MaxCandidateChecks); }
        w.Write(provider.PurchasedGrowth is not null);
        if(provider.PurchasedGrowth is { } growth) w.Write(growth.InitialMoneyMicro);
        w.Write(provider.PrimaryProduction is not null);
        if(provider.PrimaryProduction is { } primary)
        {
            w.Write(primary.References.CropYieldMicro); w.Write(primary.References.WoodYieldMicro);
            w.Write(primary.References.StoneYieldMicro); w.Write(primary.Wood.Value); w.Write(primary.Stone.Value);
            w.Write(primary.Crops.Count);
            foreach(var crop in primary.Crops.OrderBy(p=>p.Key))
            { w.Write((byte)crop.Key); w.Write(crop.Value.Value); }
            w.Write(primary.Minerals is not null);
            if(primary.Minerals is { } minerals)
            { w.Write(minerals.BaseWholeTurnOutputMicro); w.Write(minerals.Digest); }
        }
        Sensitivity(p.Sensitivity); w.Write(p.RiverReferenceFlow);
        w.Write(p.RiverReferenceCargo); w.Write(p.SeaLearningCargo);
        Sensitivity(cycle.Sensitivity); w.Write(cycle.RiverReferenceFlowRaw);
        w.Write(cycle.RiverReferenceCargoMicro); w.Write(cycle.SeaLearningCargoMicro);
        w.Write(cycle.ReferenceAutonomyHalfEdges); w.Write((uint)cycle.AutonomyLaw);
        w.Write(cycle.PenaltyMicro); w.Write(cycle.CongestionRelaxation); w.Write(cycle.LearningRelaxation);
        w.Write(settlement.Cargo.CargoUnitCode);
        w.Write(settlement.Demand.Commodities.Count);
        foreach(var item in settlement.Demand.Commodities)
        {
            w.Write(item.Value);
            // Exact cargo factor per whole good, in the existing micro domain.
            w.Write(settlement.Cargo.CargoMicro(item,1_000_000UL));
            foreach(var profile in Enum.GetValues<FoundationPhysicalDemandProfile>())
                w.Write(settlement.Demand.IntensityMicroPerWorker(profile,item));
        }
        w.Write(settlement.TaxRates.Count);
        foreach(var tax in settlement.TaxRates)
        { w.Write(tax.Civilization.Value); w.Write(tax.GrossRevenueBasisPoints); }
        w.Write(settlement.MaxProducerPasses); w.Write(settlement.UseTemporalProgressiveDistribution);
        w.Write(settlement.RequireSafeProgressiveRoutes); w.Write(settlement.UseBoundedSafeProgressiveRoutes);
        w.Write(settlement.UseExperimentalLocalMarginalAllocation);
        // Append only for opt-in; historical policy digests remain exact.
        if(provider.InventoryDemand is { } inventory)
        {
            w.Write("GA-SUEF-INSTALLED-DEMAND-V1");
            w.Write(inventory.Coefficients.Count);
            foreach(var row in inventory.Coefficients)
            { w.Write((byte)row.Source); w.Write(row.Commodity.Value); w.Write(row.MicroGoodsPerWholeCapital); }
            w.Write(inventory.Transitions.Count);
            foreach(var row in inventory.Transitions)
            { w.Write((byte)row.Source); w.Write(row.Commodity.Value); w.Write(row.StartCapitalMoneyMicro);
              w.Write(row.EndCapitalMoneyMicro); w.Write(row.AdvancedMicroGoodsPerWholeCapital); }
        }
        if(provider.CapitalTrackingInertiaDenominator is { } denominator)
        {
            w.Write("GA-SUEF-CAPITAL-TRACKING-V1");
            w.Write(denominator);
        }
        if(provider.CapitalLossPreviewPolicy is { } loss)
        {
            w.Write("GA-SUEF-CAPITAL-LOSS-PREVIEW-V1");
            w.Write(loss.Inertia.Numerator); w.Write(loss.Inertia.Denominator);
            w.Write(loss.Weights.Count);
            foreach(var row in loss.Weights)
            { w.Write((byte)row.Source); w.Write(row.Item.Value); w.Write(row.Value); }
            if(loss.ApplyExperimentalLoss) w.Write("GA-SUEF-EXPERIMENTAL-MATERIAL-LOSS-V1");
        }
        if(provider.SettleExperimentalMaintenance) w.Write("GA-SUEF-EXPERIMENTAL-REALIZED-FINANCE-SIGNED-V2");
        if(provider.LocalNutritionAllocationBudget is { } localBudget)
        { w.Write("GA-SUEF-LOCAL-NUTRITION-ALLOCATION-V1"); w.Write(localBudget); }
        if(provider.TerritorialProduction is { } territorial)
        {
            w.Write("GA-SUEF-TERRITORIAL-PRODUCTION-V1");
            w.Write(territorial.CapacityMicro);
            w.Write(territorial.PhysicalParameters.M); w.Write(territorial.PhysicalParameters.N);
            foreach(uint i in Enumerable.Range(1,20).Select(i=>(uint)i))
            {
                var row=territorial.Policy.For(new CommodityId(i));
                w.Write(row.Item.Value); w.Write(row.ContributionMicro); w.Write(row.ExposureMicro);
            }
            if(territorial.AllocateNewborns)w.Write("GA-SUEF-NEWBORN-OCCUPATION-V1");
            if(territorial.AutomaticArrivalOwner is { } autoOwner)
            {
                w.Write("GA-SUEF-ARRIVAL-OCCUPATION-V1");w.Write(autoOwner.Value);
            }
        }
        if(provider.Electrical is { } electrical)electrical.WriteIdentity(w);
        if(provider.IndustrialWorkMoneyMicro is { } factoryRate)
        {w.Write("GA-SUEF-INDUSTRIAL-CONSTRUCTION-V1");w.Write(factoryRate);}
        if(provider.IndustrialMaintenance is { } industry)
        {
            w.Write("GA-SUEF-INDUSTRIAL-MAINTENANCE-V1");
            w.Write(industry.Coefficients.Count);
            foreach(var r in industry.Coefficients)
            {w.Write((uint)r.Family);w.Write(r.Item.Value);w.Write(r.MicroGoodsPerWholeCapital);}
        }
        provider.IndustrialEffects?.WriteIdentity(w);
        provider.MilitaryUnits?.WriteIdentity(w);
        // Extend only explicitly selected policies; zero retains the old stream.
        if(o.WetSoilMicro!=0UL){w.Write("GA-SUEF-WET-SOIL-01");w.Write(o.WetSoilMicro);}
        if(o.SampledCrossingRelief)w.Write("GA-SUEF-SAMPLED-CROSSING-01");
        if(provider.PrimaryProduction?.References.SampledLocalRelief==true)w.Write("GA-SUEF-SAMPLED-PRODUCTION-01");
        if(time.PhysicalGroundEffort)w.Write("GA-SUEF-PHYSICAL-WORKER-TRAVEL-01");
        if(p.FlowDependentCrossingEffort)w.Write("GA-SUEF-FLOW-DEPENDENT-CROSSING-EFFORT-01");
        if(p.RiverLoadCongestion){w.Write("GA-SUEF-RIVER-LOAD-CONGESTION-01");w.Write("GA-SUEF-SHARED-GROUND-LOAD-01");w.Write("GA-SUEF-SHARED-GROUND-FEEDBACK-01");w.Write("GA-SUEF-SHARED-GROUND-ADVANCE-01");w.Write("GA-SUEF-COASTAL-MOVEMENT-LOAD-01");w.Write("GA-SUEF-COASTAL-MOVEMENT-FEEDBACK-01");}
        if(p.RiverLoadCongestion&&provider.MilitaryUnits?.UnifiedTemporalMovement==true)
            w.Write("GA-SUEF-MILITARY-GROUND-CARRY-01");
        if(c.SampledLandRelief)w.Write("GA-SUEF-SAMPLED-LAND-CAPITAL-01");
        if(specializeTiles)w.Write("GA-SUEF-TILE-SPECIALIZATION-01");
        if(tileProductivity)w.Write("GA-SUEF-TILE-PRODUCTIVITY-03");
        w.Flush(); return SHA256.HashData(stream.ToArray());
    }

    internal static void Write(Stream destination,SuefConsecutiveEconomicSession session)
        =>Write(destination,session,commitNaming:true);

    // Explicit legacy fixture writer; all ordinary callers commit names.
    internal static void Write(Stream destination,SuefConsecutiveEconomicSession session,bool commitNaming)
    {
        ArgumentNullException.ThrowIfNull(destination); ArgumentNullException.ThrowIfNull(session);
        using var opening=new MemoryStream(); session.WriteOpening(opening);
        if (opening.Length>MaxOpeningBytes) throw new InvalidDataException("Opening archive too large.");
        var accepted=session.Accepted; RequireCount(accepted.Count);
        int total=0;
        foreach(var row in accepted)
        { total=checked(total+row.Witness.Commands.Count+row.Witness.Funding.Count+row.Witness.Construction.Count+row.Witness.ServiceOrders.Count+row.Witness.ActivityOrders.Count+row.Witness.ProductiveFunding.Count+row.Witness.ProductiveConstruction.Count+row.Witness.OccupationOrders.Count+row.Witness.GrowthOrders.Count+row.Witness.ElectricalFunding.Count+row.Witness.ElectricalWork.Count+row.Witness.IndustrialFunding.Count+row.Witness.IndustrialWork.Count+row.Witness.MilitaryPurchases.Count+row.Witness.MilitaryMoves.Count+row.Witness.MilitaryEngagements.Count+row.Witness.MilitaryHostility.Count+row.Witness.MilitaryInfrastructure.Count); RequireCount(total); }
        using var w=new BinaryWriter(destination,Encoding.UTF8,leaveOpen:true);
        bool manualEnergy=session.CurrentProvider.Electrical?.ManualOrders==true;
        bool industry=session.CurrentProvider.IndustrialWorkMoneyMicro.HasValue;
        bool military=session.CurrentProvider.MilitaryUnits is not null;
        bool militaryMovement=session.CurrentProvider.MilitaryUnits?.GroundEffortUnitsPerTurn.HasValue==true;
        bool militaryCombat=session.CurrentProvider.MilitaryUnits?.Combat is not null;
        bool diplomacy=session.CurrentProvider.MilitaryUnits?.Combat?.UseRuntimeDiplomacy==true;
        bool infrastructure=session.CurrentProvider.MilitaryUnits?.Combat?.InfrastructureDamageMicro.HasValue==true;
        bool qualified=accepted.Any(row=>row.Witness.MilitaryMoves.Any(o=>o.IsQualified));
        if(qualified&&!militaryMovement)throw new InvalidOperationException("Qualified orders require military movement.");
        uint orderVersion=qualified?QualifiedMilitaryOrdersFormatVersion:infrastructure?32U:diplomacy?31U:militaryCombat?30U:militaryMovement?29U:military?28U:industry?26U:manualEnergy?25U:FormatVersion;
        bool specialized=session.TileSpecialization is not null;
        w.Write(Magic);
        if(commitNaming)
        {
            w.Write(NamingFormatVersion);
            SuefNamingReplayCommitment.WriteVersions(w);
        }
        if(specialized)w.Write(SpecializationFormatVersion);
        w.Write(orderVersion); w.Write(session.PolicyDigest());
        w.Write(checked((int)opening.Length)); w.Write(opening.ToArray());
        if(specialized)w.Write(Convert.FromHexString(session.OpeningSpecializationDigest!));
        w.Write(accepted.Count);
        int index=0;
        foreach(var row in accepted)
        {
            w.Write(row.Witness.Commands.Count);
            foreach(var step in row.Witness.Commands)
            {
                w.Write(step.Owner.Value); w.Write(step.Worker.Value);
                w.Write(step.Origin.FineStrategicCellId.Value); w.Write(step.Target.FineStrategicCellId.Value);
            }
            w.Write(row.Witness.Funding.Count);
            foreach(var order in row.Witness.Funding)
            {
                w.Write(order.Investor.Value); w.Write(order.Edge.FineStrategicEdgeId.Value); w.Write(order.MoneyMicro);
                w.Write(order.RiverBank?.Value ?? 0UL);
            }
            w.Write(row.Witness.Construction.Count);
            foreach(var assignment in row.Witness.Construction)
            { w.Write(assignment.Worker.Value); w.Write(assignment.ProjectId); }
            w.Write(row.Witness.ServiceOrders.Count);
            foreach(var order in row.Witness.ServiceOrders)
            { w.Write((byte)order.Kind); w.Write(order.Owner.Value); w.Write(order.Seller.Value);
              w.Write(order.TariffMicroPerWholeCargoUnit); }
            w.Write(row.Witness.ActivityOrders.Count);
            foreach(var order in row.Witness.ActivityOrders)
            { w.Write(order.Owner.Value); w.Write(order.Worker.Value);
              w.Write(order.Node.FineStrategicCellId.Value); w.Write((uint)order.Activity); }
            w.Write(row.Witness.ProductiveFunding.Count);
            foreach(var order in row.Witness.ProductiveFunding)
            { w.Write(order.Investor.Value); w.Write(order.Target.Node.FineStrategicCellId.Value);
              w.Write((uint)order.Target.Activity); w.Write((uint)(order.Target.Mineral ?? 0)); w.Write(order.MoneyMicro); }
            w.Write(row.Witness.ProductiveConstruction.Count);
            foreach(var assignment in row.Witness.ProductiveConstruction)
            { w.Write(assignment.Worker.Value); w.Write(assignment.ProjectId); }
            w.Write(row.Witness.OccupationOrders.Count);
            foreach(var order in row.Witness.OccupationOrders)
            { w.Write(order.Owner.Value); w.Write(order.Worker.Value); w.Write(order.Node.FineStrategicCellId.Value);
              w.Write((uint)order.Occupation); w.Write(order.Commodity.Value); }
            w.Write(row.Witness.GrowthOrders.Count);
            foreach(var order in row.Witness.GrowthOrders) { w.Write(order.Owner.Value); w.Write(order.Quantity); }
            if(manualEnergy)SuefElectricalOrderEncoding.Write(w,row.Witness.ElectricalFunding,row.Witness.ElectricalWork);
            if(industry)SuefIndustrialOrderEncoding.Write(w,row.Witness.IndustrialFunding,row.Witness.IndustrialWork);
            if(military)SuefMilitaryUnitPolicy.WriteOrders(w,row.Witness.MilitaryPurchases);
            if(militaryMovement)SuefMilitaryUnitPolicy.WriteMoves(w,row.Witness.MilitaryMoves,qualified);
            if(militaryCombat)SuefMilitaryCombatPolicy.WriteOrders(w,row.Witness.MilitaryEngagements);
            if(diplomacy)SuefMilitaryCombatPolicy.WriteHostility(w,row.Witness.MilitaryHostility);
            if(infrastructure)SuefMilitaryInfrastructureDamage.WriteOrders(w,row.Witness.MilitaryInfrastructure);
            w.Write(row.Witness.ReassessActive);
            WriteHash(w,row.Hash);
            if(specialized)w.Write(Convert.FromHexString(session.SpecializationDigestAt(index)));
            index++;
        }
        WriteHash(w,new CanonicalWorldStateHasher().Compute(session.Current));
        if(specialized)w.Write(Convert.FromHexString(session.SpecializationDigest!));
        if(commitNaming)w.Write(SuefNamingReplayCommitment.ComputeNative(session));
    }

    internal static SuefConsecutiveEconomicSession Read(Stream source,SuefPreparedWorldGeography geography,
        SuefPhysicalCalendarPolicy time,SuefBoundNaturalLogistics provider,
        FoundationAuthoritativeEconomicSettlementPolicy settlement,SuefEconomicCyclePolicy cycle,
        WorldStateHash? expectedOpeningHash=null,bool specializeTiles=false,bool tileProductivity=false)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(geography);
        using var r=new BinaryReader(source,Encoding.UTF8,leaveOpen:true);
        try
        {
            bool manualEnergy=provider.Electrical?.ManualOrders==true;
            bool industry=provider.IndustrialWorkMoneyMicro.HasValue;
            bool military=provider.MilitaryUnits is not null;
            bool militaryMovement=provider.MilitaryUnits?.GroundEffortUnitsPerTurn.HasValue==true;
            bool militaryCombat=provider.MilitaryUnits?.Combat is not null;
            bool diplomacy=provider.MilitaryUnits?.Combat?.UseRuntimeDiplomacy==true;
            bool infrastructure=provider.MilitaryUnits?.Combat?.InfrastructureDamageMicro.HasValue==true;
            if(!Exact(r,Magic.Length).SequenceEqual(Magic))
                throw new InvalidDataException("Economic archive magic mismatch.");
            uint version=r.ReadUInt32();
            bool naming=version==NamingFormatVersion;
            if(naming)
            {
                SuefNamingReplayCommitment.RequireVersions(r);
                version=r.ReadUInt32();
            }
            bool specialized=version==SpecializationFormatVersion;
            if(specialized!=specializeTiles)
                throw new InvalidDataException("Economic archive specialization policy mismatch.");
            if(specialized)version=r.ReadUInt32();
            uint legacyVersion=infrastructure?32U:diplomacy?31U:militaryCombat?30U:militaryMovement?29U:military?28U:industry?26U:manualEnergy?25U:FormatVersion;
            bool qualified=version==QualifiedMilitaryOrdersFormatVersion;
            if ((qualified?!militaryMovement:version!=legacyVersion) ||
                !Exact(r,32).SequenceEqual(PolicyDigest(time,provider,settlement,cycle,specializeTiles,tileProductivity)))
                throw new InvalidDataException("Economic archive format or fixed policy mismatch.");
            int length=r.ReadInt32();
            if (length<=0 || length>MaxOpeningBytes) throw new InvalidDataException("Invalid opening archive size.");
            using var opening=new MemoryStream(Exact(r,length),writable:false);
            var initial=SuefExplorationReplayArchive.Read(opening,geography);
            if(expectedOpeningHash is { } expectedOpening &&
                new CanonicalWorldStateHasher().Compute(initial.Current)!=expectedOpening)
                throw new InvalidDataException("Economic archive does not match the configured game genesis.");
            // Validate exact provider geography even if there are no cycles.
            provider.Capture(initial);
            var result=new SuefConsecutiveEconomicSession(initial,time,provider,settlement,cycle,specializeTiles,tileProductivity);
            if(specialized&&!Exact(r,32).SequenceEqual(Convert.FromHexString(result.OpeningSpecializationDigest!)))
                throw new InvalidDataException("Economic archive opening specialization mismatch.");
            int count=r.ReadInt32(); RequireCount(count);
            int total=0;
            bool seenQualified=false;
            PhysicalTacticalTileId Tile(ulong id)=>new(geography.PhysicalIdentity.PhysicalParameters,new StrategicCellId(id));
            for(int i=0;i<count;i++)
            {
                int n=r.ReadInt32(); RequireCount(n); total=checked(total+n); RequireCount(total);
                var steps=new SuefFounderStep[n];
                for(int j=0;j<n;j++)
                    steps[j]=new(new CivilizationId(r.ReadUInt64()),new PhysicalWorkerId(r.ReadUInt64()),
                        Tile(r.ReadUInt64()),Tile(r.ReadUInt64()));
                int f=r.ReadInt32(); RequireCount(f); total=checked(total+f); RequireCount(total);
                var funding=new SuefEdgeFundingOrder[f];
                for(int j=0;j<f;j++)
                {
                    var investor=new CivilizationId(r.ReadUInt64());
                    var edge=new PhysicalTacticalEdgeId(geography.PhysicalIdentity.PhysicalParameters,new StrategicEdgeId(r.ReadUInt64()));
                    ulong money=r.ReadUInt64(),bank=r.ReadUInt64();
                    funding[j]=new(investor,edge,money) { RiverBank=bank==0UL?null:new StrategicCellId(bank) };
                }
                int a=r.ReadInt32(); RequireCount(a); total=checked(total+a); RequireCount(total);
                var assignments=new FoundationConstructionWorkerAssignment[a];
                for(int j=0;j<a;j++) assignments[j]=new(new PhysicalWorkerId(r.ReadUInt64()),r.ReadUInt64());
                int g=r.ReadInt32(); RequireCount(g); total=checked(total+g); RequireCount(total);
                var changes=new SuefPaidServiceOrder[g];
                for(int j=0;j<g;j++)
                {
                    var kind=(SuefPaidServiceKind)r.ReadByte();
                    changes[j]=new(new CivilizationId(r.ReadUInt64()),new CivilizationId(r.ReadUInt64()),kind,r.ReadUInt64());
                }
                int l=r.ReadInt32(); RequireCount(l); total=checked(total+l); RequireCount(total);
                var local=new SuefLocalActivityOrder[l];
                for(int j=0;j<l;j++) local[j]=new(new CivilizationId(r.ReadUInt64()),
                    new PhysicalWorkerId(r.ReadUInt64()),Tile(r.ReadUInt64()),(PhysicalWorkerActivity)r.ReadUInt32());
                int p=r.ReadInt32(); RequireCount(p); total=checked(total+p); RequireCount(total);
                var productive=new SuefProductiveFundingOrder[p];
                for(int j=0;j<p;j++)
                {
                    var investor=new CivilizationId(r.ReadUInt64()); var node=Tile(r.ReadUInt64());
                    var activity=(FoundationProductiveActivity)r.ReadUInt32(); uint mineral=r.ReadUInt32();
                    productive[j]=new(investor,new(node,activity,mineral==0U?null:(FoundationMineralId)mineral),r.ReadUInt64());
                }
                int b=r.ReadInt32(); RequireCount(b); total=checked(total+b); RequireCount(total);
                var productiveWork=new FoundationProductiveWorkerAssignment[b];
                for(int j=0;j<b;j++) productiveWork[j]=new(new PhysicalWorkerId(r.ReadUInt64()),r.ReadUInt64());
                int o=r.ReadInt32(); RequireCount(o); total=checked(total+o); RequireCount(total);
                var occupations=new SuefLocalOccupationOrder[o];
                for(int j=0;j<o;j++) occupations[j]=new(new CivilizationId(r.ReadUInt64()),new PhysicalWorkerId(r.ReadUInt64()),
                    Tile(r.ReadUInt64()),(PhysicalWorkerOccupation)r.ReadUInt32(),new CommodityId(r.ReadUInt32()));
                int growthCount=r.ReadInt32(); RequireCount(growthCount); total=checked(total+growthCount); RequireCount(total);
                var growthOrders=new SuefGrowthPurchaseOrder[growthCount];
                for(int j=0;j<growthCount;j++) growthOrders[j]=new(new CivilizationId(r.ReadUInt64()),r.ReadUInt64());
                var energyFunding=Array.Empty<SuefElectricalFundingOrder>();
                var energyWork=Array.Empty<SuefElectricalWorkOrder>();
                if(manualEnergy)
                    (energyFunding,energyWork)=SuefElectricalOrderEncoding.Read(r,geography.PhysicalIdentity.PhysicalParameters,
                        rowCount=>{RequireCount(rowCount);total=checked(total+rowCount);RequireCount(total);});
                var factoryFunding=Array.Empty<SuefIndustrialFundingOrder>();
                var factoryWork=Array.Empty<SuefIndustrialWorkOrder>();
                if(industry)(factoryFunding,factoryWork)=SuefIndustrialOrderEncoding.Read(r,geography.PhysicalIdentity.PhysicalParameters,
                    rowCount=>{RequireCount(rowCount);total=checked(total+rowCount);RequireCount(total);});
                var purchases=military?SuefMilitaryUnitPolicy.ReadOrders(r,geography.PhysicalIdentity.PhysicalParameters,
                    n=>{RequireCount(n);total=checked(total+n);RequireCount(total);}):Array.Empty<SuefMilitaryPurchaseOrder>();
                void CountMoves(int n){RequireCount(n);total=checked(total+n);RequireCount(total);}
                var unitMoves=qualified?SuefMilitaryUnitPolicy.ReadQualifiedMoves(r,geography.Surface.Source.World.PhysicalTopology,CountMoves):
                    militaryMovement?SuefMilitaryUnitPolicy.ReadMoves(r,geography.PhysicalIdentity.PhysicalParameters,CountMoves):
                    Array.Empty<SuefMilitaryMoveOrder>();
                seenQualified|=unitMoves.Any(o=>o.IsQualified);
                var engagements=militaryCombat?SuefMilitaryCombatPolicy.ReadOrders(r,
                    n=>{RequireCount(n);total=checked(total+n);RequireCount(total);}):Array.Empty<SuefMilitaryEngagementOrder>();
                var declarations=diplomacy?SuefMilitaryCombatPolicy.ReadHostility(r,
                    n=>{RequireCount(n);total=checked(total+n);RequireCount(total);}):Array.Empty<SuefMilitaryHostilityOrder>();
                var damage=infrastructure?SuefMilitaryInfrastructureDamage.ReadOrders(r,geography.PhysicalIdentity.PhysicalParameters,
                    n=>{RequireCount(n);total=checked(total+n);RequireCount(total);}):Array.Empty<SuefMilitaryInfrastructureOrder>();
                byte trigger=r.ReadByte();
                if(trigger>1) throw new InvalidDataException("Invalid active reassessment trigger.");
                var expected=ReadHash(r);
                if (result.Advance(steps,funding,assignments,changes,local,productive,productiveWork,occupations,trigger==1,growthOrders,energyFunding,energyWork,factoryFunding,factoryWork,purchases,unitMoves,engagements,declarations,damage).Hash!=expected)
                    throw new InvalidDataException("Economic archive turn hash mismatch.");
                if(specialized&&!Exact(r,32).SequenceEqual(Convert.FromHexString(result.SpecializationDigest!)))
                    throw new InvalidDataException("Economic archive turn specialization mismatch.");
            }
            if(qualified&&!seenQualified)throw new InvalidDataException("Noncanonical qualified archive without river orders.");
            if (new CanonicalWorldStateHasher().Compute(result.Current)!=ReadHash(r))
                throw new InvalidDataException("Economic archive final hash mismatch.");
            if(specialized&&!Exact(r,32).SequenceEqual(Convert.FromHexString(result.SpecializationDigest!)))
                throw new InvalidDataException("Economic archive final specialization mismatch.");
            if(naming&&!Exact(r,SuefNamingReplayCommitment.DigestLength)
                .SequenceEqual(SuefNamingReplayCommitment.ComputeNative(result)))
                throw new InvalidDataException("Economic archive naming commitment mismatch.");
            if(r.BaseStream.ReadByte()!=-1)throw new InvalidDataException("Economic archive trailing data mismatch.");
            return result;
        }
        catch(Exception ex) when (ex is EndOfStreamException or ArgumentException or InvalidOperationException or OverflowException)
        { throw new InvalidDataException("Invalid or truncated SUEF economic archive.",ex); }
    }

    private static void RequireCount(int count)
    { if(count<0 || count>MaxRows) throw new InvalidDataException("Economic archive row limit exceeded."); }
    private static byte[] Exact(BinaryReader r,int length)
    { var b=r.ReadBytes(length); if(b.Length!=length) throw new EndOfStreamException(); return b; }
    private static void WriteHash(BinaryWriter w,WorldStateHash hash)
    { w.Write(hash.FormatVersion); w.Write(Convert.FromHexString(hash.HexDigest)); }
    private static WorldStateHash ReadHash(BinaryReader r)=>new(r.ReadUInt32(),Convert.ToHexString(Exact(r,32)));
}
