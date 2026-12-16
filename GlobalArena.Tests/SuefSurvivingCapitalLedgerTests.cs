using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSurvivingCapitalLedgerTests
{
    private static readonly CivilizationId Owner=new(1UL);
    private static readonly GoldbergParameters Fine=new(3,0);
    private static readonly PhysicalTacticalTileId Node=new(Fine,new StrategicCellId(1UL));
    private static readonly PhysicalTacticalEdgeId Edge=new(Fine,new StrategicEdgeId(1UL));
    private static readonly FoundationProductiveTarget Farm=new(Node,FoundationProductiveActivity.Agriculture);
    private static readonly SuefCapitalAssetKey Ground=new(Owner,null,Edge,null),
        BankA=new(Owner,null,Edge,new StrategicCellId(1UL)),
        BankB=new(Owner,null,Edge,new StrategicCellId(2UL)),
        Productive=new(Owner,Farm,null,null);
    private static Dictionary<SuefCapitalAssetKey,ulong> Stocks(params (SuefCapitalAssetKey Asset,ulong Money)[] rows)
        =>rows.ToDictionary(r=>r.Asset,r=>r.Money);

    [Fact]
    public void CommissionedStockExcludesPendingAndKeepsDistinctBankAndMineralIdentities()
    {
        var ground=new FoundationConstructionRuntimeState(new FoundationConstructionProject[]{
            new(1,Edge,Owner,100,1,1,true),
            new FoundationConstructionProject(2,Edge,Owner,40,1,1,true){SuefRiverBank=BankA.RiverBank},
            new FoundationConstructionProject(3,Edge,Owner,60,1,1,true){SuefRiverBank=BankB.RiverBank},
            new(4,Edge,Owner,200,10,0)});
        var refs=Enum.GetValues<FoundationProductiveActivity>().Select(a=>new FoundationProductiveReference(a,1))
            .Concat(Enum.GetValues<FoundationMineralId>().Select(m=>new FoundationProductiveReference(FoundationProductiveActivity.Mining,1,m)));
        var iron=new FoundationProductiveTarget(Node,FoundationProductiveActivity.Mining,FoundationMineralId.Iron);
        var copper=iron with {Mineral=FoundationMineralId.Copper};
        var productive=FoundationProductiveInfrastructureRuntimeState.CreateEmpty(refs)
            .Reserve(Farm,Owner,80,1).RecordWork(1,1).Activate(1)
            .Reserve(iron,Owner,20,1).RecordWork(2,1).Activate(2)
            .Reserve(copper,Owner,90,1);
        var stocks=SuefSurvivingCapitalLedger.Commissioned(ground,productive);
        Assert.Equal(5,stocks.Count);
        Assert.Equal(100UL,stocks[Ground]);
        Assert.Equal(40UL,stocks[BankA]);
        Assert.Equal(60UL,stocks[BankB]);
        Assert.Equal(80UL,stocks[Productive]);
        Assert.Equal(20UL,stocks[new(Owner,iron,null,null)]);
        Assert.False(stocks.ContainsKey(new(Owner,copper,null,null)));
    }

    [Fact]
    public void LossAffectsOnlyOpeningStockAndRebuildingAddsOrdinaryCommissionedCapital()
    {
        var empty=Stocks();
        var first=Stocks((Ground,100),(BankA,40));
        var ledger=SuefSurvivingCapitalLedger.Create(100).Advance(1,empty,first,Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        Assert.Empty(ledger.Entries);
        var second=Stocks((Ground,120),(BankA,40),(BankB,60));
        var damaged=ledger.Advance(2,first,second,new SuefSurvivingCapitalLedger.Loss[]{
            new(Ground,90,25),new(BankA,0,5)});
        Assert.Equal(30UL,damaged.Read(Ground,120).SurvivingMoneyMicro);
        Assert.Equal(90UL,damaged.Read(Ground,120).CumulativeLossMoneyMicro);
        Assert.Equal(new BigInteger(25),damaged.Read(Ground,120).ResidualNumerator);
        Assert.Equal(40UL,damaged.Read(BankA,40).SurvivingMoneyMicro);
        Assert.Equal(60UL,damaged.Read(BankB,60).SurvivingMoneyMicro);
        Assert.Equal(100UL,ledger.Read(Ground,100).SurvivingMoneyMicro);
        var third=Stocks((Ground,150),(BankA,40),(BankB,60));
        var rebuilt=damaged.Advance(3,second,third,new SuefSurvivingCapitalLedger.Loss[]{
            new(Ground,30,0),new(BankA,0,5),new(BankB,0,0)});
        Assert.Equal(30UL,rebuilt.Read(Ground,150).SurvivingMoneyMicro);
        Assert.Equal(120UL,rebuilt.Read(Ground,150).CumulativeLossMoneyMicro);
        Assert.Equal(BigInteger.Zero,rebuilt.Read(Ground,150).ResidualNumerator);
        Assert.Equal(2,rebuilt.Entries.Count);
        Assert.Equal(rebuilt.Entries.ToArray(),damaged.Advance(3,second,third,new SuefSurvivingCapitalLedger.Loss[]{
            new(BankB,0,0),new(BankA,0,5),new(Ground,30,0)}).Entries.ToArray());
    }

    [Fact]
    public void RejectsOverlossDuplicateMissingAndRetroactiveLoss()
    {
        var opening=Stocks((Ground,100));
        var closing=Stocks((Ground,150),(BankA,40));
        var ledger=SuefSurvivingCapitalLedger.Create(100).Advance(1,Stocks(),opening,Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(3,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{new(Ground,1,0)}));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{new(Ground,101,0)}));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{new(Ground,100,1)}));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{new(Ground,0,100)}));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{new(Ground,1,0),new(Ground,1,0)}));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{new(Ground,0,0),new(BankA,1,0)}));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,closing,Array.Empty<SuefSurvivingCapitalLedger.Loss>()));
        Assert.Throws<InvalidOperationException>(()=>ledger.Advance(2,opening,Stocks((Ground,99)),new SuefSurvivingCapitalLedger.Loss[]{new(Ground,0,0)}));
    }

    [Fact]
    public void AdditionalVerifiedLossPreservesCycleGrossNewStockAndOtherAssets()
    {
        var opening=Stocks((Ground,100),(Productive,20));
        var closing=Stocks((Ground,150),(Productive,20));
        var before=SuefSurvivingCapitalLedger.Create(100).Advance(1,Stocks(),opening,Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        var maintained=before.Advance(2,opening,closing,new SuefSurvivingCapitalLedger.Loss[]{
            new(Ground,10,7),new(Productive,0,9)});
        var damaged=maintained.ApplyAdditionalLoss(opening,new Dictionary<SuefCapitalAssetKey,ulong>{{Ground,90}});
        Assert.Equal(2UL,damaged.SourceCycle);
        Assert.Equal(100UL,damaged.Read(Ground,150).CumulativeLossMoneyMicro);
        Assert.Equal(50UL,damaged.Read(Ground,150).SurvivingMoneyMicro);
        Assert.Equal(BigInteger.Zero,damaged.Read(Ground,150).ResidualNumerator);
        Assert.Equal(maintained.Read(Productive,20),damaged.Read(Productive,20));
        Assert.Equal(140UL,maintained.Read(Ground,150).SurvivingMoneyMicro);
        Assert.Throws<InvalidOperationException>(()=>maintained.ApplyAdditionalLoss(opening,
            new Dictionary<SuefCapitalAssetKey,ulong>{{Ground,91}}));
        Assert.Throws<InvalidOperationException>(()=>maintained.ApplyAdditionalLoss(opening,
            new Dictionary<SuefCapitalAssetKey,ulong>{{BankA,1}}));
    }

    [Fact]
    public void DestroyedAssetRetainsHistoricalLossWithoutResidualOrFreeReconstruction()
    {
        var opening=Stocks((Productive,10));
        var ledger=SuefSurvivingCapitalLedger.Create(100).Advance(1,Stocks(),opening,Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        var destroyed=ledger.Advance(2,opening,opening,new SuefSurvivingCapitalLedger.Loss[]{new(Productive,10,0)});
        Assert.Equal(0UL,destroyed.Read(Productive,10).SurvivingMoneyMicro);
        Assert.Equal(10UL,destroyed.Read(Productive,10).CumulativeLossMoneyMicro);
        var stillDestroyed=destroyed.Advance(3,opening,opening,Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        Assert.Equal(destroyed.Entries.ToArray(),stillDestroyed.Entries.ToArray());
        var restored=stillDestroyed.Advance(4,opening,Stocks((Productive,17)),Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        Assert.Equal(7UL,restored.Read(Productive,17).SurvivingMoneyMicro);
        Assert.Equal(10UL,restored.Read(Productive,17).CumulativeLossMoneyMicro);
    }
}
