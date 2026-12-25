using System.Text;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefToponymCatalogueTests
{
    [Fact]
    public void PilotMatricesHaveDistinctCompleteComposableForms()
    {
        Assert.Equal(new[]{SuefLinguisticMatrix.English,SuefLinguisticMatrix.Portuguese},
            SuefToponymCatalogue.CompletedMatrices.ToArray());
        foreach(var matrix in SuefPersonalNameCatalogue.Matrices)
        {
            bool complete=SuefToponymCatalogue.CompletedMatrices.Contains(matrix);
            Assert.Equal(complete,SuefToponymCatalogue.TryGet(matrix,out var lexicon));
            if(!complete){Assert.Null(lexicon);continue;}
            Assert.Equal(matrix,lexicon!.Matrix);
            Assert.False(string.IsNullOrWhiteSpace(lexicon.EditorialNote));
            var names=Names(lexicon).ToArray();
            Assert.Equal(matrix==SuefLinguisticMatrix.English?100:85,names.Length);
            Assert.Equal(names.Length,names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(names,n=>{
                Assert.True(n.IsNormalized(NormalizationForm.FormC));
                Assert.Equal(n.Trim(),n);
                Assert.DoesNotContain("  ",n);
                Assert.True(char.IsUpper(n[0]));
            });
        }
        Assert.False(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)0,out _));
    }

    [Fact]
    public void CompatibleFormsKeepLanguageSpecificJoiningAndAgreement()
    {
        Assert.True(SuefToponymCatalogue.TryGet(SuefLinguisticMatrix.English,out var english));
        Assert.True(SuefToponymCatalogue.TryGet(SuefLinguisticMatrix.Portuguese,out var portuguese));
        var en=Names(english!).ToHashSet(StringComparer.Ordinal);
        var pt=Names(portuguese!).ToHashSet(StringComparer.Ordinal);
        foreach(var name in new[]{"Oakwood","Millford","Stonebridge","Westhaven","Greenhill","Silverlake"})
            Assert.Contains(name,en);
        foreach(var name in new[]{"Vila Nova","Vila das Flores","Santa Vitória","São João",
            "Monte Alto","Serra Alta","Vale do Cedro","Rio Claro","Porto Seguro","Lagoa Nova"})
            Assert.Contains(name,pt);
        Assert.DoesNotContain("Monte Alta",pt);
        Assert.DoesNotContain("Vila Novo",pt);
        Assert.DoesNotContain("São Maria",pt);
        Assert.DoesNotContain("Oak wood",en);
        Assert.Contains(english!.Patterns,p=>p.Hint==SuefToponymHint.Waterfront);
        Assert.Contains(portuguese!.Patterns,p=>p.Hint==SuefToponymHint.River);
    }

    [Fact]
    public void InvalidOrDuplicatedPatternsAreRejectedAndPoolsAreImmutable()
    {
        var pattern=new SuefToponymPattern(SuefToponymHint.General,SuefToponymJoin.Compound,
            new[]{"Oak"},new[]{"wood"});
        Assert.Throws<ArgumentOutOfRangeException>(()=>pattern.Compose(-1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>pattern.Compose(0,1));
        Assert.Throws<NotSupportedException>(()=>((IList<string>)pattern.Leading)[0]="Ash");
        SuefToponymPattern Build(string[] leading,string[] trailing)=>new(
            SuefToponymHint.General,SuefToponymJoin.Compound,leading,trailing);
        Assert.Throws<ArgumentException>(()=>Build(Array.Empty<string>(),new[]{"wood"}));
        Assert.Throws<ArgumentException>(()=>Build(new[]{"Oak","oak"},new[]{"wood"}));
        Assert.Throws<ArgumentException>(()=>Build(new[]{" Oak"},new[]{"wood"}));
        Assert.Throws<ArgumentException>(()=>Build(new[]{"Oak Tree"},new[]{"wood"}));
        Assert.Throws<ArgumentException>(()=>Build(new[]{"A\u0301"},new[]{"wood"}));
        Assert.Throws<ArgumentException>(()=>Build(new[]{"Oak"},new[]{"wood2"}));
        Assert.Throws<ArgumentException>(()=>new SuefToponymLexicon(SuefLinguisticMatrix.English,
            new[]{pattern,pattern},"duplicate"));
    }

    private static IEnumerable<string> Names(SuefToponymLexicon lexicon)
        =>lexicon.Patterns.SelectMany(p=>Enumerable.Range(0,p.Leading.Count)
            .SelectMany(i=>Enumerable.Range(0,p.Trailing.Count).Select(j=>p.Compose(i,j))));
}
