using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Immutable, owner-scoped memory of names actually disclosed. This does
// not confer terrain knowledge, ownership, vision or economic access.
internal sealed class SuefLearnedProvinceNames
{
    internal const uint Version=1U;
    private readonly Dictionary<CivilizationId,HashSet<StrategicCellId>> _learned;

    internal static SuefLearnedProvinceNames Empty {get;}=new(new());
    private SuefLearnedProvinceNames(Dictionary<CivilizationId,HashSet<StrategicCellId>> learned)
        =>_learned=learned;

    internal IReadOnlyList<CivilizationId> Observers=>Array.AsReadOnly(_learned.Keys.OrderBy(o=>o.Value).ToArray());

    internal bool Knows(CivilizationId owner,StrategicCellId province)
        =>_learned.TryGetValue(owner,out var names)&&names.Contains(province);

    internal IReadOnlyList<StrategicCellId> For(CivilizationId owner)
        =>_learned.TryGetValue(owner,out var names)?
            Array.AsReadOnly(names.OrderBy(p=>p.Value).ToArray()):Array.Empty<StrategicCellId>();

    // An observed but unnamed province is not recorded. Learning a later
    // name requires another actual disclosure, never old terrain knowledge.
    internal SuefLearnedProvinceNames Observe(SuefProvinceNameAssignment assignment,
        IEnumerable<(CivilizationId Owner,StrategicCellId Province)> visible)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        ArgumentNullException.ThrowIfNull(visible);
        Dictionary<CivilizationId,HashSet<StrategicCellId>>? next=null;
        foreach(var group in visible.GroupBy(r=>r.Owner))
        {
            if(!group.Key.IsValid)throw new ArgumentException("Invalid naming observer.");
            var additions=group.Select(r=>r.Province).Distinct().Where(p=>
                assignment.Names.ContainsKey(p)&&!Knows(group.Key,p)).ToArray();
            if(additions.Length==0)continue;
            next??=new(_learned);
            var names=_learned.TryGetValue(group.Key,out var prior)?new HashSet<StrategicCellId>(prior):new();
            names.UnionWith(additions);
            next[group.Key]=names;
        }
        return next is null?this:new(next);
    }

    internal string? Read(CivilizationId owner,StrategicCellId province,SuefProvinceNameAssignment assignment)
        =>Knows(owner,province)&&assignment.Names.TryGetValue(province,out var name)?name.DisplayName:null;
}
