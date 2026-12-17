using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefEdgeConquestTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL),C=new(3UL);
    private static PhysicalTacticalTileId Tile(ulong n)=>new(new GoldbergParameters(3,0),new StrategicCellId(n));

    [Fact]
    public void LandLinksRequireCompatibleAnchorsAndBanksUseOnlyTheirOwnAnchor()
    {
        var x=Tile(1);var y=Tile(2);
        var titles=new Dictionary<PhysicalTacticalTileId,CivilizationId>{{x,A}};
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy);
        var locals=new Dictionary<PhysicalTacticalTileId,CivilizationId[]>{{y,new[]{B}}};
        CivilizationId? Resolve(params PhysicalTacticalTileId[] anchors)=>SuefEdgeConquest.Recipient(B,anchors,titles,
            t=>locals.GetValueOrDefault(t,Array.Empty<CivilizationId>()),(t,owner)=>t==x && owner==A,diplomacy);
        Assert.Null(Resolve(x,y));
        Assert.Equal(A,Resolve(x)!.Value); // coast or occupied river bank
        Assert.Null(Resolve(y)); // opposite bank remains independent
        locals[y]=new[]{A,B};Assert.Null(Resolve(x,y));
        locals[y]=Array.Empty<CivilizationId>();Assert.Null(Resolve(x,y));
        locals[y]=new[]{A};Assert.Equal(A,Resolve(x,y)!.Value);
        titles[y]=C;Assert.Null(Resolve(x,y));
        titles[y]=A;Assert.Equal(A,Resolve(x,y)!.Value);
        Assert.Null(SuefEdgeConquest.Recipient(B,new[]{x,y},titles,t=>locals[t],(_,_)=>false,diplomacy));
        Assert.Null(SuefEdgeConquest.Recipient(B,new[]{x,y},titles,t=>locals[t],(_,_)=>true,BaselineDiplomacyRuntimeState.Empty));
        Assert.Null(Resolve());
    }

    [Fact]
    public void EdgeCapturePreservesIndependentBankLossesAndHistoricalDebits()
    {
        var edge=new PhysicalTacticalEdgeId(new GoldbergParameters(3,0),new StrategicEdgeId(1UL));
        var bank=new StrategicCellId(1UL);var opposite=new StrategicCellId(2UL);
        var original=new FoundationConstructionProject(1UL,edge,B,1000UL,100UL,100UL,true);
        var pending=new FoundationConstructionProject(2UL,edge,B,500UL,100UL,40UL);
        var shore=new FoundationConstructionProject(3UL,edge,B,1000UL,100UL,100UL,true){SuefRiverBank=bank};
        var other=new FoundationConstructionProject(4UL,edge,B,1000UL,100UL,100UL,true){SuefRiverBank=opposite};
        var roads=new FoundationConstructionRuntimeState(new[]{original,pending,shore,other});
        var keys=SuefSurvivingCapitalLedger.Commissioned(roads,FoundationProductiveInfrastructureRuntimeState.Uninitialized);
        var ledger=SuefSurvivingCapitalLedger.Create(new BigInteger(100UL))
            .Advance(1UL,keys,keys,keys.Select(p=>new SuefSurvivingCapitalLedger.Loss(p.Key,400UL,new BigInteger(17))));
        var transfers=new Dictionary<(PhysicalTacticalEdgeId,StrategicCellId?),CivilizationId>{{(edge,null),A},{(edge,bank),A}};
        var captured=roads.AfterConquest(transfers);
        var capital=ledger.AfterEdgeConquest(transfers);
        Assert.Equal(new[]{A,A,A,B},captured.Projects.Select(p=>p.Investor).ToArray());
        Assert.All(captured.Projects,p=>Assert.Equal(B,p.HistoricalInvestor));
        Assert.Equal(40UL,captured.Projects[1].CompletedWorkMicro);
        foreach(var p in keys)
        {
            var expected=p.Key.RiverBank==opposite?p.Key:p.Key with {Owner=A};
            Assert.Equal(ledger.Read(p.Key,p.Value) with {Asset=expected},capital.Read(expected,p.Value));
        }
        Assert.Equal(3,capital.Entries.Count);
        Assert.Equal(roads.Projects.ToArray(),captured.AfterConquest(
            new Dictionary<(PhysicalTacticalEdgeId,StrategicCellId?),CivilizationId>{{(edge,null),B},{(edge,bank),B}}).Projects.ToArray());
    }
}
