using System.Text;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefToponymJoin : byte
{
    Compound=1,
    Space=2
}

// A compatible pair of lexical pools, not arbitrary free syllables.
// Each row has an explicit joining convention and editorial meaning.
internal sealed class SuefToponymPattern
{
    internal SuefToponymJoin Join {get;}
    internal IReadOnlyList<string> Leading {get;}
    internal IReadOnlyList<string> Trailing {get;}

    internal SuefToponymPattern(SuefToponymJoin join,
        IEnumerable<string> leading,IEnumerable<string> trailing)
    {
        if(!Enum.IsDefined(join))
            throw new ArgumentException("Unknown toponym pattern.");
        Join=join;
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

    // Stable index-driven composition; assignment uses the validated
    // ordered forms cached by the lexicon.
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
    internal IReadOnlyList<string> Forms {get;}
    internal int Capacity=>Forms.Count;

    internal SuefToponymLexicon(SuefLinguisticMatrix matrix,IEnumerable<SuefToponymPattern> patterns,string editorialNote)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        if(!Enum.IsDefined(matrix)||string.IsNullOrWhiteSpace(editorialNote))
            throw new ArgumentException("Require known matrix and editorial note.");
        var rows=patterns.ToArray();
        if(rows.Length==0||rows.Any(p=>p is null))
            throw new ArgumentException("Require nonempty compatible pattern inventory.");
        var distinct=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var forms=new List<string>();
        foreach(var pattern in rows)
            for(int i=0;i<pattern.Leading.Count;i++)
                for(int j=0;j<pattern.Trailing.Count;j++)
                {
                    string form=pattern.Compose(i,j);
                    if(!distinct.Add(form))
                        throw new ArgumentException("Duplicate composed form in matrix.");
                    forms.Add(form);
                }
        Matrix=matrix;Patterns=Array.AsReadOnly(rows);EditorialNote=editorialNote;
        Forms=Array.AsReadOnly(forms.ToArray());
    }
}

internal static class SuefToponymCatalogue
{
    internal const uint Version=9U;
    private static string[] Split(string s)=>s.Split('|');
    private static SuefToponymPattern Compound(string leading,string trailing)
        =>new(SuefToponymJoin.Compound,Split(leading),Split(trailing));
    private static SuefToponymPattern Phrase(string leading,string trailing)
        =>new(SuefToponymJoin.Space,Split(leading),Split(trailing));

    // Independent editorial vocabulary. All combinations inside each
    // grammatical row are valid, without semantic or geographic screening.
    private static readonly SuefToponymLexicon English=new(SuefLinguisticMatrix.English,new[]
    {
        Phrase("Amber|Ancient|Autumn|Azure|Bright|Broken|Bronze|Calm|Copper|Crimson|Distant|Dusky|Eastern|Elder|Emerald|Evening|Faint|Fallen|Flint|Frosted|Gentle|Glass|Golden|Grand|Hidden|Hollow|Ivory|Jade|Kindred|Last|Little|Misty|Morning|Northern|Quiet|Rare|Red|Rising|Royal|Sable|Scarlet|Verdant|Shining|Sleeping|Snowy|Southern|Spring|Still|Western|Wild","Anchor|Arch|Aspen|Banner|Bell|Bramble|Brook|Cairn|Cedar|Chapel|Clover|Crest|Crown|Dale|Deer|Dove|Elm|Falcon|Fern|Field|Flame|Fountain|Gate|Harbor|Hearth|Heron|Horizon|Iris|Lantern|Lark|Lily|Maple|Marsh|Mill|Orchard|Pearl|Pheasant|Pine|Quarry|Raven|Reed|Ridge|Rose|Sparrow|Spire|Summit|Thorn|Tower|Trail|Willow"),
        Compound("Alder|Birch|Briar|Cinder|Cloud|Dawn|Dusk|Fennel|Hazel|Holly|Juniper|Linden|Moon|Moss|Rowan|Rush|Saffron|Star|Thistle|Yew","bank|bourne|burn|cliff|combe|croft|fell|glen|hurst|lea|moor|reach|shaw|stead|wick")
    },"Open English modifier/noun phrases plus traditional joined roots and endings; no terrain inputs.");

    // Explicit inflected adjective pools preserve agreement without
    // imposing any semantic affinity between a noun and its modifier.
    private static readonly SuefToponymLexicon Portuguese=new(SuefLinguisticMatrix.Portuguese,new[]
    {
        Phrase("Farol|Sino|Cedro|Freixo|Falcão|Cervo|Trigo|Granito|Arco|Jardim|Moinho|Claustro|Castelo|Mirante|Caminho|Horizonte|Bosque|Remanso|Rochedo|Estreito|Pomar|Pinhal|Louvor|Alvorecer|Refúgio","Alto|Amplo|Antigo|Azul|Belo|Branco|Brando|Bravio|Brilhante|Calmo|Castanho|Celeste|Claro|Coberto|Distante|Encantado|Escarlate|Escuro|Esplêndido|Eterno|Fecundo|Firme|Florido|Formoso|Frio|Generoso|Glorioso|Grande|Ilustre|Imenso|Livre|Luminoso|Manso|Misterioso|Nobre|Novo|Oculto|Pacífico|Pálido|Pequeno|Perene|Plácido|Prateado|Próspero|Radiante|Régio|Remoto|Rubro|Sereno|Vasto"),
        Phrase("Bruma|Aurora|Acácia|Amendoeira|Oliveira|Andorinha|Garça|Cotovia|Hera|Lavanda|Rosa|Pérola|Âncora|Torre|Ponte|Fonte|Gruta|Colina|Charneca|Enseada|Ribeira|Vereda|Várzea|Memória|Alameda","Alta|Ampla|Antiga|Azul|Bela|Branca|Branda|Bravia|Brilhante|Calma|Castanha|Celeste|Clara|Coberta|Distante|Encantada|Escarlate|Escura|Esplêndida|Eterna|Fecunda|Firme|Florida|Formosa|Fria|Generosa|Gloriosa|Grande|Ilustre|Imensa|Livre|Luminosa|Mansa|Misteriosa|Nobre|Nova|Oculta|Pacífica|Pálida|Pequena|Perene|Plácida|Prateada|Próspera|Radiante|Régia|Remota|Rubra|Serena|Vasta")
    },"Open Portuguese noun/adjective phrases, with separate grammatical genders; no terrain inputs.");

    private static readonly SuefToponymLexicon Spanish=new(SuefLinguisticMatrix.Spanish,new[]
    {
        Phrase("Alcázar|Almendro|Altar|Barranco|Bastión|Ciervo|Clavel|Coral|Cuervo|Estandarte|Fresno|Gavilán|Hayedo|Jazmín|Laurel|Manantial|Mirador|Naranjo|Olmo|Pedernal|Roble|Santuario|Sendero|Trigal|Umbral","Abierto|Amable|Ámbar|Antiguo|Ardiente|Azul|Blanco|Boreal|Brillante|Calado|Callado|Carmesí|Celeste|Claro|Dichoso|Distante|Dorado|Dulce|Elevado|Escondido|Esmeralda|Espacioso|Estrellado|Fecundo|Fiel|Florido|Fugaz|Gallardo|Gentil|Gris|Hermoso|Ilustre|Indómito|Lejano|Limpio|Lúcido|Magnífico|Manso|Morado|Nevado|Nítido|Noble|Olvidado|Perdido|Plácido|Remoto|Rosado|Sereno|Solemne|Venerable"),
        Phrase("Atalaya|Azucena|Bahía|Campana|Candela|Cañada|Cascada|Cigüeña|Concha|Cornisa|Corona|Dehesa|Encina|Ermita|Espiga|Fortaleza|Gaviota|Hoguera|Ladera|Llanura|Marisma|Montaña|Ráfaga|Sabina|Senda","Abierta|Amable|Ámbar|Antigua|Ardiente|Azul|Blanca|Boreal|Brillante|Calada|Callada|Carmesí|Celeste|Clara|Dichosa|Distante|Dorada|Dulce|Elevada|Escondida|Esmeralda|Espaciosa|Estrellada|Fecunda|Fiel|Florida|Fugaz|Gallarda|Gentil|Gris|Hermosa|Ilustre|Indómita|Lejana|Limpia|Lúcida|Magnífica|Mansa|Morada|Nevada|Nítida|Noble|Olvidada|Perdida|Plácida|Remota|Rosada|Serena|Solemne|Venerable")
    },"Independently curated Spanish noun and postposed modifier pools, explicit grammatical agreement and no geographic screening.");

    private static readonly SuefToponymLexicon French=new(SuefLinguisticMatrix.French,new[]
    {
        Phrase("Aigle|Arceau|Bastion|Beffroi|Bocage|Bouclier|Canal|Cèdre|Châtaignier|Chêne|Colombier|Corbeau|Coteau|Courtil|Cyprès|Donjon|Écu|Étendard|Faucon|Hêtre|Laurier|Merle|Moulin|Orme|Verger","Abrité|Aérien|Alpin|Ambré|Ancien|Argenté|Ardent|Azur|Boisé|Brillant|Brumeux|Caché|Céleste|Charmant|Clair|Cuivré|Désert|Doré|Douillet|Doux|Éclatant|Égaré|Émeraude|Endormi|Enchanté|Éternel|Fidèle|Fleuri|Hardi|Heureux|Immense|Joyeux|Lointain|Lumineux|Lustré|Majestueux|Mystérieux|Neigeux|Noble|Paisible|Pourpre|Radieux|Rare|Retiré|Royal|Serein|Silencieux|Sombre|Vaillant|Verdoyant"),
        Phrase("Abbaye|Abeille|Aigrette|Anse|Aubépine|Aurore|Bruyère|Cime|Clairière|Colombe|Combe|Couronne|Églantine|Étoile|Falaise|Flèche|Fontaine|Garenne|Grange|Hirondelle|Lisière|Louve|Prairie|Rocaille|Vallée","Abritée|Aérienne|Alpine|Ambrée|Ancienne|Argentée|Ardente|Azur|Boisée|Brillante|Brumeuse|Cachée|Céleste|Charmante|Claire|Cuivrée|Déserte|Dorée|Douillette|Douce|Éclatante|Égarée|Émeraude|Endormie|Enchantée|Éternelle|Fidèle|Fleurie|Hardie|Heureuse|Immense|Joyeuse|Lointaine|Lumineuse|Lustrée|Majestueuse|Mystérieuse|Neigeuse|Noble|Paisible|Pourpre|Radieuse|Rare|Retirée|Royale|Sereine|Silencieuse|Sombre|Vaillante|Verdoyante")
    },"Independently curated French noun and postposed modifier pools, explicit grammatical agreement and no geographic screening.");

    private static readonly SuefToponymLexicon Italian=new(SuefLinguisticMatrix.Italian,new[]
    {
        Phrase("Abete|Acero|Altare|Aratro|Campanile|Capriolo|Carpino|Cavaliere|Cipresso|Colle|Corallo|Dardo|Faro|Fico|Fienile|Frassino|Giglio|Grano|Leccio|Melo|Monastero|Nibbio|Olivo|Pergolato|Portico","Acceso|Allegro|Alpino|Ambrato|Ancestrale|Antico|Argenteo|Armonioso|Aureo|Azzurro|Beato|Candido|Celeste|Chiaro|Coraggioso|Dorato|Eterno|Fedele|Fertile|Fiero|Fiorito|Fragrante|Gentile|Glorioso|Grigio|Illustre|Incantato|Infinito|Lontano|Lucente|Lunare|Mansueto|Meridiano|Mite|Nascosto|Nebuloso|Nevoso|Nobile|Quieto|Radioso|Regale|Remoto|Roseo|Sacro|Selvaggio|Sereno|Silvestre|Ventoso|Vasto|Vermiglio"),
        Phrase("Anfora|Aquila|Baita|Basilica|Betulla|Cascina|Cetra|Chiusa|Cicogna|Conca|Contrada|Duna|Edera|Felce|Fiamma|Ghirlanda|Ginestra|Loggia|Lucciola|Magnolia|Quercia|Rondine|Rugiada|Terrazza|Vite","Accesa|Allegra|Alpina|Ambrata|Ancestrale|Antica|Argentea|Armoniosa|Aurea|Azzurra|Beata|Candida|Celeste|Chiara|Coraggiosa|Dorata|Eterna|Fedele|Fertile|Fiera|Fiorita|Fragrante|Gentile|Gloriosa|Grigia|Illustre|Incantata|Infinita|Lontana|Lucente|Lunare|Mansueta|Meridiana|Mite|Nascosta|Nebulosa|Nevosa|Nobile|Quieta|Radiosa|Regale|Remota|Rosea|Sacra|Selvaggia|Serena|Silvestre|Ventosa|Vasta|Vermiglia")
    },"Independently curated Italian noun and postposed modifier pools, explicit grammatical agreement and no geographic screening.");

    private static readonly SuefToponymLexicon German=new(SuefLinguisticMatrix.German,new[]
    {
        Compound("Abend|Adler|Ahorn|Bernstein|Birken|Buchen|Drachen|Eber|Eichen|Eisen|Falken|Farn|Fichten|Flieder|Frieden|Frost|Glocken|Gold|Habicht|Hasel|Heide|Hirsch|Honig|Kaiser|Kastanien|Kiefern|Kranich|Kronen|Kupfer|Lerchen|Licht|Linden|Marmor|Mond|Nebel|Raben|Regen|Rosen|Schnee|Schwanen|Silber|Sonnen|Sternen|Tannen|Tauben|Wacholder|Weiden|Wiesen|Wolken|Zedern","au|bach|berg|bogen|born|bronn|brück|burg|damm|dorf|feld|fels|forst|furt|garten|grund|hain|hall|halde|hang|kloster|heim|hof|holm|horn|höhe|kammer|klamm|klippe|kopf|kranz|kuppe|land|leite|mark|moor|mühle|quell|rain|ried|rode|ruh|schanze|stein|tal|tor|turm|ufer|wald|warte")
    },"Independently curated German compound stems and place-name endings; fixed linking forms, broad semantic freedom, no terrain input.");

    private static readonly SuefToponymLexicon Dutch=new(SuefLinguisticMatrix.Dutch,new[]
    {
        Compound("Avond|Baken|Barnsteen|Berk|Beuken|Bliksem|Bloesem|Brons|Dageraad|Dassen|Distel|Donder|Droom|Duiven|Eiken|Elzen|Esdoorn|Fluweel|Ganzen|Goud|Hulst|Hazelaar|Herten|Honing|Iepen|IJzer|Jasmijn|Kersen|Klaver|Koper|Koren|Kraaien|Kristal|Linden|Maan|Merel|Morgen|Nevel|Noten|Olmen|Parel|Reiger|Rozen|Saffraan|Sneeuw|Valken|Vlam|Wilgen|Zilver|Zonne","baai|beek|berg|bos|brug|burg|dam|dal|dijk|donk|dorp|duin|gaard|gracht|grens|grind|grond|haag|heide|hoek|hof|hol|hoogte|horst|kamp|kapel|kloof|kroon|kust|laan|land|meer|molen|poort|rade|rand|riet|ring|rots|schans|singel|sluis|spits|steen|terp|tocht|toren|veen|veld|waard")
    },"Independently curated Dutch compound stems and place-name endings; fixed linking forms, broad semantic freedom, no terrain input.");

    private static readonly SuefToponymLexicon Russian=new(SuefLinguisticMatrix.Russian,new[]
    {
        Phrase("Alyy|Barkhatnyy|Belyy|Blagorodnyy|Blistatelnyy|Bronzovyy|Buryy|Vecherniy|Vesenniy|Vesyolyy|Vetrenyy|Volnyy|Gornyy|Goryachiy|Divnyy|Dobryy|Drevniy|Zavetnyy|Zelyonyy|Zimniy|Zolotoy|Izumrudnyy|Kamenistyy|Kedrovyy|Khrustalnyy|Lazurnyy|Ledyanoy|Lesnoy|Letniy|Lunnyy|Mednyy|Moguchiy|Mramornyy|Nadezhnyy|Nebesnyy|Nezhnyy|Ognennyy|Otradnyy|Peschanyy|Pryamoy|Raduzhnyy|Rassvetnyy|Severnyy|Serebristyy|Siniy|Svetlyy|Tikhiy|Tumannyy|Yantarnyy|Yasnyy","Bereg|Bor|Brod|Val|Vostok|Grad|Grot|Dub|Zakat|Zaslon|Istok|Klyuch|Kolokol|Kurgan|Les|Mayak|Most|Mys|Obryv|Oryol|Ostrov|Rodnik|Sokol|Utyos|Vozdukh"),
        Phrase("Alaya|Barkhatnaya|Belaya|Blagorodnaya|Blistatelnaya|Bronzovaya|Buraya|Vechernyaya|Vesennyaya|Vesyolaya|Vetrenaya|Volnaya|Gornaya|Goryachaya|Divnaya|Dobraya|Drevnyaya|Zavetnaya|Zelyonaya|Zimnyaya|Zolotaya|Izumrudnaya|Kamenistaya|Kedrovaya|Khrustalnaya|Lazurnaya|Ledyanaya|Lesnaya|Letnyaya|Lunnaya|Mednaya|Moguchaya|Mramornaya|Nadezhnaya|Nebesnaya|Nezhnaya|Ognennaya|Otradnaya|Peschanaya|Pryamaya|Raduzhnaya|Rassvetnaya|Severnaya|Serebristaya|Sinyaya|Svetlaya|Tikhaya|Tumannaya|Yantarnaya|Yasnaya","Beryoza|Bukhta|Volna|Gora|Dolina|Zarya|Zvezda|Zemlya|Iva|Kosa|Laguna|Lipa|Luna|Mechta|Melnitsa|Polyana|Reka|Roshcha|Skala|Sosna|Tishina|Tropa|Chayka|Rosa|Yagoda")
    },"Independently curated Russian preposed adjective and noun pools; explicit singular gender agreement, editorial Latin transliteration, no terrain input.");

    private static readonly SuefToponymLexicon Polish=new(SuefLinguisticMatrix.Polish,new[]
    {
        Phrase("Aksamitny|Biały|Błękitny|Brązowy|Bursztynowy|Cichy|Cienisty|Cudowny|Czerwony|Dawny|Daleki|Dostojny|Dziki|Górski|Gwiezdny|Jasny|Jesienny|Kasztanowy|Koralowy|Królewski|Kryształowy|Leśny|Letni|Lodowy|Łagodny|Mglisty|Miedziany|Nocny|Nowy|Ognisty|Perłowy|Północny|Promienny|Purpurowy|Radosny|Rozległy|Różany|Słoneczny|Srebrny|Stary|Szafirowy|Świetlisty|Tajemniczy|Uroczy|Wiosenny|Wolny|Wschodni|Zielony|Zimowy|Złoty","Bór|Brzeg|Brzask|Dąb|Dwór|Dzwon|Gaj|Głaz|Gościniec|Gród|Jastrząb|Jar|Kasztan|Klasztor|Klon|Kurhan|Las|Most|Ogród|Orzeł|Potok|Sokół|Szlak|Wąwóz|Zamek"),
        Phrase("Aksamitna|Biała|Błękitna|Brązowa|Bursztynowa|Cicha|Cienista|Cudowna|Czerwona|Dawna|Daleka|Dostojna|Dzika|Górska|Gwiezdna|Jasna|Jesienna|Kasztanowa|Koralowa|Królewska|Kryształowa|Leśna|Letnia|Lodowa|Łagodna|Mglista|Miedziana|Nocna|Nowa|Ognista|Perłowa|Północna|Promienna|Purpurowa|Radosna|Rozległa|Różana|Słoneczna|Srebrna|Stara|Szafirowa|Świetlista|Tajemnicza|Urocza|Wiosenna|Wolna|Wschodnia|Zielona|Zimowa|Złota","Brama|Brzezina|Czapla|Dolina|Grota|Gwiazda|Jabłoń|Jaskółka|Jodła|Korona|Kotlina|Latarnia|Łąka|Mewa|Mgła|Ostoja|Polana|Przełęcz|Róża|Rzeka|Skała|Sosna|Strażnica|Wierzba|Zatoka")
    },"Independently curated Polish preposed adjective and noun pools; explicit singular gender agreement, Polish diacritics, no terrain input.");

    private static readonly SuefToponymLexicon Chinese=new(SuefLinguisticMatrix.Chinese,new[]
    {
        Compound("Jin|Yin|Yu|Tong|Tie|Qing|Bai|Hong|Zi|Bi|Cang|Xuan|Cui|Dan|Chi|Huang|Mo|Zhao|Rui|Fu|An|Ning|Le|Kang|Ming|Guang|Hui|Yao|Chen|Mu|Xing|Yue|Ri|Yun|Xue|Shuang|Lei|Chun|Qiu|Dong|Xia|Nan|Bei|Chang|Yong|Xin|Hao|Heng|Sheng|Lan","shan|ling|feng|yan|ya|gu|he|jiang|xi|quan|hu|ze|wan|gang|hai|tan|zhou|dao|yuan|ping|ye|lin|sen|shu|song|zhu|mei|qiao|men|cheng|bao|ting|tai|lou|ta|ge|gong|tang|dian|guan|zhuang|cun|zhen|pu|du|jing|lu|jie|xiang|fang")
    },"Mandarin Pinyin-style untoned Latin readings of meaningful modifiers and place/nature elements; editorial joined display, no terrain input.");

    private static readonly SuefToponymLexicon Japanese=new(SuefLinguisticMatrix.Japanese,new[]
    {
        Compound("Aka|Ao|Shiro|Kuro|Midori|Murasaki|Kin|Gin|Tama|Asa|Yugure|Haru|Natsu|Aki|Fuyu|Hoshi|Tsuki|Hana|Kumo|Yuki|Kiri|Kaze|Ame|Niji|Sora|Hikari|Kage|Matsu|Sugi|Take|Ume|Sakura|Yanagi|Momiji|Kaede|Kashi|Kuri|Momo|Fuji|Hagi|Kiku|Tsubaki|Tsuru|Taka|Kiji|Suzume|Chidori|Kitsune|Shika|Usagi","yama|oka|dake|mine|mori|hayashi|hara|no|tani|sawa|kawa|ike|numa|umi|hama|ura|saki|shima|se|taki|izumi|ido|michi|hashi|machi|mura|sato|yashiki|dera|miya|mon|kura|tsuka|ishi|iwa|kubo|zaka|da|hata|sono|en|tsuji|guchi|to|wada|fuchi|maru|hori|zono|nami")
    },"Meaningful Japanese roots and attested types of place-name ending, fixed editorial Latin readings without contextual sound-change inference; no terrain input.");

    private static readonly SuefToponymLexicon Korean=new(SuefLinguisticMatrix.Korean,new[]
    {
        Compound("Achim|Jeonyeok|Saebyeok|Noeul|Haneul|Gureum|Baram|Nun|Bi|Iseul|Seori|Angae|Haetsal|Dalbit|Byeolbit|Bom|Gaeul|Gyeoul|Yeoreum|Hae|Dal|Byeol|Bada|Sonamu|Daenamu|Beodeul|Danpung|Eunhaeng|Maehwa|Moran|Jindallae|Deulgukhwa|Yeonkkot|Nari|Jebi|Hak|Sae|Nabi|Gorae|Yeou|Tokki|Saseum|Geobugi|Daramjwi|Jinju|Sujeong|Geum|Eun|Bidan|Kkum","san|bong|deung|maru|gogae|jae|teo|deul|beol|gol|gok|sup|naru|gang|cheon|ho|yeon|mot|saem|mul|gae|po|man|got|seom|do|am|bawi|dol|dae|jeong|mun|gwan|gung|seong|tap|dang|sa|gyo|jin|hang|ri|maeul|dong|chon|gil|madang|tteul|gul|dam")
    },"Meaningful Korean vocabulary and geographic or settlement elements, editorial joined Revised Romanization-style readings; no automatic sound changes or terrain input.");

    private static readonly SuefToponymLexicon Arabic=new(SuefLinguisticMatrix.Arabic,new[]
    {
        Phrase("Wadi|Jabal|Tall|Ras|Bab|Qasr|Hisn|Burj|Jisr|Nahr|Bahr|Khalij|Marsa|Mina|Shati|Sahl|Marj|Haql|Ain|Bir|Dar|Maqam|Dayr|Suq|Khan|Qubbat|Madinat|Qaryat|Jazirat|Rawdat|Hadiqat|Qanat|Sadd|Karm|Bustan|Saqiyat|Mazraat|Raml|Sakhr|Kahf|Ghar|Darb|Tariq|Mamar|Midan|Markaz|Manar|Hajar|Jurf|Hawd","al Qamar|al Shams|al Najm|al Fajr|al Layl|al Subh|al Nur|al Zill|al Sahab|al Matar|al Barq|al Thalj|al Rih|al Nada|al Badr|al Ward|al Yasmin|al Rayhan|al Nakhil|al Zaytun|al Tin|al Rumman|al Lawz|al Sidr|al Arz|al Qamh|al Dhahab|al Fidda|al Nuhas|al Marjan|al Lulu|al Yaqut|al Anbar|al Misk|al Harir|al Saqr|al Nasr|al Ghazal|al Asad|al Faras|al Hamam|al Hudhud|al Bulbul|al Amal|al Salam|al Wafa|al Majd|al Karam|al Hikma|al Farah")
    },"Arabic construct-state noun phrases with explicit definite al particle and editorial Latin spellings; fixed construct forms, no contextual assimilation or terrain input.");

    private static readonly SuefToponymLexicon Turkish=new(SuefLinguisticMatrix.Turkish,new[]
    {
        Compound("Ak|Al|Kara|Gök|Boz|Sarı|Yeşil|Kızıl|Mor|Ulu|Yüce|Büyük|Küçük|Eski|Yeni|Güzel|Serin|Ilık|Sıcak|Soğuk|Aydın|Parlak|Geniş|Dar|Uzun|Kısa|Yassı|Sarp|Dik|Düz|Yalçın|Sessiz|Şen|Şirin|Issız|Sakin|Duru|Berrak|Temiz|Gür|Bol|Bereketli|Kutlu|Güçlü|Sağlam|Engin|Yüksek|İnce|Kalın|Tatlı","pınar|dere|tepe|dağ|kaya|taş|su|göl|ova|yurt|kent|köy|hisar|kale|saray|konak|han|köprü|kapı|yol|geçit|bel|sırt|yamaç|bayır|kır|yayla|orman|koru|çam|meşe|ardıç|kavak|söğüt|çınar|fidan|dal|yaprak|çiçek|gül|lale|bahçe|tarla|bağ|çayır|koy|liman|ada|burun|ırmak")
    },"Turkish adjective and noun compounds in an editorial joined place-name style; Turkish characters preserved, no inflection or terrain input.");

    private static readonly SuefToponymLexicon Persian=new(SuefLinguisticMatrix.Persian,new[]
    {
        Phrase("Kuh e|Dasht e|Bagh e|Rud e|Pol e|Borj e|Qasr e|Kakh e|Dezh e|Shahr e|Deh e|Kuy e|Marz e|Band e|Sang e|Takht e|Darband e|Tang e|Keshtzar e|Gozar e|Rah e|Meydan e|Bazar e|Mahal e|Manzel e|Manzar e|Sahil e|Khalij e|Kenar e|Gonbad e|Karvansaray e|Golshan e|Golzar e|Bostan e|Chaman e|Marghzar e|Bam e|Daman e|Sarv e|Chenar e|Bid e|Nahal e|Gol e|Sonbol e|Anar e|Morgh e|Shahin e|Simorgh e|Akhtar e|Mehr e","Roshan|Tireh|Zarrin|Simin|Laal|Nilgun|Firuzeh|Sabz|Sorkh|Sefid|Siah|Banafsheh|Now|Kohan|Bozorg|Kuchak|Boland|Dur|Nazdik|Aram|Khamush|Shad|Khosh|Narm|Sakht|Pak|Saf|Noorani|Delneshin|Delara|Azad|Javid|Paydar|Ostovar|Tavana|Farakh|Vasi|Sard|Garm|Bahari|Payizi|Zemestani|Barfani|Barani|Taban|Derakhshan|Foruzan|Asemani|Royayi|Marmarin")
    },"Persian noun and modifier phrases with explicit ezafe e after selected consonant-final heads; compact editorial Latin display, no terrain input.");

    private static readonly SuefToponymLexicon MalayIndonesian=new(SuefLinguisticMatrix.MalayIndonesian,new[]
    {
        Phrase("Bukit|Gunung|Lembah|Dataran|Rimba|Hutan|Taman|Kebun|Ladang|Sawah|Padang|Sungai|Tasik|Telaga|Pantai|Teluk|Tanjung|Pulau|Selat|Kuala|Muara|Air|Batu|Pasir|Karang|Gua|Kota|Kampung|Desa|Dusun|Bandar|Istana|Balai|Pintu|Jambatan|Menara|Benteng|Dermaga|Bunga|Melati|Teratai|Bambu|Kelapa|Beringin|Cendana|Meranti|Rusa|Rajawali|Merpati|Pelangi","Abadi|Agung|Aman|Asri|Baru|Bening|Besar|Biru|Cahaya|Cemerlang|Cerah|Damai|Elok|Emas|Fajar|Gemilang|Harum|Hijau|Indah|Jernih|Kencana|Kecil|Kekal|Kenanga|Lestari|Luhur|Makmur|Manis|Megah|Mekar|Merah|Mulia|Murni|Nyaman|Perak|Permai|Putih|Raya|Rindang|Sakti|Sari|Sejahtera|Selaras|Sentosa|Sejuk|Suci|Suria|Teduh|Tenang|Utama")
    },"Shared Malay-Indonesian editorial inventory of noun heads and postposed descriptive or nominal modifiers; recognizable regional vocabulary rather than a claim of identical usage in both languages. No terrain input.");

    private static readonly SuefToponymLexicon Thai=new(SuefLinguisticMatrix.Thai,new[]
    {
        Phrase("Ban|Mueang|Wiang|Nakhon|Khet|Tambon|Khok|Non|Don|Noen|Doi|Phu|Khao|Pha|Hin|Tham|Pa|Dong|Suan|Thung|Na|Rai|Nong|Bueng|Huai|Khlong|Nam|Wang|Bo|Sa|Than|Namtok|Thale|Ao|Hat|Ko|Laem|Pak|Tha|Saphan|Pratu|Wat|Sala|Prasat|Chedi|Pong|Lan|Khum|Kaeng|Samnak","Thong|Ngoen|Phet|Kaeo|Muk|Daeng|Hom|Dam|Khiao|Fa|Lueang|Som|Ngam|Mai|Kao|Yai|Noi|Sung|Tam|Kwang|Yao|Chai|Suk|Santi|Si|Siri|Rung|Dao|Duean|Tawan|Chan|Saeng|Fon|Mok|Lom|Bua|Mali|Kulap|Dok|Sak|Sai|Phai|Yang|Mak|Maphrao|Nok|Hong|Chang|Suea|Krachang")
    },"Thai place and nature heads with postposed modifiers or meaningful nouns, spaced editorial Latin readings without tones or context-sensitive spelling. No terrain input.");

    private static readonly SuefToponymLexicon Vietnamese=new(SuefLinguisticMatrix.Vietnamese,new[]
    {
        Phrase("Núi|Đồi|Đèo|Dốc|Thung|Rừng|Vườn|Ruộng|Đồng|Bãi|Cồn|Gò|Sông|Suối|Hồ|Ao|Đầm|Giếng|Thác|Biển|Vịnh|Đảo|Bến|Cầu|Đường|Cổng|Tháp|Thành|Làng|Xóm|Phố|Chợ|Đình|Chùa|Miếu|Đền|Điện|Cung|Lầu|Nhà|Tre|Trúc|Thông|Mai|Sen|Lan|Hạc|Én|Sáo|Trăng","An|Bạch|Bình|Cẩm|Cao|Cát|Châu|Chiêu|Dạ|Diệu|Đông|Đức|Hạ|Hải|Hạnh|Hiền|Hiển|Hoa|Hoàng|Hồng|Huy|Hưng|Khánh|Kim|Lam|Linh|Long|Lộc|Minh|Nam|Ngọc|Nhật|Ninh|Phúc|Phú|Quang|Quý|Sơn|Tân|Thanh|Thái|Thiên|Thịnh|Thu|Thụy|Tiên|Tĩnh|Trường|Vân|Vĩnh")
    },"Vietnamese noun heads with postposed evocative nominal or descriptive elements, including conventional Sino-Vietnamese morphemes; preserve Vietnamese diacritics. No terrain input.");

    private static readonly SuefToponymLexicon Punjabi=new(SuefLinguisticMatrix.Punjabi,new[]
    {
        Phrase("Anmol|Azaad|Abaad|Adbhut|Amar|Asmani|Badami|Barfani|Bemisaal|Buland|Chamakdaar|Dilkash|Durlabh|Gambhir|Garam|Gulabi|Gulzar|Haseen|Jamuni|Kashni|Khaas|Khush|Khushhaal|Komal|Laal|Madhur|Mahan|Makhmali|Mashhoor|Naram|Nayab|Nirmal|Pahari|Paak|Pavittar|Puratan|Rangeen|Reshmi|Roshan|Sakht|Samundari|Shaant|Shandaar|Sundar|Udaas|Vishaal|Zordaar|Firozi|Kudrati|Itihaasik","Pind|Shehar|Qila|Kot|Dera|Haveli|Darwaza|Burj|Pul|Rasta|Vehra|Chubara|Khooh|Baoli|Talab|Sarovar|Dariya|Nadi|Nala|Chashma|Jharna|Pahaar|Tibba|Choti|Maidan|Jangal|Baagh|Khet|Rukh|Pippal|Bohar|Tahli|Nim|Kikar|Amb|Ber|Gulab|Kamal|Chambeli|Mor|Koyal|Baaz|Kabootar|Hiran|Chann|Tara|Suraj|Badal|Savera|Lehar")
    },"Independent Punjabi invariant descriptive modifiers and noun heads, including ordinary shared regional vocabulary; editorial Latin readings without gender-changing adjectives, no terrain input.");

    private static readonly SuefToponymLexicon Bengali=new(SuefLinguisticMatrix.Bengali,new[]
    {
        Phrase("Shonar|Rupali|Neel|Shobuj|Lal|Shada|Kalo|Golapi|Beguni|Holud|Komola|Dhushor|Ujjwal|Nirmol|Shanto|Nirob|Shundor|Modhur|Komol|Bishal|Khudro|Prachin|Notun|Chiroton|Ochin|Durer|Shishirbheja|Roudrojjwal|Meghla|Kuashachchhanno|Brishtibheja|Chhayamoy|Phulbhora|Shyamal|Shital|Ushno|Molin|Mrinmoy|Pathure|Balumoy|Sphatik|Muktomoy|Chondoner|Anondomoy|Mongolmoy|Shubho|Pobitro|Oporup|Mohoniyo|Surobhito","Gram|Nogor|Para|Palli|Bazar|Ghat|Setu|Duar|Minar|Mondir|Prasad|Kuthi|Dighi|Pukur|Jhil|Nodi|Khal|Bil|Char|Dip|Sagor|Pahar|Tila|Upotyoka|Math|Bon|Jongol|Bagan|Bithi|Udyan|Bansh|Bot|Ashwattha|Shimul|Palash|Kodom|Krishnochura|Bokul|Jui|Shapla|Padma|Doyel|Shalik|Kokil|Bok|Horin|Chand|Tara|Megh|Batash")
    },"Independent Bengali preposed descriptive modifiers and noun heads, with readable editorial Latin spellings and no gender inflection or terrain input.");

    internal static IReadOnlyList<SuefLinguisticMatrix> CompletedMatrices {get;}=
        Array.AsReadOnly(new[]{SuefLinguisticMatrix.English,SuefLinguisticMatrix.Chinese,SuefLinguisticMatrix.Spanish,
            SuefLinguisticMatrix.German,SuefLinguisticMatrix.Arabic,SuefLinguisticMatrix.Japanese,SuefLinguisticMatrix.Russian,
            SuefLinguisticMatrix.MalayIndonesian,SuefLinguisticMatrix.Portuguese,SuefLinguisticMatrix.French,SuefLinguisticMatrix.Turkish,SuefLinguisticMatrix.Italian,
            SuefLinguisticMatrix.Korean,SuefLinguisticMatrix.Dutch,SuefLinguisticMatrix.Polish,SuefLinguisticMatrix.Thai,
            SuefLinguisticMatrix.Persian,SuefLinguisticMatrix.Vietnamese,SuefLinguisticMatrix.Punjabi,SuefLinguisticMatrix.Bengali});

    // All twenty canonical matrices are now represented. Unknown identities
    // remain explicit; never substitute English or personal-name fallback.
    internal static bool TryGet(SuefLinguisticMatrix matrix,out SuefToponymLexicon? lexicon)
    {
        lexicon=matrix switch
        {
            SuefLinguisticMatrix.English=>English,
            SuefLinguisticMatrix.Portuguese=>Portuguese,
            SuefLinguisticMatrix.Spanish=>Spanish,
            SuefLinguisticMatrix.French=>French,
            SuefLinguisticMatrix.Italian=>Italian,
            SuefLinguisticMatrix.German=>German,
            SuefLinguisticMatrix.Dutch=>Dutch,
            SuefLinguisticMatrix.Russian=>Russian,
            SuefLinguisticMatrix.Polish=>Polish,
            SuefLinguisticMatrix.Chinese=>Chinese,
            SuefLinguisticMatrix.Japanese=>Japanese,
            SuefLinguisticMatrix.Korean=>Korean,
            SuefLinguisticMatrix.Arabic=>Arabic,
            SuefLinguisticMatrix.Turkish=>Turkish,
            SuefLinguisticMatrix.Persian=>Persian,
            SuefLinguisticMatrix.MalayIndonesian=>MalayIndonesian,
            SuefLinguisticMatrix.Thai=>Thai,
            SuefLinguisticMatrix.Vietnamese=>Vietnamese,
            SuefLinguisticMatrix.Punjabi=>Punjabi,
            SuefLinguisticMatrix.Bengali=>Bengali,
            _=>null
        };
        return lexicon is not null;
    }
}
