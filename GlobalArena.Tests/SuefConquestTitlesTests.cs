using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefConquestTitlesTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL),C=new(3UL);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static MilitaryUnitRuntimeState Unit(ulong id,CivilizationId owner,ulong tile,ulong integrity=1_000_000UL)
        =>new(new MilitaryUnitId(id),owner,new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=Tile(tile),AcquisitionMoneyMicro=1UL,IntegrityMicro=integrity};

    [Fact]
    public void HostileClosingLandOccupationPersistsAndCanBeRecaptured()
    {
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy)
            .WithRelation(B,C,BaselineDiplomacyRelationKind.Enemy);
        var a=Unit(1,A,1);var b=Unit(2,B,1);var c=Unit(3,C,1);
        IReadOnlyList<SuefConquestTitle> Resolve(IReadOnlyList<SuefConquestTitle> prior,params MilitaryUnitRuntimeState[] units)
            =>SuefConquestTitles.Resolve(prior,units,diplomacy,t=>t==Tile(1),_=>new[]{B});
        var empty=Array.Empty<SuefConquestTitle>();
        Assert.Empty(Resolve(empty));
        Assert.Empty(Resolve(empty,Unit(1,A,2)));
        Assert.Empty(Resolve(empty,Unit(1,A,1,0UL)));
        var conquered=Resolve(empty,a);
        Assert.Equal(new SuefConquestTitle(Tile(1),A),Assert.Single(conquered));
        Assert.Equal(conquered.ToArray(),Resolve(conquered).ToArray());
        // C is hostile to the historical economic owner, but neutral
        // towards the current title holder; it cannot usurp the title.
        Assert.Equal(conquered.ToArray(),Resolve(conquered,c).ToArray());
        var recaptured=Resolve(conquered,b);
        Assert.Equal(new SuefConquestTitle(Tile(1),B),Assert.Single(recaptured));
        Assert.Equal(recaptured.ToArray(),Resolve(recaptured).ToArray());
        Assert.Empty(SuefConquestTitles.Resolve(empty,new[]{a},BaselineDiplomacyRuntimeState.Empty,_=>true,_=>new[]{B}));
        Assert.Empty(SuefConquestTitles.Resolve(empty,new[]{a},diplomacy,_=>true,_=>Array.Empty<CivilizationId>()));
    }

    [Fact]
    public void TerritorialTitleFollowsCompletedLandArrivalWithoutClosingGarrison()
    {
        var diplomacy=BaselineDiplomacyRuntimeState.Empty.WithRelation(A,B,BaselineDiplomacyRelationKind.Enemy)
            .WithRelation(B,C,BaselineDiplomacyRelationKind.Enemy);
        var civilian=new[]{new SuefConquestTitle(Tile(1),B),new SuefConquestTitle(Tile(2),C)};
        var arrivals=new[]{new SuefConquestTitle(Tile(1),A),new SuefConquestTitle(Tile(2),A),
            new SuefConquestTitle(Tile(3),A),new SuefConquestTitle(Tile(4),A)};
        var titles=SuefConquestTitles.ResolveTerritory(Array.Empty<SuefConquestTitle>(),civilian,arrivals,
            Array.Empty<MilitaryUnitRuntimeState>(),diplomacy,t=>t!=Tile(4),_=>Array.Empty<CivilizationId>());
        Assert.Equal(new[]{new SuefConquestTitle(Tile(1),A),new SuefConquestTitle(Tile(2),C),
            new SuefConquestTitle(Tile(3),A)},titles.ToArray());
        var recaptured=SuefConquestTitles.ResolveTerritory(titles,Array.Empty<SuefConquestTitle>(),
            new[]{new SuefConquestTitle(Tile(1),B),new SuefConquestTitle(Tile(1),A)},
            Array.Empty<MilitaryUnitRuntimeState>(),diplomacy,_=>true,_=>Array.Empty<CivilizationId>());
        Assert.Equal(titles.ToArray(),recaptured.ToArray());
        var neutral=SuefConquestTitles.ResolveTerritory(titles,new[]{new SuefConquestTitle(Tile(1),C)},
            Array.Empty<SuefConquestTitle>(),new[]{Unit(1,C,1)},diplomacy,_=>true,_=>Array.Empty<CivilizationId>());
        Assert.Equal(titles.ToArray(),neutral.ToArray());
    }

    [Fact]
    public void TitlesAreCanonicalAndSurviveUnitReplacement()
    {
        var a=Unit(1,A,1);
        var first=new SuefConquestTitle(Tile(1),A);
        var second=new SuefConquestTitle(Tile(2),B);
        var warfare=new WarfareRuntimeState(new[]{a},new[]{second,first});
        Assert.Equal(new[]{first,second},warfare.ConquestTitles.ToArray());
        var withdrawn=warfare.WithUnits(new[]{a.WithVerifiedPosition(Tile(3),a.StrategicCellId)});
        Assert.Equal(warfare.ConquestTitles.ToArray(),withdrawn.ConquestTitles.ToArray());
        Assert.Throws<ArgumentException>(()=>new WarfareRuntimeState(new[]{a},new[]{first,first with {Owner=B}}));
    }
}
