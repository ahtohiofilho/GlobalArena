using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLearnedProvinceNamesTests
{
    [Fact]
    public void LearnedNameSurvivesLostSightButLaterRemoteNamingIsNotDisclosed()
    {
        var a=new CivilizationId(1);var b=new CivilizationId(2);
        var first=new StrategicCellId(10);var later=new StrategicCellId(20);
        var opening=SuefProvinceNameAssignment.Empty(104729,1442)
            .Append(new[]{new SuefProvinceNamingRequest(first,a)});
        var empty=SuefLearnedProvinceNames.Empty;
        var observed=empty.Observe(opening,new[]{(a,first),(a,later),(a,first)});
        Assert.False(empty.Knows(a,first));
        Assert.Equal(opening.Names[first].DisplayName,observed.Read(a,first,opening));
        Assert.Null(observed.Read(b,first,opening));
        Assert.False(observed.Knows(a,later));
        var named=opening.Append(new[]{new SuefProvinceNamingRequest(later,b)});
        var next=observed.Observe(named,new[]{(b,later)});
        Assert.Equal(opening.Names[first].DisplayName,next.Read(a,first,named));
        Assert.Null(next.Read(a,later,named));
        Assert.Equal(named.Names[later].DisplayName,next.Read(b,later,named));
        Assert.False(observed.Knows(b,later));
        Assert.Same(next,next.Observe(named,Array.Empty<(CivilizationId,StrategicCellId)>()));
        Assert.Same(next,next.Observe(named,new[]{(b,later),(a,first)}));
        var rediscovered=next.Observe(named,new[]{(a,later)});
        Assert.Equal(new[]{first,later},rediscovered.For(a).ToArray());
        Assert.Equal(new[]{later},rediscovered.For(b).ToArray());
        Assert.Equal(named.Names[later].DisplayName,rediscovered.Read(a,later,named));
        Assert.Null(next.Read(a,later,named));
        Assert.Throws<NotSupportedException>(()=>((IList<StrategicCellId>)rediscovered.For(a))[0]=later);
    }

    [Fact]
    public void AcceptedExactG12ReplayReconstructsNamesAndLearnedMemory()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        config=config with {World=config.World with {Regional=new GoldbergParameters(12,0)}};
        var (source,provider,policy)=config.PrepareRecomposedCivilian(
            SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000,calibratedShoreline:true);
        var commands=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,commands,config.Rules.Time,provider,
            config.Rules.Settlement,policy);
        var second=first.Advance(commands);
        Assert.NotNull(second.ProvincePresence);
        using var archive=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(archive,second);
        archive.Position=0;
        var restored=SuefExactCivilianReplayArchive.Read(archive,source,config.Rules.Time,provider,
            config.Rules.Settlement,policy);
        Assert.Equal(second.Hash,restored.Hash);
        Assert.Equal(second.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray(),
            restored.ProvincePresence!.Assignment.Names.Values.OrderBy(n=>n.Province.Value).ToArray());
        foreach(var owner in second.State.Civilizations.Civilizations)
        {
            Assert.NotEmpty(second.LearnedProvinceNames.For(owner));
            Assert.Equal(second.LearnedProvinceNames.For(owner).ToArray(),restored.LearnedProvinceNames.For(owner).ToArray());
            var expected=second.ReadPlayer(owner).Snapshot;
            var actual=restored.ReadPlayer(owner).Snapshot;
            Assert.Equal(expected.Tiles.Select(t=>(t.Tile,t.ProvinceName)).ToArray(),
                actual.Tiles.Select(t=>(t.Tile,t.ProvinceName)).ToArray());
            Assert.Equal(expected.Workers.Select(w=>(w.Worker,w.DisplayName)).ToArray(),
                actual.Workers.Select(w=>(w.Worker,w.DisplayName)).ToArray());
            Assert.Equal(expected.ProvincialSales.ToArray(),actual.ProvincialSales.ToArray());
            var disclosed=expected.Tiles.Select(t=>t.Tile).ToHashSet();
            var sales=second.Close.Economic.Result.Market.Sales.Where(s=>s.Seller==owner&&
                s.GoodsMicro>0UL&&disclosed.Contains(s.Source)&&disclosed.Contains(s.Destination)).ToArray();
            var byPair=sales.GroupBy(s=>(second.ProvincePresence!.ProvinceOf(s.Source),
                second.ProvincePresence.ProvinceOf(s.Destination))).ToArray();
            Assert.NotEmpty(sales);
            Assert.Equal(byPair.Length,expected.ProvincialSales.Count);
            foreach(var row in expected.ProvincialSales)
            {
                var group=Assert.Single(byPair,g=>g.Key==(row.Origin,row.Destination));
                Assert.Equal(group.Aggregate(BigInteger.Zero,(n,s)=>n+s.GrossScaled),row.GrossScaled);
                Assert.Equal(group.Aggregate(BigInteger.Zero,(n,s)=>n+s.NetScaled),row.NetScaled);
                Assert.Equal(group.Aggregate(BigInteger.Zero,(n,s)=>n+s.FreightScaled),row.FreightScaled);
                Assert.Equal(group.Aggregate(BigInteger.Zero,(n,s)=>n+s.TollScaled),row.TollScaled);
                Assert.Equal(group.Aggregate(BigInteger.Zero,(n,s)=>n+s.TaxScaled),row.TaxScaled);
                Assert.Equal(group.Aggregate(BigInteger.Zero,(n,s)=>n+second.Close.Economic.Policy.Cargo.CargoMicro(s.Commodity,s.GoodsMicro)),row.CargoMicro);
                Assert.Equal(row.GrossScaled,row.NetScaled+row.FreightScaled+row.TollScaled+row.TaxScaled);
            }
            // Detached disclosure and direction controls reuse real accepted
            // receipt amounts, not new market outcomes. A foreign sale or
            // hidden endpoint cannot enter the projection, even in review.
            var sample=sales[0];
            var foreignOwner=second.State.Civilizations.Civilizations.First(c=>c!=owner);
            var destination=expected.Tiles.First(t=>t.Tile!=sample.Source).Tile;
            var fakeProvinceA=new StrategicCellId(1);var fakeProvinceB=new StrategicCellId(2);
            StrategicCellId Resolve(PhysicalTacticalTileId t)=>t==sample.Source?fakeProvinceA:fakeProvinceB;
            var pair=sample with {Destination=destination};
            var reverse=pair with {Source=destination,Destination=sample.Source};
            var foreign=pair with {Seller=foreignOwner};
            var payload=new[]{pair,pair,reverse,foreign};
            var cargo=second.Close.Economic.Policy.Cargo;
            var directional=SuefProvincialCommerce.Project(owner,payload,cargo,
                new HashSet<PhysicalTacticalTileId>{sample.Source,destination},Resolve);
            Assert.Equal(2,directional.Count);
            Assert.Equal(pair.GrossScaled*2,directional[0].GrossScaled);
            Assert.Equal(pair.GrossScaled,directional[1].GrossScaled);
            Assert.Equal(fakeProvinceA,directional[0].Origin);
            Assert.Equal(fakeProvinceB,directional[0].Destination);
            Assert.Empty(SuefProvincialCommerce.Project(owner,payload,cargo,
                new HashSet<PhysicalTacticalTileId>{sample.Source},_=>throw new InvalidOperationException("Hidden endpoint resolved.")));
            Console.WriteLine($"GA_SUEF_PROVINCIAL_COMMERCE owner={owner.Value} pairs={byPair.Length} exact=true directional=true scope=true replay=true");
        }
        // The new archive pins eight naming versions and commits the
        // reconstructed identities, independently of the economic hash.
        var encoded=archive.ToArray();
        const int formatOffset=8, versionsOffset=56, versionsLength=32;
        Assert.Equal(2U,System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(formatOffset,4)));
        Assert.Equal(SuefNamingReplayCommitment.Compute(second),encoded[^32..]);
        Assert.Equal(SuefNamingReplayCommitment.Compute(second),SuefNamingReplayCommitment.Compute(restored));
        using var roundtrip=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(roundtrip,restored);
        Assert.Equal(encoded,roundtrip.ToArray());
        SuefRecomposedFirstPublication Read(byte[] data)=>SuefExactCivilianReplayArchive.Read(
            new MemoryStream(data),source,config.Rules.Time,provider,config.Rules.Settlement,policy);
        for(int i=0;i<versionsLength;i+=4)
        {
            var badVersion=encoded.ToArray();badVersion[versionsOffset+i]^=0x80;
            Assert.Contains("naming policy versions",
                Assert.Throws<InvalidDataException>(()=>Read(badVersion)).Message);
        }
        var badDigest=encoded.ToArray();badDigest[^1]^=1;
        Assert.Contains("committed names or knowledge",
            Assert.Throws<InvalidDataException>(()=>Read(badDigest)).Message);
        Assert.Throws<InvalidDataException>(()=>Read(encoded[..^1]));
        Assert.Throws<InvalidDataException>(()=>Read(encoded.Append((byte)0).ToArray()));
        // Reconstruct the exact former v1 wire layout (same command rows
        // and accepted hashes). Reading upgrades it with today's naming
        // rules, not a retroactive guarantee of its old display strings.
        var legacy=encoded[..versionsOffset].Concat(encoded[(versionsOffset+versionsLength)..^32]).ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(legacy.AsSpan(formatOffset,4),1U);
        var upgraded=Read(legacy);
        Assert.Equal(second.Hash,upgraded.Hash);
        using var upgradedArchive=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(upgradedArchive,upgraded);
        Assert.Equal(encoded,upgradedArchive.ToArray());
        var continued=restored.Advance(commands);
        var expectedNext=second.Advance(commands);
        Assert.Equal(expectedNext.Hash,continued.Hash);
        Assert.Equal(SuefNamingReplayCommitment.Compute(expectedNext),SuefNamingReplayCommitment.Compute(continued));
        Assert.Equal(0UL,source.Current.Revision);
        Console.WriteLine($"GA_SUEF_NAMING_REPLAY_V2 bytes={encoded.Length} overhead={encoded.Length-legacy.Length} versions=true digest=true legacy_upgrade=true continuation=true");
        Console.WriteLine($"GA_SUEF_LEARNED_NAMES_REPLAY turns={restored.State.Revision} names={restored.ProvincePresence.Assignment.Names.Count} matched=true");
    }
}
