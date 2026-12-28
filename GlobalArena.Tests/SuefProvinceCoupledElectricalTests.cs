using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceCoupledElectricalTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnGridUsesOpeningCapitalAndSeparatesFuelFromMaterialLoss(bool upkeep)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        // Same explicit small reference fixtures as native energy tests.
        // Not new balance constants for gameplay.
        ulong capital=upkeep?4UL:1UL;
        ulong workRate=2UL*capital;
        var electrical=new SuefElectricalPolicy(world.Topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,workRate)),
            new FoundationElectricalLineReference(1UL,1000UL,workRate,950_000U),1000UL,4,128L,true);
        var coal=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Coal);
        var uranium=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Uranium);
        var fuel=new SuefElectricalFuelPolicy(new[]{
            new SuefElectricalFuelReference(FoundationGeneratorFamily.Thermal,coal,1_000_000UL),
            new SuefElectricalFuelReference(FoundationGeneratorFamily.Nuclear,uranium,1_000_000UL)});
        var material=upkeep?new SuefElectricalMaintenancePolicy(uranium,1_000_000UL,new(1UL,2UL)):null;
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true,electricalProductivityBonusMicro:500_000U,
            electricalFuel:fuel,dryCoolingFactorMicro:500_000U,electricalMaintenance:material);
        var clock=rules.Time with {EffortUnitsPerTurn=uint.MaxValue};
        var policy=rules.Cycle with {ExactCivilianMarket=true};
        var first=SuefProvinceStationaryPublication.Publish(source,clock,provider,rules.Settlement,policy,4096);
        var owner=config.Human;
        var worker=first.State.Workers.Workers.Single(w=>w.Owner==owner);
        var node=worker.TacticalTileId!.Value;
        var crossing=first.Fork().KnownLand(owner).Crossings.Where(c=>c.A==node||c.B==node)
            .Where(c=>provider.Primary.Crops.Values.Any(item=>provider.Primary.Quote(
                c.A==node?c.B:c.A,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput>0UL))
            .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First();
        var edge=crossing.Edge;
        var target=crossing.A==node?crossing.B:crossing.A;
        Assert.Empty(first.Electrical!.Close.Balance.Supply);
        var player=new SuefProvincePlayerSession(first,owner);
        var priorView=player.Read();
        var choice=Assert.Single(player.ElectricalChoices(worker.Id),c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
        player.ValidateElectricalConstruction(first.Hash,worker.Id,choice,capital);
        Assert.Same(priorView,player.Read());
        var solarOnly=first.Advance(electricalFunding:new[]{new SuefElectricalFundingOrder(owner,node,null,FoundationGeneratorFamily.Solar,capital)},
            electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,1UL,null)});
        Assert.Equal(solarOnly.Hash,player.SubmitElectricalConstruction(first.Hash,worker.Id,choice,capital).OpeningHash);
        var built=first.Advance(electricalFunding:new SuefElectricalFundingOrder[]{
            new(owner,node,null,FoundationGeneratorFamily.Solar,capital),
            new(owner,null,edge,null,capital)},
            electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,1UL,null)});
        Assert.Empty(built.Electrical!.Close.Balance.Supply);
        Assert.True(built.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==1UL).Activated);
        Assert.False(built.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==0UL).Activated);
        Assert.Empty(MaterialShares(built));
        VerifyFinance(first,built,owner,2UL*capital);
        var line=built.Advance(electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,null,edge)});
        Assert.Equal(line.Hash,built.Advance(electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,null,edge)}).Hash);
        Assert.Empty(line.Electrical!.Close.Balance.Lines);
        Assert.NotEmpty(line.Electrical.Close.Sales);
        Assert.All(line.State.Treasury.SuefElectricalProjects,p=>Assert.True(p.Activated));
        Assert.Equal(0UL,line.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==0UL).LostMoneyMicro);
        ulong nominal=capital*1000UL*(ulong)world.NaturalEnergy.At(node).SolarMicro/1_000_000UL;
        Assert.Equal(nominal,Assert.Single(line.Electrical.Close.Balance.Supply).Supply.AvailableMicro);
        VerifyFinance(built,line,owner,0UL);
        var move=new SuefFounderStep(owner,worker.Id,node,target);
        var moved=line.Advance(new[]{move});
        Assert.Equal(moved.Hash,line.Advance(new[]{move}).Hash);
        var mover=new SuefProvincePlayerSession(line,owner);
        Assert.Contains(target,mover.MoveChoices(worker.Id));
        Assert.Equal(moved.Hash,mover.Submit(line.Hash,new[]{move}).OpeningHash);
        Assert.Equal(target,moved.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
        var grid=moved.Electrical!.Close;
        var plant=line.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==1UL);
        Assert.Equal(nominal*plant.SurvivingMoneyMicro/capital,Assert.Single(grid.Balance.Supply).Supply.AvailableMicro);
        Assert.True(Assert.Single(grid.Balance.Lines).UsedMicro>0UL);
        Assert.True(grid.Balance.LossMicro>0);
        Assert.Equal(grid.Balance.InjectedMicro,grid.Balance.DeliveredMicro+grid.Balance.LossMicro);
        VerifyFinance(line,moved,owner,0UL);
        if(upkeep)
        {
            // The native upkeep policy evaluates actual rational shares,
            // not installed demand or a synthetic quantity of uranium.
            Assert.NotEmpty(MaterialShares(moved));
            var expected=material!.Close(line.State.Treasury,line.State.Treasury,moved.Consequences.Consumption.Maintenance!);
            Assert.Equal(expected,moved.State.Treasury.SuefElectricalProjects.ToArray());
            Assert.Contains(moved.State.Treasury.SuefElectricalProjects,p=>p.LostMoneyMicro>0UL||!p.LossResidual.IsZero);
        }
        else
        {
            // Build a real thermal generator. Coal is demanded only after
            // commissioning; the first operational turn has no prior fuel.
            var thermal=moved.Advance(electricalFunding:new[]{new SuefElectricalFundingOrder(owner,target,null,FoundationGeneratorFamily.Thermal,1UL)},
                electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,2UL,null)});
            Assert.Empty(FuelShares(thermal));
            Assert.DoesNotContain(thermal.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==target);
            VerifyFinance(moved,thermal,owner,1UL);
            var cold=thermal.Advance();
            Assert.Equal(0UL,Assert.Single(cold.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==target).Supply.AvailableMicro);
            var received=Assert.Single(FuelShares(cold));
            Assert.Equal(coal,received.Asset.Item);
            Assert.Equal(1000UL,received.Asset.DemandMicro);
            Assert.Equal((BigInteger)received.Asset.DemandMicro*received.Denominator,received.MaintainedNumerator+received.UnmetNumerator);
            var next=cold.Advance();
            Assert.Equal(next.Hash,cold.Advance().Hash);
            ulong cooled=1000UL*provider.ElectricalCooling!.Factor(target)/1_000_000UL;
            var expected=cooled*received.MaintainedNumerator/((BigInteger)received.Denominator*received.Asset.DemandMicro);
            Assert.Equal(expected,new BigInteger(Assert.Single(next.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==target).Supply.AvailableMicro));
            Assert.All(next.State.Treasury.SuefElectricalProjects,p=>Assert.Equal(0UL,p.LostMoneyMicro));
            VerifyFinance(thermal,cold,owner,0UL);
            VerifyFinance(cold,next,owner,0UL);
            Console.WriteLine($"GA_PROVINCE_ECON07F5_FUEL prior_received={received.MaintainedNumerator}/{received.Denominator} available={expected} capital_loss=0 replay=true");
        }
        Assert.Equal(first.Hash,new CanonicalWorldStateHasher().Compute(first.State));
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_PROVINCE_ECON07F5_GRID upkeep={upkeep} injected={grid.Balance.InjectedMicro} delivered={grid.Balance.DeliveredMicro} loss={grid.Balance.LossMicro} own_cash=true replay=true");
    }

    private static SuefRealizedMaintenance.Share[] FuelShares(SuefProvinceStationaryPublication p)
        =>p.Consequences.Consumption.Maintenance!.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.FuelGeneratorId.HasValue).ToArray();
    private static SuefRealizedMaintenance.Share[] MaterialShares(SuefProvinceStationaryPublication p)
        =>p.Consequences.Consumption.Maintenance!.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.ElectricalCapital.HasValue).ToArray();

    private static void VerifyFinance(SuefProvinceStationaryPublication before,SuefProvinceStationaryPublication after,
        CivilizationId investor,ulong funding)
    {
        var grid=after.Electrical!.Close;
        Assert.Equal(BigInteger.Zero,grid.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled));
        foreach(var f in after.Consequences.Sustainability!.Finances)
        {
            var prior=before.State.Treasury.Get(f.Owner);
            var account=after.State.Treasury.Get(f.Owner);
            var power=grid.Finances.Single(q=>q.Owner==f.Owner);
            var goods=after.Finance.Treasuries.Where(t=>t.Owner==f.Owner).Aggregate(BigInteger.Zero,(sum,t)=>sum+t.TotalScaled);
            var material=after.Consequences.Consumption.Maintenance!.Buckets.Where(b=>b.Owner==f.Owner)
                .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
            var debit=f.Owner==investor?GlobalArenaMoneyScale.FromMoneyMicro(funding):BigInteger.Zero;
            Assert.Equal(goods+power.CreditScaled,after.Consequences.Credits[f.Owner]);
            Assert.Equal(material+power.BurdenScaled,f.BurdenScaled);
            Assert.Equal(prior.CashScaled+goods+power.CreditScaled-debit-f.BurdenScaled,account.CashScaled);
            Assert.Equal(f.NetBalanceScaled,account.CashScaled);
            Assert.Equal(prior.TotalInfrastructureInvestmentScaled+debit,account.TotalInfrastructureInvestmentScaled);
            Assert.Equal(prior.TotalSuefMaintenanceDebitsScaled+f.BurdenScaled,account.TotalSuefMaintenanceDebitsScaled);
        }
        Assert.Equal(after.Hash,new CanonicalWorldStateHasher().Compute(after.Fork().Current));
    }
}
