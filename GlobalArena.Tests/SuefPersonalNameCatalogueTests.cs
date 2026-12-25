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
            Assert.Equal(matrix is SuefLinguisticMatrix.English or SuefLinguisticMatrix.MalayIndonesian or SuefLinguisticMatrix.Spanish or SuefLinguisticMatrix.French,exists);
            if(!exists)Assert.Null(lexicon);
            Assert.Equal(matrix is SuefLinguisticMatrix.English or SuefLinguisticMatrix.MalayIndonesian or SuefLinguisticMatrix.Spanish or SuefLinguisticMatrix.French?1:0,
                SuefPersonalNameCatalogue.Variants(matrix).Count);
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

    [Theory]
    [InlineData(3,"José María","María Pilar","García")]
    [InlineData(10,"Émile","Renée","Lefèvre")]
    public void EuropeanPilotsPreserveTraditionalForms(int matrixId,string masculine,string feminine,string family)
    {
        var matrix=(SuefLinguisticMatrix)matrixId;
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var lexicon));
        Assert.Equal(50,lexicon!.Masculine.Count);
        Assert.Equal(50,lexicon.Feminine.Count);
        Assert.Equal(100,lexicon.FamilyNames.Count);
        Assert.Equal(SuefPersonalNamePattern.GivenAndFamily,lexicon.Pattern);
        Assert.Contains(masculine,lexicon.Masculine);
        Assert.Contains(feminine,lexicon.Feminine);
        Assert.Contains(family,lexicon.FamilyNames);
        foreach(var pool in new[]{lexicon.Masculine,lexicon.Feminine,lexicon.FamilyNames})
        {
            Assert.Equal(pool.Count,pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(pool,s=>Assert.True(s.IsNormalized(NormalizationForm.FormC)));
        }
    }

    [Fact]
    public void MalayIndonesianUsesOnlyBetawiReferenceWithoutInventedFamilyNames()
    {
        var matrix=SuefLinguisticMatrix.MalayIndonesian;
        var betawi=Assert.Single(SuefPersonalNameCatalogue.Variants(matrix));
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var selected));
        Assert.Same(betawi,selected);
        Assert.Equal(matrix,betawi.Matrix);
        Assert.Equal(SuefPersonalNamePattern.BetawiPersonalName,betawi.Pattern);
        Assert.Equal(25,betawi.Masculine.Count);
        Assert.Equal(25,betawi.Feminine.Count);
        Assert.Empty(betawi.FamilyNames);
        Assert.Contains("Abdul Hamid",betawi.Masculine);
        Assert.Contains("Mamat",betawi.Masculine);
        Assert.Contains("Amne",betawi.Feminine);
        Assert.Contains("Siti Zulaikha",betawi.Feminine);
        Assert.DoesNotContain("Sukarno",betawi.Masculine);
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,betawi.Masculine,
            betawi.Feminine,new[]{"Smith"},"invalid surname",betawi.Pattern));
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(SuefLinguisticMatrix.English,
            betawi.Masculine,betawi.Feminine,Array.Empty<string>(),"invalid matrix",betawi.Pattern));
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,betawi.Masculine,
            betawi.Feminine,Array.Empty<string>(),"retired pattern",(SuefPersonalNamePattern)2));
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
