using System.Text;

namespace GlobalArena.Simulation.Foundation;

// Semantic hints for a later optional geography-weighted draw.
// Never a terrain admission rule or a province boundary definition.
internal enum SuefToponymHint : byte
{
    General=1,
    Woodland=2,
    River=3,
    Waterfront=4,
    Highland=5,
    Lake=6,
    Plain=7
}

internal enum SuefToponymJoin : byte
{
    Compound=1,
    Space=2
}

// A compatible pair of lexical pools, not arbitrary free syllables.
// Each row has an explicit joining convention and editorial meaning.
internal sealed class SuefToponymPattern
{
    internal SuefToponymHint Hint {get;}
    internal SuefToponymJoin Join {get;}
    internal IReadOnlyList<string> Leading {get;}
    internal IReadOnlyList<string> Trailing {get;}

    internal SuefToponymPattern(SuefToponymHint hint,SuefToponymJoin join,
        IEnumerable<string> leading,IEnumerable<string> trailing)
    {
        if(!Enum.IsDefined(hint)||!Enum.IsDefined(join))
            throw new ArgumentException("Unknown toponym pattern.");
        Hint=hint;Join=join;
        Leading=Read(leading);Trailing=Read(trailing);
        if(join==SuefToponymJoin.Compound&&Leading.Concat(Trailing).Any(s=>s.Contains(' ')))
            throw new ArgumentException("Compound elements must be single components.");
    }

    private static IReadOnlyList<string> Read(IEnumerable<string> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var rows=source.ToArray();
        if(rows.Length==0||rows.Any(s=>string.IsNullOrWhiteSpace(s)||s!=s.Trim()||
            !s.IsNormalized(NormalizationForm.FormC)||s.Contains("  ")||
            s.Any(c=>c!=' '&&!char.IsLetter(c)))||
            rows.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Length)
            throw new ArgumentException("Require nonempty distinct normalized lexical elements.");
        return Array.AsReadOnly(rows);
    }

    // Index-driven review surface only. Generation, seed selection and
    // collision handling will be implemented after the catalogue gates.
    internal string Compose(int leading,int trailing)
    {
        if((uint)leading>=(uint)Leading.Count)throw new ArgumentOutOfRangeException(nameof(leading));
        if((uint)trailing>=(uint)Trailing.Count)throw new ArgumentOutOfRangeException(nameof(trailing));
        return Leading[leading]+(Join==SuefToponymJoin.Space?" ":"")+Trailing[trailing];
    }
}

internal sealed class SuefToponymLexicon
{
    internal SuefLinguisticMatrix Matrix {get;}
    internal IReadOnlyList<SuefToponymPattern> Patterns {get;}
    internal string EditorialNote {get;}

    internal SuefToponymLexicon(SuefLinguisticMatrix matrix,IEnumerable<SuefToponymPattern> patterns,string editorialNote)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        if(!Enum.IsDefined(matrix)||string.IsNullOrWhiteSpace(editorialNote))
            throw new ArgumentException("Require known matrix and editorial note.");
        var rows=patterns.ToArray();
        if(rows.Length==0||rows.Any(p=>p is null))
            throw new ArgumentException("Require nonempty compatible pattern inventory.");
        var distinct=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pattern in rows)
            for(int i=0;i<pattern.Leading.Count;i++)
                for(int j=0;j<pattern.Trailing.Count;j++)
                    if(!distinct.Add(pattern.Compose(i,j)))
                        throw new ArgumentException("Duplicate composed form in matrix.");
        Matrix=matrix;Patterns=Array.AsReadOnly(rows);EditorialNote=editorialNote;
    }
}

internal static class SuefToponymCatalogue
{
    internal const uint Version=1U;
    private static string[] Split(string s)=>s.Split('|');
    private static SuefToponymPattern Compound(SuefToponymHint hint,string leading,string trailing)
        =>new(hint,SuefToponymJoin.Compound,Split(leading),Split(trailing));
    private static SuefToponymPattern Phrase(SuefToponymHint hint,string leading,string trailing)
        =>new(hint,SuefToponymJoin.Space,Split(leading),Split(trailing));

    // Editorial pilots inspired by ordinary English and Portuguese place-
    // name vocabulary. Not historical rankings or a list of real provinces.
    private static readonly SuefToponymLexicon English=new(SuefLinguisticMatrix.English,new[]
    {
        Compound(SuefToponymHint.General,"West|East|North|South|High|Low|Fair|New","field|ton|ham|bury"),
        Compound(SuefToponymHint.Woodland,"Oak|Ash|Elm|Birch|Willow|Alder|Pine|Hawthorn","wood|grove"),
        Compound(SuefToponymHint.River,"Stone|Mill|Brook|Ash|Willow|Alder","ford|bridge"),
        Compound(SuefToponymHint.Highland,"Green|Stone|Rose|Wind|Heather","hill|ridge"),
        Compound(SuefToponymHint.Plain,"Oak|Ash|Barley|Clover|Wheat","field|meadow"),
        Compound(SuefToponymHint.Waterfront,"West|East|North|South|Stone|Mill","haven|port"),
        Compound(SuefToponymHint.Lake,"Silver|Clear|Green|Pine","lake|mere")
    },"Curated English place-name roots and compatible endings; no claimed historical frequency or geography requirement.");

    private static readonly SuefToponymLexicon Portuguese=new(SuefLinguisticMatrix.Portuguese,new[]
    {
        Phrase(SuefToponymHint.General,"Vila","Nova|Velha|Bela|Real|Formosa|Verde|do Carvalho|das Flores|dos Pinheiros|da Esperança|do Souto|da Ribeira"),
        Phrase(SuefToponymHint.General,"São","João|Pedro|Paulo|Miguel|Vicente|Lourenço|Tiago|Jorge"),
        Phrase(SuefToponymHint.General,"Santa","Maria|Luzia|Clara|Rosa|Cruz|Helena|Vitória|Teresa"),
        Phrase(SuefToponymHint.Highland,"Serra","Alta|Grande|Verde|Bela|do Mar|das Pedras|do Freixo|dos Montes"),
        Phrase(SuefToponymHint.Highland,"Monte","Alto|Belo|Claro|Novo|do Freixo|da Serra|das Pedras|dos Olivais"),
        Phrase(SuefToponymHint.Plain,"Campo","Verde|Belo|Novo|Grande|das Flores|do Trigo|da Esperança|dos Olivais"),
        Phrase(SuefToponymHint.Woodland,"Vale","Verde|Formoso|Alto|Fundo|do Carvalho|das Flores|da Ribeira|dos Pinheiros|do Cedro"),
        Phrase(SuefToponymHint.River,"Rio","Claro|Verde|Novo|Grande|do Freixo|das Pedras|dos Pinheiros|da Serra"),
        Phrase(SuefToponymHint.Waterfront,"Porto","Belo|Novo|Velho|Real|Seguro|da Ribeira|das Pedras|do Sol"),
        Phrase(SuefToponymHint.Lake,"Lagoa","Nova|Clara|Verde|Bela|Grande|das Flores|dos Cedros|da Serra")
    },"Curated Portuguese place-name vocabulary, explicit agreement and contractions; traditional saint-name forms are linguistic, not religious gameplay.");

    internal static IReadOnlyList<SuefLinguisticMatrix> CompletedMatrices {get;}=
        Array.AsReadOnly(new[]{SuefLinguisticMatrix.English,SuefLinguisticMatrix.Portuguese});

    // Incomplete matrices are explicit. Never substitute English names
    // or use a personal name as a fallback province toponym.
    internal static bool TryGet(SuefLinguisticMatrix matrix,out SuefToponymLexicon? lexicon)
    {
        lexicon=matrix switch
        {
            SuefLinguisticMatrix.English=>English,
            SuefLinguisticMatrix.Portuguese=>Portuguese,
            _=>null
        };
        return lexicon is not null;
    }
}
