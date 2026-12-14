using System.Diagnostics;
using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

// Exploratory characterization, not an assertion of favorable balance.
// Two actual unchanged candidate games, one native advance per turn.
public sealed class SuefCandidateSeedCalibrationDiagnosticsTests
{
    private readonly ITestOutputHelper _output;
    public SuefCandidateSeedCalibrationDiagnosticsTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ObserveTwoCandidateSeedsThroughEightPassiveTurns()
    {
        foreach(ulong seed in new[]{20261013UL,20261014UL})
        {
            var config=SuefExperimentalStartup.Candidate(seed,48,7,1U); // historical J6B1 trajectory
            var setup=Stopwatch.StartNew();
            var game=config.Start();
            setup.Stop();
            var session=game.Session;
            session.MeasureTurnPhases=true;
            var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
            var genesis=session.Current;
            Assert.Equal(0UL,genesis.Revision);
            Assert.Equal(7,genesis.Workers.Workers.Count);
            _output.WriteLine(FormattableString.Invariant($"J6B1 WORLD seed={seed} physical=48 regional=8 owners={owners.Length} setup_ms={setup.Elapsed.TotalMilliseconds:F3}"));
            foreach(var owner in owners)
            {
                var w=Assert.Single(genesis.Workers.Workers,w=>w.Owner==owner);
                var tile=w.TacticalTileId!.Value;
                var terrain=game.Geography.Surface.TerrainAt(tile.FineStrategicCellId);
                var quote=session.CurrentProvider.PrimaryProduction!.Quote(tile,w.Occupation!.Value,w.Commodity).WholeTurnOutput;
                Assert.True(quote>0UL);
                _output.WriteLine($"J6B1 FOUNDER seed={seed} owner={owner.Value} tile={tile.FineStrategicCellId.Value} terrain={terrain} commodity={w.Commodity.Value} quote_micro={quote}");
            }
            for(ulong turn=1;turn<=8;turn++)
            {
                var before=session.Current;
                var watch=Stopwatch.StartNew();
                var receipt=game.Player.AdvanceWithReceipt();
                watch.Stop();
                var close=receipt.Publication;
                var state=close.State;
                Assert.Same(state,session.Current);
                Assert.Equal(turn,state.Revision);
                Assert.Equal((int)turn,session.Accepted.Count);
                var phase=session.LastTurnPhaseMetrics;
                Assert.NotNull(phase);
                _output.WriteLine(FormattableString.Invariant($"J6B1 TURN seed={seed} turn={turn} hash={close.Hash.HexDigest} host_ms={watch.Elapsed.TotalMilliseconds:F3} proposal_ms={phase!.Proposal?.Milliseconds:F3} verification_ms={phase.Verification.Milliseconds:F3} publication_ms={phase.Publication.Milliseconds:F3} allocated_proposal={phase.Proposal?.AllocatedBytes} allocated_verification={phase.Verification.AllocatedBytes} allocated_publication={phase.Publication.AllocatedBytes} lines={close.Witness.Lines.Count}"));
                foreach(var owner in owners)
                {
                    // Pure reporting over accepted publications; no new solve.
                    var report=SuefPlayerEconomicReport.Read(owner,session.Accepted);
                    var econ=report.History[^1];
                    Assert.Equal(turn,econ.Turn);
                    Assert.True(econ.MaintenanceSettled);
                    var cashBefore=before.Treasury.HasClosedEconomicCycle?before.Treasury.Get(owner).CashScaled:BigInteger.Zero;
                    Assert.Equal(cashBefore+econ.OperatingResultScaled-econ.InfrastructureDebitScaled-econ.GrowthDebitScaled,econ.CashScaled);
                    var account=state.PurchasedDemography.Get(owner);
                    // Cash-only affordability: not an assertion of eligible
                    // parents or native order admission.
                    var cashAffordable=config.Rules.Growth.QuoteBatchWithinBudget(account,1UL,
                        BigInteger.Max(BigInteger.Zero,econ.CashScaled)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro).HasValue;
                    var decision=receipt.Decisions.SingleOrDefault(d=>d.Owner==owner)?.Result;
                    var status=owner==config.Human?"human_passive":receipt.DeferredOwners.Contains(owner)?"deferred":
                        decision?.Assessment?.Evidence.ToString()??"not_assessed";
                    var workers=state.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
                    var oldWorkers=before.Workers.Workers.Where(w=>w.Owner==owner).ToDictionary(w=>w.Id);
                    var people=string.Join(";",workers.Select(w=>{
                        var prior=oldWorkers.TryGetValue(w.Id,out var old)?
                            before.HumanEfficiency!.ReadProductionEfficiency(old,before.Treasury.LastSettledEconomicCycleOrdinal).ToString():"new";
                        var next=state.HumanEfficiency!.ReadProductionEfficiency(w,state.Treasury.LastSettledEconomicCycleOrdinal);
                        return $"{w.Id.Value}:{w.TacticalTileId?.FineStrategicCellId.Value}:{w.Commodity.Value}:{w.Activity}:{prior}:{next}";
                    }));
                    var ownSales=close.Witness.Lines.Where(l=>l.Seller==owner).ToArray();
                    var foreignSales=ownSales.Where(l=>l.Buyer!=owner).ToArray();
                    var freight=ownSales.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled);
                    var foreignFreight=foreignSales.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled);
                    // Each tuple is a single commodity, never summed across goods.
                    var goods=string.Join(";",report.Commodities.Select(g=>
                        $"{g.Item.Value}:{g.ProducedMicro}:{g.DemandMicro}:{g.ReceivedMicro}:{g.MaintainedMicro}:{g.UnmetMicro}:{g.ExcessMicro}:{g.DomesticIntertileSoldMicro}:{g.ExportedMicro}:{g.ImportedMicro}"));
                    Assert.Equal(20,report.Commodities.Count);
                    _output.WriteLine($"J6B1 OWNER seed={seed} turn={turn} owner={owner.Value} pop={econ.Population} cash_scaled={econ.CashScaled} operating_scaled={econ.OperatingResultScaled} seller_net_scaled={econ.SellerNetScaled} tax_scaled={econ.RevenueTaxScaled} toll_scaled={econ.TollIncomeScaled} maintenance_scaled={econ.MaintenanceDebitScaled} growth_debit_scaled={econ.GrowthDebitScaled} investment_debit_scaled={econ.InfrastructureDebitScaled} commissioned_micro={econ.CommissionedCapitalMicro} surviving_micro={econ.SurvivingCapitalMicro} loss_micro={econ.CapitalLossMicro} purchases={account.PurchasedWorkers} cash_affordable_next={cashAffordable} ai={status} triggers={(uint)(decision?.Triggers??SuefAiGrowthTrigger.None)} preferred={decision?.Assessment?.Preferred?.Quote.Kind} migration_selected={decision?.SelectedMigration.HasValue??false} sales={ownSales.Length} exports={foreignSales.Length} freight_scaled={freight} export_freight_scaled={foreignFreight} people={people} goods={goods}");
                }
            }
            _output.WriteLine($"J6B1 COMPLETE seed={seed} accepted={session.Accepted.Count} passive_human=true");
        }
    }
}
