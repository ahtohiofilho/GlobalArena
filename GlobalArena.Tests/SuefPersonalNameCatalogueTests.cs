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
            Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var lexicon));
            Assert.NotNull(lexicon);
            Assert.Equal(matrix,lexicon!.Matrix);
            Assert.Same(lexicon,Assert.Single(SuefPersonalNameCatalogue.Variants(matrix)));
            Assert.False(string.IsNullOrWhiteSpace(lexicon.Provenance));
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
    [InlineData(3,"José","Pilar","García")]
    [InlineData(10,"Émile","Renée","Lefèvre")]
    [InlineData(4,"Günther","Käthe","Müller")]
    [InlineData(9,"António","Deolinda","Gonçalves")]
    [InlineData(12,"Giuseppe","Giuseppina","De Luca")]
    [InlineData(7,"Aleksandr","Tatyana","Ivanov")]
    [InlineData(14,"Willem","Johanna","van der Meer")]
    [InlineData(15,"Stanisław","Zofia","Wiśniewski")]
    public void EuropeanPilotsPreserveTraditionalForms(int matrixId,string masculine,string feminine,string family)
    {
        var matrix=(SuefLinguisticMatrix)matrixId;
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var lexicon));
        Assert.Equal(matrix==SuefLinguisticMatrix.Spanish?48:50,lexicon!.Masculine.Count);
        Assert.Equal(matrix==SuefLinguisticMatrix.Spanish?42:50,lexicon.Feminine.Count);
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

    [Theory]
    [InlineData(2,40,100,"Mingde","Xiuying","Wang")]
    [InlineData(6,40,100,"Kiyoshi","Sachiko","Tanaka")]
    [InlineData(13,25,50,"Yeongsu","Yeongja","Kim")]
    public void EastAsianPilotsHaveCompactDistinctDisplayComponents(int matrixId,int givenCount,int familyCount,
        string masculine,string feminine,string family)
    {
        var matrix=(SuefLinguisticMatrix)matrixId;
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var selected));
        var lexicon=selected!;
        Assert.Equal(givenCount,lexicon.Masculine.Count);
        Assert.Equal(givenCount,lexicon.Feminine.Count);
        Assert.Equal(familyCount,lexicon.FamilyNames.Count);
        Assert.Contains(masculine,lexicon.Masculine);
        Assert.Contains(feminine,lexicon.Feminine);
        Assert.Contains(family,lexicon.FamilyNames);
        foreach(var pool in new[]{lexicon.Masculine,lexicon.Feminine,lexicon.FamilyNames})
        {
            Assert.Equal(pool.Count,pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(pool,n=>{
                Assert.True(n.IsNormalized(NormalizationForm.FormC));
                Assert.DoesNotContain(" ",n);
                Assert.DoesNotContain("-",n);
            });
        }
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,lexicon.Masculine,
            lexicon.Feminine,lexicon.FamilyNames.Skip(1),"incomplete inventory"));
    }

    [Theory]
    [InlineData(5,50,"Fouad","Fawzia","El Masry")]
    [InlineData(11,100,"İbrahim","Gülsüm","Çetinkaya")]
    [InlineData(17,50,"Reza","Forugh","Shirazi")]
    public void WestAsianPilotsHaveCompactDistinctDisplayComponents(int matrixId,int familyCount,
        string masculine,string feminine,string family)
    {
        var matrix=(SuefLinguisticMatrix)matrixId;
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var selected));
        var lexicon=selected!;
        Assert.Equal(40,lexicon.Masculine.Count);
        Assert.Equal(40,lexicon.Feminine.Count);
        Assert.Equal(familyCount,lexicon.FamilyNames.Count);
        Assert.Contains(masculine,lexicon.Masculine);
        Assert.Contains(feminine,lexicon.Feminine);
        Assert.Contains(family,lexicon.FamilyNames);
        foreach(var pool in new[]{lexicon.Masculine,lexicon.Feminine,lexicon.FamilyNames})
        {
            Assert.Equal(pool.Count,pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(pool,n=>Assert.True(n.IsNormalized(NormalizationForm.FormC)));
        }
        Assert.All(lexicon.Masculine.Concat(lexicon.Feminine),n=>Assert.DoesNotContain(" ",n));
        Assert.All(lexicon.FamilyNames,n=>{
            if(n.Contains(' ')) {
                Assert.Equal(SuefLinguisticMatrix.Arabic,matrix);
                Assert.StartsWith("El ",n);
                Assert.Equal(2,n.Split(' ').Length);
            }
        });
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,lexicon.Masculine,
            lexicon.Feminine,lexicon.FamilyNames.Skip(1),"incomplete inventory"));
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,lexicon.Masculine,
            lexicon.Feminine,lexicon.FamilyNames.Skip(1).Append("Hassan Hussein"),"double surname"));
    }

    [Theory]
    [InlineData(16,25,25,"Somchai","Malee","Wangdee")]
    [InlineData(18,30,25,"Đức","Hương","Nguyễn")]
    [InlineData(20,30,30,"Subhas","Labanya","Ghosh")]
    public void FinalFamilyNamePilotsHaveCompactDistinctDisplayComponents(int matrixId,int givenCount,int familyCount,
        string masculine,string feminine,string family)
    {
        var matrix=(SuefLinguisticMatrix)matrixId;
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var selected));
        var lexicon=selected!;
        Assert.Equal(SuefPersonalNamePattern.GivenAndFamily,lexicon.Pattern);
        Assert.Equal(givenCount,lexicon.Masculine.Count);
        Assert.Equal(givenCount,lexicon.Feminine.Count);
        Assert.Equal(familyCount,lexicon.FamilyNames.Count);
        Assert.Contains(masculine,lexicon.Masculine);
        Assert.Contains(feminine,lexicon.Feminine);
        Assert.Contains(family,lexicon.FamilyNames);
        foreach(var pool in new[]{lexicon.Masculine,lexicon.Feminine,lexicon.FamilyNames})
        {
            Assert.Equal(pool.Count,pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(pool,n=>{
                Assert.True(n.IsNormalized(NormalizationForm.FormC));
                Assert.DoesNotContain(" ",n);
            });
        }
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,lexicon.Masculine,
            lexicon.Feminine,lexicon.FamilyNames.Skip(1),"incomplete inventory"));
    }

    [Fact]
    public void PunjabiUsesFixedGenderedDesignationsRatherThanRandomSurnames()
    {
        var matrix=SuefLinguisticMatrix.Punjabi;
        Assert.True(SuefPersonalNameCatalogue.TryGet(matrix,out var selected));
        var lexicon=selected!;
        Assert.Equal(SuefPersonalNamePattern.PunjabiGenderedDesignation,lexicon.Pattern);
        Assert.Equal(25,lexicon.Masculine.Count);
        Assert.Equal(25,lexicon.Feminine.Count);
        Assert.Equal(new[]{"Singh","Kaur"},lexicon.FamilyNames.ToArray());
        Assert.Contains("Kartar",lexicon.Masculine);
        Assert.Contains("Jeet",lexicon.Feminine);
        Assert.Contains("Har",lexicon.Masculine.Intersect(lexicon.Feminine));
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,lexicon.Masculine,
            lexicon.Feminine,new[]{"Kaur","Singh"},"reversed designations",lexicon.Pattern));
        Assert.Throws<ArgumentException>(()=>new SuefPersonalNameLexicon(matrix,lexicon.Masculine,
            lexicon.Feminine,new[]{"Singh","Kaur"},"wrong pattern"));
    }

    [Fact]
    public void AllTwentyMatricesHaveCompletePilotInventories()
    {
        int count=SuefPersonalNameCatalogue.Matrices.Sum(matrix=>{
            var lexicon=Assert.Single(SuefPersonalNameCatalogue.Variants(matrix));
            return lexicon.Masculine.Count+lexicon.Feminine.Count+lexicon.FamilyNames.Count;
        });
        Assert.Equal(3042,count);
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
    public void CompactDisplayRejectsCompoundGivenNamesAndDoubleSurnamesButAllowsParticles()
    {
        Assert.True(SuefPersonalNameCatalogue.TryGet(SuefLinguisticMatrix.Spanish,out var pilot));
        var valid=pilot!;
        SuefPersonalNameLexicon Build(IEnumerable<string> given,IEnumerable<string> family)
            =>new(valid.Matrix,given,valid.Feminine,family,"test fixture");
        Assert.All(valid.Masculine.Concat(valid.Feminine),n=>Assert.DoesNotContain(" ",n));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Skip(1).Append("José María"),valid.FamilyNames));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Skip(1).Append("José-María"),valid.FamilyNames));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine,valid.FamilyNames.Skip(1).Append("García Martínez")));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine,valid.FamilyNames.Skip(1).Append("García-Martínez")));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine,valid.FamilyNames.Skip(1).Append("van der Berg")));
        var compact=Build(valid.Masculine,valid.FamilyNames.Skip(1).Append("de la Cruz"));
        Assert.Contains("de la Cruz",compact.FamilyNames);
    }

    [Fact]
    public void ValidationRejectsIncompleteDuplicatedAndNoncanonicalInventories()
    {
        Assert.True(SuefPersonalNameCatalogue.TryGet(SuefLinguisticMatrix.English,out var pilot));
        var valid=pilot!;
        SuefPersonalNameLexicon Build(IEnumerable<string> names)=>new(valid.Matrix,names,
            valid.Feminine,valid.FamilyNames,"test fixture");
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(24)));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(49).Append(valid.Masculine[0].ToUpperInvariant())));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(49).Append(" ")));
        Assert.Throws<ArgumentException>(()=>Build(valid.Masculine.Take(49).Append("A\u0301")));
        var input=valid.Masculine.ToArray();
        var copy=Build(input);input[0]="Changed";
        Assert.Equal(valid.Masculine[0],copy.Masculine[0]);
    }
}
