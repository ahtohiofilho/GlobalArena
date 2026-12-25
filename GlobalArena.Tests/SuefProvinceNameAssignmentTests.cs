using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefProvinceNameAssignmentTests
{
    private const ulong Seed=104729UL;
    private const int ProvinceCount=1442;

    private static SuefProvinceNamingRequest Request(int province,ulong owner)
        =>new(new StrategicCellId((ulong)province),new CivilizationId(owner));

    [Fact]
    public void SameHistoryAndPermutedSimultaneousRequestsProduceSameNames()
    {
        var opening=SuefProvinceNameAssignment.Empty(Seed,ProvinceCount);
        var batch=Enumerable.Range(1,100).Select(i=>Request(i,(ulong)(i%20+1))).ToArray();
        var first=opening.Append(batch);
        var second=opening.Append(batch.Reverse().Concat(batch.Take(10)));
        Assert.Empty(opening.Names);
        Assert.Equal(first.Names.Values.OrderBy(n=>n.Province.Value).ToArray(),
            second.Names.Values.OrderBy(n=>n.Province.Value).ToArray());
        Assert.All(first.Names.Values,n=>{
            Assert.Equal(SuefPersonalNameAssignment.MatrixFor(Seed,n.FirstOwner),n.Matrix);
            Assert.True(SuefToponymCatalogue.TryGet(n.Matrix,out var lexicon));
            Assert.Contains(n.DisplayName,lexicon!.Forms);
        });
        Assert.Same(first,first.Append(batch));
        Assert.Same(first,first.Append(Array.Empty<SuefProvinceNamingRequest>()));
        var otherSeed=SuefProvinceNameAssignment.Empty(Seed+1,ProvinceCount).Append(batch);
        Assert.Contains(first.Names.Values,n=>n.DisplayName!=otherSeed.Names[n.Province].DisplayName);
    }

    [Fact]
    public void NamesRemainFixedThroughLaterOwnershipChangesAndNewNamingEvents()
    {
        var first=SuefProvinceNameAssignment.Empty(Seed,ProvinceCount).Append(new[]{Request(7,1)});
        var original=first.Names[new StrategicCellId(7)];
        var later=first.Append(new[]{Request(7,2),Request(7,3),Request(1,2),Request(8,3)});
        Assert.Equal(3,later.Names.Count);
        Assert.Equal(original,later.Names[original.Province]);
        Assert.Equal(new CivilizationId(1),later.Names[original.Province].FirstOwner);
        Assert.Single(first.Names);
        Assert.Same(later,later.Append(new[]{Request(7,4),Request(1,5)}));
        Assert.Throws<NotSupportedException>(()=>
            ((IDictionary<StrategicCellId,SuefAssignedProvinceName>)later.Names).Clear());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EntireG12PlanetCanBeNamedWithoutDuplicates(bool mixed)
    {
        var empty=SuefProvinceNameAssignment.Empty(Seed,ProvinceCount);
        var requests=Enumerable.Range(1,ProvinceCount)
            .Select(i=>Request(i,mixed?(ulong)(i%200+1):1UL)).ToArray();
        var named=empty.Append(requests);
        Assert.Equal(ProvinceCount,named.Names.Count);
        Assert.Equal(ProvinceCount,named.Names.Values.Select(n=>n.DisplayName)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count());
        if(mixed)
            Assert.Equal(20,named.Names.Values.Select(n=>n.Matrix).Distinct().Count());
        else
            Assert.Single(named.Names.Values.Select(n=>n.Matrix).Distinct());
        Assert.All(named.Names.Values,n=>{
            Assert.True(SuefToponymCatalogue.TryGet(n.Matrix,out var lexicon));
            Assert.Contains(n.DisplayName,lexicon!.Forms);
        });
    }

    [Fact]
    public void AvailableSelectionSkipsGloballyUsedNamesAndTerminatesAtExhaustion()
    {
        Assert.True(SuefToponymCatalogue.TryGet(SuefLinguisticMatrix.German,out var selected));
        var lexicon=selected!;
        // Lindenberg is also in the Dutch inventory: exclusion is global,
        // and independent of which matrix previously supplied a string.
        var used=new HashSet<string>(lexicon.Forms,StringComparer.OrdinalIgnoreCase);
        Assert.True(used.Remove("Lindenberg"));
        var rng=new DeterministicRandom(new SimulationSeed(0));
        Assert.Equal("Lindenberg",SuefProvinceNameAssignment.ChooseAvailable(lexicon,used,rng));
        used.Add("LINDENBERG");
        Assert.Throws<InvalidOperationException>(()=>
            SuefProvinceNameAssignment.ChooseAvailable(lexicon,used,rng));
        Assert.True(SuefToponymCatalogue.TryGet(SuefLinguisticMatrix.Dutch,out var dutch));
        var onlyDutch=new HashSet<string>(dutch!.Forms,StringComparer.OrdinalIgnoreCase);
        Assert.True(onlyDutch.Remove("Lindenberg"));
        Assert.True(onlyDutch.Remove("Lindenhof"));
        onlyDutch.Add("LINDENBERG");
        Assert.Equal("Lindenhof",SuefProvinceNameAssignment.ChooseAvailable(dutch,onlyDutch,rng));
    }

    [Fact]
    public void InvalidOrAmbiguousFirstNamingRequestsCannotMutateTheOpeningHistory()
    {
        var opening=SuefProvinceNameAssignment.Empty(Seed,ProvinceCount);
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefProvinceNameAssignment.Empty(Seed,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefProvinceNameAssignment.Empty(Seed,2501));
        Assert.Throws<ArgumentException>(()=>opening.Append(new[]{Request(1443,1)}));
        Assert.Throws<ArgumentException>(()=>opening.Append(new[]{new SuefProvinceNamingRequest(default,new CivilizationId(1))}));
        Assert.Throws<ArgumentException>(()=>opening.Append(new[]{new SuefProvinceNamingRequest(new StrategicCellId(1),default)}));
        Assert.Throws<ArgumentException>(()=>opening.Append(new[]{Request(1,1),Request(1,2)}));
        Assert.Empty(opening.Names);
    }

    [Fact]
    public void CachedFormsKeepTheExactCatalogueOrderAndAreReadOnly()
    {
        foreach(var matrix in SuefToponymCatalogue.CompletedMatrices)
        {
            Assert.True(SuefToponymCatalogue.TryGet(matrix,out var selected));
            var lexicon=selected!;
            var expected=lexicon.Patterns.SelectMany(p=>Enumerable.Range(0,p.Leading.Count)
                .SelectMany(i=>Enumerable.Range(0,p.Trailing.Count).Select(j=>p.Compose(i,j)))).ToArray();
            Assert.Equal(expected,lexicon.Forms.ToArray());
            Assert.Equal(expected.Length,lexicon.Capacity);
            Assert.Throws<NotSupportedException>(()=>((IList<string>)lexicon.Forms)[0]="Invalid");
        }
    }
}
