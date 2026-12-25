using System.Text;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefToponymCatalogueTests
{
    [Fact]
    public void PilotMatricesHaveDistinctCompleteComposableForms()
    {
        Assert.Equal(new[]{SuefLinguisticMatrix.English,SuefLinguisticMatrix.Spanish,SuefLinguisticMatrix.Portuguese,
            SuefLinguisticMatrix.French,SuefLinguisticMatrix.Italian},
            SuefToponymCatalogue.CompletedMatrices.ToArray());
        foreach(var matrix in SuefPersonalNameCatalogue.Matrices)
        {
            bool complete=SuefToponymCatalogue.CompletedMatrices.Contains(matrix);
            Assert.Equal(complete,SuefToponymCatalogue.TryGet(matrix,out var lexicon));
            if(!complete){Assert.Null(lexicon);continue;}
            Assert.Equal(matrix,lexicon!.Matrix);
            Assert.False(string.IsNullOrWhiteSpace(lexicon.EditorialNote));
            var names=Names(lexicon).ToArray();
            Assert.Equal(matrix==SuefLinguisticMatrix.English?2800:2500,names.Length);
            Assert.Equal(names.Length,names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.True(names.Length>=1442);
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
        foreach(var name in new[]{"Amber Anchor","Sleeping Chapel","Scarlet Heron","Fallen Crown",
            "Moonwick","Aldercombe","Starreach"})
            Assert.Contains(name,en);
        foreach(var name in new[]{"Farol Antigo","Granito Celeste","Sino Régio","Cervo Encantado",
            "Bruma Radiante","Memória Fecunda","Âncora Vasta","Cotovia Pacífica"})
            Assert.Contains(name,pt);
        Assert.DoesNotContain("Farol Antiga",pt);
        Assert.DoesNotContain("Bruma Antigo",pt);
        Assert.DoesNotContain("Cotovia Régio",pt);
        Assert.DoesNotContain("Moon wick",en);
        Assert.Equal(new[]{SuefToponymJoin.Space,SuefToponymJoin.Compound},
            english!.Patterns.Select(p=>p.Join).ToArray());
        Assert.All(portuguese!.Patterns,p=>Assert.Equal(SuefToponymJoin.Space,p.Join));
        Assert.Equal(new[]{(50,50),(20,15)},
            english.Patterns.Select(p=>(p.Leading.Count,p.Trailing.Count)).ToArray());
        Assert.Equal(new[]{(25,50),(25,50)},
            portuguese.Patterns.Select(p=>(p.Leading.Count,p.Trailing.Count)).ToArray());
    }

    [Theory]
    [InlineData(3,"Alcázar Boreal","Encina Escondida","Alcázar Escondida","Encina Escondido")]
    [InlineData(10,"Châtaignier Mystérieux","Églantine Douce","Châtaignier Mystérieuse","Églantine Doux")]
    [InlineData(12,"Abete Armonioso","Edera Fiera","Abete Armoniosa","Edera Fiero")]
    public void RomanceInventoriesHaveIndependentGenderAgreementAndFullCapacity(int matrixId,
        string masculine,string feminine,string wrongMasculine,string wrongFeminine)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var selected));
        var lexicon=selected!;
        Assert.Equal(new[]{(25,50),(25,50)},
            lexicon.Patterns.Select(p=>(p.Leading.Count,p.Trailing.Count)).ToArray());
        Assert.All(lexicon.Patterns,p=>Assert.Equal(SuefToponymJoin.Space,p.Join));
        Assert.Empty(lexicon.Patterns[0].Leading.Intersect(lexicon.Patterns[1].Leading,StringComparer.OrdinalIgnoreCase));
        var names=Names(lexicon).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        Assert.Contains(masculine,names);
        Assert.Contains(feminine,names);
        Assert.DoesNotContain(wrongMasculine,names);
        Assert.DoesNotContain(wrongFeminine,names);
    }

    [Fact]
    public void InvalidOrDuplicatedPatternsAreRejectedAndPoolsAreImmutable()
    {
        var pattern=new SuefToponymPattern(SuefToponymJoin.Compound,
            new[]{"Oak"},new[]{"wood"});
        Assert.Throws<ArgumentOutOfRangeException>(()=>pattern.Compose(-1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>pattern.Compose(0,1));
        Assert.Throws<NotSupportedException>(()=>((IList<string>)pattern.Leading)[0]="Ash");
        SuefToponymPattern Build(string[] leading,string[] trailing)=>new(
            SuefToponymJoin.Compound,leading,trailing);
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
