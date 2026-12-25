using System.Text;

namespace GlobalArena.Simulation.Foundation;

// Stable linguistic keys, not public civilization labels or gameplay traits.
// Never renumber. Multiple civilizations may share a matrix.
internal enum SuefLinguisticMatrix
{
    English=1,
    Chinese=2,
    Spanish=3,
    German=4,
    Arabic=5,
    Japanese=6,
    Russian=7,
    MalayIndonesian=8,
    Portuguese=9,
    French=10,
    Turkish=11,
    Italian=12,
    Korean=13,
    Dutch=14,
    Polish=15,
    Thai=16,
    Persian=17,
    Vietnamese=18,
    Punjabi=19,
    Bengali=20
}

// Internal lexical composition patterns, never separate civilizations or cultures.
internal enum SuefPersonalNamePattern
{
    GivenAndFamily=1,
    // Values 2 and 3 belonged to retired, unactivated pilots.
    BetawiPersonalName=4
}

// Immutable lexical inventory. Composition and assignment are separate gates.
// The two given-name pools may overlap; uniqueness is required within each pool.
internal sealed class SuefPersonalNameLexicon
{
    internal SuefLinguisticMatrix Matrix {get;}
    internal IReadOnlyList<string> Masculine {get;}
    internal IReadOnlyList<string> Feminine {get;}
    internal IReadOnlyList<string> FamilyNames {get;}
    internal string Provenance {get;}
    internal SuefPersonalNamePattern Pattern {get;}

    internal SuefPersonalNameLexicon(SuefLinguisticMatrix matrix,IEnumerable<string> masculine,
        IEnumerable<string> feminine,IEnumerable<string> familyNames,string provenance,
        SuefPersonalNamePattern pattern=SuefPersonalNamePattern.GivenAndFamily)
    {
        if(!Enum.IsDefined(matrix)||string.IsNullOrWhiteSpace(provenance))
            throw new ArgumentException("Require known linguistic matrix and provenance.");
        if(!Enum.IsDefined(pattern)||
            (pattern!=SuefPersonalNamePattern.GivenAndFamily&&matrix!=SuefLinguisticMatrix.MalayIndonesian))
            throw new ArgumentException("Unsupported linguistic pattern for matrix.");
        Matrix=matrix;
        Pattern=pattern;
        int givenCount=pattern==SuefPersonalNamePattern.BetawiPersonalName?25:50;
        Masculine=Validate(masculine,givenCount);
        Feminine=Validate(feminine,givenCount);
        FamilyNames=Validate(familyNames,pattern==SuefPersonalNamePattern.GivenAndFamily?100:0);
        Provenance=provenance;
    }

    private static IReadOnlyList<string> Validate(IEnumerable<string> values,int count)
    {
        ArgumentNullException.ThrowIfNull(values);
        var rows=values.ToArray();
        if(rows.Length!=count||rows.Any(s=>string.IsNullOrWhiteSpace(s)||s!=s.Trim()||
            !s.IsNormalized(NormalizationForm.FormC)||s.Any(char.IsControl))||
            rows.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=count)
            throw new ArgumentException("Require complete, distinct, normalized lexical entries.");
        return Array.AsReadOnly(rows);
    }
}

internal static class SuefPersonalNameCatalogue
{
    internal const uint Version=1U;
    internal static IReadOnlyList<SuefLinguisticMatrix> Matrices {get;}=
        Array.AsReadOnly(Enum.GetValues<SuefLinguisticMatrix>());

    // Pilot only. No silent English fallback for an unfinished matrix.
    private static readonly SuefPersonalNameLexicon English=new(SuefLinguisticMatrix.English,
        Split("Robert|John|James|William|Charles|George|Joseph|Richard|Edward|Donald|Thomas|Frank|Harold|Paul|Raymond|Walter|Jack|Henry|Kenneth|Arthur|Albert|David|Harry|Eugene|Ralph|Howard|Carl|Willie|Louis|Clarence|Earl|Roy|Fred|Joe|Francis|Lawrence|Herbert|Leonard|Ernest|Alfred|Anthony|Stanley|Norman|Gerald|Daniel|Samuel|Bernard|Billy|Melvin|Marvin"),
        Split("Mary|Dorothy|Helen|Betty|Margaret|Ruth|Virginia|Doris|Mildred|Frances|Elizabeth|Evelyn|Anna|Marie|Alice|Jean|Shirley|Barbara|Irene|Marjorie|Florence|Lois|Martha|Rose|Lillian|Louise|Catherine|Ruby|Eleanor|Patricia|Gladys|Annie|Josephine|Thelma|Edna|Norma|Pauline|Lucille|Edith|Gloria|Ethel|Phyllis|Grace|Hazel|June|Bernice|Marion|Dolores|Rita|Lorraine"),
        Split("Smith|Johnson|Williams|Jones|Brown|Davis|Miller|Wilson|Moore|Taylor|Anderson|Thomas|Jackson|White|Harris|Martin|Thompson|Robinson|Clark|Lewis|Lee|Walker|Hall|Allen|Young|King|Wright|Hill|Scott|Green|Adams|Baker|Nelson|Carter|Mitchell|Roberts|Turner|Phillips|Campbell|Parker|Evans|Edwards|Collins|Stewart|Morris|Rogers|Reed|Cook|Morgan|Bell|Murphy|Bailey|Cooper|Richardson|Cox|Howard|Ward|Peterson|Gray|James|Watson|Brooks|Kelly|Sanders|Price|Bennett|Wood|Barnes|Ross|Henderson|Coleman|Jenkins|Perry|Powell|Long|Patterson|Hughes|Washington|Butler|Simmons|Foster|Bryant|Alexander|Russell|Griffin|Hayes|Myers|Ford|Hamilton|Graham|Sullivan|Wallace|Woods|Cole|West|Jordan|Owens|Reynolds|Fisher|Ellis"),
        "Pilot: SSA US births 1920–1929 top 50 per sex; 100 curated English-language-compatible surnames from US Census 1990 frequency file. Not an aggregate 1900–1949 ranking.");
    // Single Jakarta/Betawi reference, not a mixture of national traditions.
    // Complete display forms (possibly multiword), not hereditary surnames.
    private static readonly SuefPersonalNameLexicon Betawi=new(SuefLinguisticMatrix.MalayIndonesian,
        Split("Abdul Hamid|Abdullah|Abdul Rahman|Abdul Khadir|Abdul Latif|Abdul Gofur|Ali|Umar|Usman|Ibrahim|Salim|Amat|Mamat|Kosim|Ayup|Karim|Sahri|Sairun|Amsar|Ismail|Yusuf|Hamzah|Hasyim|Mahmud|Senan"),
        Split("Amne|Nuraini|Maryam|Siti Zulaikha|Siti Sarah|Aminah|Fatimah|Khadijah|Zainab|Halimah|Aisyah|Salmah|Rahmah|Rukiah|Hasnah|Hamidah|Saadiah|Jamilah|Latifah|Azizah|Maimunah|Safiah|Siti Hajar|Siti Hawa|Tinah"),
        Array.Empty<string>(),
        "Curated Betawi pilot for 1900–1949; Si Doel Anak Betawi (1932), traditional naming descriptions and early-1950s literary corroboration. Modernized spelling; not a historical frequency ranking.",
        SuefPersonalNamePattern.BetawiPersonalName);

    private static string[] Split(string source)=>source.Split('|');

    private static readonly IReadOnlyList<SuefPersonalNameLexicon> EnglishVariants=Array.AsReadOnly(new[]{English});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> MalayIndonesianVariants=Array.AsReadOnly(new[]{Betawi});
    internal static IReadOnlyList<SuefPersonalNameLexicon> Variants(SuefLinguisticMatrix matrix)=>matrix switch
    {
        SuefLinguisticMatrix.English=>EnglishVariants,
        SuefLinguisticMatrix.MalayIndonesian=>MalayIndonesianVariants,
        _=>Array.Empty<SuefPersonalNameLexicon>()
    };

    // No fallback to another matrix. A single reference is sufficient for each pilot.
    internal static bool TryGet(SuefLinguisticMatrix matrix,out SuefPersonalNameLexicon? lexicon)
    {
        var variants=Variants(matrix);
        lexicon=variants.Count==1?variants[0]:null;
        return lexicon is not null;
    }
}
