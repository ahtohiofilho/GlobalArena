using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedCivilianHostTests
{
    [Fact]
    public void ConfiguredCivilianHostAcceptsOnlyCurrentHumanOrdersAndRotatesAi()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var ai=config.Roster.Civilizations.Where(o=>o!=config.Human).OrderBy(o=>o.Value).ToArray();
        var policies=ai.Select(o=>new SuefRecomposedDiscoveryRequest(o,2,0,BigInteger.Pow(10,100),
            SuefTileFinalistObjective.CashAndSurvivingCapital,4,EnableMigration:false,EnableGrowth:false,
            EnableConversion:true)).ToArray();
        var request=new SuefRecomposedCollectiveDiscoveryRequest(policies,4);
        var host=config.StartRecomposedCivilian(SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000,request);
        var opening=host.Current;
        var none=Array.Empty<SuefFounderStep>();
        Assert.True(opening.State.WorldBinding!.IsRecomposedSuefWorld);
        Assert.Equal(1UL,opening.State.Revision);
        Assert.Equal(config.Human,host.Human);
        Assert.Equal(config.Roster.Civilizations.Count,opening.State.Workers.Workers.Count);
        Assert.Throws<ArgumentException>(()=>new SuefRecomposedCivilianHost(opening,host.Human,
            request with {Owners=new[]{policies[0] with {Owner=host.Human}}}));
        var foreign=opening.State.Workers.Workers.First(w=>w.Owner!=host.Human);
        var origin=foreign.TacticalTileId!.Value;
        Assert.Throws<ArgumentException>(()=>host.Advance(opening.Hash,
            new[]{new SuefFounderStep(foreign.Owner,foreign.Id,origin,origin)}));
        Assert.Throws<ArgumentException>(()=>host.Advance(opening.Hash,
            new[]{new SuefFounderStep(host.Human,foreign.Id,origin,origin)}));
        Assert.Throws<ArgumentException>(()=>host.Advance(opening.Hash,none,
            growthOrders:new[]{new SuefGrowthPurchaseOrder(foreign.Owner,1UL)}));
        Assert.Same(opening,host.Current);

        var first=host.Advance(opening.Hash,none);
        Assert.Equal(ai[0],first.AssessedOwner);
        Assert.Same(first.Publication,host.Current);
        Assert.Equal(2UL,host.Current.State.Revision);
        Assert.Equal(opening.AdvanceWithCollectiveDiscovery(request,none).Publication.Hash,host.Current.Hash);
        Assert.Throws<InvalidOperationException>(()=>host.Advance(opening.Hash,none));
        Assert.Same(first.Publication,host.Current);

        var before=host.Current;
        var human=before.State.Workers.Workers.Single(w=>w.Owner==host.Human);
        var conversion=before.DiscoverConversionFinalists(host.Human,0).First();
        var orders=before.PrepareCollectiveConversion(host.Human,conversion);
        var manual=host.Advance(before.Hash,none,occupationOrders:orders);
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manual.Status);
        Assert.Null(manual.AssessedOwner);
        Assert.Equal(conversion.Commodity,host.Current.State.Workers.Workers.Single(w=>w.Id==human.Id).Commodity);
        Assert.Equal(before.Advance(none,occupationOrders:orders).Hash,host.Current.Hash);
        var next=host.Advance(host.Current.Hash,none);
        Assert.Equal(ai[1],next.AssessedOwner);
        Assert.Equal(4UL,host.Current.State.Revision);
        Assert.Equal(host.Current.State.Revision,host.Current.State.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(config.Roster.Civilizations.Count,host.Current.Close.Credits.Count);
        Assert.Equal(opening.State.WorldBinding,host.Current.State.WorldBinding);
        Console.WriteLine($"GA_FAULT_CIVILIAN_HOST revision={host.Current.State.Revision} first={first.AssessedOwner} next={next.AssessedOwner} manual={manual.Status}");
    }
}
