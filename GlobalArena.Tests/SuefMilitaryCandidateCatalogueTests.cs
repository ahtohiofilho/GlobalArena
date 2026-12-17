using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryCandidateCatalogueTests
{
    [Fact]
    public void CandidateRolesUseDistinctExistingCapabilitiesAndStableIdentity()
    {
        var policy=SuefMilitaryCandidateCatalogue.Create();
        Assert.Equal(Enum.GetValues<SuefMilitaryCandidateType>().Select(x=>(uint)x),policy.Definitions.Select(d=>d.Id));
        SuefMilitaryUnitDefinition Get(SuefMilitaryCandidateType type)=>policy.Definitions.Single(d=>d.Id==(uint)type);
        var infantry=Get(SuefMilitaryCandidateType.Infantry);
        var mounted=Get(SuefMilitaryCandidateType.Mounted);
        var artillery=Get(SuefMilitaryCandidateType.Artillery);
        var escort=Get(SuefMilitaryCandidateType.Escort);
        var ship=Get(SuefMilitaryCandidateType.SurfaceWarship);
        var scout=Get(SuefMilitaryCandidateType.Reconnaissance);
        Assert.True(mounted.TacticalProfile!.Mobility>infantry.TacticalProfile!.Mobility);
        Assert.True(artillery.TacticalProfile!.Range>infantry.TacticalProfile.Range);
        Assert.True(ship.TacticalProfile!.Attack>escort.TacticalProfile!.Attack);
        Assert.True(escort.TacticalProfile.CanTargetDomain(Get(SuefMilitaryCandidateType.Submarine).TacticalProfile!));
        Assert.False(ship.TacticalProfile.CanTargetDomain(Get(SuefMilitaryCandidateType.Submarine).TacticalProfile!));
        Assert.Equal(0U,scout.TacticalProfile!.Attack);
        Assert.Contains(scout.Id,policy.Detection!.SubmergedDetectorTypes);
        Assert.Equal(4,policy.Definitions.Select(d=>d.TacticalProfile!.Domain).Distinct().Count());
        Assert.All(policy.Definitions,d=>Assert.All(d.Needs,n=>Assert.InRange(n.Item.Value,1U,20U)));
        Assert.True(policy.RetainTemporaryTransport && policy.MilitaryExploration && policy.Supply is not null);
        Assert.True(policy.Environment!.ContinuousGroundCapital);
        Assert.True(policy.UnifiedTemporalMovement);
        Assert.True(policy.SingleCombatTarget);
        Assert.True(policy.PersistentConquest);
        Assert.True(policy.CaptureWorkers);
        Assert.True(policy.CaptureIndustry);
        Assert.True(policy.CaptureProductive);
        Assert.True(policy.CaptureGenerators);
        Assert.True(policy.CaptureEdges);
        Assert.True(policy.TerritorialTitles);
        Assert.True(policy.HostileBorderAccess);
        Assert.True(policy.SharedIndustrialThroughput);
        Assert.True(policy.Supply!.NativeProcurement);
        Assert.True(policy.Supply.LastLegWork);
        Assert.True(policy.Supply.SettleSeaFreight);
        Assert.True(policy.Supply.SharedSeaHistory);
        Assert.True(policy.Supply.TemporalSupply);
        Assert.Equal(WarfareRuntimeState.UnboundedFriendlyCapacity,policy.GroundCapacity);
        byte[] Identity(SuefMilitaryUnitPolicy p)
        {
            using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
            p.WriteIdentity(writer);return stream.ToArray();
        }
        Assert.Equal(Identity(policy),Identity(SuefMilitaryCandidateCatalogue.Create()));
    }

    [Fact]
    public void MilitaryStartupIsExplicitAndUsesTheExistingNewGameContracts()
    {
        var old=SuefExperimentalStartup.ElectricalCandidate(20261013UL,48,2);
        var config=SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,2);
        Assert.Null(old.Rules.MilitaryUnits);
        Assert.NotNull(config.Rules.MilitaryUnits);
        Assert.True(SuefIndustrialFamilies.Military.All(config.Rules.IndustrialMaintenance!.Supports));
        Assert.Equal(old.World,config.World);
        var game=config.Start();
        Assert.Empty(game.Session.Current.Warfare.Units);
        Assert.Same(config.Rules.MilitaryUnits,game.Session.CurrentProvider.MilitaryUnits);
        var first=game.Session.Advance(Array.Empty<SuefFounderStep>());
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,game.Session);archive.Position=0;
        var restored=config.RestoreAcceptedPrepared(archive,game.Geography);
        Assert.Equal(first.Hash,restored.Session.LatestAccepted!.Hash);
        Assert.Empty(restored.Session.Current.Warfare.Units);
    }
}
