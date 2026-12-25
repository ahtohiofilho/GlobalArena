using GlobalArena.Simulation.Foundation;
using System.Text;

namespace GlobalArena.Tests;

public sealed class SuefPersonalNameCatalogueTests
{
    [Fact]
    public void CanonicalMatricesHaveStableKeysAndNoImplicitFallback()
    {
        var matrices=SuefPersonalNameCatalogue.Matrices;
        Assert.Equal(new[]{"English","Chinese","Spanish","German","Arabic","Japanese","Russian",
            "MalayIndonesian","Portuguese","French","Turkish","Italian","Korean","Dutch","Polish",
            "Thai","Persian","Vietnamese","Punjabi","Bengali"},matrices.Select(m=>m.ToString()).ToArray());
        Assert.Equal(Enumerable.Range(1,20).ToArray(),matrices.Select(m=>(int)m).ToArray());
        foreach(var matrix in matrices)
        {
            bool exists=SuefPersonalNameCatalogue.TryGet(matrix,out var lexicon);
            Assert.Equal(matrix==SuefLinguisticMatrix.English,exists);
            if(!exists)Assert.Null(lexicon);
        }
        Assert.False(SuefPersonalNameCatalogue.TryGet((SuefLinguisticMatrix)0,out _));
    }

    [Fact]
    public void EnglishPilotHasCompleteDistinctLexicalPools()
    {
        Assert.True(SuefPersonalNameCatalogue.TryGet(SuefLinguisticMatrix.English,out var pilot));
        var lexicon=pilot!;
        Assert.Equal(SuefLinguisticMatrix.English,lexicon.Matrix);
        Assert.Equal(50,lexicon.Masculine.Count);
        Assert.Equal(50,lexicon.Feminine.Count);
        Assert.Equal(100,lexicon.FamilyNames.Count);
        foreach(var pool in new[]{lexicon.Masculine,lexicon.Feminine,lexicon.FamilyNames})
        {
            Assert.Equal(pool.Count,pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(pool,s=>Assert.True(s.IsNormalized(NormalizationForm.FormC)));
        }
        Assert.Contains("Robert",lexicon.Masculine);
        Assert.Contains("Mary",lexicon.Feminine);
        Assert.Contains("Smith",lexicon.FamilyNames);
        Assert.Equal(10_000,(lexicon.Masculine.Count+lexicon.Feminine.Count)*lexicon.FamilyNames.Count);
    }

    [Fact]
    public void ValidationRejectsIncompleteDuplicatedAndNoncanonicalInventories()
    {
        Assert.True(SuefPersonalNameCatalogue.TryGet(SuefLinguisticMatrix.English,out var pilot));
        var valid=pilot!;
        SuefPersonalNameLexicon Build(IEnumerable<string> names)=>new(valid.Matrix,names,
            valid.Feminine,valid.FamilyNames,"test fixture");
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Skip(1)));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(49).Append(valid.Masculine[0].ToUpperInvariant())));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(49).Append(" ")));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(49).Append("A\u0301")));
        var input=valid.Masculine.ToArray();
        var copy=Build(input);input[0]="Changed";
        Assert.Equal(valid.Masculine[0],copy.Masculine[0]);
    }
}
