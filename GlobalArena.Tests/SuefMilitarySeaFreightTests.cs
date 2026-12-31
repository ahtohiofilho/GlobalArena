using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitarySeaFreightTests
{
    [Fact]
    public void NativeMaritimeRateChargesDepartureAndOnlySubsequentSeaEdges()
    {
        const ulong departure=1000UL,sea=100UL,autonomy=10UL;
        var law=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
        var capability=FoundationMaritimeAutonomyPreview.CapabilityScale;
        Assert.Equal(2UL*departure,SuefMilitarySeaFreight.RateHalfMicro(departure,sea,1U,autonomy,capability,law));
        Assert.Equal(2UL*departure+FoundationMaritimeAutonomyPreview.Quote(sea,4UL,autonomy,capability,law),
            SuefMilitarySeaFreight.RateHalfMicro(departure,sea,3U,autonomy,capability,law));
        Assert.Equal((BigInteger)200UL*300UL*5000U,SuefMilitarySeaFreight.Burden(200UL,300UL));
        Assert.Throws<ArgumentException>(()=>SuefMilitarySeaFreight.RateHalfMicro(departure,sea,0U,autonomy,capability,law));
    }

    [Fact]
    public void CurrentRemoteFreightUsesTheSameSingleCapitalMultiplierAsCommercialSeaFreight()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,2).WithCurrentMaritimeLaw();
        var law=config.Rules.Cycle.AutonomyLaw;
        Assert.Equal(FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly,law);
        const ulong sea=100_000UL,autonomy=4UL,distance=20UL,departure=250_000UL;
        ulong capability=4UL*FoundationMaritimeAutonomyPreview.CapabilityScale;
        ulong commercial=FoundationMaritimeAutonomyPreview.Quote(sea,distance,autonomy,capability,law);
        Assert.Equal(3_000_000UL,commercial);
        Assert.Equal(2UL*departure+commercial,
            SuefMilitarySeaFreight.RateHalfMicro(departure,sea,11U,autonomy,capability,law));
    }

    [Fact]
    public void SeaPathIsValueEqualAndUsesNativeUndirectedMemoryKeys()
    {
        PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
        var path=new SuefMilitarySupplyPolicy.SeaPath(new[]{Tile(3),Tile(2),Tile(4)});
        Assert.Equal(path,new SuefMilitarySupplyPolicy.SeaPath(new[]{Tile(3),Tile(2),Tile(4)}));
        Assert.Equal(new[]{new FoundationUseConsolidationKey(FoundationUseConsolidationKind.OpenSeaEdge,2,3),
            new FoundationUseConsolidationKey(FoundationUseConsolidationKind.OpenSeaEdge,2,4)},
            SuefMilitarySeaFreight.SeaKeys(path).ToArray());
        Assert.Throws<ArgumentException>(()=>new SuefMilitarySupplyPolicy.SeaPath(new[]{Tile(3),Tile(3)}));
        Assert.Throws<ArgumentException>(()=>SuefMilitarySupplyPolicy.Native(sharedSeaHistory:true));
    }

    [Fact]
    public void OnlyActualMaintainedProportionalGoodsAreCosted()
    {
        var asset=new SuefRealizedMaintenance.Asset(new CivilizationId(1UL),
            new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL)),
            new CommodityId(3U),null,null,null,null,100UL,MilitaryUnit:new MilitaryUnitId(1UL));
        var share=new SuefRealizedMaintenance.Share(asset,10UL,600,400,0);
        Assert.Equal(60UL,SuefMilitarySeaFreight.ReceivedGoods(100UL,share));
        Assert.Equal(15UL,SuefMilitarySeaFreight.ReceivedGoods(25UL,share));
        Assert.Equal(0UL,SuefMilitarySeaFreight.ReceivedGoods(100UL,share with {MaintainedNumerator=0}));
        Assert.Throws<InvalidOperationException>(()=>SuefMilitarySeaFreight.ReceivedGoods(101UL,share));
        Assert.False(SuefMilitarySupplyPolicy.Native(lastLegWork:true).SettleSeaFreight);
        Assert.Throws<ArgumentException>(()=>SuefMilitarySupplyPolicy.Native(settleSeaFreight:true));
    }
}