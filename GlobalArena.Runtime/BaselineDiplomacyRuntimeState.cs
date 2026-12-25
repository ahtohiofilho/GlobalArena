namespace GlobalArena.Runtime;

public sealed class BaselineDiplomacyRuntimeState
{
    private static readonly BaselineDiplomacyRuntimeState EmptyInstance =
        new(
            Array.Empty<BaselineDiplomacyRelationEntry>());

    private readonly BaselineDiplomacyRelationEntry[] _relations;

    private readonly IReadOnlyList<BaselineDiplomacyRelationEntry> _readOnlyRelations;

    private readonly Dictionary<
        (CivilizationId First, CivilizationId Second),
        BaselineDiplomacyRelationKind> _relationsByPair;

    private readonly IReadOnlyList<CivilizationId> _mandatoryWarRing;
    private readonly HashSet<(CivilizationId First,CivilizationId Second)> _mandatoryWars;

    private readonly IReadOnlyList<CivilizationId> _eliminatedCivilizations;
    private readonly HashSet<CivilizationId> _eliminated;
    private readonly IReadOnlyList<CivilizationId> _activeWarRing;

    // The original founding sequence never changes, even after elimination.
    // Empty means the historical, unrestricted diplomacy contract.
    public IReadOnlyList<CivilizationId> MandatoryWarRing => _mandatoryWarRing;
    public IReadOnlyList<CivilizationId> ActiveWarRing => _activeWarRing;
    public IReadOnlyList<CivilizationId> EliminatedCivilizations => _eliminatedCivilizations;
    public bool IsEliminated(CivilizationId civilization)=>_eliminated.Contains(civilization);

    public static BaselineDiplomacyRuntimeState Empty =>
        EmptyInstance;

    public IReadOnlyList<BaselineDiplomacyRelationEntry> Relations =>
        _readOnlyRelations;

    public BaselineDiplomacyRuntimeState(
        IEnumerable<BaselineDiplomacyRelationEntry> relations)
        : this(relations,Array.Empty<CivilizationId>()) { }

    private BaselineDiplomacyRuntimeState(IEnumerable<BaselineDiplomacyRelationEntry> relations,
        IReadOnlyList<CivilizationId> ring,IEnumerable<CivilizationId>? eliminated=null)
    {
        ArgumentNullException.ThrowIfNull(
            relations);

        var canonical =
            relations.ToArray();

        if (canonical.Any(
            relation =>
                relation is null))
        {
            throw new ArgumentException(
                "Diplomacy relation state cannot contain null entries.",
                nameof(relations));
        }

        canonical =
            canonical
                .OrderBy(
                    relation =>
                        relation.First.Value)
                .ThenBy(
                    relation =>
                        relation.Second.Value)
                .ToArray();

        for (var index = 1;
             index < canonical.Length;
             index++)
        {
            var previous =
                canonical[index - 1];

            var current =
                canonical[index];

            if (previous.First == current.First
                && previous.Second == current.Second)
            {
                throw new ArgumentException(
                    "Diplomacy relation state cannot contain duplicate civilization pairs.",
                    nameof(relations));
            }
        }

        _relations =
            canonical;

        _readOnlyRelations =
            Array.AsReadOnly(
                _relations);

        _relationsByPair =
            canonical.ToDictionary(
                relation =>
                    (
                        relation.First,
                        relation.Second
                    ),
                relation =>
                    relation.Relation);
        _mandatoryWarRing=Array.AsReadOnly(ring.ToArray());
        _eliminatedCivilizations=Array.AsReadOnly((eliminated??Array.Empty<CivilizationId>()).OrderBy(c=>c.Value).ToArray());
        _eliminated=_eliminatedCivilizations.ToHashSet();
        if(_eliminated.Count!=_eliminatedCivilizations.Count||_eliminated.Any(c=>!_mandatoryWarRing.Contains(c))||
            canonical.Any(r=>_eliminated.Contains(r.First)||_eliminated.Contains(r.Second)))
            throw new ArgumentException("Eliminated civilizations must be historical ring members without current relations.");
        _activeWarRing=Array.AsReadOnly(_mandatoryWarRing.Where(c=>!_eliminated.Contains(c)).ToArray());
        _mandatoryWars=RingPairs(_activeWarRing);
        if(_mandatoryWars.Any(p=>!_relationsByPair.TryGetValue(p,out var relation)||
            relation!=BaselineDiplomacyRelationKind.Enemy))
            throw new ArgumentException("Every mandatory war must be an enemy relation.",nameof(relations));
    }

    // Founding-only factory. Rotation and reflection of a circular order
    // represent the same undirected diplomatic structure.
    public static BaselineDiplomacyRuntimeState CreateMandatoryWarRing(IEnumerable<CivilizationId> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var input=order.ToArray();
        if(input.Length==0||input.Any(c=>!c.IsValid)||input.Distinct().Count()!=input.Length)
            throw new ArgumentException("Require a nonempty ring of distinct valid civilizations.",nameof(order));
        ulong first=input.Min(x=>x.Value);
        int start=Array.FindIndex(input,c=>c.Value==first);
        var ring=Enumerable.Range(0,input.Length).Select(i=>input[(start+i)%input.Length]).ToArray();
        if(ring.Length>2&&ring[1].Value>ring[^1].Value)Array.Reverse(ring,1,ring.Length-1);
        return new BaselineDiplomacyRuntimeState(RingPairs(ring).Select(p=>
            new BaselineDiplomacyRelationEntry(p.First,p.Second,BaselineDiplomacyRelationKind.Enemy)),ring);
    }

    private static HashSet<(CivilizationId First,CivilizationId Second)> RingPairs(IReadOnlyList<CivilizationId> ring)
    {
        var pairs=new HashSet<(CivilizationId,CivilizationId)>();
        if(ring.Count>1)
            for(int i=0;i<ring.Count;i++)pairs.Add(CanonicalizePair(ring[i],ring[(i+1)%ring.Count]));
        return pairs;
    }

    // Only an explicit trusted elimination transition may contract the ring.
    // Simultaneous eliminations are a set, independent of event order.
    internal BaselineDiplomacyRuntimeState AfterVerifiedEliminations(IEnumerable<CivilizationId> eliminated)
    {
        ArgumentNullException.ThrowIfNull(eliminated);
        var batch=eliminated.ToArray();
        if(_mandatoryWarRing.Count==0||batch.Any(c=>!c.IsValid||!_activeWarRing.Contains(c))||
            batch.Distinct().Count()!=batch.Length)
            throw new ArgumentException("Require distinct active founding-ring members for elimination.",nameof(eliminated));
        if(batch.Length==0)return this;
        var retired=_eliminated.Concat(batch).ToHashSet();
        var surviving=_mandatoryWarRing.Where(c=>!retired.Contains(c)).ToArray();
        var relations=_relations.Where(r=>!retired.Contains(r.First)&&!retired.Contains(r.Second))
            .ToDictionary(r=>(r.First,r.Second));
        foreach(var pair in RingPairs(surviving))
            relations[pair]=new BaselineDiplomacyRelationEntry(pair.First,pair.Second,BaselineDiplomacyRelationKind.Enemy);
        return new BaselineDiplomacyRuntimeState(relations.Values,_mandatoryWarRing,retired);
    }

    internal bool HasSameRingLifecycle(BaselineDiplomacyRuntimeState other)
        =>_mandatoryWarRing.SequenceEqual(other._mandatoryWarRing)&&
            _eliminatedCivilizations.SequenceEqual(other._eliminatedCivilizations);

    public bool IsMandatoryWar(CivilizationId first,CivilizationId second)
    {
        ValidateCivilization(first,nameof(first));ValidateCivilization(second,nameof(second));
        return first!=second&&_mandatoryWars.Contains(CanonicalizePair(first,second));
    }

    public BaselineDiplomacyRelationKind GetRelation(
        CivilizationId first,
        CivilizationId second)
    {
        ValidateCivilization(
            first,
            nameof(first));

        ValidateCivilization(
            second,
            nameof(second));

        if (first == second)
        {
            return BaselineDiplomacyRelationKind.Neutral;
        }

        var pair =
            CanonicalizePair(
                first,
                second);

        if (_relationsByPair.TryGetValue(
            pair,
            out var relation))
        {
            return relation;
        }

        return BaselineDiplomacyRelationKind.Neutral;
    }

    public BaselineDiplomacyRuntimeState WithRelation(
        CivilizationId first,
        CivilizationId second,
        BaselineDiplomacyRelationKind relation)
    {
        ValidateCivilization(
            first,
            nameof(first));

        ValidateCivilization(
            second,
            nameof(second));

        if (first == second)
        {
            throw new ArgumentException(
                "Diplomacy mutation cannot target a self relation.",
                nameof(second));
        }

        if (relation != BaselineDiplomacyRelationKind.Neutral
            && relation != BaselineDiplomacyRelationKind.Enemy
            && relation != BaselineDiplomacyRelationKind.Ally)
        {
            throw new ArgumentOutOfRangeException(
                nameof(relation),
                "Diplomacy relation must be Neutral, Enemy or Ally.");
        }

        var pair =
            CanonicalizePair(
                first,
                second);

        if(_eliminated.Contains(first)||_eliminated.Contains(second))
            throw new InvalidOperationException("Eliminated civilizations cannot enter diplomatic relations.");
        if(_mandatoryWars.Contains(pair))
        {
            if(relation!=BaselineDiplomacyRelationKind.Enemy)
                throw new InvalidOperationException("Mandatory war cannot be ended by a diplomatic relation change.");
            return this;
        }

        var updated =
            _relations
                .Where(
                    existing =>
                        existing.First != pair.First
                        || existing.Second != pair.Second)
                .ToList();

        if (relation != BaselineDiplomacyRelationKind.Neutral)
        {
            updated.Add(
                new BaselineDiplomacyRelationEntry(
                    pair.First,
                    pair.Second,
                    relation));
        }

        if (updated.Count == 0 && _mandatoryWarRing.Count==0)
        {
            return Empty;
        }

        return new BaselineDiplomacyRuntimeState(updated,_mandatoryWarRing,_eliminatedCivilizations);
    }

    private static (
        CivilizationId First,
        CivilizationId Second
    ) CanonicalizePair(
        CivilizationId first,
        CivilizationId second)
    {
        if (first.Value < second.Value)
        {
            return (
                first,
                second
            );
        }

        return (
            second,
            first
        );
    }

    private static void ValidateCivilization(
        CivilizationId civilization,
        string parameterName)
    {
        if (!civilization.IsValid)
        {
            throw new ArgumentException(
                "Diplomacy lookup requires a valid civilization identity.",
                parameterName);
        }
    }
}
