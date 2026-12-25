using System.Globalization;
using System.Text;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefPersonalNameGrammarTests
{
    [Theory]
    [InlineData(1,1,"John","Smith","John Smith")]
    [InlineData(9,1,"João","Silva","João Silva")]
    [InlineData(5,2,"Amina","El Masry","Amina El Masry")]
    [InlineData(14,1,"Willem","van der Meer","Willem van der Meer")]
    [InlineData(2,1,"Mingde","Wang","Wang Mingde")]
    [InlineData(6,1,"Kiyoshi","Tanaka","Tanaka Kiyoshi")]
    [InlineData(13,2,"Yeongja","Kim","Kim Yeongja")]
    [InlineData(18,2,"Hương","Nguyễn","Nguyễn Hương")]
    [InlineData(7,2,"Tatyana","Ivanov","Tatyana Ivanova")]
    [InlineData(7,2,"Tatyana","Kuzminsky","Tatyana Kuzminskaya")]
    [InlineData(15,2,"Zofia","Wiśniewski","Zofia Wiśniewska")]
    [InlineData(15,2,"Zofia","Nowak","Zofia Nowak")]
    public void CompositionPreservesApprovedCompactLinguisticConventions(int matrixId,int formId,
        string given,string family,string expected)
    {
        var matrix=(SuefLinguisticMatrix)matrixId;
        var form=(SuefPersonalNameForm)formId;
        var lexicon=Assert.Single(SuefPersonalNameCatalogue.Variants(matrix));
        var pool=form==SuefPersonalNameForm.Masculine?lexicon.Masculine:lexicon.Feminine;
        int i=Array.IndexOf(pool.ToArray(),given);
        int j=Array.IndexOf(lexicon.FamilyNames.ToArray(),family);
        Assert.Equal(expected,SuefPersonalNameGrammar.Compose(matrix,form,i,j));
    }

    [Fact]
    public void AllMatricesGenerateOnlyTheirOwnCompleteCompactForms()
    {
        foreach(var matrix in SuefPersonalNameCatalogue.Matrices)
        {
            var lexicon=Assert.Single(SuefPersonalNameCatalogue.Variants(matrix));
            foreach(var form in Enum.GetValues<SuefPersonalNameForm>())
            {
                var pool=form==SuefPersonalNameForm.Masculine?lexicon.Masculine:lexicon.Feminine;
                int families=lexicon.Pattern==SuefPersonalNamePattern.GivenAndFamily?lexicon.FamilyNames.Count:1;
                var allowed=new HashSet<string>(StringComparer.Ordinal);
                for(int i=0;i<pool.Count;i++)
                    for(int j=0;j<families;j++)
                    {
                        string name=SuefPersonalNameGrammar.Compose(matrix,form,i,j);
                        Assert.True(name.IsNormalized(NormalizationForm.FormC));
                        Assert.Equal(name.Trim(),name);
                        Assert.DoesNotContain("  ",name);
                        if(lexicon.Pattern==SuefPersonalNamePattern.BetawiPersonalName)
                            Assert.Equal(pool[i],name);
                        if(lexicon.Pattern==SuefPersonalNamePattern.PunjabiGenderedDesignation)
                            Assert.Equal(pool[i]+(form==SuefPersonalNameForm.Masculine?" Singh":" Kaur"),name);
                        allowed.Add(name);
                    }
                var sampled=new HashSet<string>(StringComparer.Ordinal);
                for(ulong seed=0;seed<128;seed++)
                {
                    var name=SuefPersonalNameGrammar.Generate(matrix,form,seed);
                    Assert.Contains(name,allowed);
                    Assert.Equal(name,SuefPersonalNameGrammar.Generate(matrix,form,seed));
                    sampled.Add(name);
                }
                Assert.True(sampled.Count>1);
            }
        }
    }

    [Fact]
    public void NamingSeedIsDeterministicIndependentOfCultureAndOtherCalls()
    {
        const SuefLinguisticMatrix matrix=SuefLinguisticMatrix.English;
        const SuefPersonalNameForm form=SuefPersonalNameForm.Masculine;
        Assert.Equal("Lawrence Smith",SuefPersonalNameGrammar.Generate(matrix,form,0UL));
        var before=SuefPersonalNameGrammar.Generate(matrix,form,ulong.MaxValue);
        var old=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("tr-TR");
            foreach(var other in SuefPersonalNameCatalogue.Matrices)
                _=SuefPersonalNameGrammar.Generate(other,SuefPersonalNameForm.Feminine,7UL);
            Assert.Equal(before,SuefPersonalNameGrammar.Generate(matrix,form,ulong.MaxValue));
        }
        finally {CultureInfo.CurrentCulture=old;}
    }

    [Fact]
    public void InvalidInputsNeverFallBackOrInventSurname()
    {
        const SuefPersonalNameForm form=SuefPersonalNameForm.Masculine;
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefPersonalNameGrammar.Generate((SuefLinguisticMatrix)0,form,0UL));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefPersonalNameGrammar.Generate(SuefLinguisticMatrix.English,(SuefPersonalNameForm)0,0UL));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefPersonalNameGrammar.Compose(SuefLinguisticMatrix.English,form,-1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefPersonalNameGrammar.Compose(SuefLinguisticMatrix.English,form,0,100));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefPersonalNameGrammar.Compose(SuefLinguisticMatrix.MalayIndonesian,form,0,1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefPersonalNameGrammar.Compose(SuefLinguisticMatrix.Punjabi,form,0,1));
    }
}
