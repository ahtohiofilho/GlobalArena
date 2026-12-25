using GlobalArena.Kernel;

namespace GlobalArena.Simulation.Foundation;

// Grammatical selection only; not a demographic or character attribute.
internal enum SuefPersonalNameForm : byte
{
    Masculine=1,
    Feminine=2
}

// Pure presentation grammar. The caller supplies the stable name seed,
// matrix and grammatical form. No mutation, identity allocation, roster,
// global random stream, uniqueness policy or military mechanics.
internal static class SuefPersonalNameGrammar
{
    internal const uint Version=1U;

    internal static string Generate(SuefLinguisticMatrix matrix,SuefPersonalNameForm form,ulong nameSeed)
    {
        var lexicon=RequireLexicon(matrix);
        var given=GivenPool(lexicon,form);
        // The caller's seed belongs to the naming domain. Use the
        // existing fixed integer PRNG, not System.Random or string hashes.
        var random=new DeterministicRandom(new SimulationSeed(nameSeed));
        int givenIndex=Draw(random,given.Count);
        int familyIndex=lexicon.Pattern==SuefPersonalNamePattern.GivenAndFamily?
            Draw(random,lexicon.FamilyNames.Count):0;
        return Compose(matrix,form,givenIndex,familyIndex);
    }

    // Uniform index selection without modulo bias.
    private static int Draw(DeterministicRandom random,int count)
    {
        if(count<=0)throw new ArgumentOutOfRangeException(nameof(count));
        ulong n=(ulong)count;
        ulong threshold=unchecked(0UL-n)%n;
        ulong sample;
        do {sample=random.NextUInt64();} while(sample<threshold);
        return (int)(sample%n);
    }

    private static SuefPersonalNameLexicon RequireLexicon(SuefLinguisticMatrix matrix)
        =>SuefPersonalNameCatalogue.TryGet(matrix,out var lexicon)?lexicon!:
            throw new ArgumentOutOfRangeException(nameof(matrix));

    private static IReadOnlyList<string> GivenPool(SuefPersonalNameLexicon lexicon,SuefPersonalNameForm form)
        =>form switch
        {
            SuefPersonalNameForm.Masculine=>lexicon.Masculine,
            SuefPersonalNameForm.Feminine=>lexicon.Feminine,
            _=>throw new ArgumentOutOfRangeException(nameof(form))
        };

    // Index-driven composition is also the deterministic review surface.
    // An entire Betawi name and a Punjabi designation consume no random
    // family index. Require zero rather than silently ignore invalid input.
    internal static string Compose(SuefLinguisticMatrix matrix,SuefPersonalNameForm form,int givenIndex,int familyIndex=0)
    {
        var lexicon=RequireLexicon(matrix);
        var given=GivenPool(lexicon,form);
        if((uint)givenIndex>=(uint)given.Count)throw new ArgumentOutOfRangeException(nameof(givenIndex));
        string personal=given[givenIndex];
        if(lexicon.Pattern==SuefPersonalNamePattern.BetawiPersonalName)
        {
            if(familyIndex!=0)throw new ArgumentOutOfRangeException(nameof(familyIndex));
            return personal;
        }
        if(lexicon.Pattern==SuefPersonalNamePattern.PunjabiGenderedDesignation)
        {
            if(familyIndex!=0)throw new ArgumentOutOfRangeException(nameof(familyIndex));
            return personal+" "+lexicon.FamilyNames[form==SuefPersonalNameForm.Masculine?0:1];
        }
        if((uint)familyIndex>=(uint)lexicon.FamilyNames.Count)throw new ArgumentOutOfRangeException(nameof(familyIndex));
        string family=lexicon.FamilyNames[familyIndex];
        if(form==SuefPersonalNameForm.Feminine)family=FeminineFamily(matrix,family);
        return matrix is SuefLinguisticMatrix.Chinese or SuefLinguisticMatrix.Japanese
            or SuefLinguisticMatrix.Korean or SuefLinguisticMatrix.Vietnamese?
            family+" "+personal:personal+" "+family;
    }

    // These rules apply to the curated catalogue's actual masculine
    // bases, not arbitrary surnames from all Russian/Polish traditions.
    private static string FeminineFamily(SuefLinguisticMatrix matrix,string family)
    {
        if(matrix==SuefLinguisticMatrix.Russian)
        {
            if(family.EndsWith("sky",StringComparison.Ordinal))return family[..^1]+"aya";
            if(family.EndsWith("ov",StringComparison.Ordinal)||family.EndsWith("ev",StringComparison.Ordinal)||
                family.EndsWith("in",StringComparison.Ordinal))return family+"a";
        }
        if(matrix==SuefLinguisticMatrix.Polish&&
            (family.EndsWith("ski",StringComparison.Ordinal)||family.EndsWith("cki",StringComparison.Ordinal)||
             family.EndsWith("dzki",StringComparison.Ordinal)))return family[..^1]+"a";
        return family;
    }
}
