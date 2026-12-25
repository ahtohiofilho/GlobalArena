using System.Text;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefToponymCatalogueTests
{
    [Fact]
    public void AllCanonicalMatricesHaveDistinctCompleteComposableForms()
    {
        Assert.Equal(20,SuefToponymCatalogue.CompletedMatrices.Count);
        Assert.Equal(SuefPersonalNameCatalogue.Matrices.ToArray(),
            SuefToponymCatalogue.CompletedMatrices.ToArray());
        foreach(var matrix in SuefPersonalNameCatalogue.Matrices)
        {
            bool complete=SuefToponymCatalogue.CompletedMatrices.Contains(matrix);
            Assert.Equal(complete,SuefToponymCatalogue.TryGet(matrix,out var lexicon));
            Assert.True(complete);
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

    [Theory]
    [InlineData(4,"Abendforst","Buchenkopf","Nebelfurt","Taubenwald")]
    [InlineData(14,"Avondgaard","Bliksemlaan","Maangracht","Sneeuwveld")]
    public void GermanicInventoriesUseWholeCompoundRootsAndLowercaseEndings(int matrixId,
        string first,string second,string third,string fourth)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var lexicon));
        var pattern=Assert.Single(lexicon!.Patterns);
        Assert.Equal(SuefToponymJoin.Compound,pattern.Join);
        Assert.Equal(50,pattern.Leading.Count);
        Assert.Equal(50,pattern.Trailing.Count);
        Assert.All(pattern.Trailing,s=>Assert.Equal(s.ToLowerInvariant(),s));
        var names=Names(lexicon).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        Assert.All(names,n=>Assert.DoesNotContain(" ",n));
        foreach(string sample in new[]{first,second,third,fourth})
            Assert.Contains(sample,names);
    }

    [Theory]
    [InlineData(7,"Alyy Dub","Gornaya Sosna","Alyy Sosna","Gornaya Dub")]
    [InlineData(15,"Aksamitny Głaz","Dzika Rzeka","Aksamitny Rzeka","Dzika Głaz")]
    public void SlavicInventoriesUsePreposedModifiersAndSingularGenderAgreement(int matrixId,
        string masculine,string feminine,string wrongFeminine,string wrongMasculine)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var selected));
        var lexicon=selected!;
        Assert.Equal(new[]{(50,25),(50,25)},
            lexicon.Patterns.Select(p=>(p.Leading.Count,p.Trailing.Count)).ToArray());
        Assert.All(lexicon.Patterns,p=>Assert.Equal(SuefToponymJoin.Space,p.Join));
        Assert.Empty(lexicon.Patterns[0].Trailing.Intersect(lexicon.Patterns[1].Trailing,StringComparer.OrdinalIgnoreCase));
        var names=Names(lexicon).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        Assert.Contains(masculine,names);
        Assert.Contains(feminine,names);
        Assert.DoesNotContain(wrongFeminine,names);
        Assert.DoesNotContain(wrongMasculine,names);
        Assert.All(names,n=>Assert.Equal(2,n.Split(' ').Length));
        if(matrixId==7)Assert.All(names,n=>Assert.All(n,c=>Assert.True(c<=127)));
    }

    [Theory]
    [InlineData(2,"Jinwan","Qingcheng","Xuegang","Yongxiang")]
    [InlineData(6,"Akanuma","Murasakimiya","Kaedeumi","Kijizono")]
    [InlineData(13,"Achimnaru","Gureumdae","Jebigang","Jinjugul")]
    public void EastAsianInventoriesUseDistinctMeaningfulRomanizedCompoundElements(int matrixId,
        string first,string second,string third,string fourth)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var selected));
        var lexicon=selected!;
        var pattern=Assert.Single(lexicon.Patterns);
        Assert.Equal(SuefToponymJoin.Compound,pattern.Join);
        Assert.Equal(50,pattern.Leading.Count);
        Assert.Equal(50,pattern.Trailing.Count);
        Assert.Empty(pattern.Leading.Intersect(pattern.Trailing,StringComparer.OrdinalIgnoreCase));
        Assert.All(pattern.Trailing,s=>Assert.Equal(s.ToLowerInvariant(),s));
        var names=Names(lexicon).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        Assert.All(names,n=>Assert.All(n,c=>Assert.True(char.IsAsciiLetter(c))));
        foreach(string sample in new[]{first,second,third,fourth})
            Assert.Contains(sample,names);
    }

    [Theory]
    [InlineData(5,"Wadi al Qamar","Jisr al Yasmin","Qubbat al Zaytun")]
    [InlineData(11,"Akpınar","Morhan","Kısayol")]
    [InlineData(17,"Kuh e Roshan","Dezh e Boland","Manzar e Aram")]
    public void WestAsianInventoriesPreserveLanguageSpecificComposition(int matrixId,
        string first,string second,string third)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var selected));
        var lexicon=selected!;
        var pattern=Assert.Single(lexicon.Patterns);
        Assert.Equal(50,pattern.Leading.Count);
        Assert.Equal(50,pattern.Trailing.Count);
        var names=Names(lexicon).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        Assert.Contains(first,names);
        Assert.Contains(second,names);
        Assert.Contains(third,names);
        if(matrixId==11)
        {
            Assert.Equal(SuefToponymJoin.Compound,pattern.Join);
            Assert.All(names,n=>Assert.DoesNotContain(" ",n));
            Assert.Contains("Yeşilırmak",names);
            Assert.Contains("İncegöl",names);
        }
        else
        {
            Assert.Equal(SuefToponymJoin.Space,pattern.Join);
            string particle=matrixId==5?"al":"e";
            Assert.All(names,n=>{
                var parts=n.Split(' ');
                Assert.Equal(3,parts.Length);
                Assert.Equal(particle,parts[1]);
                Assert.All(n,c=>Assert.True(c==' '||char.IsAsciiLetter(c)));
            });
            if(matrixId==5)Assert.All(pattern.Trailing,s=>Assert.StartsWith("al ",s));
            else Assert.All(pattern.Leading,s=>Assert.EndsWith(" e",s));
        }
    }

    [Theory]
    [InlineData(8,"Bukit Biru","Ladang Harum","Cendana Tenang")]
    [InlineData(16,"Ban Dam","Don Noi","Khlong Kwang")]
    [InlineData(18,"Núi Chiêu","Đồng Hiển","Sen Vân")]
    public void SoutheastAsianInventoriesUseIndependentPostposedElements(int matrixId,
        string first,string second,string third)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var selected));
        var pattern=Assert.Single(selected!.Patterns);
        Assert.Equal(SuefToponymJoin.Space,pattern.Join);
        Assert.Equal(50,pattern.Leading.Count);
        Assert.Equal(50,pattern.Trailing.Count);
        Assert.Empty(pattern.Leading.Intersect(pattern.Trailing,StringComparer.OrdinalIgnoreCase));
        var names=Names(selected).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        Assert.Contains(first,names);
        Assert.Contains(second,names);
        Assert.Contains(third,names);
        Assert.All(names,n=>Assert.Equal(2,n.Split(' ').Length));
        if(matrixId==18)
            Assert.Contains(names,n=>n.Any(c=>!char.IsAscii(c)));
        else
            Assert.All(names,n=>Assert.All(n,c=>Assert.True(c==' '||char.IsAsciiLetter(c))));
    }

    [Theory]
    [InlineData(19,"Anmol Pind","Buland Baoli","Nayab Nim","Sundar Kabootar")]
    [InlineData(20,"Shonar Gram","Holud Pukur","Brishtibheja Ashwattha","Anondomoy Shalik")]
    public void SouthAsianInventoriesUseIndependentPreposedModifiers(int matrixId,
        string first,string second,string third,string fourth)
    {
        Assert.True(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)matrixId,out var selected));
        var pattern=Assert.Single(selected!.Patterns);
        Assert.Equal(SuefToponymJoin.Space,pattern.Join);
        Assert.Equal(50,pattern.Leading.Count);
        Assert.Equal(50,pattern.Trailing.Count);
        Assert.Empty(pattern.Leading.Intersect(pattern.Trailing,StringComparer.OrdinalIgnoreCase));
        var names=Names(selected).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2500,names.Count);
        foreach(string sample in new[]{first,second,third,fourth})
            Assert.Contains(sample,names);
        Assert.All(names,n=>{
            Assert.Equal(2,n.Split(' ').Length);
            Assert.All(n,c=>Assert.True(c==' '||char.IsAsciiLetter(c)));
        });
    }

    [Fact]
    public void CompletePlanetaryInventoryHasExpectedCapacityAndNaturalOverlaps()
    {
        var global=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        int total=0;
        foreach(var matrix in SuefToponymCatalogue.CompletedMatrices)
        {
            Assert.True(SuefToponymCatalogue.TryGet(matrix,out var lexicon));
            foreach(string name in Names(lexicon!))
            {
                total++;
                global[name]=global.GetValueOrDefault(name)+1;
            }
        }
        Assert.Equal(50300,total);
        Assert.Equal(50293,global.Count);
        var overlaps=global.Where(p=>p.Value>1).ToArray();
        Assert.Equal(7,overlaps.Length);
        Assert.All(overlaps,p=>Assert.Equal(2,p.Value));
        foreach(string name in new[]{"Lindenmoor","Lindenberg","Lindenburg","Lindenhof","Lindenland","Bigang","Akada"})
            Assert.Equal(2,global[name]);
        Assert.False(SuefToponymCatalogue.TryGet((SuefLinguisticMatrix)21,out _));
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
