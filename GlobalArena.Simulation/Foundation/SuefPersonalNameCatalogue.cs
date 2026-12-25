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
    BetawiPersonalName=4,
    PunjabiGenderedDesignation=5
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
        var expectedPattern=matrix switch
        {
            SuefLinguisticMatrix.MalayIndonesian=>SuefPersonalNamePattern.BetawiPersonalName,
            SuefLinguisticMatrix.Punjabi=>SuefPersonalNamePattern.PunjabiGenderedDesignation,
            _=>SuefPersonalNamePattern.GivenAndFamily
        };
        if(pattern!=expectedPattern)
            throw new ArgumentException("Unsupported linguistic pattern for matrix.");
        Matrix=matrix;
        Pattern=pattern;
        Masculine=Validate(masculine,25,50);
        Feminine=Validate(feminine,25,50);
        int familyCount=matrix switch
        {
            SuefLinguisticMatrix.MalayIndonesian=>0,
            SuefLinguisticMatrix.Punjabi=>2,
            SuefLinguisticMatrix.Thai or SuefLinguisticMatrix.Vietnamese=>25,
            SuefLinguisticMatrix.Bengali=>30,
            SuefLinguisticMatrix.Korean or SuefLinguisticMatrix.Arabic or SuefLinguisticMatrix.Persian=>50,
            _=>100
        };
        FamilyNames=Validate(familyNames,familyCount,familyCount);
        if(pattern==SuefPersonalNamePattern.GivenAndFamily&&
            (Masculine.Concat(Feminine).Any(n=>!SingleComponent(n))||
             FamilyNames.Any(n=>!CompactFamilyName(matrix,n))))
            throw new ArgumentException("Display names require one given and one family component; only admitted particles may extend a family name.");
        if(pattern==SuefPersonalNamePattern.BetawiPersonalName&&
            Masculine.Concat(Feminine).Any(n=>n.Split(' ').Length>2||n.Split(' ').Any(p=>!SingleComponent(p))))
            throw new ArgumentException("Betawi complete display forms must contain one or two components.");
        if(pattern==SuefPersonalNamePattern.PunjabiGenderedDesignation&&
            (!FamilyNames.SequenceEqual(new[]{"Singh","Kaur"},StringComparer.Ordinal)||
             Masculine.Concat(Feminine).Any(n=>!SingleComponent(n))))
            throw new ArgumentException("Punjabi display uses one given component and fixed Singh/Kaur designations.");
        Provenance=provenance;
    }

    private static bool SingleComponent(string value)
        =>value.Length!=0&&!value.Any(c=>char.IsWhiteSpace(c)||c=='-'||c=='‐'||c=='‑');

    // Particles are permitted only as part of a single family name, not
    // as permission to concatenate surnames. Extend explicitly per grammar.
    private static bool CompactFamilyName(SuefLinguisticMatrix matrix,string value)
    {
        var parts=value.Split(' ');
        if(!parts.All(SingleComponent))return false;
        if(parts.Length==1)return true;
        var prefix=string.Join(" ",parts.Take(parts.Length-1)).ToLowerInvariant();
        return matrix switch
        {
            SuefLinguisticMatrix.Spanish=>prefix is "de" or "del" or "de la" or "de los" or "de las",
            SuefLinguisticMatrix.Portuguese=>prefix is "de" or "da" or "do" or "das" or "dos",
            SuefLinguisticMatrix.French=>prefix is "de" or "du" or "des" or "de la",
            SuefLinguisticMatrix.Dutch=>prefix is "van" or "van de" or "van den" or "van der" or "de" or "ter" or "ten",
            SuefLinguisticMatrix.German=>prefix is "von" or "von der" or "zu" or "zur" or "zum",
            SuefLinguisticMatrix.Italian=>prefix is "di" or "de" or "da" or "della" or "del",
            SuefLinguisticMatrix.Arabic=>prefix is "el",
            _=>false
        };
    }

    private static IReadOnlyList<string> Validate(IEnumerable<string> values,int minimum,int maximum)
    {
        ArgumentNullException.ThrowIfNull(values);
        var rows=values.ToArray();
        if((rows.Length<minimum||rows.Length>maximum)||rows.Any(s=>string.IsNullOrWhiteSpace(s)||s!=s.Trim()||
            !s.IsNormalized(NormalizationForm.FormC)||s.Any(char.IsControl))||
            rows.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Length)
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

    private static readonly SuefPersonalNameLexicon Spanish=new(SuefLinguisticMatrix.Spanish,
        Split("José|Antonio|Manuel|Francisco|Juan|Pedro|Luis|Ángel|Miguel|Jesús|Rafael|Vicente|Ramón|Joaquín|Fernando|Enrique|Andrés|Emilio|Julián|Félix|Julio|Santiago|Carlos|Tomás|Salvador|Mariano|Agustín|Domingo|Jaime|Alfonso|Eduardo|Ricardo|Pablo|Felipe|Gregorio|Diego|Josep|Eugenio|Alejandro|Alberto|Lorenzo|Sebastián|Ignacio|Alfredo|Joan|Esteban|Benito|Gabriel"),
        Split("María|Carmen|Josefa|Dolores|Francisca|Antonia|Isabel|Pilar|Concepción|Teresa|Juana|Manuela|Rosa|Ana|Mercedes|Rosario|Encarnación|Julia|Ángeles|Ángela|Margarita|Amparo|Consuelo|Luisa|Emilia|Josefina|Victoria|Catalina|Vicenta|Aurora|Felisa|Milagros|Montserrat|Purificación|Esperanza|Asunción|Elena|Matilde|Trinidad|Natividad|Lucía|Petra"),
        Split("García|Rodríguez|González|Fernández|López|Martínez|Sánchez|Pérez|Gómez|Martín|Jiménez|Hernández|Ruiz|Díaz|Moreno|Muñoz|Álvarez|Romero|Gutiérrez|Alonso|Torres|Navarro|Domínguez|Ramírez|Ramos|Vázquez|Gil|Serrano|Morales|Molina|Suárez|Castro|Blanco|Delgado|Ortega|Ortiz|Marín|Rubio|Medina|Núñez|Castillo|Cortés|Sanz|Iglesias|Santos|Garrido|Guerrero|Lozano|Flores|Cruz|Herrera|Cano|Méndez|Peña|León|Prieto|Cabrera|Márquez|Reyes|Gallego|Campos|Vidal|Calvo|Vega|Fuentes|Aguilar|Vargas|Carrasco|Caballero|Nieto|Díez|Rojas|Santana|Giménez|Benítez|Arias|Hidalgo|Montero|Santiago|Pascual|Durán|Mora|Herrero|Lorenzo|Ibáñez|Ferrer|Carmona|Soto|Vicente|Rivera|Silva|Román|Parra|Crespo|Mendoza|Velasco|Pastor|Bravo|Rivas|Moya"),
        "INE 1930s surviving birth-cohort top 50 filtered to simple given names and supplemented with distinct simple names from the pre-1930 cohort; 2024 first-surname top 100. Editorial orthography, not a whole-period birth ranking.");

    private static readonly SuefPersonalNameLexicon French=new(SuefLinguisticMatrix.French,
        Split("Jean|André|Pierre|René|Marcel|Roger|Louis|Henri|Georges|Robert|Maurice|Paul|Joseph|Raymond|Albert|Lucien|Jacques|Charles|Émile|François|Fernand|Eugène|Léon|Gaston|Michel|Gilbert|Auguste|Bernard|Gabriel|Antoine|Jules|Yves|Guy|Alfred|Roland|Julien|Marius|Victor|Edmond|Camille|Édouard|Ernest|Claude|Armand|Alphonse|Francis|Aimé|Étienne|Gustave|Daniel"),
        Split("Marie|Jeanne|Madeleine|Suzanne|Yvonne|Marcelle|Marguerite|Paulette|Renée|Denise|Andrée|Simone|Odette|Germaine|Lucienne|Georgette|Raymonde|Louise|Simonne|Jacqueline|Henriette|Hélène|Anne|Yvette|Geneviève|Marthe|Alice|Fernande|Thérèse|Juliette|Maria|Lucie|Gabrielle|Gisèle|Antoinette|Gilberte|Joséphine|Berthe|Solange|Émilienne|Jeannine|Irène|Élise|Françoise|Rose|Anna|Eugénie|Angèle|Cécile|Paule"),
        Split("Martin|Bernard|Thomas|Petit|Robert|Richard|Dubois|Durand|Moreau|Laurent|Simon|Michel|Lefebvre|Leroy|David|Roux|Morel|Bertrand|Fournier|Girard|Fontaine|Lambert|Dupont|Bonnet|Rousseau|Vincent|Muller|Lefèvre|Faure|André|Mercier|Guérin|Boyer|Blanc|Garnier|Chevalier|François|Legrand|Gauthier|Perrin|Robin|Clément|Morin|Henry|Nicolas|Roussel|Gautier|Mathieu|Masson|Duval|Marchand|Denis|Lemaire|Dumont|Marie|Noël|Meyer|Dufour|Meunier|Blanchard|Brun|Rivière|Lucas|Joly|Giraud|Brunet|Gaillard|Barbier|Gérard|Arnaud|Renard|Roche|Schmitt|Roy|Leroux|Caron|Colin|Vidal|Picard|Roger|Fabre|Aubert|Lemoine|Renaud|Dumas|Payet|Olivier|Lacroix|Philippe|Pierre|Bourgeois|Benoît|Leclerc|Rey|Leclercq|Lecomte|Rolland|Guillaume|Jean|Dupuy"),
        "INSEE 1920 birth first names, top 50 per sex; 1891–2000 family-name frequency inventory with four later-rising Spanish forms replaced by Rolland, Guillaume, Jean and Dupuy from Filae. Editorial accents; not an aggregate 1900–1949 ranking.");

    private static readonly SuefPersonalNameLexicon German=new(SuefLinguisticMatrix.German,
        Split("Hans|Horst|Karl|Günther|Klaus|Gerhard|Peter|Heinz|Helmut|Dieter|Werner|Manfred|Wolfgang|Jürgen|Walter|Rolf|Joachim|Hermann|Herbert|Uwe|Georg|Franz|Kurt|Harald|Ernst|Gerd|Rudolf|Heinrich|Siegfried|Alfred|Otto|Egon|Friedrich|Paul|Wilhelm|Erwin|Erich|Willi|Lothar|Harry|Bernhard|Fritz|Ulrich|Bernd|Rainer|Dietrich|Eckhard|Adolf|Michael|Jens"),
        Split("Gisela|Helga|Ursula|Ingrid|Inge|Renate|Eva|Erika|Christa|Ingeborg|Gerda|Karin|Maria|Waltraud|Ilse|Irmgard|Marianne|Elisabeth|Barbara|Edith|Luise|Brigitte|Hildegard|Sigrid|Monika|Hannelore|Christel|Ruth|Lieselotte|Margot|Rita|Anneliese|Gertrud|Elfriede|Rosemarie|Marion|Jutta|Margarete|Annemarie|Christine|Elke|Lisa|Anna|Vera|Käthe|Margrit|Hertha|Erna|Irma|Else"),
        Split("Müller|Schmidt|Schneider|Fischer|Weber|Meyer|Wagner|Becker|Schulz|Hoffmann|Schäfer|Bauer|Koch|Richter|Klein|Wolf|Schröder|Neumann|Schwarz|Braun|Hofmann|Zimmermann|Schmitt|Hartmann|Krüger|Schmid|Werner|Lange|Schmitz|Meier|Krause|Maier|Lehmann|Huber|Mayer|Herrmann|Köhler|Walter|König|Schulze|Fuchs|Kaiser|Lang|Weiß|Peters|Scholz|Jung|Möller|Hahn|Keller|Vogel|Schubert|Roth|Frank|Friedrich|Beck|Günther|Berger|Winkler|Lorenz|Baumann|Schuster|Kraus|Böhm|Simon|Franke|Albrecht|Winter|Ludwig|Martin|Krämer|Schumacher|Vogt|Jäger|Stein|Otto|Groß|Sommer|Haas|Graf|Heinrich|Seidel|Schreiber|Ziegler|Brandt|Kuhn|Schulte|Dietrich|Kühn|Engel|Pohl|Horn|Sauer|Arnold|Thomas|Bergmann|Busch|Pfeiffer|Voigt|Götz"),
        "Baby-Vornamen.de 1930s average annual ranks (nonofficial reconstruction); Welt 2011 surname frequency list. Period pilot, not 1900–1949 aggregate.");

    private static readonly SuefPersonalNameLexicon Portuguese=new(SuefLinguisticMatrix.Portuguese,
        Split("Manuel|José|António|João|Joaquim|Francisco|Fernando|Carlos|Domingos|Luís|Pedro|Miguel|Augusto|Sebastião|Alfredo|Jerónimo|Henrique|Vicente|Inácio|André|Mário|Eduardo|Artur|Jorge|Alberto|Armando|Aníbal|Américo|Adelino|Álvaro|Antão|Aurélio|Abílio|Afonso|Bernardo|Cândido|Daniel|Ernesto|Estêvão|Filipe|Gaspar|Gonçalo|Humberto|Jaime|Júlio|Leonel|Lourenço|Raul|Rui|Vítor"),
        Split("Maria|Rosa|Ana|Emília|Deolinda|Teresa|Fernanda|Margarida|Joaquina|Ilda|Isabel|Antónia|Catarina|Joana|Francisca|Mariana|Luísa|Josefa|Gertrudes|Domingas|Júlia|Rita|Inês|Adelaide|Adelina|Amélia|Alice|Alzira|Beatriz|Cecília|Clara|Conceição|Cristina|Ermelinda|Eugénia|Fátima|Gracinda|Helena|Idalina|Laura|Leonor|Lídia|Lurdes|Manuela|Natália|Olívia|Palmira|Rosaura|Salomé|Virgínia"),
        Split("Silva|Santos|Ferreira|Pereira|Rodrigues|Costa|Oliveira|Martins|Sousa|Gonçalves|Fernandes|Gomes|Lopes|Marques|Alves|Almeida|Ribeiro|Jesus|Carvalho|Dias|Pinto|Correia|Teixeira|Mendes|Nunes|Conceição|Vieira|Moreira|Soares|Duarte|Cardoso|Monteiro|Pires|Rocha|Coelho|Freitas|Neves|Cruz|Ramos|Reis|Simões|Matos|Antunes|Cunha|Maria|Fonseca|Rosa|Tavares|Machado|Lourenço|Figueiredo|Araújo|Manuel|José|Henriques|Castro|António|Barbosa|Lima|Andrade|Azevedo|Guerreiro|Batista|Abreu|Augusto|Afonso|Faria|Esteves|Magalhães|Pinheiro|Barros|Miranda|Morais|Francisco|Luís|Borges|Brito|Nascimento|Melo|Nogueira|Mota|Baptista|Campos|Gouveia|Jorge|Vaz|Garcia|Amaral|Sá|Gaspar|Vicente|Domingues|Joaquim|Carmo|Pedro|Moura|Neto|Branco|Leite|Valente"),
        "Traditional curated given names informed by Portuguese 1930 registration figures reproduced by Nomes e mais Nomes and historical NÓS Portugueses aggregates, supplemented editorially; Mapa de Sobrenomes top 100 family frequency list. Not exact historical ranks.");

    private static readonly SuefPersonalNameLexicon Italian=new(SuefLinguisticMatrix.Italian,
        Split("Giuseppe|Giovanni|Antonio|Luigi|Francesco|Mario|Angelo|Vincenzo|Salvatore|Domenico|Carlo|Pietro|Paolo|Michele|Giulio|Giorgio|Enrico|Umberto|Achille|Annibale|Attilio|Aurelio|Cesare|Erminio|Ettore|Ezio|Orazio|Remo|Romolo|Virgilio|Virginio|Alfredo|Armando|Nello|Dino|Gino|Rino|Giacomo|Sergio|Bruno|Emilio|Alberto|Renato|Rodolfo|Roberto|Giovambattista|Alessandro|Raffaele|Pasquale|Vittorio"),
        Split("Maria|Rosa|Anna|Angela|Teresa|Giuseppina|Giovanna|Lucia|Carmela|Francesca|Antonia|Paola|Luigia|Elena|Margherita|Caterina|Concetta|Domenica|Assunta|Vittoria|Virginia|Adelaide|Ada|Adele|Agata|Agnese|Amalia|Anita|Bice|Carolina|Clara|Clotilde|Elisa|Emilia|Erminia|Ester|Eugenia|Felicita|Gemma|Gina|Iolanda|Irma|Laura|Lidia|Luisa|Matilde|Nella|Nina|Olga|Rita"),
        Split("Rossi|Ferrari|Russo|Bianchi|Esposito|Colombo|Romano|Ricci|Gallo|Greco|Conti|Marino|De Luca|Bruno|Costa|Giordano|Mancini|Lombardi|Barbieri|Moretti|Fontana|Rizzo|Santoro|Caruso|Mariani|Martini|Ferrara|Galli|Rinaldi|Leone|Serra|Conte|Villa|Marini|Ferri|Bianco|Monti|De Santis|Parisi|Fiore|De Angelis|Longo|Sanna|Sala|Romeo|Martinelli|Grassi|Neri|Marchetti|Vitale|Mari|Gentile|Viola|Marchi|Rossetti|Bellini|Grasso|Fabbri|Franco|Messina|Rosso|Rizzi|D'Angelo|Morelli|Giorgi|Riva|Mazza|De Rosa|Testa|Coppola|Amato|Donati|Palumbo|Ferro|Basile|Ferraro|Castelli|Lombardo|Farina|Carli|Bruni|Piras|Giuliani|Martino|Poli|Gasparini|Montanari|Morlando|Alberti|Bernardi|Silvestri|Ferretti|Pellegrino|Sartori|Palmieri|Cattaneo|Vitali|Benedetti|Valenti|Bassi"),
        "Traditional curated given names informed by Treccani 1900/1950 onomastic analysis, supplemented editorially; PaginaInizio surname list with duplicate Palumbo replaced by Vitali (Treccani). Not exact historical ranks.");

    private static readonly SuefPersonalNameLexicon Russian=new(SuefLinguisticMatrix.Russian,
        Split("Aleksandr|Vladimir|Nikolai|Sergei|Ivan|Aleksei|Mikhail|Viktor|Vasili|Pavel|Pyotr|Yuri|Boris|Anatoli|Valentin|Yevgeni|Andrei|Dmitri|Vitali|Leonid|Gennadi|Arkadi|Georgi|Konstantin|Vladislav|Grigori|Vsevolod|Vyacheslav|Valeri|Oleg|Igor|Roman|Semyon|Stepan|Fyodor|Timofei|Yakov|Lev|Ilya|Matvei|Nikita|Yegor|Kirill|Maksim|Filipp|Anton|Artem|Denis|Gleb|Afanasi"),
        Split("Mariya|Anna|Yelena|Olga|Tatyana|Galina|Nina|Lidiya|Tamara|Valentina|Lyudmila|Zinaida|Vera|Nadezhda|Lyubov|Aleksandra|Yekaterina|Yelizaveta|Klavdiya|Antonina|Natalya|Irina|Sofiya|Margarita|Raisa|Larisa|Svetlana|Rimma|Alla|Viktoriya|Inna|Liliya|Yevgeniya|Anastasiya|Yevdokiya|Praskovya|Varvara|Darya|Alevtina|Marta|Polina|Agafya|Akulina|Anfisa|Vasilisa|Ksenia|Zoya|Serafima|Ulyana|Pelageya"),
        Split("Ivanov|Vasilyev|Petrov|Smirnov|Mikhailov|Fyodorov|Sokolov|Yakovlev|Popov|Andreyev|Alekseyev|Aleksandrov|Lebedev|Grigoryev|Stepanov|Semyonov|Pavlov|Bogdanov|Nikolayev|Dmitriyev|Yegorov|Volkov|Kuznetsov|Nikitin|Solovyov|Timofeyev|Orlov|Afanasyev|Filippov|Sergeyev|Zakharov|Matveyev|Vinogradov|Kuzmin|Maksimov|Morozov|Novikov|Kozlov|Sidorov|Makarov|Gusev|Danilov|Kiselyov|Sorokin|Tikhomirov|Kondratyev|Belyaev|Komarov|Kuzminsky|Karpov|Fomin|Zaitsev|Borisov|Gerasimov|Nazarov|Frolov|Mishin|Krylov|Trofimov|Medvedev|Zhukov|Mironov|Tarasov|Antonov|Akimov|Titov|Ilyin|Efimov|Kolesnikov|Maslov|Kulikov|Kudryavtsev|Savelyev|Vlasov|Abramov|Savin|Voronov|Kabanov|Osipov|Belov|Bykov|Melnikov|Kalinin|Davydov|Yermakov|Lazarev|Korneev|Kotov|Vasilevsky|Rozhdestvensky|Pokrovsky|Nikolsky|Uspensky|Zverev|Khokhlov|Ponomaryov|Maltsev|Gorbunov|Shestakov|Suvorov"),
        "Curated traditional Russian given names informed by Moscow and St Petersburg 1874–1990 research and Moscow 1900s/1920s tables. Surnames informed by Unbegaun's 1910 St Petersburg directory and traditional forms; not an exact ranking. Latin spelling editorial; masculine family-name bases pending feminine morphology.");

    private static readonly SuefPersonalNameLexicon Dutch=new(SuefLinguisticMatrix.Dutch,
        Split("Johannes|Jan|Cornelis|Hendrik|Willem|Pieter|Gerrit|Petrus|Jacobus|Wilhelmus|Gerardus|Antonius|Adrianus|Hendrikus|Theodorus|Jacob|Franciscus|Dirk|Johan|Marinus|Henricus|Arie|Martinus|Nicolaas|Bernardus|Peter|Albert|Hermanus|Albertus|Klaas|Leonardus|Leendert|Herman|Hubertus|Joseph|Adriaan|Lambertus|Josephus|Christiaan|Joannes|Frederik|Gerard|Teunis|Evert|Harm|Roelof|Arnoldus|Hendricus|Frans|Simon"),
        Split("Maria|Johanna|Anna|Cornelia|Wilhelmina|Elisabeth|Catharina|Hendrika|Adriana|Petronella|Geertruida|Jacoba|Margaretha|Helena|Antonia|Aaltje|Grietje|Alida|Theodora|Jantje|Trijntje|Neeltje|Christina|Elizabeth|Theresia|Geertje|Jannetje|Antje|Janna|Willemina|Pieternella|Gerarda|Gerritje|Hermina|Dirkje|Henrica|Josephina|Berendina|Hendrikje|Francisca|Martina|Marie|Aleida|Martha|Dina|Lena|Maartje|Bertha|Annie|Jannigje"),
        Split("de Jong|Jansen|de Vries|van den Berg|van Dijk|Bakker|Janssen|Visser|Smit|Meijer|de Boer|Mulder|de Groot|Bos|Vos|Peters|Hendriks|van Leeuwen|Dekker|Brouwer|de Wit|Dijkstra|Smits|de Graaf|van der Meer|van der Linden|Kok|Jacobs|de Haan|Vermeulen|van den Heuvel|van der Veen|van den Broek|de Bruijn|de Bruin|van der Heijden|Schouten|van Beek|Willems|van Vliet|van de Ven|van der Wal|Kramer|van der Pol|Prins|van Dam|Kuiper|Blom|van der Laan|van der Velden|van den Brink|de Jonge|van der Meulen|van Veen|Smeets|van der Horst|de Lange|van der Werf|van der Zanden|Post|van der Zwan|Wolters|Hoekstra|Vink|van der Molen|van den Bosch|van der Hoeven|van der Kolk|van der Mark|van der Maas|van der Kooij|van der Sluis|van der Woude|Veldman|van der Dussen|van der Graaf|Bosch|Martens|van der Ploeg|Koster|Timmermans|Huisman|van der Sande|Molenaar|van der Steeg|van der Velde|van der Zalm|van der Zee|Boon|van der Gaag|de Ruiter|van der Poel|van der Goot|van der Weide|van der Knaap|Kuijpers|van der Stoep|van der Kuil|de Leeuw|van der Burg"),
        "1930 birth-year first-name inventory as reproduced from Meertens BRP data by Voornamenatlas, subject to historical register coverage. Curated Dutch family forms informed by 2007/1947 CBG comparison; not an exact surname ranking. Preserve necessary lowercase particles.");

    private static readonly SuefPersonalNameLexicon Polish=new(SuefLinguisticMatrix.Polish,
        Split("Jan|Stanisław|Józef|Władysław|Kazimierz|Tadeusz|Henryk|Zygmunt|Antoni|Franciszek|Bronisław|Bolesław|Mieczysław|Marian|Eugeniusz|Jerzy|Stefan|Andrzej|Roman|Edward|Wojciech|Adam|Julian|Leon|Michał|Janusz|Ryszard|Włodzimierz|Zbigniew|Mirosław|Bogdan|Zdzisław|Czesław|Sławomir|Wacław|Ignacy|Wincenty|Piotr|Paweł|Witold|Aleksander|Karol|Feliks|Juliusz|Jacek|Leszek|Teodor|Marcin|Maksymilian|Wiesław"),
        Split("Zofia|Helena|Janina|Jadwiga|Irena|Stanisława|Eugenia|Marianna|Halina|Maria|Wanda|Władysława|Genowefa|Anna|Henryka|Leokadia|Krystyna|Stefania|Alicja|Czesława|Barbara|Teresa|Danuta|Urszula|Wiesława|Elżbieta|Bożena|Lucyna|Grażyna|Józefa|Apolonia|Kazimiera|Bronisława|Walentyna|Weronika|Antonina|Julianna|Marta|Mirosława|Zdzisława|Wacława|Bogdana|Bogumiła|Bogusława|Ewa|Katarzyna|Magdalena|Pelagia|Łucja|Lidia"),
        Split("Nowak|Kowalski|Wiśniewski|Wójcik|Kowalczyk|Kamiński|Lewandowski|Dąbrowski|Zieliński|Szymański|Woźniak|Kozłowski|Mazur|Jankowski|Kwiatkowski|Wojciechowski|Krawczyk|Kaczmarek|Piotrowski|Grabowski|Pawłowski|Michalski|Zając|Król|Nowakowski|Wieczorek|Wróbel|Jabłoński|Majewski|Adamczyk|Dudek|Nowicki|Olszewski|Jaworski|Malinowski|Stępień|Pawlak|Górski|Witkowski|Sikora|Walczak|Rutkowski|Baran|Michalak|Szewczyk|Ostrowski|Tomaszewski|Pietrzak|Zalewski|Duda|Wróblewski|Jasiński|Marciniak|Zawadzki|Sadowski|Jakubowski|Bąk|Chmielewski|Włodarczyk|Wilk|Borkowski|Sokołowski|Sawicki|Szczepański|Lis|Kucharski|Kubiak|Kalinowski|Maciejewski|Mazurek|Wysocki|Czarnecki|Kołodziej|Urbański|Kaźmierczak|Sobczak|Głowacki|Krupa|Zakrzewski|Krajewski|Sikorski|Wasilewski|Adamski|Gajewski|Laskowski|Ziółkowski|Makowski|Mróz|Szulc|Kozak|Baranowski|Szymczak|Czerwiński|Przybylski|Brzeziński|Kaczmarczyk|Andrzejewski|Błaszczyk|Borowski|Cieślak"),
        "Curated given names informed by historical Polish onomastic lists for 1900, 1920, 1938 and wartime studies. Family bases from modern PESEL aggregate ranking grouping masculine/feminine forms; not historical frequencies. Feminine surname morphology deferred.");

    private static readonly SuefPersonalNameLexicon Chinese=new(SuefLinguisticMatrix.Chinese,
        Split("Wen|Ming|De|Zhi|Qiang|Yi|Jun|Yong|Zhong|Cheng|Sheng|Fu|Hua|Guowen|Guohua|Wenhua|Wenbin|Wenlong|Wenjie|Mingde|Mingyuan|Ziming|Zhongwen|Zhonghua|Zhongming|Dehua|Decheng|Dexin|Zhiwen|Zhihua|Zhiqiang|Zhiyuan|Yongsheng|Yongming|Yongfu|Changsheng|Chengzhi|Jianwen|Jianhua|Shichang"),
        Split("Xiu|Ying|Hui|Lan|Fang|Mei|Yun|Yu|Zhen|Lian|Shu|Qin|Xiang|Ling|Guiying|Guihua|Xiuying|Xiulan|Xiuzhen|Xiufang|Xiumei|Shuying|Shulan|Shuzhen|Shufen|Shuqin|Yulan|Yuzhen|Yufang|Yumei|Yinghua|Meiying|Meilan|Chunhua|Chunlan|Qiuying|Yuehua|Fengying|Lihua|Huizhen"),
        Split("Wang|Li|Zhang|Liu|Chen|Yang|Huang|Zhao|Wu|Zhou|Xu|Sun|Ma|Zhu|Hu|Guo|He|Lin|Gao|Luo|Zheng|Liang|Xie|Song|Tang|Deng|Han|Cao|Peng|Zeng|Xiao|Tian|Dong|Yuan|Pan|Yu|Jiang|Cai|Wei|Du|Ye|Cheng|Su|Lu|Ding|Shen|Ren|Yao|Zhong|Cui|Tan|Liao|Fan|Jin|Shi|Lü|Qiu|Xia|Hou|Fang|Xiong|Meng|Qin|Bai|Jia|Cen|Xiang|Yin|Dai|Mo|Wan|Duan|Lei|Qian|Hong|Long|Tao|Zhai|Yan|Kong|Zhan|Sha|Ni|Ge|Kang|Qi|Mao|Ning|Hao|Gu|Wen|Gong|Niu|Weng|Chai|Ba|Xin|Shao|Ke|You"),
        "Curated traditional Mandarin personal-name forms, informed by ChineseNames historical name-character database (1930–2008, pre-1960 cohort); not exact full-name or 1900–1949 frequencies. Traditional family-name selection informed by 2020 national surname report, collapsed romanized homophones. Modern pinyin without tones, Lü retained.");

    private static readonly SuefPersonalNameLexicon Japanese=new(SuefLinguisticMatrix.Japanese,
        Split("Shoichi|Shoji|Shozo|Kiyoshi|Makoto|Saburo|Taro|Jiro|Ichiro|Takeshi|Takeo|Hideo|Yoshio|Masao|Minoru|Isamu|Susumu|Hiroshi|Akira|Kazuo|Masaru|Shigeru|Osamu|Yutaka|Noboru|Takashi|Mitsuru|Isao|Kunio|Toshio|Haruo|Fumio|Yukio|Katsuo|Norio|Hiroyuki|Koichi|Shinichi|Yoshikazu|Masaichi"),
        Split("Chiyo|Haru|Hana|Masako|Fumiko|Yoshi|Chiyoko|Kiyo|Shizuko|Kimi|Kiyoko|Miyo|Miyoko|Kazuko|Sachiko|Setsuko|Hiroko|Kyoko|Yoko|Hisako|Michiko|Etsuko|Eiko|Takako|Noriko|Keiko|Akiko|Katsuko|Mitsuko|Kumiko|Yasuko|Reiko|Toshiko|Sumiko|Tamiko|Teruko|Yoshiko|Kikuko|Haruko|Tomiko"),
        Split("Sato|Suzuki|Takahashi|Tanaka|Watanabe|Ito|Yamamoto|Nakamura|Kobayashi|Kato|Yoshida|Yamada|Sasaki|Yamaguchi|Matsumoto|Inoue|Kimura|Hayashi|Shimizu|Saito|Yamazaki|Mori|Abe|Ikeda|Hashimoto|Yamashita|Ishikawa|Nakajima|Maeda|Fujita|Ogawa|Goto|Okada|Hasegawa|Murakami|Kondo|Ishii|Sakamoto|Endo|Aoki|Fujii|Nishimura|Fukuda|Ota|Miura|Fujiwara|Okamoto|Matsuda|Kaneko|Nakano|Harada|Ono|Tamura|Takeuchi|Nakagawa|Wada|Ishida|Ueda|Morita|Hara|Shibata|Sakai|Uchida|Miyazaki|Fujimoto|Yokoyama|Ando|Miyamoto|Nishida|Matsui|Imai|Takagi|Otsuka|Koyama|Taniguchi|Maruyama|Kono|Sugiyama|Murata|Hirano|Kojima|Kudo|Chiba|Masuda|Sano|Ueno|Sugawara|Matsushita|Onishi|Higuchi|Matsuo|Nomura|Kikuchi|Kinoshita|Sugiura|Sugimoto|Ichikawa|Arai|Takada|Yoshikawa"),
        "Traditional given names informed by Meiji Yasuda annual top-ten birth-year tables 1912–1949, supplemented editorially; readings selected editorially. Family names curated from conventional frequent forms, informed by Myoji Yurai and Japan Reference; duplicate romanized variants collapsed. Plain Latin display, no macrons; not exact period rankings.");

    private static readonly SuefPersonalNameLexicon Korean=new(SuefLinguisticMatrix.Korean,
        Split("Yeongsu|Yeongho|Yeongsik|Yeonggil|Jeongung|Jeongsu|Yeongcheol|Jongsu|Yeongil|Yeonghwan|Gwangsu|Jeonggil|Jeongho|Jeongnam|Jeongsik|Yeonggi|Dongsu|Jeongcheol|Changsu|Jeongil|Jongcheol|Cheolsu|Gyeongsu|Sangho|Jongho"),
        Split("Yeongja|Jeongja|Sunja|Chunja|Jeongsun|Gyeongja|Okja|Jeongsuk|Sukja|Yeongsun|Yeongsuk|Myeongja|Oksun|Hwaja|Geumja|Jeonghui|Boksun|Yeonghui|Geumsun|Sunok|Sunhui|Myeongsuk|Sukhui|Gyeongsuk|Yeongae"),
        Split("Kim|Lee|Park|Choi|Jung|Kang|Cho|Yoon|Jang|Lim|Han|Oh|Seo|Shin|Kwon|Hwang|Ahn|Song|Jeon|Hong|Yoo|Ko|Moon|Yang|Son|Bae|Baek|Heo|Nam|Shim|Noh|Ha|Gwak|Seong|Cha|Ju|Woo|Gu|Min|Ryu|Na|Jin|Ji|Eom|Chae|Won|Cheon|Bang|Gong|Hyeon"),
        "1940s Korean given-name study (Names: A Journal of Onomastics, Table 2) and traditional near-period supplementary forms, not full-period ranking. Family inventory: 50 distinct commonly encountered Latin spellings informed by 2015 Statistics Korea surname aggregates. Editorial compact joined Revised Romanization-style given names, conventional family spelling; no inferred historical frequencies.");

    private static readonly SuefPersonalNameLexicon Arabic=new(SuefLinguisticMatrix.Arabic,
        Split("Mohamed|Ahmed|Mahmoud|Mostafa|Ali|Hassan|Hussein|Ibrahim|Ismail|Osman|Omar|Youssef|Moussa|Khalil|Kamal|Kamel|Anwar|Amin|Saad|Said|Hamza|Salem|Salah|Fouad|Farid|Farouk|Fathi|Hafez|Hamdi|Hamed|Hani|Tawfik|Zaki|Naguib|Rashad|Mansour|Abbas|Abdullah|Abdelrahman|Abdelaziz"),
        Split("Fatma|Aisha|Zeinab|Khadiga|Amina|Mariam|Halima|Salma|Hafsa|Asma|Samira|Souad|Nawal|Nadia|Hoda|Fawzia|Fathia|Zakia|Naima|Aziza|Karima|Gamila|Latifa|Safia|Nafisa|Ruqaya|Hassiba|Sakina|Rahma|Habiba|Ragaa|Sana|Amal|Siham|Zahra|Badia|Bahiga|Haniya|Nabawia|Wadida"),
        Split("Hassan|Hussein|Mahmoud|Ahmed|Ali|Ibrahim|Osman|Ismail|Khalil|Youssef|Mansour|Salem|Farag|Saad|Said|Hamdy|Fahmy|Fawzy|Shaker|Nassar|Shalaby|Badawy|Gohar|Kamel|Kamal|Amin|Nasr|Sharaf|Anwar|Tawfik|Zaki|Naguib|Wahba|Gabr|Soliman|Mourad|Riad|Hamza|Lotfy|Madkour|Mahfouz|Shafie|Attia|Sobhi|Awad|Fekry|Abdelrahman|El Sayed|El Masry|El Sherif"),
        "Editorial traditional Egyptian Arabic reference, informed by Egyptian naming conventions and modern Forebears aggregate name samples. No verified 1900–1949 ranking. Compact given plus one family or lineage designation; Egyptian Latin spellings, including necessary El article.");

    private static readonly SuefPersonalNameLexicon Turkish=new(SuefLinguisticMatrix.Turkish,
        Split("Mehmet|Mustafa|Ahmet|Ali|Hüseyin|Hasan|İbrahim|İsmail|Osman|Halil|Süleyman|Yusuf|Ömer|Abdullah|Mahmut|Salih|Kemal|Ramazan|Recep|Yaşar|Bekir|İsmet|Abdurrahman|Nuri|Rıza|Zeki|Kamil|Fikret|Refik|Emin|Ethem|Şükrü|Hakkı|Sadık|Sabri|Tahsin|Şevket|Celal|Cemal|Orhan"),
        Split("Fatma|Ayşe|Emine|Hatice|Zeynep|Şerife|Hanife|Meryem|Sultan|Zehra|Havva|Hayriye|Cemile|Zeliha|Elif|Gülsüm|Naciye|Fadime|Hacer|Sevim|Nazmiye|Döndü|Kadriye|Nuriye|Nezihe|Şükriye|Sabiha|Semiha|Halide|Hamide|Safiye|Afife|Leman|Nimet|Adile|Refika|Rabia|Melahat|Muazzez|Müzeyyen"),
        Split("Yılmaz|Kaya|Demir|Çelik|Şahin|Yıldız|Yıldırım|Öztürk|Aydın|Özdemir|Arslan|Doğan|Kılıç|Aslan|Çetin|Kara|Koç|Kurt|Özkan|Şimşek|Polat|Korkmaz|Erdoğan|Çakır|Yavuz|Can|Acar|Şen|Aktaş|Güler|Yalçın|Güneş|Bozkurt|Bulut|Keskin|Işık|Turan|Özcan|Ünal|Gül|Özer|Kaplan|Tekin|Taş|Köse|Avcı|Karaca|Aksoy|Öz|Gündüz|Yiğit|Karataş|Duman|Eren|Çoban|Çiçek|Uçar|Çınar|Kalkan|Yüksel|Bayram|Güngör|Tunç|Akbaş|Akın|Ay|Koçak|Çetinkaya|Yaman|Çalışkan|Ergin|Sezer|Ateş|Balcı|Baran|Başaran|Baş|Aksu|Altun|Alkan|Aydoğan|Bayraktar|Boz|Çevik|Dağ|Demirci|Dursun|Durmaz|Ekici|Erdem|Eroğlu|Gök|Gökçe|Gültekin|Karaman|Kavak|Keleş|Kocaman|Kösemen|Toprak"),
        "Traditional given-name selection informed by Yildirim (2016), tables 1 and 2, 1923–1950 cohorts and editorial additions. Family forms curated using modern aggregate surname references and the 1934 surname reform context; not exact historical rankings. Turkish spelling.");

    private static readonly SuefPersonalNameLexicon Persian=new(SuefLinguisticMatrix.Persian,
        Split("Reza|Ali|Mohammad|Hassan|Hossein|Mahmud|Ahmad|Ebrahim|Ismail|Mostafa|Abbas|Mehdi|Jafar|Karim|Rahim|Gholamreza|Abdolhossein|Abdolkarim|Morteza|Javad|Kazem|Taghi|Bagher|Naser|Hamid|Majid|Farhad|Bahram|Bahman|Rostam|Jamshid|Fereydun|Esfandiar|Iraj|Kaveh|Parviz|Manuchehr|Hushang|Dariush|Shapur"),
        Split("Fatemeh|Zahra|Khadijeh|Zeynab|Maryam|Masumeh|Roghayeh|Sakineh|Robabeh|Batul|Afsar|Tajolmoluk|Moluk|Monir|Forugh|Parvin|Parichehr|Pari|Puran|Touran|Azar|Iran|Shirin|Leili|Mahnaz|Mahin|Mahvash|Mahbanu|Mehrangiz|Mehrbanu|Giti|Gohar|Golnar|Goli|Nasrin|Narges|Simin|Shahnaz|Shahin|Zarrin"),
        Split("Mohammadi|Hosseini|Ahmadi|Hassani|Rezaei|Karimi|Rahimi|Ebrahimi|Jafari|Ghasemi|Moradi|Mousavi|Sadeghi|Akbari|Abbasi|Asadi|Heidari|Hashemi|Mahmoudi|Amini|Rostami|Ramezani|Yousefi|Soleimani|Habibi|Gholami|Kazemi|Shirazi|Isfahani|Yazdi|Kermani|Tabrizi|Tehrani|Kashani|Mazandarani|Gilani|Araki|Qazvini|Dehghan|Fallah|Najafi|Nouri|Taheri|Farhadi|Bahrami|Farahani|Shafiei|Rahmani|Naderi|Ansari"),
        "Editorial traditional Iranian Persian reference, informed by Iranian Genealogy on civil registration reform in 1918 and 1925 and modern Forebears aggregate name samples. No verified 1900–1949 ranking. Latin display spellings; integral Persian name compounds kept joined.");

    private static readonly SuefPersonalNameLexicon Thai=new(SuefLinguisticMatrix.Thai,
        Split("Chai|Det|Damrong|Danai|Thawan|Thawi|Prayun|Han|Bamrung|Bunsong|Pradit|Prakit|Somchai|Paithoon|Arthit|Prasert|Somsak|Somboon|Boonmee|Prasong|Manit|Saman|Sawat|Sompong|Pramote"),
        Split("Malee|Anong|Kanya|Sukanya|Sopha|Saitharn|Pennapa|Somying|Ngamta|Panwad|Duangkamol|Preeda|Suda|Buppha|Bua|Mali|Somsri|Sunee|Lamduan|Champa|Chompoo|Wilai|Siri|Samorn|Ubon"),
        Split("Wangdee|Boonma|Buntham|Buatoom|Jaikum|Parami|Intapanya|Wianglor|Pimpaeng|Thongkumpun|Namuang|Mongkhon|Malai|Bunchantha|Thianthong|Ayuyen|Thipakson|Srisuk|Srisai|Boonmee|Sukjai|Srisawat|Saetang|Saelim|Saeueng"),
        "Editorial traditional Thai forms; Thailand Foundation historical naming overview and contemporary surname examples, with selected short family forms and Chinese-Thai registered forms. No verified 1900–1949 ranking. Post-1913 two-part display convention.");

    private static readonly SuefPersonalNameLexicon Vietnamese=new(SuefLinguisticMatrix.Vietnamese,
        Split("An|Bình|Cường|Dũng|Đạt|Đức|Hải|Hòa|Hùng|Hưng|Huy|Khang|Khánh|Kiên|Lâm|Long|Minh|Nam|Nghĩa|Nhân|Phúc|Phong|Quang|Quốc|Sơn|Tài|Thành|Thắng|Trung|Tuấn"),
        Split("Anh|Bích|Châu|Dung|Diệu|Đào|Hạnh|Hoa|Hồng|Huệ|Hương|Lan|Liên|Linh|Loan|Mai|Mận|Nga|Ngọc|Nhung|Oanh|Phượng|Quỳnh|Sen|Tâm|Thảo|Thu|Thủy|Trang|Vân"),
        Split("Nguyễn|Trần|Lê|Phạm|Hoàng|Vũ|Phan|Trương|Bùi|Đặng|Đỗ|Ngô|Hồ|Dương|Đinh|Đoàn|Lý|Trịnh|Cao|Lâm|Mai|Lưu|Tạ|Phùng|Tô"),
        "Editorial traditional monosyllabic given names, informed by Vietnamese onomastic literature and the 1946 parliamentary name-structure study; surname forms informed by 2022 aggregate list, regional spelling variants collapsed. Preserve Vietnamese diacritics; omit optional middle elements for compact display. Not historical ranks.");

    private static readonly SuefPersonalNameLexicon Punjabi=new(SuefLinguisticMatrix.Punjabi,
        Split("Banta|Bhag|Jant|Har|Balwant|Gurbakhsh|Kartar|Gopal|Harnam|Harchand|Hakam|Gurdial|Gurdit|Gurmukh|Gurdev|Udham|Bhagat|Tara|Bishan|Kehar|Mehar|Sohan|Mohan|Teja|Partap"),
        Split("Jeet|Har|Sundar|Basanti|Amar|Gurmeet|Gurdev|Gurbachan|Gurdial|Gurbakhsh|Dhan|Harnam|Kartar|Pritam|Surjit|Harbans|Satwant|Balwant|Karam|Mohan|Rattan|Tej|Daya|Inder|Raj"),
        Split("Singh|Kaur"),
        "Single Sikh Punjabi naming reference, informed by historical short forms and Sikh Rehat Maryada naming conventions. Given names may be shared across sexes; fixed Singh/Kaur designations, never random surnames. Editorial forms, not frequency ranks. Not representative of every Punjabi tradition.",
        SuefPersonalNamePattern.PunjabiGenderedDesignation);

    private static readonly SuefPersonalNameLexicon Bengali=new(SuefLinguisticMatrix.Bengali,
        Split("Abani|Amal|Anil|Ashok|Atul|Bankim|Bimal|Bipin|Birendra|Chittaranjan|Debendra|Dhirendra|Haridas|Hemanta|Jagadish|Jatindra|Jiban|Jyotindra|Kamal|Manindra|Nirmal|Prabhat|Prasanta|Prafulla|Rabindra|Rajendra|Sarat|Satyendra|Subhas|Sunil"),
        Split("Abala|Amala|Anila|Aparna|Ashalata|Basanti|Binodini|Charulata|Indira|Kadambini|Kamala|Kamini|Kalyani|Karuna|Kusum|Labanya|Lila|Malati|Manorama|Mrinalini|Nalini|Nirmala|Pratima|Pramila|Prabha|Sarala|Sita|Sujata|Suniti|Uma"),
        Split("Basu|Ghosh|Dutta|Sen|Mitra|Ray|Das|Mandal|Mukherjee|Banerjee|Chatterjee|Bhattacharya|Chakraborty|Ganguly|Majumdar|Chowdhury|Sarkar|Sinha|Pal|Dey|Guha|Saha|Halder|Biswas|Nandi|Kar|Bhowmik|Lahiri|Samanta|Bagchi"),
        "Editorial Bengali Hindu reference from historical Bengal, informed by early twentieth-century literary and biographical forms and traditional Bengali naming conventions. One given name and one surname, no extra title or call name. Latin display spelling; not a representative historical frequency ranking or all Bengali naming traditions.");

    private static string[] Split(string source)=>source.Split('|');

    private static readonly IReadOnlyList<SuefPersonalNameLexicon> EnglishVariants=Array.AsReadOnly(new[]{English});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> MalayIndonesianVariants=Array.AsReadOnly(new[]{Betawi});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> SpanishVariants=Array.AsReadOnly(new[]{Spanish});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> FrenchVariants=Array.AsReadOnly(new[]{French});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> GermanVariants=Array.AsReadOnly(new[]{German});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> PortugueseVariants=Array.AsReadOnly(new[]{Portuguese});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> ItalianVariants=Array.AsReadOnly(new[]{Italian});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> RussianVariants=Array.AsReadOnly(new[]{Russian});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> DutchVariants=Array.AsReadOnly(new[]{Dutch});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> PolishVariants=Array.AsReadOnly(new[]{Polish});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> ChineseVariants=Array.AsReadOnly(new[]{Chinese});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> JapaneseVariants=Array.AsReadOnly(new[]{Japanese});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> KoreanVariants=Array.AsReadOnly(new[]{Korean});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> ArabicVariants=Array.AsReadOnly(new[]{Arabic});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> TurkishVariants=Array.AsReadOnly(new[]{Turkish});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> PersianVariants=Array.AsReadOnly(new[]{Persian});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> ThaiVariants=Array.AsReadOnly(new[]{Thai});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> VietnameseVariants=Array.AsReadOnly(new[]{Vietnamese});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> PunjabiVariants=Array.AsReadOnly(new[]{Punjabi});
    private static readonly IReadOnlyList<SuefPersonalNameLexicon> BengaliVariants=Array.AsReadOnly(new[]{Bengali});
    internal static IReadOnlyList<SuefPersonalNameLexicon> Variants(SuefLinguisticMatrix matrix)=>matrix switch
    {
        SuefLinguisticMatrix.English=>EnglishVariants,
        SuefLinguisticMatrix.MalayIndonesian=>MalayIndonesianVariants,
        SuefLinguisticMatrix.Spanish=>SpanishVariants,
        SuefLinguisticMatrix.French=>FrenchVariants,
        SuefLinguisticMatrix.German=>GermanVariants,
        SuefLinguisticMatrix.Portuguese=>PortugueseVariants,
        SuefLinguisticMatrix.Italian=>ItalianVariants,
        SuefLinguisticMatrix.Russian=>RussianVariants,
        SuefLinguisticMatrix.Dutch=>DutchVariants,
        SuefLinguisticMatrix.Polish=>PolishVariants,
        SuefLinguisticMatrix.Chinese=>ChineseVariants,
        SuefLinguisticMatrix.Japanese=>JapaneseVariants,
        SuefLinguisticMatrix.Korean=>KoreanVariants,
        SuefLinguisticMatrix.Arabic=>ArabicVariants,
        SuefLinguisticMatrix.Turkish=>TurkishVariants,
        SuefLinguisticMatrix.Persian=>PersianVariants,
        SuefLinguisticMatrix.Thai=>ThaiVariants,
        SuefLinguisticMatrix.Vietnamese=>VietnameseVariants,
        SuefLinguisticMatrix.Punjabi=>PunjabiVariants,
        SuefLinguisticMatrix.Bengali=>BengaliVariants,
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
