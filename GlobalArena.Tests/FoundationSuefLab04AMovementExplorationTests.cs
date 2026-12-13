using System.Xml.Linq;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.World;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using SuefGenesisExploration = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab04AMovementExplorationTests
{
    [Fact]
    public void ScoutExploresPhysicalTilesAndCrossesRegionalBoardsWithoutTeleportation()
    {
        bool gateB = Environment.GetEnvironmentVariable("GA_SUEF_GATE_B_SCALE") == "1";
        long generationStart = System.Diagnostics.Stopwatch.GetTimestamp();
        long generationAllocated = GC.GetAllocatedBytesForCurrentThread();
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48, 0));
        var world = SuefFineTerrainCandidate.Generate(topology, 20261013UL);
        var drainage = SuefEdgeDrainageCandidate.Generate(world);
        var surface = SuefRetentionIntegratedCandidate.Generate(drainage, new(500_000, 50_000), 500_000);
        double generationMs = System.Diagnostics.Stopwatch.GetElapsedTime(generationStart).TotalMilliseconds;
        long generationBytes = GC.GetAllocatedBytesForCurrentThread() - generationAllocated;
        // LAB08D: hash the already-generated physical world, not a second
        // worldgen run and not the old FineFirst signature namespace.
        var physicalIdentity = SuefPhysicalGeographySignature.Compute(surface);
        Assert.Equal(SuefPhysicalGeographySignature.CurrentFormatVersion, physicalIdentity.FormatVersion);
        Assert.Equal(topology.Parameters, physicalIdentity.PhysicalParameters);
        Assert.Equal(world.Seed, physicalIdentity.Seed);
        Assert.Equal(topology.Cells.Count, physicalIdentity.TileCount);
        Assert.Matches("^[0-9a-f]{64}$", physicalIdentity.Sha256Hex);
        SuefPhysicalGeographySignature.RequireExact(physicalIdentity, surface);
        Assert.Throws<InvalidOperationException>(() => SuefPhysicalGeographySignature.RequireExact(
            physicalIdentity with { FormatVersion = physicalIdentity.FormatVersion + 1 }, surface));
        Assert.Throws<InvalidOperationException>(() => SuefPhysicalGeographySignature.RequireExact(
            physicalIdentity with { Sha256Hex = new string('0', 64) }, surface));
        Console.WriteLine($"LAB08D physical_format={physicalIdentity.FormatVersion} seed={physicalIdentity.Seed} tiles={physicalIdentity.TileCount} sha256={physicalIdentity.Sha256Hex}");

        bool Land(StrategicCellId c) => surface.SurfaceAt(c) == FoundationFineSurfaceKind.Land;
        IReadOnlyList<StrategicCellId> Adjacent(StrategicCellId c) =>
            topology.Cells[checked((int)c.Value - 1)].AdjacentCellIds;
        PhysicalTacticalTileId Id(StrategicCellId c) => new(topology.Parameters, c);

        // Select a fixture witness with a real detour, not just the first
        // lake polygon (which could have only one terrestrial neighbor).
        StrategicCellId lake = default, start = default;
        StrategicCellId[] around = Array.Empty<StrategicCellId>();
        foreach (var candidate in surface.ChangedTerrain.Keys.OrderBy(c => c.Value))
        {
            if (!surface.IsProposedLake(candidate)) continue;
            var shores = Adjacent(candidate).Where(Land).OrderBy(c => c.Value).ToArray();
            foreach (var shore in shores)
            {
                var targets = shores.Where(c => c != shore && !Adjacent(shore).Contains(c)).ToHashSet();
                if (targets.Count == 0) continue;
                around = FindPath(new[] { shore }, targets.Contains, Adjacent, Land);
                if (around.Length == 0) continue;
                lake = candidate; start = shore; break;
            }
            if (around.Length > 0) break;
        }
        Assert.NotEmpty(around);
        var unit = new SuefMovementExplorationCandidate(surface, Id(start));
        Assert.Equal(Adjacent(start).Append(start).Select(Id).OrderBy(c => c.FineStrategicCellId.Value),
            unit.KnownTiles);
        Assert.Equal(SuefExplorationStepResult.WaterBlocked, unit.TryStep(Id(lake)));
        Assert.Equal(SuefExplorationStepResult.InvalidTile, unit.TryStep(default));
        Assert.Throws<ArgumentException>(() => new SuefMovementExplorationCandidate(surface, Id(lake)));
        var unknown = topology.Cells.Select(c => c.Id).First(c => !unit.KnownTiles.Contains(Id(c)));
        Assert.Null(unit.KnownTerrainAt(Id(unknown)));
        Assert.Empty(unit.PlanKnownRoute(Id(unknown)));
        Assert.Equal(SuefExplorationStepResult.Unknown, unit.TryStep(Id(unknown)));
        Assert.Equal(Id(start), unit.Position);
        Assert.Equal(0, unit.StepCount);
        Assert.Equal(0L, unit.EffortSpent);
        Assert.Null(unit.KnownCrossingAt(unit.Position, Id(unknown)));
        Assert.Null(unit.KnownStepEffort(unit.Position, Id(lake)));
        var before = unit.KnownTiles.ToArray();
        Assert.Empty(unit.PlanKnownRoute(Id(lake)));
        Assert.Equal(before, unit.KnownTiles.ToArray());
        AuditFog(unit, topology, 4_000_000);

        // Fixture oracle finds a terrestrial path around the lake; only
        // the next adjacent revealed tile is issued as a scout command.
        // The witness was selected above using the fixture oracle.
        Assert.NotEmpty(around);
        Assert.True(around.Length >= 3);
        foreach (var c in around.Skip(1))
        {
            Assert.NotNull(unit.KnownTerrainAt(Id(c)));
            Assert.Equal(SuefExplorationStepResult.Moved, unit.TryStep(Id(c)));
        }
        AuditMinimumEffort(unit, surface, topology);
        var known = unit.KnownTiles.ToHashSet();
        var returnRoute = unit.PlanKnownRoute(Id(start));
        Assert.NotEmpty(returnRoute);
        Assert.Equal(unit.Position, returnRoute[0]);
        Assert.Equal(Id(start), returnRoute[^1]);
        Assert.All(returnRoute, c => Assert.Contains(c, known));
        for (int i = 1; i < returnRoute.Count; i++)
            Assert.Contains(returnRoute[i].FineStrategicCellId, Adjacent(returnRoute[i-1].FineStrategicCellId));
        Assert.Equal(SuefExplorationStepResult.NotAdjacent, unit.TryStep(Id(start)));
        long expectedReturn = RouteEffort(unit, returnRoute);
        long beforeReturn = unit.EffortSpent;
        foreach (var c in returnRoute.Skip(1))
            Assert.Equal(SuefExplorationStepResult.Moved, unit.TryStep(c));
        Assert.Equal(expectedReturn, unit.EffortSpent - beforeReturn);
        Assert.Equal(Id(start), unit.Position);

        // Use actual positive-area regional memberships, not synthetic
        // ownership or nearest-center assignments. Find two adjacent
        // regional boards near the lake and a terrestrial crossing.
        long boardStart = System.Diagnostics.Stopwatch.GetTimestamp();
        long boardAllocated = GC.GetAllocatedBytesForCurrentThread();
        // LAB09J: prepare actual full board incidence once, then reuse it
        // for the existing routing and geometry fixture.
        var preparedWorld=SuefPreparedWorldGeography.Prepare(surface,new GoldbergParameters(8,0));
        var regions=preparedWorld.RegionalTopology;
        var boards=preparedWorld.Boards;
        double boardMs = System.Diagnostics.Stopwatch.GetElapsedTime(boardStart).TotalMilliseconds;
        long boardBytes = GC.GetAllocatedBytesForCurrentThread() - boardAllocated;
        var suefBinding=RuntimeWorldBinding.FromSuef(preparedWorld);
        Assert.True(suefBinding.IsSuefWorld);
        Assert.False(suefBinding.IsFineFirstWorld);
        Assert.False(suefBinding.HasMineralWorldIdentity);
        Assert.Equal(physicalIdentity,preparedWorld.PhysicalIdentity);
        Assert.Equal(preparedWorld.Sha256Hex,suefBinding.WorldSignatureSha256Hex);
        Assert.Equal((ulong)regions.Cells.Count,suefBinding.StrategicCellCount);
        Assert.NotEqual(physicalIdentity.Sha256Hex,preparedWorld.Sha256Hex);
        Assert.True(suefBinding.Contains(regions.Cells.Last().Id));
        Assert.False(suefBinding.Contains(new StrategicCellId((ulong)regions.Cells.Count+1UL)));
        Assert.Throws<ArgumentException>(()=>SuefPreparedWorldGeography.Prepare(surface,topology.Parameters));
        Assert.Throws<ArgumentException>(()=>SuefPreparedWorldGeography.Prepare(surface,default));
        // Smaller alternate overlay of the SAME physical world; verify
        // independent world identity but identical physical identity.
        var alternateWorld=SuefPreparedWorldGeography.Prepare(surface,new GoldbergParameters(2,0));
        var alternateBinding=RuntimeWorldBinding.FromSuef(alternateWorld);
        Assert.Equal(physicalIdentity,alternateWorld.PhysicalIdentity);
        Assert.NotEqual(suefBinding,alternateBinding);
        Assert.NotEqual(suefBinding.WorldSignatureSha256Hex,alternateBinding.WorldSignatureSha256Hex);
        Assert.Equal(42UL,alternateBinding.StrategicCellCount);
        Console.WriteLine($"LAB09J format={suefBinding.WorldSignatureFormatVersion} regions={suefBinding.StrategicCellCount} physical={physicalIdentity.TileCount} alternate_regions={alternateBinding.StrategicCellCount} distinct=true");
        // LAB09K: same physical founder under independently chosen
        // regional resolutions, including a ratio other than six.
        var founderOwner=new CivilizationId(1UL);
        var founderRoster=new CivilizationRuntimeState(new[]{founderOwner});
        PhysicalWorkerRuntimeState Founders(StrategicCellId region,PhysicalTacticalTileId tile)=>
            new(new[]{new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(1UL),founderOwner,region,
                new CommodityId(1U),1_000_000UL,PhysicalWorkerActivity.Other,
                tacticalTileId:tile,occupation:PhysicalWorkerOccupation.Unassigned)},true,true);
        var founderRegion=boards.First(p=>p.Value.Contains(start)).Key;
        var alternateRegion=alternateWorld.Boards.First(p=>p.Value.Contains(start)).Key;
        var genesis=WorldState.CreateSuefBound(preparedWorld,founderRoster,Founders(founderRegion,Id(start)));
        var alternateGenesis=WorldState.CreateSuefBound(alternateWorld,founderRoster,Founders(alternateRegion,Id(start)));
        Assert.Equal(0UL,genesis.Revision);
        Assert.Equal(suefBinding,genesis.WorldBinding);
        Assert.Equal(topology.Parameters,genesis.WorldBinding!.SuefPhysicalParameters!.Value);
        Assert.Equal(alternateBinding,alternateGenesis.WorldBinding);
        Assert.Equal(Id(start),Assert.Single(genesis.Workers.Workers).TacticalTileId!.Value);
        Assert.Equal(Id(start),Assert.Single(alternateGenesis.Workers.Workers).TacticalTileId!.Value);
        Assert.False(genesis.Transport.IsInitialized);
        Assert.False(genesis.Treasury.IsInitialized);
        Assert.False(genesis.WorkerOrders.IsInitialized);
        var genesisHasher=new GlobalArena.Simulation.CanonicalWorldStateHasher();
        Assert.Equal(genesisHasher.Compute(genesis),genesisHasher.Compute(
            WorldState.CreateSuefBound(preparedWorld,founderRoster,Founders(founderRegion,Id(start)))));
        Assert.NotEqual(genesisHasher.Compute(genesis),genesisHasher.Compute(alternateGenesis));
        var wrongRegion=boards.First(p=>!p.Value.Contains(start)).Key;
        Assert.Throws<ArgumentException>(()=>WorldState.CreateSuefBound(preparedWorld,founderRoster,
            Founders(wrongRegion,Id(start))));
        var lakeRegion=boards.First(p=>p.Value.Contains(lake)).Key;
        Assert.Throws<ArgumentException>(()=>WorldState.CreateSuefBound(preparedWorld,founderRoster,
            Founders(lakeRegion,Id(lake))));
        Assert.Throws<ArgumentException>(()=>WorldState.CreateSuefBound(preparedWorld,founderRoster,
            Founders(founderRegion,new PhysicalTacticalTileId(new GoldbergParameters(24,0),new StrategicCellId(1UL)))));
        Assert.Throws<InvalidOperationException>(()=>genesis.WithWorkers(Founders(founderRegion,Id(start))));
        Console.WriteLine($"LAB09K revision={genesis.Revision} founders={genesis.Workers.Workers.Count} alternate_regions={alternateBinding.StrategicCellCount} physical={physicalIdentity.TileCount} hash_distinct=true");
        // LAB09L: replay-scoped owner knowledge and initial natural land graph.
        var otherOwner09L=new CivilizationId(2UL);
        var far09L=topology.Cells.Select(c=>c.Id).First(c=>Land(c) &&
            c!=start && !Adjacent(start).Contains(c) &&
            !Adjacent(c).Contains(around[1]) && c!=around[1]);
        var farRegion09L=boards.First(p=>p.Value.Contains(far09L)).Key;
        var roster09L=new CivilizationRuntimeState(new[]{founderOwner,otherOwner09L});
        PhysicalWorkerRuntimeRecord Worker09L(ulong id,CivilizationId owner,StrategicCellId region,StrategicCellId tile)=>
            new(new PhysicalWorkerId(id),owner,region,new CommodityId(1U),1_000_000UL,
                PhysicalWorkerActivity.Other,tacticalTileId:Id(tile),occupation:PhysicalWorkerOccupation.Unassigned);
        var workers09L=new PhysicalWorkerRuntimeState(new[]{
            Worker09L(1UL,founderOwner,founderRegion,start),
            Worker09L(2UL,founderOwner,farRegion09L,far09L),
            Worker09L(3UL,otherOwner09L,farRegion09L,far09L)},true,true);
        var session09L=SuefGenesisExploration.Create(preparedWorld,roster09L,workers09L);
        var first09L=new PhysicalWorkerId(1UL);
        Assert.Same(session09L.Genesis,session09L.Current);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefExplorationFormatVersion,
            genesisHasher.Compute(session09L.Genesis).FormatVersion);
        Assert.Equal(3,session09L.Genesis.SuefExploration!.Observations.Count);
        Assert.Same(session09L.Genesis,session09L.Genesis.WithWorkers(session09L.Genesis.Workers));
        Assert.Throws<InvalidOperationException>(()=>session09L.Genesis.AdvanceRevision());
        var firstKnown09L=session09L.Knowledge(founderOwner).KnownTiles.ToArray();
        var otherKnown09L=session09L.Knowledge(otherOwner09L).KnownTiles.ToArray();
        Assert.Equal(Adjacent(start).Append(start).Concat(Adjacent(far09L)).Append(far09L)
            .Distinct().OrderBy(c=>c.Value).Select(Id),firstKnown09L);
        Assert.Equal(Adjacent(far09L).Append(far09L).OrderBy(c=>c.Value).Select(Id),otherKnown09L);
        Assert.DoesNotContain(Id(start),otherKnown09L);
        Assert.Equal(firstKnown09L,session09L.Genesis.SuefExploration!.KnownByOwner(founderOwner).ToArray());
        Assert.Equal(otherKnown09L,session09L.Genesis.SuefExploration.KnownByOwner(otherOwner09L).ToArray());
        var graph09L=session09L.KnownLand(founderOwner);
        Assert.Contains(Id(start),graph09L.Land);
        Assert.DoesNotContain(Id(lake),graph09L.Land);
        Assert.All(graph09L.Crossings,e=>{Assert.Contains(e.A,graph09L.Land);Assert.Contains(e.B,graph09L.Land);});
        var move09L=new SuefFounderStep(founderOwner,first09L,Id(start),Id(around[1]));
        Assert.Throws<ArgumentException>(()=>session09L.TryStep(move09L with { Owner=otherOwner09L }));
        Assert.Equal(SuefExplorationStepResult.WaterBlocked,
            session09L.TryStep(move09L with { Target=Id(lake) }));
        Assert.Equal(Id(start),session09L.Position(founderOwner,first09L));
        Assert.Same(session09L.Genesis,session09L.Current);
        Assert.Equal(firstKnown09L,session09L.Knowledge(founderOwner).KnownTiles.ToArray());
        Assert.Equal(SuefExplorationStepResult.Moved,session09L.TryStep(move09L));
        Assert.Equal(Id(around[1]),session09L.Position(founderOwner,first09L));
        var moved09M=session09L.Current.Workers.Workers.Single(w=>w.Id==first09L);
        Assert.Equal(Id(around[1]),moved09M.TacticalTileId!.Value);
        Assert.Contains(around[1],boards[moved09M.CellId]);
        Assert.Equal(0UL,session09L.Current.Revision);
        Assert.NotEqual(genesisHasher.Compute(session09L.Genesis),genesisHasher.Compute(session09L.Current));
        Assert.Throws<InvalidOperationException>(()=>session09L.Current.WithWorkers(workers09L));
        Assert.Throws<ArgumentException>(()=>session09L.TryStep(move09L));
        Assert.Equal(otherKnown09L,session09L.Knowledge(otherOwner09L).KnownTiles.ToArray());
        Assert.Equal(firstKnown09L.Concat(Adjacent(around[1]).Append(around[1]).Select(Id))
            .Distinct().OrderBy(t=>t.FineStrategicCellId.Value),
            session09L.Knowledge(founderOwner).KnownTiles);
        var replay09L=SuefGenesisExploration.Replay(preparedWorld,roster09L,workers09L,new[]{move09L});
        Assert.Equal(session09L.Position(founderOwner,first09L),replay09L.Position(founderOwner,first09L));
        Assert.Equal(genesisHasher.Compute(session09L.Current),genesisHasher.Compute(replay09L.Current));
        Assert.Equal(session09L.Knowledge(founderOwner).KnownTiles.ToArray(),replay09L.Knowledge(founderOwner).KnownTiles.ToArray());
        Assert.Equal(session09L.KnownLand(founderOwner).Crossings.ToArray(),replay09L.KnownLand(founderOwner).Crossings.ToArray());
        Assert.Throws<ArgumentException>(()=>SuefGenesisExploration.Replay(preparedWorld,roster09L,workers09L,
            new[]{move09L with { Target=Id(lake) }}));
        Assert.Equal(Id(start),session09L.Genesis.Workers.Workers.Single(w=>w.Id==first09L).TacticalTileId!.Value);
        Assert.False(session09L.Genesis.Transport.IsInitialized);
        Console.WriteLine($"LAB09L owners=2 founders=3 replay_equal=true known_land={graph09L.Land.Count} known_crossings={graph09L.Crossings.Count}");
        // LAB09N: same canonical worker facts and presentation region after
        // returning to origin, but a strictly larger revealed set.
        var pair09N=boards.OrderBy(p=>p.Key.Value)
            .SelectMany(p=>p.Value.Where(Land).SelectMany(a=>Adjacent(a)
                .Where(b=>Land(b)&&p.Value.Contains(b)&&Adjacent(b).Any(c=>c!=a&&!Adjacent(a).Contains(c)))
                .Select(b=>(Region:p.Key,A:a,B:b)))).First();
        var loopRoster09N=Founders(pair09N.Region,Id(pair09N.A));
        var loop09N=SuefGenesisExploration.Create(preparedWorld,founderRoster,loopRoster09N);
        var before09N=loop09N.Current;
        var out09N=new SuefFounderStep(founderOwner,first09L,Id(pair09N.A),Id(pair09N.B));
        var back09N=out09N with { Origin=out09N.Target,Target=out09N.Origin };
        Assert.Equal(SuefExplorationStepResult.Moved,loop09N.TryStep(out09N));
        Assert.Equal(SuefExplorationStepResult.Moved,loop09N.TryStep(back09N));
        Assert.Equal(before09N.Workers.Workers.Single(),loop09N.Current.Workers.Workers.Single());
        var initialObservation09N=before09N.SuefExploration!.Observations.Single();
        var finalObservation09N=loop09N.Current.SuefExploration!.Observations.Single();
        Assert.True(finalObservation09N.KnownTiles.Count>initialObservation09N.KnownTiles.Count);
        Assert.Equal(0,initialObservation09N.StepCount);
        Assert.Single(initialObservation09N.VisitedTiles);
        Assert.Equal(2,finalObservation09N.StepCount);
        Assert.Equal(2,finalObservation09N.VisitedTiles.Count);
        Assert.True(finalObservation09N.EffortSpent>0L);
        Assert.NotEqual(genesisHasher.Compute(before09N),genesisHasher.Compute(loop09N.Current));
        var loopReplay09N=SuefGenesisExploration.Replay(preparedWorld,founderRoster,loopRoster09N,new[]{out09N,back09N});
        Assert.Equal(genesisHasher.Compute(loop09N.Current),genesisHasher.Compute(loopReplay09N.Current));
        Assert.Equal(finalObservation09N.KnownTiles.ToArray(),loopReplay09N.Current.SuefExploration!.Observations.Single().KnownTiles.ToArray());
        Console.WriteLine($"LAB09N same_position=true distinct_hash=true replay_equal=true known={initialObservation09N.KnownTiles.Count}->{finalObservation09N.KnownTiles.Count}");
        // LAB09O: persist accepted commands, not caller-provided territory.
        Assert.Equal(new[]{move09L},session09L.AcceptedSteps.ToArray());
        Assert.Equal(new[]{out09N,back09N},loop09N.AcceptedSteps.ToArray());
        using var archive09O=new MemoryStream();
        SuefExplorationReplayArchive.Write(archive09O,loop09N);
        var bytes09O=archive09O.ToArray();
        archive09O.Position=0;
        var loaded09O=SuefExplorationReplayArchive.Read(archive09O,preparedWorld);
        Assert.Equal(genesisHasher.Compute(loop09N.Genesis),genesisHasher.Compute(loaded09O.Genesis));
        Assert.Equal(genesisHasher.Compute(loop09N.Current),genesisHasher.Compute(loaded09O.Current));
        Assert.Equal(loop09N.AcceptedSteps.ToArray(),loaded09O.AcceptedSteps.ToArray());
        Assert.Equal(loop09N.Knowledge(founderOwner).KnownTiles.ToArray(),loaded09O.Knowledge(founderOwner).KnownTiles.ToArray());
        using var repeated09O=new MemoryStream();
        SuefExplorationReplayArchive.Write(repeated09O,loaded09O);
        Assert.Equal(bytes09O,repeated09O.ToArray());
        Assert.Throws<InvalidDataException>(()=>SuefExplorationReplayArchive.Read(new MemoryStream(bytes09O),alternateWorld));
        Assert.Throws<InvalidDataException>(()=>SuefExplorationReplayArchive.Read(new MemoryStream(bytes09O[..^1]),preparedWorld));
        Assert.Throws<InvalidDataException>(()=>SuefExplorationReplayArchive.Read(new MemoryStream(bytes09O.Append((byte)0).ToArray()),preparedWorld));
        var corrupt09O=bytes09O.ToArray();
        corrupt09O[^1]^=1;
        Assert.Throws<InvalidDataException>(()=>SuefExplorationReplayArchive.Read(new MemoryStream(corrupt09O),preparedWorld));
        // Resume from the restored session, preserving the accepted prefix.
        Assert.Equal(SuefExplorationStepResult.Moved,loaded09O.TryStep(out09N));
        Assert.Equal(SuefExplorationStepResult.Moved,loop09N.TryStep(out09N));
        Assert.Equal(genesisHasher.Compute(loop09N.Current),genesisHasher.Compute(loaded09O.Current));
        Assert.Equal(loop09N.AcceptedSteps.ToArray(),loaded09O.AcceptedSteps.ToArray());
        Console.WriteLine($"LAB09O archive_bytes={bytes09O.Length} replay_equal=true resume_equal=true");
        // LAB09P: actual coastal witness and a distant independent owner.
        bool Open09P(StrategicCellId c)=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.OpenWater;
        var coast09P=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&Adjacent(c).Any(Open09P));
        var coastRegion09P=boards.First(p=>p.Value.Contains(coast09P)).Key;
        var inland09P=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&
            c!=coast09P&&!Adjacent(c).Contains(coast09P)&&
            !Adjacent(c).Any(n=>Adjacent(coast09P).Contains(n)));
        var inlandRegion09P=boards.First(p=>p.Value.Contains(inland09P)).Key;
        var founders09P=new PhysicalWorkerRuntimeState(new[]{
            Worker09L(1UL,founderOwner,coastRegion09P,coast09P),
            Worker09L(2UL,otherOwner09L,inlandRegion09P,inland09P)},true,true);
        var session09P=SuefGenesisExploration.Create(preparedWorld,roster09L,founders09P);
        var policy09P=new SuefNaturalOpeningPolicy(
            new FoundationNaturalLogisticsCostPreview(250_000UL,0UL,0UL,100_000UL,125_000UL),
            new FoundationMonetaryConstructionPolicy(100UL,200UL,100UL,0UL),
            1_000_000UL,1_000_000UL,25_000UL,
            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
            1_000_000L,1_000_000UL,500_000UL);
        var provider09P=new SuefBoundNaturalLogistics(preparedWorld,policy09P);
        var opening09P=provider09P.Capture(session09P);
        Assert.Equal(genesisHasher.Compute(session09P.Current),opening09P.StateHash);
        Assert.Equal(2,opening09P.Land.Count);
        foreach(var owner09P in roster09L.Civilizations)
        {
            var actual09P=session09P.KnownLand(owner09P);
            Assert.Equal(actual09P.Land.ToArray(),opening09P.Land[owner09P].KnownLand.ToArray());
            Assert.Equal(actual09P.Crossings.Count,opening09P.Land[owner09P].QuotedCrossingCount);
            var flow09P=surface.Edges.ToDictionary(e=>e.Residual.Edge,e=>e.Residual.FlowRaw);
            Assert.All(opening09P.Land[owner09P].MixedGroundLinks,l=>
                Assert.Equal(checked(2UL*(250_000UL+policy09P.Operating.Transverse(
                    flow09P.GetValueOrDefault(l.GroundEdge!.Value)))),l.AtoBHalfMicro));
            var mixed09P=opening09P.Aquatic[owner09P].Freeze(opening09P.Land[owner09P],null,0U);
            Assert.DoesNotContain(mixed09P.Links,l=>l.PortAccess.HasValue);
        }
        var expectedCoasts09P=Adjacent(coast09P).Where(Open09P)
            .Select(c=>new FoundationAquaticBankAccess(coast09P,FoundationAquaticLocation.Sea(c))).ToArray();
        var scales09P=opening09P.Aquatic[founderOwner].RepriceScales(null,0U);
        Assert.NotEmpty(expectedCoasts09P);
        Assert.All(expectedCoasts09P,c=>Assert.Contains(scales09P,s=>s.Access==c));
        Assert.All(scales09P,s=>Assert.Equal(500_000UL,s.PhysicalHalfMicro));
        Assert.DoesNotContain(opening09P.Aquatic[otherOwner09L].RepriceScales(null,0U),
            s=>s.Access.Land==coast09P);
        Assert.DoesNotContain(Id(coast09P),opening09P.Land[otherOwner09L].KnownLand);
        Assert.False(session09P.Current.Transport.IsInitialized);
        Assert.False(session09P.Current.Treasury.IsInitialized);
        Assert.Throws<ArgumentException>(()=>provider09P.Capture(
            SuefGenesisExploration.Create(alternateWorld,founderRoster,Founders(alternateRegion,Id(start)))));
        var beforeLogistics09P=provider09P.Capture(session09L);
        var restoredLogistics09P=provider09P.Capture(replay09L);
        Assert.Equal(beforeLogistics09P.StateHash,restoredLogistics09P.StateHash);
        Assert.Equal(beforeLogistics09P.Land[founderOwner].MixedGroundLinks.ToArray(),
            restoredLogistics09P.Land[founderOwner].MixedGroundLinks.ToArray());
        Assert.Equal(beforeLogistics09P.Aquatic[founderOwner].RepriceScales(null,0U).ToArray(),
            restoredLogistics09P.Aquatic[founderOwner].RepriceScales(null,0U).ToArray());
        // Explicit sparse-drainage regression: one real ordinary crossing
        // outside the drainage network and one with positive residual flow.
        var residual09P=surface.Edges.ToDictionary(e=>e.Residual.Edge,e=>e.Residual.FlowRaw);
        var groundEdges09P=topology.Edges.Where(e=>e.IncidentCellIds.All(Land)).ToArray();
        foreach(var witness09P in new[]{
            groundEdges09P.First(e=>!residual09P.ContainsKey(e.Id)),
            groundEdges09P.First(e=>residual09P.GetValueOrDefault(e.Id)>0L)})
        {
            var origin09P=witness09P.IncidentCellIds[0];
            var region09P=boards.First(p=>p.Value.Contains(origin09P)).Key;
            var witnessSession09P=SuefGenesisExploration.Create(preparedWorld,founderRoster,
                Founders(region09P,Id(origin09P)));
            var link09P=Assert.Single(provider09P.Capture(witnessSession09P).Land[founderOwner].MixedGroundLinks,
                l=>l.GroundEdge==witness09P.Id);
            ulong expected09P=checked(2UL*(250_000UL+policy09P.Operating.Transverse(
                residual09P.GetValueOrDefault(witness09P.Id))));
            Assert.Equal(expected09P,link09P.AtoBHalfMicro);
            Assert.Equal(expected09P,link09P.BtoAHalfMicro);
            if(!residual09P.ContainsKey(witness09P.Id)) Assert.Equal(500_000UL,expected09P);
            Console.WriteLine($"LAB09P sparse_flow edge={witness09P.Id.Value} recorded={residual09P.ContainsKey(witness09P.Id)} rate={expected09P}");
        }
        Console.WriteLine($"LAB09P sellers={opening09P.Land.Count} coastal_stops={scales09P.Count} ports=0 replay_equal=true");
        // LAB09Q: one actual producer and one distant nonproducer. A second
        // preview after verified replay must have the same market and money.
        var item09Q=new CommodityId(1U);
        var demand09Q=new FoundationActivityCommodityDemandPolicy(new[]{item09Q},
            Enum.GetValues<FoundationPhysicalDemandProfile>().Select(p=>
                new FoundationActivityCommodityDemandCoefficient(p,item09Q,1_000_000UL)));
        var cargo09Q=new FoundationCommodityCargoConversionPolicy("suef-lab09q-vector",
            new[]{new FoundationCommodityCargoConversion(item09Q,1_000_000UL)});
        var tax09Q=roster09L.Civilizations.Select(c=>new FoundationPhysicalEconomicTaxRate(c,100U)).ToArray();
        var settlement09Q=new FoundationAuthoritativeEconomicSettlementPolicy(demand09Q,cargo09Q,tax09Q);
        var cyclePolicy09Q=new SuefEconomicCyclePolicy(cargo09Q,policy09P.Sensitivity,
            policy09P.RiverReferenceFlow,policy09P.RiverReferenceCargo,policy09P.SeaLearningCargo,
            1UL,FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,250_000U,4U,2U);
        var producing09Q=new PhysicalWorkerRuntimeRecord(first09L,founderOwner,coastRegion09P,
            item09Q,1_250_000UL,PhysicalWorkerActivity.Producing,900_000U,Id(coast09P),
            PhysicalWorkerOccupation.Agriculture);
        var census09Q=new PhysicalWorkerRuntimeState(new[]{producing09Q,founders09P.Workers[1]},true,true);
        var economic09Q=SuefGenesisExploration.Create(preparedWorld,roster09L,census09Q);
        var state09Q=economic09Q.Current;
        var result09Q=SuefStationaryEconomicOpening.Evaluate(economic09Q,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(genesisHasher.Compute(state09Q),result09Q.StateHash);
        Assert.Equal(result09Q.StateHash,result09Q.Logistics.StateHash);
        Assert.Equal(2_000_000UL,result09Q.Calendar.TotalPresenceMicro);
        Assert.Equal(1_000_000UL,result09Q.Calendar.TotalProductiveEffortMicro);
        Assert.Equal(1_250_000UL,result09Q.Calendar.TotalProductionMicro);
        Assert.Equal(1_900_000UL,result09Q.Market.TotalCommodityDemandMicro);
        Assert.Equal(2,result09Q.Market.DistinctWorkers);
        var lot09Q=Assert.Single(result09Q.Market.SupplyLots);
        Assert.Equal(founderOwner,lot09Q.Owner);
        Assert.Equal(Id(coast09P),lot09Q.Tile);
        Assert.Equal(1_250_000UL,result09Q.Preview.Result.Market.SoldGoodsMicro);
        Assert.All(result09Q.Preview.Result.Market.Sales,sale=>
        {
            Assert.Equal(founderOwner,sale.Seller);
            Assert.Equal(Id(coast09P),sale.Destination);
        });
        Assert.Same(state09Q,economic09Q.Current);
        Assert.Equal(0UL,economic09Q.Current.Revision);
        Assert.False(economic09Q.Current.Treasury.IsInitialized);
        using var archive09Q=new MemoryStream();
        SuefExplorationReplayArchive.Write(archive09Q,economic09Q);
        archive09Q.Position=0;
        var loaded09Q=SuefExplorationReplayArchive.Read(archive09Q,preparedWorld);
        var replayEconomic09Q=SuefStationaryEconomicOpening.Evaluate(loaded09Q,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(result09Q.StateHash,replayEconomic09Q.StateHash);
        Assert.Equal(result09Q.Market.DemandByCivilization.ToArray(),replayEconomic09Q.Market.DemandByCivilization.ToArray());
        Assert.Equal(result09Q.Market.SupplyLots.ToArray(),replayEconomic09Q.Market.SupplyLots.ToArray());
        Assert.Equal(result09Q.Preview.Result.Market.GrossScaled,replayEconomic09Q.Preview.Result.Market.GrossScaled);
        Assert.Equal(result09Q.Preview.Result.Market.NetScaled,replayEconomic09Q.Preview.Result.Market.NetScaled);
        var idleEconomic09Q=SuefStationaryEconomicOpening.Evaluate(session09P,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(2_000_000UL,idleEconomic09Q.Calendar.TotalPresenceMicro);
        Assert.Equal(0UL,idleEconomic09Q.Calendar.TotalProductionMicro);
        Assert.Empty(idleEconomic09Q.Preview.Result.Market.Sales);
        Assert.Throws<ArgumentException>(()=>SuefStationaryEconomicOpening.Evaluate(economic09Q,provider09P,
            new FoundationAuthoritativeEconomicSettlementPolicy(demand09Q,cargo09Q,tax09Q.Take(1)),cyclePolicy09Q));
        var traveling09Q=producing09Q.WithTacticalLocationAndActivity(Id(coast09P),coastRegion09P,PhysicalWorkerActivity.Traveling);
        var travelSession09Q=SuefGenesisExploration.Create(preparedWorld,roster09L,
            new PhysicalWorkerRuntimeState(new[]{traveling09Q,founders09P.Workers[1]},true,true));
        Assert.Throws<ArgumentException>(()=>SuefStationaryEconomicOpening.Evaluate(travelSession09Q,provider09P,settlement09Q,cyclePolicy09Q));
        Console.WriteLine($"LAB09Q workers={result09Q.Market.DistinctWorkers} production={result09Q.Calendar.TotalProductionMicro} sold={result09Q.Preview.Result.Market.SoldGoodsMicro} idle_sold=0 replay_equal=true");
        // LAB09R: actual producer on the previously identified legal land
        // crossing. Explicit speed makes the crossing exactly half a turn.
        var moving09R=new PhysicalWorkerRuntimeRecord(first09L,founderOwner,pair09N.Region,
            item09Q,1_250_000UL,PhysicalWorkerActivity.Producing,900_000U,Id(pair09N.A),
            PhysicalWorkerOccupation.Agriculture);
        var roster09R=new PhysicalWorkerRuntimeState(new[]{moving09R,founders09P.Workers[1]},true,true);
        var session09R=SuefGenesisExploration.Create(preparedWorld,roster09L,roster09R);
        var initial09R=session09R.Current;
        var probe09R=new SuefMovementExplorationCandidate(surface,Id(pair09N.A));
        uint effort09R=checked((uint)probe09R.KnownStepEffort(Id(pair09N.A),Id(pair09N.B))!.Value);
        var halfPolicy09R=new SuefPhysicalCalendarPolicy(checked(2U*effort09R));
        var calendar09R=SuefPhysicalCalendar.Evaluate(session09R,new[]{out09N},halfPolicy09R,demand09Q);
        Assert.Same(initial09R,session09R.Current);
        Assert.Empty(session09R.AcceptedSteps);
        Assert.Equal(genesisHasher.Compute(initial09R),calendar09R.Before);
        Assert.NotEqual(calendar09R.Before,calendar09R.After);
        Assert.Equal(Id(pair09N.B),calendar09R.Ending.Workers.Workers.Single(w=>w.Id==first09L).TacticalTileId!.Value);
        var slices09R=calendar09R.Timeline.Where(s=>s.Worker==first09L).ToArray();
        Assert.Equal(2,slices09R.Length);
        Assert.Equal(0U,slices09R[0].StartMicro);
        Assert.Equal(500_000U,slices09R[0].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Traveling,slices09R[0].Activity);
        Assert.Equal(Id(pair09N.A),slices09R[0].Node);
        Assert.Equal(500_000U,slices09R[1].StartMicro);
        Assert.Equal(500_000U,slices09R[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing,slices09R[1].Activity);
        Assert.Equal(Id(pair09N.B),slices09R[1].Node);
        Assert.Equal(2_000_000UL,calendar09R.Calendar.TotalPresenceMicro);
        Assert.Equal(500_000UL,calendar09R.Calendar.TotalProductiveEffortMicro);
        Assert.Equal(625_000UL,calendar09R.Calendar.TotalProductionMicro);
        Assert.Equal(1_900_000UL,calendar09R.Market.TotalCommodityDemandMicro);
        Assert.Equal(Id(pair09N.B),Assert.Single(calendar09R.Market.SupplyLots).Tile);
        Assert.Equal(450_000UL,Assert.Single(calendar09R.Market.DemandByCivilization,
            d=>d.Owner==founderOwner&&d.Tile==Id(pair09N.A)).DemandMicro);
        Assert.Equal(450_000UL,Assert.Single(calendar09R.Market.DemandByCivilization,
            d=>d.Owner==founderOwner&&d.Tile==Id(pair09N.B)).DemandMicro);
        var full09R=SuefPhysicalCalendar.Evaluate(session09R,new[]{out09N},
            new SuefPhysicalCalendarPolicy(effort09R),demand09Q);
        Assert.Equal(0UL,full09R.Calendar.TotalProductionMicro);
        Assert.Empty(full09R.Market.SupplyLots);
        Assert.Single(full09R.Timeline,s=>s.Worker==first09L);
        var loopCalendar09R=SuefPhysicalCalendar.Evaluate(session09R,new[]{out09N,back09N},halfPolicy09R,demand09Q);
        Assert.Equal(0UL,loopCalendar09R.Calendar.TotalProductionMicro);
        Assert.Equal(initial09R.Workers.Workers.ToArray(),loopCalendar09R.Ending.Workers.Workers.ToArray());
        Assert.NotEqual(loopCalendar09R.Before,loopCalendar09R.After);
        Assert.Throws<ArgumentException>(()=>SuefPhysicalCalendar.Evaluate(session09R,
            new[]{out09N,back09N,out09N},halfPolicy09R,demand09Q));
        Assert.Throws<ArgumentException>(()=>SuefPhysicalCalendar.Evaluate(session09R,
            new[]{out09N with { Owner=otherOwner09L }},halfPolicy09R,demand09Q));
        Assert.Throws<ArgumentException>(()=>SuefPhysicalCalendar.Evaluate(session09R,
            new[]{back09N},halfPolicy09R,demand09Q));
        Assert.Same(initial09R,session09R.Current);
        Assert.Empty(session09R.AcceptedSteps);
        var replay09R=SuefGenesisExploration.Replay(preparedWorld,roster09L,roster09R,new[]{out09N});
        Assert.Equal(genesisHasher.Compute(replay09R.Current),calendar09R.After);
        var again09R=SuefPhysicalCalendar.Evaluate(session09R,new[]{out09N},halfPolicy09R,demand09Q);
        Assert.Equal(calendar09R.After,again09R.After);
        Assert.Equal(calendar09R.Timeline.ToArray(),again09R.Timeline.ToArray());
        Assert.Equal(calendar09R.Market.SupplyLots.ToArray(),again09R.Market.SupplyLots.ToArray());
        var stationary09R=SuefPhysicalCalendar.Evaluate(session09R,Array.Empty<SuefFounderStep>(),halfPolicy09R,demand09Q);
        Assert.Equal(stationary09R.Before,stationary09R.After);
        Assert.Equal(1_250_000UL,stationary09R.Calendar.TotalProductionMicro);
        Console.WriteLine($"LAB09R effort={effort09R} travel_micro=500000 production={calendar09R.Calendar.TotalProductionMicro} full_turn_production=0 replay_equal=true");
        // LAB09S-A: end-of-movement settlement, exact temporal goods and
        // independently reconstructed monetary and sparse history witness.
        var timed09S=SuefTimedEconomicClose.Evaluate(session09R,new[]{out09N},halfPolicy09R,
            provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(calendar09R.Before,timed09S.Witness.Beginning);
        Assert.Equal(calendar09R.After,timed09S.Witness.Ending);
        Assert.Equal(timed09S.Physical.After,timed09S.Logistics.StateHash);
        Assert.Equal(calendar09R.Timeline.ToArray(),timed09S.Witness.Timeline.ToArray());
        Assert.Equal(625_000UL,timed09S.Economic.Result.Market.SoldGoodsMicro);
        Assert.All(timed09S.Economic.Result.Market.Sales,s=>
        {
            Assert.Equal(Id(pair09N.B),s.Source);
            Assert.Contains(s.Destination,timed09S.Logistics.Land[s.Seller].KnownLand);
        });
        Assert.Equal(timed09S.Economic.Result.Market.TreasuryCreditScaled,
            timed09S.Witness.Accounts.Aggregate(System.Numerics.BigInteger.Zero,
                (sum,a)=>sum+a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled));
        Assert.Equal(timed09S.Physical.Ending.SuefExploration!.KnownByOwner(founderOwner)
            .Where(t=>Land(t.FineStrategicCellId)).ToArray(),
            timed09S.Logistics.Land[founderOwner].KnownLand.ToArray());
        Assert.Same(initial09R,session09R.Current);
        Assert.Empty(session09R.AcceptedSteps);
        Assert.False(session09R.Current.Treasury.IsInitialized);
        var replayClose09S=SuefTimedEconomicClose.ReplayAndVerify(session09R,timed09S.Witness);
        Assert.Equal(timed09S.Witness.Lines.ToArray(),replayClose09S.Witness.Lines.ToArray());
        Assert.Equal(timed09S.Witness.Accounts.ToArray(),replayClose09S.Witness.Accounts.ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefTimedEconomicClose.ReplayAndVerify(replay09R,timed09S.Witness));
        Assert.Throws<InvalidOperationException>(()=>SuefTimedEconomicClose.ReplayAndVerify(session09R,
            timed09S.Witness with { TimePolicy=new SuefPhysicalCalendarPolicy(effort09R) }));
        Assert.Throws<InvalidOperationException>(()=>SuefTimedEconomicClose.ReplayAndVerify(session09R,
            timed09S.Witness with { Accounts=timed09S.Witness.Accounts.Select(a=>
                a with { SellerNetScaled=a.SellerNetScaled+1 }).ToArray() }));
        var idleClose09S=SuefTimedEconomicClose.Evaluate(session09R,new[]{out09N},
            new SuefPhysicalCalendarPolicy(effort09R),provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(0UL,idleClose09S.Economic.Result.Market.SoldGoodsMicro);
        Assert.Empty(idleClose09S.Witness.Lines);
        Assert.Throws<InvalidOperationException>(()=>SuefTimedEconomicClose.ReplayAndVerify(session09R,
            timed09S.Witness with { Supply=Array.Empty<FoundationPhysicalSupplyLot>() }));
        Assert.Same(initial09R,session09R.Current);
        Console.WriteLine($"LAB09S-A production={timed09S.Physical.Calendar.TotalProductionMicro} sold={timed09S.Economic.Result.Market.SoldGoodsMicro} replay_equal=true tampered_money_rejected=true");
        // LAB09S-B: independently replay and publish a canonical first
        // monetary snapshot, without creating legacy freight quotes.
        var published09S=SuefFirstEconomicPublication.Publish(session09R,timed09S.Witness);
        Assert.Equal(1UL,published09S.State.Revision);
        Assert.Equal(1UL,published09S.State.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.True(published09S.State.Treasury.IsInitialized);
        Assert.False(published09S.State.Transport.IsInitialized);
        Assert.Empty(published09S.State.Treasury.LastSettledFreightQuotes);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefFirstEconomicCloseFormatVersion,published09S.Hash.FormatVersion);
        Assert.Equal(64,published09S.State.SuefEconomicCloseDigest!.Length);
        Assert.Equal(timed09S.Physical.Ending.Workers.Workers.ToArray(),published09S.State.Workers.Workers.ToArray());
        Assert.Equal(timed09S.Physical.Ending.SuefExploration!.KnownByOwner(founderOwner).ToArray(),
            published09S.State.SuefExploration!.KnownByOwner(founderOwner).ToArray());
        foreach(var account09S in published09S.State.Treasury.Accounts)
        {
            var line09S=Assert.Single(timed09S.Witness.Accounts,a=>a.Civilization==account09S.Civilization);
            Assert.Equal(line09S.SellerNetScaled+line09S.RevenueTaxScaled+line09S.TollIncomeScaled,account09S.CashScaled);
            Assert.Equal(account09S.CashScaled,account09S.TotalSettledEconomicIncomeScaled);
        }
        Assert.True(published09S.State.Treasury.Get(founderOwner).CashScaled.Sign>0);
        Assert.NotEqual(timed09S.Physical.After,published09S.Hash);
        var publishedReplay09S=SuefFirstEconomicPublication.Publish(session09R,timed09S.Witness);
        Assert.Equal(published09S.Hash,publishedReplay09S.Hash);
        Assert.Equal(published09S.State.Treasury.Accounts.ToArray(),publishedReplay09S.State.Treasury.Accounts.ToArray());
        Assert.Throws<InvalidOperationException>(()=>published09S.State.AdvanceRevision());
        // White-box boundary regression: the credit transition must remain
        // internal. Use otherwise valid credits and the explicit opt-out
        // capital ledger so the rejection proves the closed-state guard.
        var publicationMethod09S=typeof(WorldState).GetMethod("PublishVerifiedSuefFirstClose",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(publicationMethod09S);
        Assert.True(publicationMethod09S!.IsAssembly);
        var credits09S=timed09S.Witness.Accounts.ToDictionary(a=>a.Civilization,
            a=>a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled);
        var duplicate09S=Assert.Throws<System.Reflection.TargetInvocationException>(()=>
            publicationMethod09S.Invoke(published09S.State,new object?[]{
                cargo09Q.CargoUnitCode,credits09S,published09S.State.SuefEconomicCloseDigest!,null}));
        Assert.IsType<InvalidOperationException>(duplicate09S.InnerException);
        Assert.Contains("unused bound ending state",duplicate09S.InnerException!.Message);
        Assert.Throws<InvalidOperationException>(()=>SuefFirstEconomicPublication.Publish(session09R,
            timed09S.Witness with { Accounts=timed09S.Witness.Accounts.Select(a=>
                a with { SellerNetScaled=a.SellerNetScaled+1 }).ToArray() }));
        var idlePublished09S=SuefFirstEconomicPublication.Publish(session09R,idleClose09S.Witness);
        Assert.All(idlePublished09S.State.Treasury.Accounts,a=>Assert.True(a.CashScaled.IsZero));
        Assert.Equal(1UL,idlePublished09S.State.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.NotEqual(published09S.Hash,idlePublished09S.Hash);
        Assert.Same(initial09R,session09R.Current);
        Assert.False(session09R.Current.Treasury.IsInitialized);
        Console.WriteLine($"LAB09S-B ordinal={published09S.State.Treasury.LastSettledEconomicCycleOrdinal} cash_exact=true replay_equal=true duplicate_state_rejected=true");
        // LAB09S-C: move out, produce stationary, then move back. Reuse
        // exact policies and accepted prior history; cash never resets.
        var consecutive09S=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            provider09P,settlement09Q,cyclePolicy09Q);
        var firstClose09S=consecutive09S.Advance(new[]{out09N});
        Assert.Equal(published09S.Hash,firstClose09S.Hash);
        Assert.Throws<InvalidOperationException>(()=>consecutive09S.AdvanceVerified(firstClose09S.Witness));
        Assert.Same(firstClose09S.State,consecutive09S.Current);
        var secondClose09S=consecutive09S.Advance(Array.Empty<SuefFounderStep>());
        var thirdClose09S=consecutive09S.Advance(new[]{back09N});
        Assert.Equal(3UL,consecutive09S.Current.Revision);
        Assert.Equal(3UL,consecutive09S.Current.Treasury.LastSettledEconomicCycleOrdinal);
        Assert.Equal(3,consecutive09S.Accepted.Count);
        Assert.Equal(Id(pair09N.A),consecutive09S.Current.Workers.Workers.Single(w=>w.Id==first09L).TacticalTileId!.Value);
        Assert.Equal(firstClose09S.Hash,secondClose09S.Witness.Beginning);
        Assert.Equal(secondClose09S.Hash,thirdClose09S.Witness.Beginning);
        Assert.Equal(1_250_000UL,Assert.Single(secondClose09S.Witness.Supply).CapacityMicroPerTurn);
        Assert.Equal(625_000UL,Assert.Single(thirdClose09S.Witness.Supply).CapacityMicroPerTurn);
        foreach(var account09SC in consecutive09S.Current.Treasury.Accounts)
        {
            var expected09SC=consecutive09S.Accepted.SelectMany(p=>p.Witness.Accounts)
                .Where(a=>a.Civilization==account09SC.Civilization)
                .Aggregate(System.Numerics.BigInteger.Zero,
                    (sum,a)=>sum+a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled);
            Assert.Equal(expected09SC,account09SC.CashScaled);
            Assert.Equal(expected09SC,account09SC.TotalSettledEconomicIncomeScaled);
        }
        var replaySession09SC=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            provider09P,settlement09Q,cyclePolicy09Q);
        foreach(var publication09SC in consecutive09S.Accepted)
            Assert.Equal(publication09SC.Hash,replaySession09SC.AdvanceVerified(publication09SC.Witness).Hash);
        Assert.Equal(consecutive09S.Current.Treasury.Accounts.ToArray(),replaySession09SC.Current.Treasury.Accounts.ToArray());
        Assert.Same(initial09R,session09R.Current);
        Assert.Throws<ArgumentException>(()=>consecutive09S.Advance(new[]{back09N}));
        Assert.Same(thirdClose09S.State,consecutive09S.Current);
        Assert.Equal(3,consecutive09S.Accepted.Count);
        Console.WriteLine($"LAB09S-C ordinal={consecutive09S.Current.Revision} cumulative_cash_exact=true replay_equal=true stale_rejected=true");
        // LAB09S-D: durable replay commands, exact policy fingerprint, each
        // published hash, deterministic re-encoding and resumed next close.
        using var econArchive09SD=new MemoryStream();
        SuefEconomicReplayArchive.Write(econArchive09SD,consecutive09S);
        byte[] econBytes09SD=econArchive09SD.ToArray();
        SuefConsecutiveEconomicSession Read09SD(byte[] bytes,SuefPhysicalCalendarPolicy speed)
        {
            using var input=new MemoryStream(bytes,writable:false);
            return SuefEconomicReplayArchive.Read(input,preparedWorld,speed,
                provider09P,settlement09Q,cyclePolicy09Q);
        }
        var restored09SD=Read09SD(econBytes09SD,halfPolicy09R);
        Assert.Equal(genesisHasher.Compute(consecutive09S.Current),genesisHasher.Compute(restored09SD.Current));
        Assert.Equal(consecutive09S.Current.Treasury.Accounts.ToArray(),restored09SD.Current.Treasury.Accounts.ToArray());
        Assert.Equal(consecutive09S.Accepted.Select(p=>p.Hash).ToArray(),restored09SD.Accepted.Select(p=>p.Hash).ToArray());
        using var rewritten09SD=new MemoryStream();
        SuefEconomicReplayArchive.Write(rewritten09SD,restored09SD);
        Assert.Equal(econBytes09SD,rewritten09SD.ToArray());
        Assert.Throws<InvalidDataException>(()=>Read09SD(econBytes09SD,new SuefPhysicalCalendarPolicy(effort09R)));
        Assert.Throws<InvalidDataException>(()=>Read09SD(econBytes09SD[..^1],halfPolicy09R));
        Assert.Throws<InvalidDataException>(()=>Read09SD(econBytes09SD.Append((byte)0).ToArray(),halfPolicy09R));
        // Change the first turn commitment, reject before later replay.
        var damaged09SD=(byte[])econBytes09SD.Clone();
        int genesisLength09SD=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(damaged09SD.AsSpan(44,4));
        int firstDigest09SD=checked(48+genesisLength09SD+4+4+32+4+4+4);
        damaged09SD[firstDigest09SD]^=1;
        Assert.Throws<InvalidDataException>(()=>Read09SD(damaged09SD,halfPolicy09R));
        var resumed09SD=restored09SD.Advance(Array.Empty<SuefFounderStep>());
        var continuous09SD=consecutive09S.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(continuous09SD.Hash,resumed09SD.Hash);
        Assert.Equal(4UL,restored09SD.Current.Revision);
        var unused09SD=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            provider09P,settlement09Q,cyclePolicy09Q);
        using var unusedArchive09SD=new MemoryStream();
        SuefEconomicReplayArchive.Write(unusedArchive09SD,unused09SD);
        Assert.Equal(0UL,Read09SD(unusedArchive09SD.ToArray(),halfPolicy09R).Current.Revision);
        Assert.Throws<InvalidDataException>(()=>Read09SD(unusedArchive09SD.ToArray(),new SuefPhysicalCalendarPolicy(effort09R)));
        Console.WriteLine($"LAB09S-D bytes={econBytes09SD.Length} resumed={restored09SD.Current.Revision} archive_equal=true tamper_rejected=true");
        // LAB10A: an actual categorical crossing takes >1 turn at an
        // explicit slow laboratory speed. No revelation or production
        // until arrival; archive a pending journey and resume identically.
        var slow10A=new SuefPhysicalCalendarPolicy(1U);
        var duration10A=slow10A.DurationMicro(effort09R);
        Assert.True(duration10A>1_000_000UL);
        var travel10A=new SuefConsecutiveEconomicSession(session09R,slow10A,provider09P,settlement09Q,cyclePolicy09Q);
        var departed10A=travel10A.Advance(new[]{out09N});
        var pending10A=Assert.Single(departed10A.State.EdgeTravels.Pending);
        Assert.Equal(duration10A,pending10A.OriginalDurationMicro);
        Assert.Equal(duration10A-1_000_000UL,pending10A.RemainingMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing,pending10A.SuefResumeActivity!.Value);
        Assert.Equal(PhysicalWorkerActivity.Traveling,departed10A.State.Workers.Workers.Single(w=>w.Id==first09L).Activity);
        Assert.Equal(Id(pair09N.A),departed10A.State.Workers.Workers.Single(w=>w.Id==first09L).TacticalTileId!.Value);
        Assert.Equal(initial09R.SuefExploration!.KnownByOwner(founderOwner).ToArray(),
            departed10A.State.SuefExploration!.KnownByOwner(founderOwner).ToArray());
        Assert.Empty(departed10A.Witness.Supply);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefPendingTravelFormatVersion,departed10A.Hash.FormatVersion);
        Assert.Throws<ArgumentException>(()=>travel10A.Advance(new[]{back09N}));
        Assert.Same(departed10A.State,travel10A.Current);
        using var pendingArchive10A=new MemoryStream();
        SuefEconomicReplayArchive.Write(pendingArchive10A,travel10A);
        var resumed10A=Read09SD(pendingArchive10A.ToArray(),slow10A);
        Assert.Equal(departed10A.Hash,genesisHasher.Compute(resumed10A.Current));
        Assert.Equal(pending10A,Assert.Single(resumed10A.Current.EdgeTravels.Pending));
        ulong turns10A=(duration10A+999_999UL)/1_000_000UL;
        for(ulong turn10A=2UL;turn10A<=turns10A;turn10A++)
        {
            var next10A=travel10A.Advance(Array.Empty<SuefFounderStep>());
            Assert.Equal(next10A.Hash,resumed10A.Advance(Array.Empty<SuefFounderStep>()).Hash);
            Assert.Empty(next10A.Witness.Supply);
            if(turn10A<turns10A)
            {
                Assert.Equal(duration10A-turn10A*1_000_000UL,Assert.Single(next10A.State.EdgeTravels.Pending).RemainingMicro);
                Assert.Equal(Id(pair09N.A),next10A.State.Workers.Workers.Single(w=>w.Id==first09L).TacticalTileId!.Value);
            }
        }
        Assert.Empty(travel10A.Current.EdgeTravels.Pending);
        Assert.Equal(Id(pair09N.B),travel10A.Current.Workers.Workers.Single(w=>w.Id==first09L).TacticalTileId!.Value);
        Assert.Equal(PhysicalWorkerActivity.Producing,travel10A.Current.Workers.Workers.Single(w=>w.Id==first09L).Activity);
        Assert.Equal(calendar09R.Ending.SuefExploration!.KnownByOwner(founderOwner).ToArray(),
            travel10A.Current.SuefExploration!.KnownByOwner(founderOwner).ToArray());
        var afterArrival10A=travel10A.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(1_250_000UL,Assert.Single(afterArrival10A.Witness.Supply).CapacityMicroPerTurn);
        // Explicit slow policy with a non-integral duration for this fixture.
        var residualSpeed10A=new SuefPhysicalCalendarPolicy(effort09R-1U);
        var residualDuration10A=residualSpeed10A.DurationMicro(effort09R);
        var residual10A=new SuefConsecutiveEconomicSession(session09R,residualSpeed10A,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Empty(residual10A.Advance(new[]{out09N}).Witness.Supply);
        var arrival10A=residual10A.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(arrival10A.State.EdgeTravels.Pending);
        ulong residualTime10A=2_000_000UL-residualDuration10A;
        ulong expectedGoods10A=1_250_000UL*residualTime10A/1_000_000UL;
        Assert.Equal(expectedGoods10A,arrival10A.Witness.Supply.Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn)));
        Console.WriteLine($"LAB10A duration={duration10A} turns={turns10A} arrival_residual_goods={expectedGoods10A} pending_archive_equal=true");

        // LAB10B: two actual workers share one turn clock, with independent
        // per-worker queues. Arrival at t=.5 must precede the next departure
        // at t=.5, even if another worker's later command was listed first.
        var secondWorker10B=founders09P.Workers[1].WithTacticalLocationAndActivity(
            Id(pair09N.A),pair09N.Region,founders09P.Workers[1].Activity);
        var parallelRoster10B=new PhysicalWorkerRuntimeState(new[]{moving09R,secondWorker10B},true,true);
        var parallel10B=SuefGenesisExploration.Create(preparedWorld,roster09L,parallelRoster10B);
        var initial10B=parallel10B.Current;
        var secondOut10B=new SuefFounderStep(secondWorker10B.Owner,secondWorker10B.Id,Id(pair09N.A),Id(pair09N.B));
        var orders10B=new[]{out09N,back09N,secondOut10B};
        var permuted10B=new[]{secondOut10B,out09N,back09N};
        var first10B=SuefPhysicalCalendar.Evaluate(parallel10B,orders10B,halfPolicy09R,demand09Q);
        var alternate10B=SuefPhysicalCalendar.Evaluate(parallel10B,permuted10B,halfPolicy09R,demand09Q);
        Assert.Equal(first10B.After,alternate10B.After);
        Assert.Equal(first10B.Timeline.ToArray(),alternate10B.Timeline.ToArray());
        Assert.Equal(first10B.MotionEvents.ToArray(),alternate10B.MotionEvents.ToArray());
        var events10B=first10B.MotionEvents;
        Assert.Equal(6,events10B.Count);
        Assert.Equal(new[]{0U,0U,500_000U,500_000U,500_000U,1_000_000U},
            events10B.Select(e=>e.AtMicro).ToArray());
        Assert.Equal(SuefCalendarMotionKind.Arrive,events10B[2].Kind);
        Assert.Equal(SuefCalendarMotionKind.Arrive,events10B[3].Kind);
        Assert.Equal(SuefCalendarMotionKind.DepartOrContinue,events10B[4].Kind);
        Assert.Equal(back09N,events10B[4].Step);
        Assert.Equal(back09N,events10B[5].Step);
        Assert.Equal(new[]{first09L,secondWorker10B.Id}.OrderBy(id=>id.Value).ToArray(),
            events10B.Skip(2).Take(2).Select(e=>e.Step.Worker).ToArray());
        Assert.Equal(2_000_000UL,first10B.Calendar.TotalPresenceMicro);
        Assert.Equal(0UL,first10B.Calendar.TotalProductionMicro);
        Assert.Same(initial10B,parallel10B.Current);
        Assert.Empty(parallel10B.AcceptedSteps);
        var close10B=SuefTimedEconomicClose.Evaluate(parallel10B,orders10B,halfPolicy09R,
            provider09P,settlement09Q,cyclePolicy09Q);
        var closeAlt10B=SuefTimedEconomicClose.Evaluate(parallel10B,permuted10B,halfPolicy09R,
            provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(SuefFirstEconomicPublication.Publish(parallel10B,close10B.Witness).Hash,
            SuefFirstEconomicPublication.Publish(parallel10B,closeAlt10B.Witness).Hash);
        Assert.Throws<InvalidOperationException>(()=>SuefTimedEconomicClose.ReplayAndVerify(parallel10B,
            close10B.Witness with { MotionEvents=close10B.Witness.MotionEvents.Reverse().ToArray() }));
        // One carried journey finishes half way through the next turn
        // while a second worker begins a new longer crossing at time zero.
        var mixed10B=new SuefConsecutiveEconomicSession(parallel10B,residualSpeed10A,
            provider09P,settlement09Q,cyclePolicy09Q);
        mixed10B.Advance(new[]{out09N});
        var mixedClose10B=mixed10B.Advance(new[]{secondOut10B});
        var mixedEvents10B=mixedClose10B.Witness.MotionEvents;
        Assert.Equal(new[]{0U,0U,checked((uint)(residualDuration10A-1_000_000UL)),1_000_000U},
            mixedEvents10B.Select(e=>e.AtMicro).ToArray());
        Assert.Equal(SuefCalendarMotionKind.Arrive,mixedEvents10B[2].Kind);
        Assert.Equal(first09L,mixedEvents10B[2].Step.Worker);
        Assert.Equal(SuefCalendarMotionKind.Carry,mixedEvents10B[3].Kind);
        Assert.Equal(secondWorker10B.Id,Assert.Single(mixedClose10B.State.EdgeTravels.Pending).Worker);
        Assert.Equal(expectedGoods10A,Assert.Single(mixedClose10B.Witness.Supply).CapacityMicroPerTurn);
        using var mixedArchive10B=new MemoryStream();
        SuefEconomicReplayArchive.Write(mixedArchive10B,mixed10B);
        var mixedRestored10B=Read09SD(mixedArchive10B.ToArray(),residualSpeed10A);
        Assert.Equal(mixedClose10B.Hash,genesisHasher.Compute(mixedRestored10B.Current));
        Assert.Equal(mixed10B.Advance(Array.Empty<SuefFounderStep>()).Hash,
            mixedRestored10B.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10B events={events10B.Count} simultaneous_arrivals=2 permutation_equal=true carried_and_new=true replay_equal=true");

        // LAB10C-A: actual full-turn coastal work, not a fabricated port
        // candidate or caller-supplied interval. Own-only eligibility.
        var coast10C=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&Adjacent(c).Any(Open09P)&&Adjacent(c).Any(Land));
        var neighbor10C=Adjacent(coast10C).First(Land);
        var region10C=boards.First(p=>p.Value.Contains(coast10C)).Key;
        var worker10C=moving09R.WithTacticalLocationAndActivity(Id(coast10C),region10C,PhysicalWorkerActivity.Producing);
        var foreign10C=Worker09L(2UL,otherOwner09L,region10C,coast10C);
        var founders10C=new PhysicalWorkerRuntimeState(new[]{worker10C,foreign10C},true,true);
        var initial10C=SuefGenesisExploration.Create(preparedWorld,roster09L,founders10C);
        var move10C=new SuefFounderStep(founderOwner,first09L,Id(coast10C),Id(neighbor10C));
        var effort10C=new SuefMovementExplorationCandidate(surface,Id(coast10C)).KnownStepEffort(Id(coast10C),Id(neighbor10C))!.Value;
        var speed10C=new SuefPhysicalCalendarPolicy(checked((uint)(2*effort10C)));
        var portSession10C=new SuefConsecutiveEconomicSession(initial10C,speed10C,provider09P,settlement09Q,cyclePolicy09Q);
        var firstPorts10C=portSession10C.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(firstPorts10C.Witness.AdmittedTerminals);
        var ownWork10C=Assert.Single(firstPorts10C.Witness.ClosedWork);
        Assert.Equal(founderOwner,ownWork10C.Owner);
        Assert.Equal(Id(coast10C),ownWork10C.Node);
        Assert.Equal(0U,ownWork10C.StartMicro);
        Assert.Equal(1_000_000U,ownWork10C.DurationMicro);
        var naturalBeaches10C=provider09P.Capture(initial10C).Aquatic[founderOwner].RepriceScales(null,0U);
        Assert.Contains(naturalBeaches10C,s=>s.Access.Land==coast10C);
        var secondPorts10C=portSession10C.Advance(new[]{move10C});
        var active10C=secondPorts10C.Witness.AdmittedTerminals
            .Where(p=>p.Access.Water.Kind==FoundationAquaticLocationKind.SeaTile).ToArray();
        Assert.Equal(Adjacent(coast10C).Count(Open09P),active10C.Length);
        Assert.All(active10C,p=>
        {
            Assert.Equal(founderOwner,p.Seller);
            Assert.Equal(coast10C,p.Access.Land);
            Assert.Equal(FoundationAquaticLocationKind.SeaTile,p.Access.Water.Kind);
        });
        var partialWork10C=Assert.Single(secondPorts10C.Witness.ClosedWork);
        Assert.Equal(Id(neighbor10C),partialWork10C.Node);
        Assert.Equal(500_000U,partialWork10C.StartMicro);
        Assert.Equal(500_000U,partialWork10C.DurationMicro);
        var thirdPorts10C=portSession10C.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(thirdPorts10C.Witness.AdmittedTerminals);
        Assert.Equal(1_000_000U,Assert.Single(thirdPorts10C.Witness.ClosedWork).DurationMicro);
        Assert.Same(initial10C.Genesis,initial10C.Current);
        var tampered10C=firstPorts10C.Witness with { ClosedWork=Array.Empty<FoundationPriorNodeWork>() };
        Assert.Throws<InvalidOperationException>(()=>SuefTimedEconomicClose.ReplayAndVerify(initial10C,tampered10C));
        var replayPorts10C=new SuefConsecutiveEconomicSession(initial10C,speed10C,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(firstPorts10C.Hash,replayPorts10C.AdvanceVerified(firstPorts10C.Witness).Hash);
        Assert.Throws<InvalidOperationException>(()=>replayPorts10C.AdvanceVerified(secondPorts10C.Witness with
            { AdmittedTerminals=Array.Empty<SuefAdmittedNaturalTerminal>() }));
        Assert.Same(replayPorts10C.Accepted[0].State,replayPorts10C.Current);
        Assert.Equal(secondPorts10C.Hash,replayPorts10C.AdvanceVerified(secondPorts10C.Witness).Hash);
        using var portsArchive10C=new MemoryStream();
        SuefEconomicReplayArchive.Write(portsArchive10C,portSession10C);
        var restoredPorts10C=Read09SD(portsArchive10C.ToArray(),speed10C);
        Assert.Equal(thirdPorts10C.Hash,genesisHasher.Compute(restoredPorts10C.Current));
        Assert.Equal(portSession10C.Advance(Array.Empty<SuefFounderStep>()).Hash,
            restoredPorts10C.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10C-A prior_full_ports={active10C.Length} first=0 partial_next=0 foreign=0 replay_equal=true");

        // LAB10C-B: real thermally quotable river, independently worked
        // banks and a foreign idle worker with the same geographic knowledge.
        var riverFreight10CB=new SuefPreparedAquaticFreight(surface,policy09P.SeaRate);
        var river10CB=surface.Edges.Where(e=>e.IsRiver&&e.Residual.FlowRaw>0L)
            .Select(e=>topology.Edges[checked((int)e.Residual.Edge.Value-1)])
            .First(e=>e.IncidentCellIds.All(Land)&&riverFreight10CB.QuoteReach(e.Id).HasValue&&
                new SuefMovementExplorationCandidate(surface,Id(e.IncidentCellIds[0]))
                    .KnownStepEffort(Id(e.IncidentCellIds[0]),Id(e.IncidentCellIds[1])).HasValue);
        var bankA10CB=river10CB.IncidentCellIds[0];
        var bankB10CB=river10CB.IncidentCellIds[1];
        var regionA10CB=boards.First(p=>p.Value.Contains(bankA10CB)).Key;
        var regionB10CB=boards.First(p=>p.Value.Contains(bankB10CB)).Key;
        var workerA10CB=moving09R.WithTacticalLocationAndActivity(Id(bankA10CB),regionA10CB,PhysicalWorkerActivity.Producing);
        var workerB10CB=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(3UL),founderOwner,regionB10CB,
            item09Q,1_250_000UL,PhysicalWorkerActivity.Producing,900_000U,Id(bankB10CB),PhysicalWorkerOccupation.Agriculture);
        var foreign10CB=Worker09L(2UL,otherOwner09L,regionA10CB,bankA10CB);
        var roster10CB=new PhysicalWorkerRuntimeState(new[]{workerA10CB,workerB10CB,foreign10CB},true,true);
        var genesis10CB=SuefGenesisExploration.Create(preparedWorld,roster09L,roster10CB);
        var water10CB=FoundationAquaticLocation.River(river10CB.Id);
        var accessA10CB=new FoundationAquaticBankAccess(bankA10CB,water10CB);
        var accessB10CB=new FoundationAquaticBankAccess(bankB10CB,water10CB);
        var keyA10CB=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,bankA10CB.Value,river10CB.Id.Value);
        var keyB10CB=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,bankB10CB.Value,river10CB.Id.Value);
        Assert.NotEqual(keyA10CB,keyB10CB);
        Assert.NotEqual(keyA10CB,new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,river10CB.Id.Value));
        var move10CB=new SuefFounderStep(founderOwner,first09L,Id(bankA10CB),Id(bankB10CB));
        int effort10CB=new SuefMovementExplorationCandidate(surface,move10CB.Origin).KnownStepEffort(move10CB.Origin,move10CB.Target)!.Value;
        var speed10CB=new SuefPhysicalCalendarPolicy(checked((uint)(2*effort10CB)));
        var session10CB=new SuefConsecutiveEconomicSession(genesis10CB,speed10CB,provider09P,settlement09Q,cyclePolicy09Q);
        var first10CB=session10CB.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(first10CB.Witness.AdmittedTerminals);
        Assert.Equal(2,first10CB.Witness.ClosedWork.Count);
        var second10CB=session10CB.Advance(new[]{move10CB});
        Assert.Contains(second10CB.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access==accessA10CB);
        Assert.Contains(second10CB.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access==accessB10CB);
        Assert.DoesNotContain(second10CB.Witness.AdmittedTerminals,p=>p.Seller==otherOwner09L);
        // Compare unlagged quotes from the exact preceding publication.
        // Neither permission nor longitudinal water cost modifies ground.
        var natural10CB=provider09P.Capture(genesis10CB);
        var graphBefore10CB=natural10CB.Aquatic[founderOwner].Freeze(natural10CB.Land[founderOwner],null,0U);
        var verifiedClose10CB=SuefTimedEconomicClose.Evaluate(
            SuefPhysicalCalendar.Evaluate(genesis10CB,Array.Empty<SuefFounderStep>(),speed10CB,demand09Q)
                .ForkPublished(first10CB.State),new[]{move10CB},speed10CB,provider09P,settlement09Q,cyclePolicy09Q,first10CB);
        var opened10CB=verifiedClose10CB.Logistics;
        var graphAfter10CB=opened10CB.Aquatic[founderOwner].Freeze(opened10CB.Land[founderOwner],null,0U);
        Assert.Equal(Assert.Single(graphBefore10CB.Links,l=>l.GroundEdge==river10CB.Id),
            Assert.Single(graphAfter10CB.Links,l=>l.GroundEdge==river10CB.Id));
        foreach(var access10CB in new[]{accessA10CB,accessB10CB})
        {
            var link10CB=Assert.Single(graphAfter10CB.Links,l=>l.PortAccess==access10CB);
            Assert.Null(link10CB.GroundEdge);
            Assert.Null(link10CB.InventoryEdge);
            Assert.Equal(0UL,link10CB.SellerTariffHalfMicro);
            Assert.Equal(500_000UL,link10CB.AtoBHalfMicro);
            Assert.Equal(link10CB.AtoBHalfMicro,link10CB.BtoAHalfMicro);
        }
        Assert.DoesNotContain(graphBefore10CB.Links,l=>l.PortAccess==accessA10CB||l.PortAccess==accessB10CB);
        var third10CB=session10CB.Advance(Array.Empty<SuefFounderStep>());
        Assert.DoesNotContain(third10CB.Witness.AdmittedTerminals,p=>p.Access==accessA10CB);
        Assert.Contains(third10CB.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access==accessB10CB);
        using var archive10CB=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive10CB,session10CB);
        var restored10CB=Read09SD(archive10CB.ToArray(),speed10CB);
        Assert.Equal(third10CB.Hash,genesisHasher.Compute(restored10CB.Current));
        Assert.Equal(session10CB.Advance(Array.Empty<SuefFounderStep>()).Hash,
            restored10CB.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10C-B reach={river10CB.Id.Value} banks=2 prior_full=true one_bank_lost=true ground_unchanged=true replay_equal=true");

        // LAB10D-A: fund a real known terrestrial crossing only from
        // previously earned cash. No construction labor or activation yet.
        var fundingProvider10D=new SuefBoundNaturalLogistics(preparedWorld,
            policy09P with { ConstructionMoneyMicroPerWholeWork=2UL });
        var fundSession10D=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        var edge10D=Assert.Single(session09R.KnownLand(founderOwner).Crossings,c=>
            (c.A==out09N.Origin&&c.B==out09N.Target)||(c.B==out09N.Origin&&c.A==out09N.Target)).Edge;
        var order10D=new SuefEdgeFundingOrder(founderOwner,edge10D,1UL);
        Assert.Throws<InvalidOperationException>(()=>fundSession10D.Advance(Array.Empty<SuefFounderStep>(),new[]{order10D}));
        Assert.Equal(0UL,fundSession10D.Current.Revision);
        var first10D=fundSession10D.Advance(Array.Empty<SuefFounderStep>());
        Assert.True(first10D.State.Treasury.Get(founderOwner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(1UL));
        Assert.Throws<InvalidOperationException>(()=>fundSession10D.Advance(Array.Empty<SuefFounderStep>(),
            new[]{order10D,order10D}));
        Assert.Throws<InvalidOperationException>(()=>fundSession10D.Advance(Array.Empty<SuefFounderStep>(),
            new[]{order10D with { MoneyMicro=ulong.MaxValue }}));
        Assert.Same(first10D.State,fundSession10D.Current);
        Assert.False(fundSession10D.Current.Constructions.IsInitialized);
        var control10D=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        Assert.Equal(first10D.Hash,control10D.Advance(Array.Empty<SuefFounderStep>()).Hash);
        var controlSecond10D=control10D.Advance(Array.Empty<SuefFounderStep>());
        var second10D=fundSession10D.Advance(Array.Empty<SuefFounderStep>(),new[]{order10D});
        var project10D=Assert.Single(second10D.State.Constructions.Projects);
        Assert.Equal(edge10D,project10D.Edge);
        Assert.Equal(1UL,project10D.FundedMoneyMicro);
        Assert.Equal(500_000UL,project10D.RequiredWorkMicro);
        Assert.Equal(0UL,project10D.CompletedWorkMicro);
        Assert.False(project10D.IsActivated);
        Assert.False(second10D.State.Transport.IsInitialized);
        Assert.Equal(controlSecond10D.Witness.Lines.ToArray(),second10D.Witness.Lines.ToArray());
        var account10D=second10D.State.Treasury.Get(founderOwner);
        var debit10D=GlobalArenaMoneyScale.FromMoneyMicro(1UL);
        Assert.Equal(controlSecond10D.State.Treasury.Get(founderOwner).CashScaled-debit10D,account10D.CashScaled);
        Assert.Equal(debit10D,account10D.TotalInfrastructureInvestmentScaled);
        Assert.Equal(account10D.TotalSettledEconomicIncomeScaled,account10D.CashScaled+debit10D);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefReservedConstructionFormatVersion,second10D.Hash.FormatVersion);
        Assert.NotEqual(controlSecond10D.Hash,second10D.Hash);
        Assert.Throws<InvalidOperationException>(()=>fundSession10D.Advance(Array.Empty<SuefFounderStep>(),new[]{order10D}));
        Assert.Same(second10D.State,fundSession10D.Current);
        using var archive10D=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive10D,fundSession10D);
        var restored10D=SuefEconomicReplayArchive.Read(new MemoryStream(archive10D.ToArray()),
            preparedWorld,halfPolicy09R,fundingProvider10D,settlement09Q,cyclePolicy09Q);
        Assert.Equal(second10D.Hash,genesisHasher.Compute(restored10D.Current));
        Assert.Equal(project10D,Assert.Single(restored10D.Current.Constructions.Projects));
        Assert.Equal(fundSession10D.Advance(new[]{out09N}).Hash,restored10D.Advance(new[]{out09N}).Hash);
        Assert.Equal(project10D,Assert.Single(fundSession10D.Current.Constructions.Projects));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(archive10D.ToArray()),
            preparedWorld,halfPolicy09R,provider09P,settlement09Q,cyclePolicy09Q));
        Console.WriteLine($"LAB10D-A funding={project10D.FundedMoneyMicro} required_work={project10D.RequiredWorkMicro} no_active_capital=true debit_exact=true replay_equal=true");

        // LAB10D-B: one actual producer temporarily assigned to a funded
        // crossing, then resumes production with exactly the residual time.
        var build10DB=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        build10DB.Advance(Array.Empty<SuefFounderStep>());
        var assign10DB=new FoundationConstructionWorkerAssignment(first09L,1UL);
        var funded10DB=order10D with { MoneyMicro=3UL };
        var partial10DB=build10DB.Advance(Array.Empty<SuefFounderStep>(),new[]{funded10DB},new[]{assign10DB});
        var partialProject10DB=Assert.Single(partial10DB.State.Constructions.Projects);
        Assert.Equal(1_500_000UL,partialProject10DB.RequiredWorkMicro);
        Assert.Equal(1_000_000UL,partialProject10DB.CompletedWorkMicro);
        Assert.Empty(partial10DB.Witness.Supply);
        Assert.Equal(1_000_000U,Assert.Single(partial10DB.Witness.Timeline,s=>s.ProjectId==1UL).DurationMicro);
        Assert.False(partialProject10DB.IsActivated);
        Assert.Throws<InvalidOperationException>(()=>build10DB.Advance(Array.Empty<SuefFounderStep>(),construction:new[]{assign10DB,assign10DB}));
        Assert.Throws<InvalidOperationException>(()=>build10DB.Advance(Array.Empty<SuefFounderStep>(),construction:
            new[]{new FoundationConstructionWorkerAssignment(founders09P.Workers[1].Id,1UL)}));
        Assert.Same(partial10DB.State,build10DB.Current);
        using var archive10DB=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive10DB,build10DB);
        var restored10DB=SuefEconomicReplayArchive.Read(new MemoryStream(archive10DB.ToArray()),
            preparedWorld,halfPolicy09R,fundingProvider10D,settlement09Q,cyclePolicy09Q);
        Assert.Equal(partial10DB.Hash,genesisHasher.Compute(restored10DB.Current));
        var completed10DB=build10DB.Advance(Array.Empty<SuefFounderStep>(),construction:new[]{assign10DB});
        Assert.Equal(completed10DB.Hash,restored10DB.Advance(Array.Empty<SuefFounderStep>(),construction:new[]{assign10DB}).Hash);
        var projectComplete10DB=Assert.Single(completed10DB.State.Constructions.Projects);
        Assert.True(projectComplete10DB.IsComplete);
        Assert.True(projectComplete10DB.IsActivated);
        Assert.False(completed10DB.State.Transport.IsInitialized);
        var constructionSlice10DB=Assert.Single(completed10DB.Witness.Timeline,s=>s.ProjectId==1UL);
        Assert.Equal(0U,constructionSlice10DB.StartMicro);
        Assert.Equal(500_000U,constructionSlice10DB.DurationMicro);
        Assert.Equal(625_000UL,Assert.Single(completed10DB.Witness.Supply).CapacityMicroPerTurn);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            completed10DB.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Throws<InvalidOperationException>(()=>build10DB.Advance(Array.Empty<SuefFounderStep>(),construction:new[]{assign10DB}));
        Assert.Same(completed10DB.State,build10DB.Current);
        // Arrival then construction: only the remaining half turn can work.
        var mobileBuild10DB=new SuefConsecutiveEconomicSession(session09R,halfPolicy09R,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        mobileBuild10DB.Advance(Array.Empty<SuefFounderStep>());
        var mobileClose10DB=mobileBuild10DB.Advance(new[]{out09N},new[]{funded10DB},new[]{assign10DB});
        Assert.Equal(500_000UL,Assert.Single(mobileClose10DB.State.Constructions.Projects).CompletedWorkMicro);
        var mobileSlice10DB=Assert.Single(mobileClose10DB.Witness.Timeline,s=>s.ProjectId==1UL);
        Assert.Equal(500_000U,mobileSlice10DB.StartMicro);
        Assert.Equal(500_000U,mobileSlice10DB.DurationMicro);
        Assert.Equal(out09N.Target,mobileSlice10DB.Node);
        Assert.Empty(mobileClose10DB.Witness.Supply);
        Console.WriteLine($"LAB10D-B required={projectComplete10DB.RequiredWorkMicro} residual_goods=625000 arrival_work=500000 activation=true replay_equal=true");

        // LAB10D-C: inspect exact settlement openings independently
        // reconstructed from accepted commands, not injected capital.
        var capitalFirst10DC=SuefTimedEconomicClose.Evaluate(session09R,
            Array.Empty<SuefFounderStep>(),halfPolicy09R,fundingProvider10D,settlement09Q,cyclePolicy09Q);
        var verifiedFirst10DC=SuefTimedEconomicClose.ReplayAndVerify(session09R,capitalFirst10DC.Witness);
        var capitalPubFirst10DC=SuefFirstEconomicPublication.PublishVerified(verifiedFirst10DC);
        var capitalFork10DC=verifiedFirst10DC.Physical.ForkPublished(capitalPubFirst10DC.State);
        var capitalPartial10DC=SuefTimedEconomicClose.Evaluate(capitalFork10DC,
            Array.Empty<SuefFounderStep>(),halfPolicy09R,fundingProvider10D,settlement09Q,cyclePolicy09Q,
            capitalPubFirst10DC,new[]{funded10DB},new[]{assign10DB});
        var verifiedPartial10DC=SuefTimedEconomicClose.ReplayAndVerify(capitalFork10DC,capitalPartial10DC.Witness,capitalPubFirst10DC);
        var capitalPubPartial10DC=SuefFirstEconomicPublication.PublishVerified(verifiedPartial10DC);
        Assert.Equal(partial10DB.Hash,capitalPubPartial10DC.Hash);
        var capitalFork2_10DC=verifiedPartial10DC.Physical.ForkPublished(capitalPubPartial10DC.State);
        var capitalComplete10DC=SuefTimedEconomicClose.Evaluate(capitalFork2_10DC,
            Array.Empty<SuefFounderStep>(),halfPolicy09R,fundingProvider10D,settlement09Q,cyclePolicy09Q,
            capitalPubPartial10DC,construction:new[]{assign10DB});
        var key10DC=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
            edge10D.FineStrategicEdgeId.Value);
        FoundationLogisticsResourceProfile Profile10DC(SuefTimedEconomicClose c)=>Assert.Single(
            c.Logistics.Land[founderOwner].GroundProfiles,p=>p.Resource==key10DC);
        var naturalProfile10DC=Profile10DC(capitalFirst10DC);
        Assert.Equal(naturalProfile10DC,Profile10DC(capitalPartial10DC));
        var activeProfile10DC=Profile10DC(capitalComplete10DC);
        Assert.Equal(3UL,activeProfile10DC.ActivatedCapitalMoneyMicro);
        Assert.Equal(naturalProfile10DC.NaturalReferenceCargoMicro,activeProfile10DC.NaturalReferenceCargoMicro);
        Assert.Equal(naturalProfile10DC.ReferenceConstructionMoneyMicro,activeProfile10DC.ReferenceConstructionMoneyMicro);
        ulong reference10DC=naturalProfile10DC.ReferenceConstructionMoneyMicro!.Value;
        Assert.Equal(2UL*FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            naturalProfile10DC.ForwardFreeHalfMicro/2UL,3UL,reference10DC),activeProfile10DC.ForwardFreeHalfMicro);
        Assert.True(activeProfile10DC.ForwardFreeHalfMicro<naturalProfile10DC.ForwardFreeHalfMicro);
        var naturalCapacity10DC=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
            new[]{naturalProfile10DC},Array.Empty<FoundationLogisticsResourceLoad>(),1U));
        var activeCapacity10DC=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
            new[]{activeProfile10DC},Array.Empty<FoundationLogisticsResourceLoad>(),1U));
        Assert.True(activeCapacity10DC.EffectiveReferenceCargoMicro>naturalCapacity10DC.EffectiveReferenceCargoMicro);
        var verifiedComplete10DC=SuefTimedEconomicClose.ReplayAndVerify(capitalFork2_10DC,capitalComplete10DC.Witness,capitalPubPartial10DC);
        var capitalPubComplete10DC=SuefFirstEconomicPublication.PublishVerified(verifiedComplete10DC);
        Assert.Equal(completed10DB.Hash,capitalPubComplete10DC.Hash);
        // The old history is rebased against the new activated profile,
        // not discarded. Keep the exact previous residual and surcharge.
        var rebased10DC=capitalComplete10DC.Logistics.Shared.Restore(capitalPubPartial10DC.Economic.History);
        var rebasedQuote10DC=Assert.Single(rebased10DC.Quotes,q=>q.Profile.Resource==key10DC);
        Assert.Equal(activeCapacity10DC.EffectiveReferenceCargoMicro,rebasedQuote10DC.EffectiveReferenceCargoMicro);
        var previous10DC=capitalPubPartial10DC.Economic.History;
        var priorSurcharge10DC=previous10DC.ReadSurcharges().GetValueOrDefault(key10DC);
        Assert.Equal(priorSurcharge10DC.Forward,rebasedQuote10DC.ForwardNextSurchargeHalfMicro);
        var memoryKey10DC=FoundationUniversalUseConsolidationPreview.Finite(key10DC);
        Assert.Equal(previous10DC.ReadResiduals().GetValueOrDefault(memoryKey10DC),
            rebased10DC.Memory.GetValueOrDefault(memoryKey10DC));
        // Reinvestment by the same owner is permitted after completion.
        // No title transfer, no duplicate active capital during reservation.
        var reinvest10DC=order10D with { MoneyMicro=1UL };
        var capitalFork3_10DC=verifiedComplete10DC.Physical.ForkPublished(capitalPubComplete10DC.State);
        var reserveAgain10DC=SuefTimedEconomicClose.Evaluate(capitalFork3_10DC,
            Array.Empty<SuefFounderStep>(),halfPolicy09R,fundingProvider10D,settlement09Q,cyclePolicy09Q,
            capitalPubComplete10DC,new[]{reinvest10DC});
        Assert.Equal(activeProfile10DC,Profile10DC(reserveAgain10DC));
        var twice10DC=build10DB.Advance(Array.Empty<SuefFounderStep>(),new[]{reinvest10DC},
            new[]{new FoundationConstructionWorkerAssignment(first09L,2UL)});
        Assert.All(twice10DC.State.Constructions.Projects,p=>Assert.True(p.IsActivated));
        Assert.Equal(4UL,twice10DC.State.Constructions.Projects.Aggregate(0UL,(sum,p)=>sum+p.FundedMoneyMicro));
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(4UL),
            twice10DC.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(twice10DC.Hash,restored10DB.Advance(Array.Empty<SuefFounderStep>(),new[]{reinvest10DC},
            new[]{new FoundationConstructionWorkerAssignment(first09L,2UL)}).Hash);
        Console.WriteLine($"LAB10D-C natural_half={naturalProfile10DC.ForwardFreeHalfMicro} active_half={activeProfile10DC.ForwardFreeHalfMicro} natural_capacity={naturalCapacity10DC.EffectiveReferenceCargoMicro} active_capacity={activeCapacity10DC.EffectiveReferenceCargoMicro} history_retained=true cumulative_capital=4 replay_equal=true");

        // LAB10E-A: actual coast, reserve from earned cash, commission
        // on land. Both sellers know the same coast but only the owner
        // may use the built terminal until foreign tariff rights exist.
        var coastAccess10E=new FoundationAquaticBankAccess(coast10C,
            FoundationAquaticLocation.Sea(Adjacent(coast10C).First(Open09P)));
        var coastAdmission10E=new SuefKnownAquaticAdmission(surface,policy09P.SeaRate);
        var coastEdge10E=coastAdmission10E.CoastalInventoryEdge(coastAccess10E)!.Value;
        var coastOrder10E=new SuefEdgeFundingOrder(founderOwner,coastEdge10E,1UL);
        var coastAssign10E=new FoundationConstructionWorkerAssignment(first09L,1UL);
        var coastBuild10E=new SuefConsecutiveEconomicSession(initial10C,speed10C,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        var coastFirst10E=coastBuild10E.Advance(Array.Empty<SuefFounderStep>());
        var coastPending10E=coastBuild10E.Advance(Array.Empty<SuefFounderStep>(),new[]{coastOrder10E});
        Assert.False(Assert.Single(coastPending10E.State.Constructions.Projects).IsActivated);
        Assert.Contains(coastPending10E.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access==coastAccess10E);
        var coastComplete10E=coastBuild10E.Advance(Array.Empty<SuefFounderStep>(),construction:new[]{coastAssign10E});
        Assert.True(Assert.Single(coastComplete10E.State.Constructions.Projects).IsActivated);
        Assert.Equal(625_000UL,Assert.Single(coastComplete10E.Witness.Supply).CapacityMicroPerTurn);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            coastComplete10E.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.DoesNotContain(coastComplete10E.Witness.AdmittedTerminals,p=>p.Seller==otherOwner09L&&p.Access==coastAccess10E);
        // Inspect independently rebuilt exact openings, same natural and
        // commissioned stock; no ground improvement or paid toll.
        var probeFirst10E=SuefTimedEconomicClose.Evaluate(initial10C,Array.Empty<SuefFounderStep>(),speed10C,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        var verifiedFirst10E=SuefTimedEconomicClose.ReplayAndVerify(initial10C,probeFirst10E.Witness);
        var pubFirst10E=SuefFirstEconomicPublication.PublishVerified(verifiedFirst10E);
        Assert.Equal(coastFirst10E.Hash,pubFirst10E.Hash);
        var forkFirst10E=verifiedFirst10E.Physical.ForkPublished(pubFirst10E.State);
        var probePending10E=SuefTimedEconomicClose.Evaluate(forkFirst10E,Array.Empty<SuefFounderStep>(),speed10C,
            fundingProvider10D,settlement09Q,cyclePolicy09Q,pubFirst10E,new[]{coastOrder10E});
        var verifiedPending10E=SuefTimedEconomicClose.ReplayAndVerify(forkFirst10E,probePending10E.Witness,pubFirst10E);
        var pubPending10E=SuefFirstEconomicPublication.PublishVerified(verifiedPending10E);
        Assert.Equal(coastPending10E.Hash,pubPending10E.Hash);
        var forkPending10E=verifiedPending10E.Physical.ForkPublished(pubPending10E.State);
        var probeActive10E=SuefTimedEconomicClose.Evaluate(forkPending10E,Array.Empty<SuefFounderStep>(),speed10C,
            fundingProvider10D,settlement09Q,cyclePolicy09Q,pubPending10E,construction:new[]{coastAssign10E});
        var oldScale10E=Assert.Single(probePending10E.Logistics.Aquatic[founderOwner].RepriceScales(null,0U),
            s=>s.Access==coastAccess10E);
        var newScale10E=Assert.Single(probeActive10E.Logistics.Aquatic[founderOwner].RepriceScales(null,0U),
            s=>s.Access==coastAccess10E);
        Assert.Equal(0UL,oldScale10E.ActivatedCapitalMicro);
        Assert.Equal(1UL,newScale10E.ActivatedCapitalMicro);
        Assert.True(newScale10E.PhysicalHalfMicro<oldScale10E.PhysicalHalfMicro);
        Assert.Equal(0UL,newScale10E.TariffHalfMicro);
        Assert.Equal(probePending10E.Logistics.Land[founderOwner].GroundProfiles.ToArray(),
            probeActive10E.Logistics.Land[founderOwner].GroundProfiles.ToArray());
        Assert.DoesNotContain(probeActive10E.Logistics.Aquatic[otherOwner09L].RepriceScales(null,0U),
            s=>s.Access==coastAccess10E);
        coastBuild10E.Advance(new[]{move10C});
        var away10E=coastBuild10E.Advance(Array.Empty<SuefFounderStep>());
        Assert.Contains(away10E.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access==coastAccess10E);
        Assert.DoesNotContain(away10E.Witness.ClosedWork,w=>w.Owner==founderOwner&&w.Node==Id(coast10C));
        using var archive10E=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive10E,coastBuild10E);
        var restored10E=SuefEconomicReplayArchive.Read(new MemoryStream(archive10E.ToArray()),preparedWorld,speed10C,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        Assert.Equal(away10E.Hash,genesisHasher.Compute(restored10E.Current));
        Assert.Equal(coastBuild10E.Advance(Array.Empty<SuefFounderStep>()).Hash,
            restored10E.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10E-A coast={coastEdge10E.FineStrategicEdgeId.Value} natural_half={oldScale10E.PhysicalHalfMicro} active_half={newScale10E.PhysicalHalfMicro} owner_retained=true ground_unchanged=true replay_equal=true");

        // LAB10E-B: three independent projects on one real reach. Complete
        // bank A only, then bank B and ground; no capital leakage.
        var reachEdge10EB=new PhysicalTacticalEdgeId(topology.Parameters,river10CB.Id);
        var groundOrder10EB=new SuefEdgeFundingOrder(founderOwner,reachEdge10EB,1UL);
        var bankOrderA10EB=groundOrder10EB with { RiverBank=bankA10CB };
        var bankOrderB10EB=groundOrder10EB with { RiverBank=bankB10CB };
        var riverBuild10EB=new SuefConsecutiveEconomicSession(genesis10CB,speed10CB,
            fundingProvider10D,settlement09Q,cyclePolicy09Q);
        riverBuild10EB.Advance(Array.Empty<SuefFounderStep>());
        var riverPending10EB=riverBuild10EB.Advance(Array.Empty<SuefFounderStep>(),
            new[]{groundOrder10EB,bankOrderA10EB,bankOrderB10EB});
        Assert.Equal(3,riverPending10EB.State.Constructions.Projects.Count);
        Assert.All(riverPending10EB.State.Constructions.Projects,p=>Assert.False(p.IsActivated));
        Assert.Equal(bankA10CB,riverPending10EB.State.Constructions.Projects[1].SuefRiverBank!.Value);
        Assert.Equal(bankB10CB,riverPending10EB.State.Constructions.Projects[2].SuefRiverBank!.Value);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefRiverBankConstructionFormatVersion,
            riverPending10EB.Hash.FormatVersion);
        Assert.Throws<InvalidOperationException>(()=>riverBuild10EB.Advance(Array.Empty<SuefFounderStep>(),
            new[]{bankOrderA10EB}));
        Assert.Throws<InvalidOperationException>(()=>riverBuild10EB.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(workerB10CB.Id,2UL)}));
        Assert.Same(riverPending10EB.State,riverBuild10EB.Current);
        var oneBank10EB=riverBuild10EB.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,2UL)});
        Assert.True(oneBank10EB.State.Constructions.Projects[1].IsActivated);
        Assert.False(oneBank10EB.State.Constructions.Projects[0].IsActivated);
        Assert.False(oneBank10EB.State.Constructions.Projects[2].IsActivated);
        var groundKey10EB=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,river10CB.Id.Value);
        FoundationLogisticsResourceProfile Profile10EB(SuefFirstEconomicPublication p,FoundationLogisticsResourceKey k)
            // Checkpoints deliberately omit unused resources. The actual
            // closing history retains all admitted profiles, including
            // zero-load terminals, without expanding persisted memory.
            =>Assert.Single(p.Economic.Result.NextAquaticHistory.Quotes,x=>x.Profile.Resource==k).Profile;
        var oldBank10EB=Profile10EB(riverPending10EB,keyA10CB);
        var newBank10EB=Profile10EB(oneBank10EB,keyA10CB);
        Assert.Equal(0UL,oldBank10EB.ActivatedCapitalMoneyMicro);
        Assert.Equal(1UL,newBank10EB.ActivatedCapitalMoneyMicro);
        Assert.True(newBank10EB.ForwardFreeHalfMicro<oldBank10EB.ForwardFreeHalfMicro);
        Assert.Equal(Profile10EB(riverPending10EB,keyB10CB),Profile10EB(oneBank10EB,keyB10CB));
        Assert.Equal(Profile10EB(riverPending10EB,groundKey10EB),Profile10EB(oneBank10EB,groundKey10EB));
        Assert.DoesNotContain(oneBank10EB.Witness.AdmittedTerminals,p=>p.Seller==otherOwner09L&&p.Access==accessA10CB);
        using var riverArchive10EB=new MemoryStream();
        SuefEconomicReplayArchive.Write(riverArchive10EB,riverBuild10EB);
        var restoredRiver10EB=SuefEconomicReplayArchive.Read(new MemoryStream(riverArchive10EB.ToArray()),
            preparedWorld,speed10CB,fundingProvider10D,settlement09Q,cyclePolicy09Q);
        Assert.Equal(oneBank10EB.Hash,genesisHasher.Compute(restoredRiver10EB.Current));
        var finalAssignments10EB=new[]{new FoundationConstructionWorkerAssignment(first09L,1UL),
            new FoundationConstructionWorkerAssignment(workerB10CB.Id,3UL)};
        var allBuilt10EB=riverBuild10EB.Advance(Array.Empty<SuefFounderStep>(),construction:finalAssignments10EB);
        Assert.Equal(allBuilt10EB.Hash,restoredRiver10EB.Advance(Array.Empty<SuefFounderStep>(),construction:finalAssignments10EB).Hash);
        Assert.All(allBuilt10EB.State.Constructions.Projects,p=>Assert.True(p.IsActivated));
        Assert.Equal(newBank10EB,Profile10EB(allBuilt10EB,keyA10CB));
        Assert.Equal(1UL,Profile10EB(allBuilt10EB,keyB10CB).ActivatedCapitalMoneyMicro);
        Assert.Equal(1UL,Profile10EB(allBuilt10EB,groundKey10EB).ActivatedCapitalMoneyMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            allBuilt10EB.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Console.WriteLine($"LAB10E-B reach={river10CB.Id.Value} bank_A_half={newBank10EB.ForwardFreeHalfMicro} independent_projects=3 replay_equal=true");

        // LAB10F-A: explicit directional paid access, separate from natural
        // coverage. Real funded assets, existing exact treasury publication.
        var grant10F=new SuefPaidTerminalGrant(founderOwner,otherOwner09L,100UL);
        var grantProvider10F=new SuefBoundNaturalLogistics(preparedWorld,
            fundingProvider10D.Policy,new[]{grant10F});
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,
            fundingProvider10D.Policy,new[]{grant10F,grant10F}));
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,
            fundingProvider10D.Policy,new[]{grant10F with { TariffMicroPerWholeCargoUnit=0UL }}));
        var coastPaid10F=new SuefConsecutiveEconomicSession(initial10C,speed10C,
            grantProvider10F,settlement09Q,cyclePolicy09Q);
        coastPaid10F.Advance(Array.Empty<SuefFounderStep>());
        var coastReserved10F=coastPaid10F.Advance(Array.Empty<SuefFounderStep>(),new[]{coastOrder10E});
        Assert.DoesNotContain(coastReserved10F.Witness.AdmittedTerminals,
            p=>p.Seller==otherOwner09L&&p.Access==coastAccess10E);
        var coastPaidBuilt10F=coastPaid10F.Advance(Array.Empty<SuefFounderStep>(),construction:new[]{coastAssign10E});
        Assert.Contains(coastPaidBuilt10F.Witness.AdmittedTerminals,
            p=>p.Seller==otherOwner09L&&p.Access==coastAccess10E);
        Assert.Contains(coastPaidBuilt10F.Witness.AdmittedTerminals,
            p=>p.Seller==founderOwner&&p.Access==coastAccess10E);
        // Fixture-only relative costs make the known direct ferry cheaper
        // than the transverse road. Not a new production balance.
        var paidPolicy10F=fundingProvider10D.Policy with {
            Operating=policy09P.Operating with { TransferMicro=1UL,DrainageMicro=1_000_000UL } };
        var paidProvider10F=new SuefBoundNaturalLogistics(preparedWorld,paidPolicy10F,new[]{grant10F});
        var foreignProducer10F=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(2UL),otherOwner09L,regionB10CB,
            item09Q,1_250_000UL,PhysicalWorkerActivity.Producing,900_000U,Id(bankB10CB),PhysicalWorkerOccupation.Agriculture);
        var paidRoster10F=new PhysicalWorkerRuntimeState(new[]{workerA10CB,foreignProducer10F},true,true);
        var paidGenesis10F=SuefGenesisExploration.Create(preparedWorld,roster09L,paidRoster10F);
        var paidSession10F=new SuefConsecutiveEconomicSession(paidGenesis10F,speed10CB,
            paidProvider10F,settlement09Q,cyclePolicy09Q);
        var paidFirst10F=paidSession10F.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(paidFirst10F.Witness.AdmittedTerminals);
        var paidBuild10F=paidSession10F.Advance(Array.Empty<SuefFounderStep>(),
            new[]{bankOrderA10EB},new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)});
        Assert.Contains(paidBuild10F.Witness.AdmittedTerminals,p=>p.Seller==otherOwner09L&&p.Access==accessA10CB);
        Assert.Contains(paidBuild10F.Witness.AdmittedTerminals,p=>p.Seller==otherOwner09L&&p.Access==accessB10CB);
        Assert.DoesNotContain(paidBuild10F.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access==accessB10CB);
        Assert.True(paidBuild10F.Economic.Result.Market.TollScaled.Sign>0);
        var ownerAccount10F=Assert.Single(paidBuild10F.Witness.Accounts,a=>a.Civilization==founderOwner);
        var foreignAccount10F=Assert.Single(paidBuild10F.Witness.Accounts,a=>a.Civilization==otherOwner09L);
        Assert.Equal(paidBuild10F.Economic.Result.Market.TollScaled,ownerAccount10F.TollIncomeScaled);
        Assert.Equal(ownerAccount10F.TollIncomeScaled,foreignAccount10F.ExternalTollsPaidScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,foreignAccount10F.TollIncomeScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,ownerAccount10F.ExternalTollsPaidScaled);
        Assert.Equal(paidFirst10F.State.Treasury.Get(founderOwner).CashScaled-
            GlobalArenaMoneyScale.FromMoneyMicro(1UL)+ownerAccount10F.SellerNetScaled+
            ownerAccount10F.RevenueTaxScaled+ownerAccount10F.TollIncomeScaled,
            paidBuild10F.State.Treasury.Get(founderOwner).CashScaled);
        Assert.Equal(paidFirst10F.State.Treasury.Get(otherOwner09L).CashScaled+
            foreignAccount10F.SellerNetScaled+foreignAccount10F.RevenueTaxScaled,
            paidBuild10F.State.Treasury.Get(otherOwner09L).CashScaled);
        using var paidArchive10F=new MemoryStream();
        SuefEconomicReplayArchive.Write(paidArchive10F,paidSession10F);
        var paidRestored10F=SuefEconomicReplayArchive.Read(new MemoryStream(paidArchive10F.ToArray()),
            preparedWorld,speed10CB,paidProvider10F,settlement09Q,cyclePolicy09Q);
        Assert.Equal(paidBuild10F.Hash,genesisHasher.Compute(paidRestored10F.Current));
        var paidNext10F=paidSession10F.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(paidNext10F.Hash,paidRestored10F.Advance(Array.Empty<SuefFounderStep>()).Hash);
        var noGrantProvider10F=new SuefBoundNaturalLogistics(preparedWorld,paidPolicy10F);
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(paidArchive10F.ToArray()),
            preparedWorld,speed10CB,noGrantProvider10F,settlement09Q,cyclePolicy09Q));
        Console.WriteLine($"LAB10F-A paid_owner_credit={ownerAccount10F.TollIncomeScaled} exact_treasury=true natural_rights_unchanged=true replay_equal=true");

        // LAB10F-B: independent ground agreements, real commissioned
        // crossing, no terminal grant or paid natural traversal. Fixture
        // rates favor the direct crossing, not a production calibration.
        var groundGrant10FB=new SuefPaidGroundGrant(founderOwner,otherOwner09L,10UL);
        var groundPolicy10FB=fundingProvider10D.Policy with {
            GroundCargo=100_000_000UL,
            Operating=policy09P.Operating with { LandBaseMicro=1_000UL,ReliefMicro=0UL,
                ClimateMicro=0UL,DrainageMicro=0UL,TransferMicro=1_000_000UL } };
        var groundProvider10FB=new SuefBoundNaturalLogistics(preparedWorld,groundPolicy10FB,
            paidGroundGrants:new[]{groundGrant10FB});
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,groundPolicy10FB,
            paidGroundGrants:new[]{groundGrant10FB,groundGrant10FB}));
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,groundPolicy10FB,
            paidGroundGrants:new[]{groundGrant10FB with { Seller=founderOwner }}));
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,groundPolicy10FB,
            paidGroundGrants:new[]{groundGrant10FB with { TariffMicroPerWholeCargoUnit=0UL }}));
        var groundInitial10FB=groundProvider10FB.Capture(paidGenesis10F);
        Assert.All(groundInitial10FB.Land.Values.SelectMany(l=>l.MixedGroundLinks),
            l=>Assert.Equal(0UL,l.SellerTariffHalfMicro));
        var groundSession10FB=new SuefConsecutiveEconomicSession(paidGenesis10F,speed10CB,
            groundProvider10FB,settlement09Q,cyclePolicy09Q);
        var groundFirst10FB=groundSession10FB.Advance(Array.Empty<SuefFounderStep>());
        var groundReserved10FB=groundSession10FB.Advance(Array.Empty<SuefFounderStep>(),new[]{groundOrder10EB});
        Assert.False(Assert.Single(groundReserved10FB.State.Constructions.Projects).IsActivated);
        Assert.Equal(System.Numerics.BigInteger.Zero,groundReserved10FB.Economic.Result.Market.TollScaled);
        var groundBuilt10FB=groundSession10FB.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)});
        Assert.True(Assert.Single(groundBuilt10FB.State.Constructions.Projects).IsActivated);
        Assert.True(groundBuilt10FB.Economic.Result.Market.TollScaled.Sign>0);
        var groundOwner10FB=Assert.Single(groundBuilt10FB.Witness.Accounts,a=>a.Civilization==founderOwner);
        var groundSeller10FB=Assert.Single(groundBuilt10FB.Witness.Accounts,a=>a.Civilization==otherOwner09L);
        Assert.Equal(groundBuilt10FB.Economic.Result.Market.TollScaled,groundOwner10FB.TollIncomeScaled);
        Assert.Equal(groundOwner10FB.TollIncomeScaled,groundSeller10FB.ExternalTollsPaidScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,groundOwner10FB.ExternalTollsPaidScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,groundSeller10FB.TollIncomeScaled);
        Assert.Equal(groundReserved10FB.State.Treasury.Get(founderOwner).CashScaled+
            groundOwner10FB.SellerNetScaled+groundOwner10FB.RevenueTaxScaled+groundOwner10FB.TollIncomeScaled,
            groundBuilt10FB.State.Treasury.Get(founderOwner).CashScaled);
        Assert.Equal(groundReserved10FB.State.Treasury.Get(otherOwner09L).CashScaled+
            groundSeller10FB.SellerNetScaled+groundSeller10FB.RevenueTaxScaled,
            groundBuilt10FB.State.Treasury.Get(otherOwner09L).CashScaled);
        // Rebuild the same physical opening with and without the grant:
        // physical profile remains shared; only the foreign seller's tariff differs.
        var groundNoGrant10FB=new SuefBoundNaturalLogistics(preparedWorld,groundPolicy10FB);
        var groundControl10FB=new SuefConsecutiveEconomicSession(paidGenesis10F,speed10CB,
            groundNoGrant10FB,settlement09Q,cyclePolicy09Q);
        groundControl10FB.Advance(Array.Empty<SuefFounderStep>());
        groundControl10FB.Advance(Array.Empty<SuefFounderStep>(),new[]{groundOrder10EB});
        var groundFree10FB=groundControl10FB.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)});
        Assert.Equal(System.Numerics.BigInteger.Zero,groundFree10FB.Economic.Result.Market.TollScaled);
        Assert.Equal(Profile10EB(groundFree10FB,groundKey10EB),Profile10EB(groundBuilt10FB,groundKey10EB));
        using var groundArchive10FB=new MemoryStream();
        SuefEconomicReplayArchive.Write(groundArchive10FB,groundSession10FB);
        var groundRestored10FB=SuefEconomicReplayArchive.Read(new MemoryStream(groundArchive10FB.ToArray()),
            preparedWorld,speed10CB,groundProvider10FB,settlement09Q,cyclePolicy09Q);
        Assert.Equal(groundBuilt10FB.Hash,genesisHasher.Compute(groundRestored10FB.Current));
        Assert.Equal(groundSession10FB.Advance(Array.Empty<SuefFounderStep>()).Hash,
            groundRestored10FB.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(groundArchive10FB.ToArray()),
            preparedWorld,speed10CB,groundNoGrant10FB,settlement09Q,cyclePolicy09Q));
        Console.WriteLine($"LAB10F-B paid_ground_credit={groundOwner10FB.TollIncomeScaled} exact_treasury=true shared_physical_profile=true replay_equal=true");

        // LAB10F-C: order-driven grant/change/revoke, with canonical
        // commitment even before a commissioned asset can collect a toll.
        var groundCommand10FC=new SuefPaidServiceOrder(founderOwner,otherOwner09L,SuefPaidServiceKind.Ground,10UL);
        var terminalCommand10FC=groundCommand10FC with { Kind=SuefPaidServiceKind.Terminal, TariffMicroPerWholeCargoUnit=100UL };
        var dynamic10FC=new SuefConsecutiveEconomicSession(paidGenesis10F,speed10CB,
            groundNoGrant10FB,settlement09Q,cyclePolicy09Q);
        var dynamicMirror10FC=new SuefConsecutiveEconomicSession(paidGenesis10F,speed10CB,
            groundNoGrant10FB,settlement09Q,cyclePolicy09Q);
        var ordered10FC=dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),serviceOrders:new[]{terminalCommand10FC,groundCommand10FC});
        var reversed10FC=dynamicMirror10FC.Advance(Array.Empty<SuefFounderStep>(),serviceOrders:new[]{groundCommand10FC,terminalCommand10FC});
        Assert.Equal(ordered10FC.Hash,reversed10FC.Hash);
        Assert.Equal(System.Numerics.BigInteger.Zero,ordered10FC.Economic.Result.Market.TollScaled);
        Assert.NotEqual(groundFirst10FB.Hash,ordered10FC.Hash);
        Assert.Empty(groundNoGrant10FB.PaidGroundGrants);
        Assert.Empty(groundNoGrant10FB.PaidTerminalGrants);
        Assert.Equal(10UL,Assert.Single(dynamic10FC.CurrentProvider.PaidGroundGrants).TariffMicroPerWholeCargoUnit);
        Assert.Equal(100UL,Assert.Single(dynamic10FC.CurrentProvider.PaidTerminalGrants).TariffMicroPerWholeCargoUnit);
        var beforeReject10FC=dynamic10FC.CurrentProvider;
        Assert.Throws<ArgumentException>(()=>dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),
            serviceOrders:new[]{groundCommand10FC,groundCommand10FC}));
        Assert.Throws<ArgumentException>(()=>dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),
            serviceOrders:new[]{groundCommand10FC with { Seller=founderOwner }}));
        Assert.Throws<InvalidOperationException>(()=>dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),
            serviceOrders:new[]{groundCommand10FC}));
        Assert.Same(ordered10FC.State,dynamic10FC.Current);
        Assert.Same(beforeReject10FC,dynamic10FC.CurrentProvider);
        var reserved10FC=dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),new[]{groundOrder10EB});
        Assert.Equal(reserved10FC.Hash,dynamicMirror10FC.AdvanceVerified(reserved10FC.Witness).Hash);
        Assert.Equal(System.Numerics.BigInteger.Zero,reserved10FC.Economic.Result.Market.TollScaled);
        var built10FC=dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)},
            serviceOrders:new[]{groundCommand10FC with { TariffMicroPerWholeCargoUnit=20UL },
                terminalCommand10FC with { TariffMicroPerWholeCargoUnit=0UL }});
        Assert.True(built10FC.Economic.Result.Market.TollScaled.Sign>0);
        Assert.Equal(20UL,Assert.Single(dynamic10FC.CurrentProvider.PaidGroundGrants).TariffMicroPerWholeCargoUnit);
        Assert.Empty(dynamic10FC.CurrentProvider.PaidTerminalGrants);
        Assert.Equal(built10FC.Hash,dynamicMirror10FC.AdvanceVerified(built10FC.Witness).Hash);
        var revoke10FC=dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),
            serviceOrders:new[]{groundCommand10FC with { TariffMicroPerWholeCargoUnit=0UL }});
        Assert.Equal(System.Numerics.BigInteger.Zero,revoke10FC.Economic.Result.Market.TollScaled);
        Assert.Empty(dynamic10FC.CurrentProvider.PaidGroundGrants);
        Assert.True(Assert.Single(revoke10FC.State.Constructions.Projects).IsActivated);
        Assert.Equal(revoke10FC.Hash,dynamicMirror10FC.AdvanceVerified(revoke10FC.Witness).Hash);
        using var dynamicArchive10FC=new MemoryStream();
        SuefEconomicReplayArchive.Write(dynamicArchive10FC,dynamic10FC);
        var dynamicRestored10FC=SuefEconomicReplayArchive.Read(new MemoryStream(dynamicArchive10FC.ToArray()),
            preparedWorld,speed10CB,groundNoGrant10FB,settlement09Q,cyclePolicy09Q);
        Assert.Equal(revoke10FC.Hash,genesisHasher.Compute(dynamicRestored10FC.Current));
        Assert.Empty(dynamicRestored10FC.CurrentProvider.PaidGroundGrants);
        Assert.Empty(dynamicRestored10FC.CurrentProvider.PaidTerminalGrants);
        Assert.Equal(dynamic10FC.Advance(Array.Empty<SuefFounderStep>(),serviceOrders:new[]{groundCommand10FC}).Hash,
            dynamicRestored10FC.Advance(Array.Empty<SuefFounderStep>(),serviceOrders:new[]{groundCommand10FC}).Hash);
        Console.WriteLine("LAB10F-C directional_orders=true revocation=true exact_replay=true inactive_policy_committed=true");

        // LAB10G-A: canonical local activity without changing a worker's
        // profession or explicit opening output quote. No travel/production
        // overlap or fabricated commodity on a new profession.
        var stop10GA=new SuefLocalActivityOrder(founderOwner,first09L,Id(coast10C),PhysicalWorkerActivity.Other);
        var resume10GA=stop10GA with { Activity=PhysicalWorkerActivity.Producing };
        var activity10GA=new SuefConsecutiveEconomicSession(initial10C,speed10C,
            provider09P,settlement09Q,cyclePolicy09Q);
        var idle10GA=activity10GA.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{stop10GA});
        Assert.Empty(idle10GA.Witness.Supply);
        Assert.Empty(idle10GA.Witness.ClosedWork);
        Assert.Equal(2_000_000UL,idle10GA.Witness.Timeline.Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
        var idleWorker10GA=Assert.Single(idle10GA.State.Workers.Workers,w=>w.Id==first09L);
        Assert.Equal(PhysicalWorkerActivity.Other,idleWorker10GA.Activity);
        Assert.Equal(worker10C.Occupation,idleWorker10GA.Occupation);
        Assert.Equal(worker10C.Commodity,idleWorker10GA.Commodity);
        Assert.Equal(worker10C.OutputMicroPerTurn,idleWorker10GA.OutputMicroPerTurn);
        Assert.Equal(worker10C.TacticalTileId,idleWorker10GA.TacticalTileId);
        Assert.Throws<ArgumentException>(()=>activity10GA.Advance(new[]{move10C},activityOrders:new[]{resume10GA}));
        Assert.Throws<ArgumentException>(()=>activity10GA.Advance(Array.Empty<SuefFounderStep>(),
            activityOrders:new[]{resume10GA,resume10GA}));
        Assert.Throws<ArgumentException>(()=>activity10GA.Advance(Array.Empty<SuefFounderStep>(),
            activityOrders:new[]{resume10GA with { Owner=otherOwner09L }}));
        Assert.Throws<ArgumentException>(()=>activity10GA.Advance(Array.Empty<SuefFounderStep>(),
            activityOrders:new[]{resume10GA with { Node=Id(neighbor10C) }}));
        Assert.Same(idle10GA.State,activity10GA.Current);
        var resumed10GA=activity10GA.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{resume10GA});
        Assert.Equal(1_250_000UL,Assert.Single(resumed10GA.Witness.Supply).CapacityMicroPerTurn);
        Assert.Empty(resumed10GA.Witness.AdmittedTerminals);
        Assert.Single(resumed10GA.Witness.ClosedWork);
        var next10GA=activity10GA.Advance(Array.Empty<SuefFounderStep>());
        Assert.Contains(next10GA.Witness.AdmittedTerminals,p=>p.Seller==founderOwner&&p.Access.Land==coast10C);
        Assert.Equal(idle10GA.State.SuefExploration!.KnownByOwner(founderOwner).ToArray(),
            next10GA.State.SuefExploration!.KnownByOwner(founderOwner).ToArray());
        var activityMirror10GA=new SuefConsecutiveEconomicSession(initial10C,speed10C,
            provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(idle10GA.Hash,activityMirror10GA.AdvanceVerified(idle10GA.Witness).Hash);
        Assert.Throws<InvalidOperationException>(()=>activityMirror10GA.AdvanceVerified(resumed10GA.Witness with
            { ActivityOrders=Array.Empty<SuefLocalActivityOrder>() }));
        Assert.Equal(resumed10GA.Hash,activityMirror10GA.AdvanceVerified(resumed10GA.Witness).Hash);
        using var activityArchive10GA=new MemoryStream();
        SuefEconomicReplayArchive.Write(activityArchive10GA,activity10GA);
        var activityRestored10GA=SuefEconomicReplayArchive.Read(new MemoryStream(activityArchive10GA.ToArray()),
            preparedWorld,speed10C,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(next10GA.Hash,genesisHasher.Compute(activityRestored10GA.Current));
        Assert.Equal(activity10GA.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{stop10GA}).Hash,
            activityRestored10GA.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{stop10GA}).Hash);
        Console.WriteLine("LAB10G-A local_activity=true full_presence=true prior_work_boundary=true exact_replay=true");

        // LAB10G-B: explicit primary commodities and geography-bound output
        // on the actual final surface. No fabricated mineral field or capital.
        var cropItems10GB=CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U));
        var wood10GB=new CommodityId(1U); var stone10GB=new CommodityId(2U);
        var maize10GB=cropItems10GB[CropId.Maize];
        var primary10GB=new SuefPrimaryProduction(preparedWorld,new(1_250_000UL,1_250_000UL,1_250_000UL),
            cropItems10GB,wood10GB,stone10GB);
        ulong CropAt10GB(StrategicCellId node)=>primary10GB.Quote(Id(node),PhysicalWorkerOccupation.Agriculture,maize10GB).WholeTurnOutput;
        var source10GB=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&CropAt10GB(c)>0UL &&
            primary10GB.Quote(Id(c),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput>0UL &&
            Adjacent(c).Any(n=>Land(n)&&CropAt10GB(n)>0UL&&CropAt10GB(n)!=CropAt10GB(c)&&
                new SuefMovementExplorationCandidate(surface,Id(c)).KnownStepEffort(Id(c),Id(n)).HasValue));
        var target10GB=Adjacent(source10GB).First(n=>Land(n)&&CropAt10GB(n)>0UL&&CropAt10GB(n)!=CropAt10GB(source10GB)&&
            new SuefMovementExplorationCandidate(surface,Id(source10GB)).KnownStepEffort(Id(source10GB),Id(n)).HasValue);
        var region10GB=boards.First(p=>p.Value.Contains(source10GB)).Key;
        var primaryRoster10GB=new PhysicalWorkerRuntimeState(new[]{
            new PhysicalWorkerRuntimeRecord(first09L,founderOwner,region10GB,maize10GB,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(source10GB),PhysicalWorkerOccupation.Agriculture),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(2UL),otherOwner09L,region10GB,wood10GB,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(source10GB),PhysicalWorkerOccupation.Forestry),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(3UL),founderOwner,region10GB,stone10GB,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(source10GB),PhysicalWorkerOccupation.Mining)},true,true);
        var primaryGenesis10GB=SuefGenesisExploration.Create(preparedWorld,roster09L,primaryRoster10GB);
        var items10GB=cropItems10GB.Values.Append(wood10GB).Append(stone10GB).ToArray();
        var demand10GB=new FoundationActivityCommodityDemandPolicy(items10GB,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>items10GB.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,1_000_000UL))));
        var cargo10GB=new FoundationCommodityCargoConversionPolicy("suef-primary-fixture",
            items10GB.Select(i=>new FoundationCommodityCargoConversion(i,1_000_000UL)));
        var settlement10GB=new FoundationAuthoritativeEconomicSettlementPolicy(demand10GB,cargo10GB,tax09Q);
        var cycle10GB=cyclePolicy09Q with { Cargo=cargo10GB };
        var provider10GB=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,primaryProduction:primary10GB);
        Assert.Throws<ArgumentException>(()=>primary10GB.Quote(Id(source10GB),PhysicalWorkerOccupation.Forestry,maize10GB));
        var water10GB=topology.Cells.Select(c=>c.Id).First(c=>!Land(c));
        Assert.All(cropItems10GB.Values,i=>Assert.Equal(0UL,primary10GB.Quote(Id(water10GB),PhysicalWorkerOccupation.Agriculture,i).WholeTurnOutput));
        Assert.Equal(0UL,primary10GB.Quote(Id(water10GB),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput);
        Assert.Equal(0UL,primary10GB.Quote(Id(water10GB),PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput);
        Assert.All(cropItems10GB.Values,i=>Assert.Equal(i,primary10GB.Quote(Id(source10GB),PhysicalWorkerOccupation.Agriculture,i).Commodity));
        var move10GB=new SuefFounderStep(founderOwner,first09L,Id(source10GB),Id(target10GB));
        int effort10GB=new SuefMovementExplorationCandidate(surface,move10GB.Origin).KnownStepEffort(move10GB.Origin,move10GB.Target)!.Value;
        var speed10GB=new SuefPhysicalCalendarPolicy(checked((uint)(2*effort10GB)));
        var stationary10GB=SuefStationaryEconomicOpening.Evaluate(primaryGenesis10GB,provider10GB,settlement10GB,cycle10GB);
        Assert.Equal(CropAt10GB(source10GB),Assert.Single(stationary10GB.Market.SupplyLots,l=>l.Commodity==maize10GB).CapacityMicroPerTurn);
        Assert.Equal(primary10GB.Quote(Id(source10GB),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput,
            Assert.Single(stationary10GB.Market.SupplyLots,l=>l.Commodity==wood10GB).CapacityMicroPerTurn);
        Assert.Equal(primary10GB.Quote(Id(source10GB),PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput,
            Assert.Single(stationary10GB.Market.SupplyLots,l=>l.Commodity==stone10GB).CapacityMicroPerTurn);
        var primarySession10GB=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            provider10GB,settlement10GB,cycle10GB);
        var moved10GB=primarySession10GB.Advance(new[]{move10GB});
        var cropLot10GB=Assert.Single(moved10GB.Witness.Supply,l=>l.Commodity==maize10GB);
        Assert.Equal(Id(target10GB),cropLot10GB.Tile);
        Assert.Equal(CropAt10GB(target10GB)/2UL,cropLot10GB.CapacityMicroPerTurn);
        Assert.Equal(1UL,Assert.Single(moved10GB.State.Workers.Workers,w=>w.Id==first09L).OutputMicroPerTurn);
        using var primaryArchive10GB=new MemoryStream();
        SuefEconomicReplayArchive.Write(primaryArchive10GB,primarySession10GB);
        var primaryRestored10GB=SuefEconomicReplayArchive.Read(new MemoryStream(primaryArchive10GB.ToArray()),
            preparedWorld,speed10GB,provider10GB,settlement10GB,cycle10GB);
        Assert.Equal(moved10GB.Hash,genesisHasher.Compute(primaryRestored10GB.Current));
        // REC-A1: derive actual accepted six-food intake and H without a
        // new world, calendar, market solve or authoritative mutation.
        var nutritionA1=moved10GB.ReadNutrition(1_000_000UL,11UL,25UL);
        Assert.Equal(1UL,nutritionA1.SourceCycle);
        Assert.Equal(primaryRoster10GB.Workers.Count*6,nutritionA1.Intake.Count);
        Assert.Equal(primaryRoster10GB.Workers.Count,nutritionA1.Records.Count);
        Assert.Equal(nutritionA1.Records.ToArray(),
            primaryRestored10GB.Accepted[0].ReadNutrition(1_000_000UL,11UL,25UL).Records.ToArray());
        Assert.Equal(nutritionA1.Intake.ToArray(),
            primaryRestored10GB.Accepted[0].ReadNutrition(1_000_000UL,11UL,25UL).Intake.ToArray());
        foreach(var foodA1 in cropItems10GB.Values)
            Assert.Equal(moved10GB.Witness.Lines.Where(l=>l.Commodity==foodA1)
                .Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)),nutritionA1.Intake.Where(r=>r.Commodity==foodA1)
                .Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro)));
        Assert.Contains(nutritionA1.Records,r=>r.EfficiencyMicro.Sign>0);
        Assert.All(nutritionA1.Records,r=>Assert.Equal(
            FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,nutritionA1.Intake.Where(i=>i.Worker==r.Worker)
                .Select(i=>new FoundationRootNutritionInput(i.Commodity,i.ConsumedMicro,1_000_000UL)),11UL,25UL)
                .EfficiencyMicro,r.EfficiencyMicro));
        Assert.Null(moved10GB.State.HumanEfficiency);
        Assert.Equal(moved10GB.Hash,genesisHasher.Compute(moved10GB.State));
        Assert.Throws<ArgumentOutOfRangeException>(()=>moved10GB.ReadNutrition(0UL,11UL,25UL));
        Console.WriteLine("RECA1 actual_food=true conserved=true prior_close=true replay_equal=true read_only=true");

        // REC-A2: opt-in canonical closing H and purchased birth inheritance.
        // Same real G48, sites, six foods and price rules; no second solver.
        var nutritionPolicyA2=new SuefNutritionPolicy(1_000_000UL,11UL,25UL);
        var nutritionGenesisA2=SuefGenesisExploration.Create(preparedWorld,roster09L,primaryRoster10GB,nutritionPolicyA2);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefNutritionFormatVersion,genesisHasher.Compute(nutritionGenesisA2.Current).FormatVersion);
        Assert.All(primaryRoster10GB.Workers,w=>Assert.Equal(new System.Numerics.BigInteger(1_000_000),
            nutritionGenesisA2.Current.HumanEfficiency!.ReadProductionEfficiency(w,0UL)));
        Assert.NotEqual(genesisHasher.Compute(primaryGenesis10GB.Current),genesisHasher.Compute(nutritionGenesisA2.Current));
        var nutritionProviderA2=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var nutritionSessionA2=new SuefConsecutiveEconomicSession(nutritionGenesisA2,speed10GB,
            nutritionProviderA2,settlement10GB,cycle10GB);
        var firstA2=nutritionSessionA2.Advance(new[]{move10GB});
        Assert.Equal(moved10GB.Witness.Supply.ToArray(),firstA2.Witness.Supply.ToArray());
        var ledgerA2=firstA2.State.HumanEfficiency!;
        Assert.Equal(1UL,ledgerA2.SourceCycle);
        Assert.Equal(firstA2.ReadNutrition(1_000_000UL,11UL,25UL).Records.ToArray(),ledgerA2.Records.ToArray());
        Assert.Empty(ledgerA2.Inherited);
        Assert.True(firstA2.State.Treasury.Get(founderOwner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(3UL));
        var secondA2=nutritionSessionA2.Advance(Array.Empty<SuefFounderStep>(),
            growthOrders:new[]{new SuefGrowthPurchaseOrder(founderOwner,2UL)});
        var closeLedgerA2=secondA2.State.HumanEfficiency!;
        Assert.Equal(2UL,closeLedgerA2.SourceCycle);
        Assert.Equal(secondA2.ReadNutrition(1_000_000UL,11UL,25UL).Records.ToArray(),closeLedgerA2.Records.ToArray());
        var parentsA2=Assert.Single(secondA2.Witness.GrowthReservations).Parents;
        Assert.Equal(2,closeLedgerA2.Inherited.Count);
        Assert.Equal(parentsA2.Select(p=>p.Worker),closeLedgerA2.Inherited.Select(r=>r.Origin));
        foreach(var child in closeLedgerA2.Inherited)
        {
            Assert.Equal(Assert.Single(closeLedgerA2.Records,r=>r.Worker==child.Origin).EfficiencyMicro,child.EfficiencyMicro);
            Assert.Equal(child.EfficiencyMicro,closeLedgerA2.ReadProductionEfficiency(
                Assert.Single(secondA2.State.Workers.Workers,w=>w.Id==child.Worker),2UL));
            Assert.DoesNotContain(secondA2.Witness.Timeline,s=>s.Worker==child.Worker);
        }
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            secondA2.State.Treasury.Get(founderOwner).TotalDemographicPurchaseDebitsScaled);
        using var nutritionArchiveA2=new MemoryStream();
        SuefEconomicReplayArchive.Write(nutritionArchiveA2,nutritionSessionA2);
        var restoredA2=SuefEconomicReplayArchive.Read(new MemoryStream(nutritionArchiveA2.ToArray()),
            preparedWorld,speed10GB,nutritionProviderA2,settlement10GB,cycle10GB);
        Assert.Equal(secondA2.Hash,genesisHasher.Compute(restoredA2.Current));
        var thirdA2=nutritionSessionA2.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(thirdA2.Hash,restoredA2.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Assert.Empty(thirdA2.State.HumanEfficiency!.Inherited);
        Assert.Equal(thirdA2.State.Workers.Workers.Count,thirdA2.State.HumanEfficiency.Records.Count);
        Assert.Equal(thirdA2.ReadNutrition(1_000_000UL,11UL,25UL).Records.ToArray(),thirdA2.State.HumanEfficiency.Records.ToArray());
        Console.WriteLine("RECA2 canonical=true paid_inheritance=true own_diet=true replay_equal=true opt_in=true");
        // REC-A3A: reconcile actual second-close production to the previous
        // H and exact technical output. No added calendar or market solve.
        var expectedA3=secondA2.Witness.Timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Producing)
            .GroupBy(s=>(s.Worker,s.Node,s.Occupation))
            .Select(group=>{
                var worker=Assert.Single(firstA2.State.Workers.Workers,w=>w.Id==group.Key.Worker);
                var technical=primary10GB.QuoteWithCapital(firstA2.State,worker.Owner,group.Key.Node,
                    group.Key.Occupation,worker.Commodity).WholeTurnOutput;
                ulong time=group.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro));
                return (worker.Owner,group.Key.Node,worker.Commodity,Goods:checked((ulong)
                    FoundationRootNutritionFixedPoint.ProjectGoods(technical,time,
                        ledgerA2.ReadProductionEfficiency(worker,1UL))));
            }).Where(r=>r.Goods>0UL).GroupBy(r=>(r.Owner,r.Node,r.Commodity))
            .ToDictionary(group=>group.Key,group=>group.Aggregate(0UL,(sum,r)=>checked(sum+r.Goods)));
        Assert.Equal(expectedA3.Count,secondA2.Witness.Supply.Count);
        Assert.All(secondA2.Witness.Supply,lot=>Assert.Equal(expectedA3[(lot.Owner,lot.Tile,lot.Commodity)],lot.CapacityMicroPerTurn));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(primaryArchive10GB.ToArray()),
            preparedWorld,speed10GB,provider09P,settlement10GB,cycle10GB));
        Assert.Equal(primarySession10GB.Advance(Array.Empty<SuefFounderStep>()).Hash,
            primaryRestored10GB.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10G-B crop_source={CropAt10GB(source10GB)} crop_destination={CropAt10GB(target10GB)} residual={cropLot10GB.CapacityMicroPerTurn} primary_market=true replay_equal=true");

        // LAB14C2: the player session requires purchased growth and its
        // bound primary catalog. Reuse G48 and the LAB10G-B economic
        // configuration, choosing a real viable coastal production node.
        var roles14C2=cropItems10GB.Values.Select(i=>(Role:PhysicalWorkerOccupation.Agriculture,Item:i))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:wood10GB))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:stone10GB)).ToArray();
        var coast14C2=(from c in topology.Cells
            where Land(c.Id) && Adjacent(c.Id).Any(Open09P)
            let best=roles14C2.Select(r=>(r.Role,r.Item,Output:primary10GB.Quote(Id(c.Id),r.Role,r.Item).WholeTurnOutput))
                .OrderByDescending(r=>r.Output).ThenBy(r=>r.Item.Value).First()
            where best.Output>0UL
            select (Node:c.Id,Role:best.Role,Item:best.Item)).First();
        var access14C2=new FoundationAquaticBankAccess(coast14C2.Node,
            FoundationAquaticLocation.Sea(Adjacent(coast14C2.Node).First(Open09P)));
        var coastEdge14C2=coastAdmission10E.CoastalInventoryEdge(access14C2)!.Value;
        var coastRegion14C2=boards.First(p=>p.Value.Contains(coast14C2.Node)).Key;
        var coastRoster14C2=new PhysicalWorkerRuntimeState(new[]{
            new PhysicalWorkerRuntimeRecord(first09L,founderOwner,coastRegion14C2,coast14C2.Item,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(coast14C2.Node),coast14C2.Role),
            primaryRoster10GB.Workers.Single(w=>w.Owner==otherOwner09L)},true,true);
        var coastGenesis14C2=SuefGenesisExploration.Create(preparedWorld,roster09L,coastRoster14C2);
        var coastPlayerProvider14C2=new SuefBoundNaturalLogistics(preparedWorld,
            fundingProvider10D.Policy,primaryProduction:primary10GB,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var coastPlayerSession14C2=new SuefConsecutiveEconomicSession(coastGenesis14C2,speed10GB,
            coastPlayerProvider14C2,settlement10GB,cycle10GB);
        var coastPlayer14C2=new SuefPlayerSession(coastPlayerSession14C2,founderOwner,new[]{
            new SuefAiGrowthRequest(otherOwner09L,1UL,0,2)});
        var portChoice14C2=Assert.Single(coastPlayer14C2.GroundChoices(first09L),c=>c.Edge==coastEdge14C2);
        Assert.True(portChoice14C2.IsCoastal);
        Assert.True(portChoice14C2.CanFund);
        Assert.False(portChoice14C2.CanWork);
        Assert.Empty(coastPlayer14C2.GroundChoices(new PhysicalWorkerId(2UL)));
        Assert.All(coastPlayer14C2.GroundChoices(first09L),c=>{
            Assert.Contains(c.Neighbor,coastPlayer14C2.Snapshot().Tiles.Select(n=>n.Tile));
            Assert.Equal(Open09P(c.Neighbor.FineStrategicCellId),c.IsCoastal);
        });
        coastPlayer14C2.Advance();
        var beforePort14C2=coastPlayerSession14C2.Current;
        coastPlayer14C2.QueueGroundFunding(first09L,coastEdge14C2,1UL);
        coastPlayer14C2.QueueGroundWork(first09L,coastEdge14C2);
        Assert.Same(beforePort14C2,coastPlayerSession14C2.Current);
        coastPlayer14C2.CancelGroundFunding(coastEdge14C2);
        Assert.Empty(coastPlayer14C2.Snapshot().PendingGroundWork);
        Assert.Empty(coastPlayer14C2.Snapshot().PendingGroundFunding);
        coastPlayer14C2.QueueGroundFunding(first09L,coastEdge14C2,1UL);
        coastPlayer14C2.QueueGroundWork(first09L,coastEdge14C2);
        coastPlayer14C2.Advance();
        var builtPort14C2=Assert.Single(coastPlayer14C2.Snapshot().OwnGroundProjects);
        Assert.Equal(coastEdge14C2,builtPort14C2.Edge);
        Assert.Null(builtPort14C2.SuefRiverBank);
        Assert.True(builtPort14C2.IsActivated);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            coastPlayerSession14C2.Current.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Empty(coastPlayer14C2.Snapshot().PendingGroundWork);
        Assert.Empty(coastPlayer14C2.Snapshot().PendingGroundFunding);
        Console.WriteLine("LAB14C2 native_port=true owner_scope=true cancel=true same_turn=true exact_debit=true");

        // LAB14C3: bind the same primary economy to an actual navigable
        // river with viable production on both banks. No second world.
        var river14C3=surface.Edges.Where(e=>e.IsRiver && e.Residual.FlowRaw>0L)
            .Select(e=>topology.Edges[checked((int)e.Residual.Edge.Value-1)])
            .First(e=>e.IncidentCellIds.All(Land) && riverFreight10CB.QuoteReach(e.Id).HasValue &&
                new SuefMovementExplorationCandidate(surface,Id(e.IncidentCellIds[0]))
                    .KnownStepEffort(Id(e.IncidentCellIds[0]),Id(e.IncidentCellIds[1])).HasValue &&
                e.IncidentCellIds.All(n=>roles14C2.Any(r=>primary10GB.Quote(Id(n),r.Role,r.Item).WholeTurnOutput>0UL)));
        var edge14C3=new PhysicalTacticalEdgeId(topology.Parameters,river14C3.Id);
        var bankA14C3=river14C3.IncidentCellIds[0]; var bankB14C3=river14C3.IncidentCellIds[1];
        var workerB14C3=new PhysicalWorkerId(3UL);
        PhysicalWorkerRuntimeRecord RiverWorker14C3(StrategicCellId n,PhysicalWorkerId id)
        {
            var best=roles14C2.OrderByDescending(r=>primary10GB.Quote(Id(n),r.Role,r.Item).WholeTurnOutput)
                .ThenBy(r=>r.Item.Value).First();
            return new(id,founderOwner,boards.First(p=>p.Value.Contains(n)).Key,best.Item,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(n),best.Role);
        }
        var riverRoster14C3=new PhysicalWorkerRuntimeState(new[]{
            RiverWorker14C3(bankA14C3,first09L),RiverWorker14C3(bankB14C3,workerB14C3),
            primaryRoster10GB.Workers.Single(w=>w.Owner==otherOwner09L)},true,true);
        var riverGenesis14C3=SuefGenesisExploration.Create(preparedWorld,roster09L,riverRoster14C3);
        var riverSession14C3=new SuefConsecutiveEconomicSession(riverGenesis14C3,speed10GB,
            coastPlayerProvider14C2,settlement10GB,cycle10GB);
        var riverPlayer14C3=new SuefPlayerSession(riverSession14C3,founderOwner,new[]{
            new SuefAiGrowthRequest(otherOwner09L,1UL,0,2)});
        Assert.True(Assert.Single(riverPlayer14C3.GroundChoices(first09L),c=>c.Edge==edge14C3 && c.RiverBank==bankA14C3).CanFund);
        Assert.True(Assert.Single(riverPlayer14C3.GroundChoices(workerB14C3),c=>c.Edge==edge14C3 && c.RiverBank==bankB14C3).CanFund);
        Assert.DoesNotContain(riverPlayer14C3.GroundChoices(first09L),c=>c.Edge==edge14C3 && c.RiverBank==bankB14C3);
        Assert.Throws<ArgumentException>(()=>riverPlayer14C3.QueueGroundFunding(first09L,edge14C3,1UL,bankB14C3));
        riverPlayer14C3.Advance();
        var beforeRiver14C3=riverSession14C3.Current;
        riverPlayer14C3.QueueGroundFunding(first09L,edge14C3,1UL);
        riverPlayer14C3.QueueGroundFunding(first09L,edge14C3,1UL,bankA14C3);
        riverPlayer14C3.QueueGroundFunding(workerB14C3,edge14C3,1UL,bankB14C3);
        riverPlayer14C3.QueueGroundWork(first09L,edge14C3,bankA14C3);
        riverPlayer14C3.QueueGroundWork(workerB14C3,edge14C3,bankB14C3);
        riverPlayer14C3.CancelGroundFunding(edge14C3,bankA14C3);
        Assert.Equal(2,riverPlayer14C3.Snapshot().PendingGroundFunding.Count);
        Assert.Equal(bankB14C3,Assert.Single(riverPlayer14C3.Snapshot().PendingGroundWork).RiverBank!.Value);
        Assert.Throws<ArgumentException>(()=>riverPlayer14C3.QueueGroundWork(first09L,edge14C3,bankB14C3));
        riverPlayer14C3.QueueGroundFunding(first09L,edge14C3,1UL,bankA14C3);
        riverPlayer14C3.QueueGroundWork(first09L,edge14C3,bankA14C3);
        Assert.Same(beforeRiver14C3,riverSession14C3.Current);
        riverPlayer14C3.Advance();
        var projects14C3=riverPlayer14C3.Snapshot().OwnGroundProjects;
        Assert.Equal(3,projects14C3.Count);
        Assert.False(Assert.Single(projects14C3,p=>!p.SuefRiverBank.HasValue).IsActivated);
        Assert.True(Assert.Single(projects14C3,p=>p.SuefRiverBank==bankA14C3).IsActivated);
        Assert.True(Assert.Single(projects14C3,p=>p.SuefRiverBank==bankB14C3).IsActivated);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            riverSession14C3.Current.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Empty(riverPlayer14C3.Snapshot().PendingGroundFunding);
        Assert.Empty(riverPlayer14C3.Snapshot().PendingGroundWork);
        var mapRiver14D=riverPlayer14C3.Map(long.MaxValue);
        var edgeAssets14D=mapRiver14D.EdgeAssets.Where(a=>a.Edge==edge14C3).ToArray();
        Assert.Equal(3,edgeAssets14D.Length);
        Assert.Equal(new ulong?[]{null,Math.Min(bankA14C3.Value,bankB14C3.Value),Math.Max(bankA14C3.Value,bankB14C3.Value)},
            edgeAssets14D.Select(a=>a.RiverBank?.Value).ToArray());
        Assert.Equal(SuefInfrastructurePhase.Funded,Assert.Single(edgeAssets14D,a=>!a.RiverBank.HasValue).Phase);
        foreach(var bank14D in new[]{bankA14C3,bankB14C3})
        {
            var asset14D=Assert.Single(edgeAssets14D,a=>a.RiverBank==bank14D);
            Assert.Equal(Id(bank14D),asset14D.PortLand!.Value);
            Assert.Equal(SuefInfrastructurePhase.Active,asset14D.Phase);
            Assert.Contains(asset14D.From,preparedWorld.PhysicalGeometry.GetCell(bank14D).BoundaryVertexIds);
            Assert.Contains(asset14D.To,preparedWorld.PhysicalGeometry.GetCell(bank14D).BoundaryVertexIds);
        }
        Assert.Empty(mapRiver14D.Rivers); // display cutoff never hides built port
        var coastMap14D=coastPlayer14C2.Map(long.MaxValue);
        Assert.Equal(Id(coast14C2.Node),Assert.Single(coastMap14D.EdgeAssets).PortLand!.Value);
        // Redact one bank from the accepted projection: no asset may leak
        // the hidden neighbor, even if an own project row still exists.
        var redacted14D=riverPlayer14C3.Snapshot();
        redacted14D=redacted14D with {Tiles=Array.AsReadOnly(redacted14D.Tiles.Where(n=>n.Tile!=Id(bankB14C3)).ToArray())};
        Assert.Empty(new SuefPlayerCartography(preparedWorld).Project(redacted14D,1L).EdgeAssets);
        Console.WriteLine("LAB14D native_geometry=true bank_scope=true cutoff_independent=true fog_safe=true");
        Console.WriteLine("LAB14C3 bank_identity=true independent_ground=true same_turn=true cancel=true exact_debit=true");

        // LAB10G-C: established seed-stable mineral field on actual final
        // SUEF polygons. Submerged geology is retained but cannot produce.
        var minerals10GC=new SuefMineralProduction(preparedWorld,1_250_000UL);
        var allItems10GC=items10GB.Concat(FoundationMineralCommodityCatalog.Commodities).ToArray();
        var mineralPrimary10GC=new SuefPrimaryProduction(preparedWorld,primary10GB.References,
            cropItems10GB,wood10GB,stone10GB,minerals10GC);
        var mineralProvider10GC=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,primaryProduction:mineralPrimary10GC);
        var demand10GC=new FoundationActivityCommodityDemandPolicy(allItems10GC,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>allItems10GC.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,1_000_000UL))));
        var cargo10GC=new FoundationCommodityCargoConversionPolicy("suef-mineral-fixture",
            allItems10GC.Select(i=>new FoundationCommodityCargoConversion(i,1_000_000UL)));
        var settlement10GC=new FoundationAuthoritativeEconomicSettlementPolicy(demand10GC,cargo10GC,tax09Q);
        var cycle10GC=cyclePolicy09Q with { Cargo=cargo10GC };
        var deposit10GC=(from cell in topology.Cells where Land(cell.Id)
            from mineral in FoundationMineralCommodityCatalog.Minerals
            where minerals10GC.Quote(Id(cell.Id),mineral).WholeTurnOutput>0UL
            select (Node:cell.Id,Mineral:mineral)).First();
        var submerged10GC=(from cell in topology.Cells where !Land(cell.Id)
            from mineral in FoundationMineralCommodityCatalog.Minerals
            where minerals10GC.Geological(Id(cell.Id),mineral).AreaPico>0L
            select (Node:cell.Id,Mineral:mineral)).First();
        Assert.Equal(default(FoundationMineralTilePotential),
            minerals10GC.Terrestrial(Id(submerged10GC.Node),submerged10GC.Mineral));
        Assert.Equal(0UL,minerals10GC.Quote(Id(submerged10GC.Node),submerged10GC.Mineral).WholeTurnOutput);
        var absent10GC=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&
            minerals10GC.Terrestrial(Id(c),deposit10GC.Mineral).AreaPico==0L);
        Assert.Equal(0UL,minerals10GC.Quote(Id(absent10GC),deposit10GC.Mineral).WholeTurnOutput);
        var oreItem10GC=FoundationMineralCommodityCatalog.CommodityFor(deposit10GC.Mineral);
        var grade10GC=minerals10GC.Terrestrial(Id(deposit10GC.Node),deposit10GC.Mineral).PeakGradeMicro;
        ulong natural10GC=checked((ulong)((UInt128)1_250_000UL*(uint)grade10GC/FoundationPlanetaryMineralField.Scale));
        ulong expected10GC=FoundationTechnicalProductionCatalog.For(oreItem10GC).Output(natural10GC,0UL);
        Assert.Equal(expected10GC,minerals10GC.Quote(Id(deposit10GC.Node),deposit10GC.Mineral).WholeTurnOutput);
        var region10GC=boards.First(p=>p.Value.Contains(deposit10GC.Node)).Key;
        var absentRegion10GC=boards.First(p=>p.Value.Contains(absent10GC)).Key;
        var mineralRoster10GC=new PhysicalWorkerRuntimeState(new[]{
            new PhysicalWorkerRuntimeRecord(first09L,founderOwner,region10GC,oreItem10GC,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(deposit10GC.Node),PhysicalWorkerOccupation.Mining),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(2UL),otherOwner09L,absentRegion10GC,oreItem10GC,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(absent10GC),PhysicalWorkerOccupation.Mining)},true,true);
        var mineralGenesis10GC=SuefGenesisExploration.Create(preparedWorld,roster09L,mineralRoster10GC);
        Assert.Throws<InvalidOperationException>(()=>mineralPrimary10GC.Require(mineralGenesis10GC.Current,demand10GB));
        Assert.Throws<ArgumentException>(()=>mineralPrimary10GC.Quote(Id(deposit10GC.Node),PhysicalWorkerOccupation.Agriculture,oreItem10GC));
        var mineralSession10GC=new SuefConsecutiveEconomicSession(mineralGenesis10GC,speed10GB,
            mineralProvider10GC,settlement10GC,cycle10GC);
        var mineralClose10GC=mineralSession10GC.Advance(Array.Empty<SuefFounderStep>());
        var mineralLot10GC=Assert.Single(mineralClose10GC.Witness.Supply);
        var noFoodA1=mineralClose10GC.ReadNutrition(1_000_000UL,11UL,25UL);
        Assert.All(noFoodA1.Intake,r=>Assert.Equal(0UL,r.ConsumedMicro));
        Assert.All(noFoodA1.Records,r=>Assert.True(r.EfficiencyMicro.IsZero));
        Assert.Equal(founderOwner,mineralLot10GC.Owner);
        Assert.Equal(oreItem10GC,mineralLot10GC.Commodity);
        Assert.Equal(expected10GC,mineralLot10GC.CapacityMicroPerTurn);
        Assert.Equal(2_000_000UL,mineralClose10GC.Witness.Timeline.Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
        Assert.Contains(mineralClose10GC.Witness.Demand,d=>d.Owner==otherOwner09L&&d.Commodity==oreItem10GC);
        using var mineralArchive10GC=new MemoryStream();
        SuefEconomicReplayArchive.Write(mineralArchive10GC,mineralSession10GC);
        var mineralRestored10GC=SuefEconomicReplayArchive.Read(new MemoryStream(mineralArchive10GC.ToArray()),
            preparedWorld,speed10GB,mineralProvider10GC,settlement10GC,cycle10GC);
        Assert.Equal(mineralClose10GC.Hash,genesisHasher.Compute(mineralRestored10GC.Current));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(mineralArchive10GC.ToArray()),
            preparedWorld,speed10GB,provider10GB,settlement10GC,cycle10GC));
        Assert.Equal(mineralSession10GC.Advance(Array.Empty<SuefFounderStep>()).Hash,
            mineralRestored10GC.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10G-C mineral={deposit10GC.Mineral} grade={grade10GC} primitive_output={expected10GC} submerged_excluded=true absent_zero=true replay_equal=true geology_digest={minerals10GC.Digest}");

        // LAB10G-D1: debit and reserve productive capital using the native
        // ledger. Pending projects cannot affect any output or ownership of
        // other pools. Construction/activation is a distinct next gate.
        var fundProvider10GD=new SuefBoundNaturalLogistics(preparedWorld,fundingProvider10D.Policy,
            primaryProduction:mineralPrimary10GC);
        var capitalSession10GD=new SuefConsecutiveEconomicSession(mineralGenesis10GC,speed10GB,
            fundProvider10GD,settlement10GC,cycle10GC);
        var capitalControl10GD=new SuefConsecutiveEconomicSession(mineralGenesis10GC,speed10GB,
            fundProvider10GD,settlement10GC,cycle10GC);
        var target10GD=new FoundationProductiveTarget(Id(deposit10GC.Node),FoundationProductiveActivity.Mining,deposit10GC.Mineral);
        var fund10GD=new SuefProductiveFundingOrder(founderOwner,target10GD,1UL);
        Assert.Throws<InvalidOperationException>(()=>capitalSession10GD.Advance(Array.Empty<SuefFounderStep>(),productiveFunding:new[]{fund10GD}));
        var first10GD=capitalSession10GD.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(first10GD.Hash,capitalControl10GD.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Assert.True(first10GD.State.Treasury.Get(founderOwner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(1UL));
        Assert.Throws<InvalidOperationException>(()=>capitalSession10GD.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{fund10GD,fund10GD}));
        Assert.Throws<InvalidOperationException>(()=>capitalSession10GD.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{fund10GD with { Investor=otherOwner09L,Target=new(Id(absent10GC),FoundationProductiveActivity.Mining,deposit10GC.Mineral) }}));
        Assert.Same(first10GD.State,capitalSession10GD.Current);
        var pending10GD=capitalSession10GD.Advance(Array.Empty<SuefFounderStep>(),productiveFunding:new[]{fund10GD});
        var free10GD=capitalControl10GD.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(free10GD.Witness.Supply.ToArray(),pending10GD.Witness.Supply.ToArray());
        Assert.Equal(free10GD.Witness.Accounts.ToArray(),pending10GD.Witness.Accounts.ToArray());
        Assert.Equal(free10GD.State.Treasury.Get(founderOwner).CashScaled-GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            pending10GD.State.Treasury.Get(founderOwner).CashScaled);
        var reading10GD=pending10GD.State.ProductiveInfrastructure.Read(target10GD);
        Assert.Equal(1UL,reading10GD.PendingCapitalMoneyMicro);
        Assert.Equal(0UL,reading10GD.ActivatedCapitalMoneyMicro);
        Assert.Equal(founderOwner,reading10GD.ReservedOwner!.Value);
        Assert.Equal(0UL,pending10GD.State.ProductiveInfrastructure.Read(new(Id(deposit10GC.Node),FoundationProductiveActivity.Mining)).PendingCapitalMoneyMicro);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefProductiveConstructionFormatVersion,pending10GD.Hash.FormatVersion);
        using var capitalArchive10GD=new MemoryStream();
        SuefEconomicReplayArchive.Write(capitalArchive10GD,capitalSession10GD);
        var capitalRestored10GD=SuefEconomicReplayArchive.Read(new MemoryStream(capitalArchive10GD.ToArray()),
            preparedWorld,speed10GB,fundProvider10GD,settlement10GC,cycle10GC);
        Assert.Equal(pending10GD.Hash,genesisHasher.Compute(capitalRestored10GD.Current));
        Assert.Equal(capitalSession10GD.Advance(Array.Empty<SuefFounderStep>()).Hash,
            capitalRestored10GD.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine("LAB10G-D1 productive_reservation=true exact_debit=true output_unchanged=true mineral_pool_separate=true replay_equal=true");

        // LAB10G-D2: one typed project, exact half-turn labor at the node,
        // residual production at opening quote, next-turn owner benefit.
        var buildSession10GD2=new SuefConsecutiveEconomicSession(mineralGenesis10GC,speed10GB,
            fundProvider10GD,settlement10GC,cycle10GC);
        buildSession10GD2.Advance(Array.Empty<SuefFounderStep>());
        var beforeBuild10GD2=buildSession10GD2.Advance(Array.Empty<SuefFounderStep>(),productiveFunding:new[]{fund10GD});
        var project10GD2=Assert.Single(beforeBuild10GD2.State.ProductiveInfrastructure.Projects);
        Assert.Equal(500_000UL,project10GD2.RequiredWorkMicro);
        var assign10GD2=new FoundationProductiveWorkerAssignment(first09L,project10GD2.Id);
        Assert.Throws<ArgumentException>(()=>buildSession10GD2.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)},productiveConstruction:new[]{assign10GD2}));
        Assert.Throws<InvalidOperationException>(()=>buildSession10GD2.Advance(Array.Empty<SuefFounderStep>(),
            productiveConstruction:new[]{assign10GD2 with { Worker=new PhysicalWorkerId(2UL) }}));
        Assert.Same(beforeBuild10GD2.State,buildSession10GD2.Current);
        var built10GD2=buildSession10GD2.Advance(Array.Empty<SuefFounderStep>(),productiveConstruction:new[]{assign10GD2});
        var completed10GD2=Assert.Single(built10GD2.State.ProductiveInfrastructure.Projects);
        Assert.True(completed10GD2.IsActivated);
        Assert.Equal(completed10GD2.RequiredWorkMicro,completed10GD2.CompletedWorkMicro);
        var labor10GD2=Assert.Single(built10GD2.Witness.Timeline,s=>s.ProductiveProjectId.HasValue);
        Assert.Equal(500_000U,labor10GD2.DurationMicro);
        Assert.Equal(500_000U,Assert.Single(built10GD2.Witness.Timeline,s=>s.Worker==first09L&&s.Activity==PhysicalWorkerActivity.Producing).DurationMicro);
        Assert.Equal(expected10GC/2UL,Assert.Single(built10GD2.Witness.Supply).CapacityMicroPerTurn);
        Assert.Equal(beforeBuild10GD2.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled,
            built10GD2.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(0UL,built10GD2.State.ProductiveInfrastructure.Read(target10GD).PendingCapitalMoneyMicro);
        Assert.Equal(1UL,built10GD2.State.ProductiveInfrastructure.Read(target10GD).ActivatedCapitalMoneyMicro);
        var enhanced10GD2=FoundationTechnicalProductionCatalog.For(oreItem10GC).Output(natural10GC,1UL);
        Assert.True(enhanced10GD2>expected10GC);
        Assert.Equal(expected10GC,mineralPrimary10GC.QuoteWithCapital(built10GD2.State,otherOwner09L,
            Id(deposit10GC.Node),PhysicalWorkerOccupation.Mining,oreItem10GC).WholeTurnOutput);
        Assert.Equal(mineralPrimary10GC.Quote(Id(deposit10GC.Node),PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput,
            mineralPrimary10GC.QuoteWithCapital(built10GD2.State,founderOwner,Id(deposit10GC.Node),
                PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput);
        Assert.Throws<InvalidOperationException>(()=>buildSession10GD2.Advance(Array.Empty<SuefFounderStep>(),productiveConstruction:new[]{assign10GD2}));
        var benefited10GD2=buildSession10GD2.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(enhanced10GD2,Assert.Single(benefited10GD2.Witness.Supply).CapacityMicroPerTurn);
        using var buildArchive10GD2=new MemoryStream();
        SuefEconomicReplayArchive.Write(buildArchive10GD2,buildSession10GD2);
        var buildRestored10GD2=SuefEconomicReplayArchive.Read(new MemoryStream(buildArchive10GD2.ToArray()),
            preparedWorld,speed10GB,fundProvider10GD,settlement10GC,cycle10GC);
        Assert.Equal(benefited10GD2.Hash,genesisHasher.Compute(buildRestored10GD2.Current));
        Assert.Equal(buildSession10GD2.Advance(Array.Empty<SuefFounderStep>()).Hash,
            buildRestored10GD2.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10G-D2 productive_work={labor10GD2.DurationMicro} residual={expected10GC/2UL} next_output={enhanced10GD2} owner_only=true no_second_debit=true replay_equal=true");

        // LAB10G-E: actual local reassignment changes both output commodity
        // and demand profile without changing identity, position or knowledge.
        var occupationDemand10GE=new FoundationActivityCommodityDemandPolicy(items10GB,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>items10GB.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,p==FoundationPhysicalDemandProfile.ForestryProduction?2_000_000UL:1_000_000UL))));
        var occupationSettlement10GE=new FoundationAuthoritativeEconomicSettlementPolicy(occupationDemand10GE,cargo10GB,tax09Q);
        var occupationSession10GE=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            provider10GB,occupationSettlement10GE,cycle10GB);
        var toWood10GE=new SuefLocalOccupationOrder(founderOwner,first09L,Id(source10GB),PhysicalWorkerOccupation.Forestry,wood10GB);
        Assert.Throws<ArgumentException>(()=>occupationSession10GE.Advance(new[]{move10GB},occupationOrders:new[]{toWood10GE}));
        Assert.Throws<ArgumentException>(()=>occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),
            occupationOrders:new[]{toWood10GE,toWood10GE}));
        Assert.Throws<ArgumentException>(()=>occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),
            occupationOrders:new[]{toWood10GE with { Owner=otherOwner09L }}));
        Assert.Throws<ArgumentException>(()=>occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),
            occupationOrders:new[]{toWood10GE with { Node=Id(target10GB) }}));
        Assert.Throws<ArgumentException>(()=>occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),
            occupationOrders:new[]{toWood10GE with { Commodity=maize10GB }}));
        Assert.Equal(0UL,occupationSession10GE.Current.Revision);
        var changed10GE=occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toWood10GE});
        var newWorker10GE=Assert.Single(changed10GE.State.Workers.Workers,w=>w.Id==first09L);
        Assert.Equal(PhysicalWorkerOccupation.Forestry,newWorker10GE.Occupation);
        Assert.Equal(wood10GB,newWorker10GE.Commodity);
        Assert.Equal(Id(source10GB),newWorker10GE.TacticalTileId);
        Assert.Equal(1UL,newWorker10GE.OutputMicroPerTurn);
        Assert.Equal(900_000U,newWorker10GE.DemandMultiplierMicro);
        Assert.DoesNotContain(changed10GE.Witness.Supply,l=>l.Commodity==maize10GB);
        Assert.Equal(primary10GB.Quote(Id(source10GB),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput,
            Assert.Single(changed10GE.Witness.Supply,l=>l.Owner==founderOwner&&l.Commodity==wood10GB).CapacityMicroPerTurn);
        Assert.All(changed10GE.Witness.Demand.Where(d=>d.Owner==founderOwner),d=>Assert.Equal(2_700_000UL,d.DemandMicro));
        Assert.Equal(3_000_000UL,changed10GE.Witness.Timeline.Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
        Assert.Equal(primaryGenesis10GB.Current.SuefExploration!.KnownByOwner(founderOwner).ToArray(),
            changed10GE.State.SuefExploration!.KnownByOwner(founderOwner).ToArray());
        Assert.Throws<ArgumentException>(()=>occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toWood10GE}));
        Assert.Same(changed10GE.State,occupationSession10GE.Current);
        var toCrop10GE=toWood10GE with { Occupation=PhysicalWorkerOccupation.Agriculture,Commodity=maize10GB };
        var restoredCrop10GE=occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toCrop10GE});
        Assert.Equal(CropAt10GB(source10GB),Assert.Single(restoredCrop10GE.Witness.Supply,l=>l.Commodity==maize10GB).CapacityMicroPerTurn);
        Assert.All(restoredCrop10GE.Witness.Demand.Where(d=>d.Owner==founderOwner),d=>Assert.Equal(1_800_000UL,d.DemandMicro));
        using var occupationArchive10GE=new MemoryStream();
        SuefEconomicReplayArchive.Write(occupationArchive10GE,occupationSession10GE);
        var occupationRestored10GE=SuefEconomicReplayArchive.Read(new MemoryStream(occupationArchive10GE.ToArray()),
            preparedWorld,speed10GB,provider10GB,occupationSettlement10GE,cycle10GB);
        Assert.Equal(restoredCrop10GE.Hash,genesisHasher.Compute(occupationRestored10GE.Current));
        Assert.Equal(occupationSession10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toWood10GE}).Hash,
            occupationRestored10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toWood10GE}).Hash);

        // A worker cannot be ordered to extract an absent mineral; a change
        // of commodity within Mining selects the distinct stone/ore pools.
        var mineralSwitch10GE=new SuefConsecutiveEconomicSession(mineralGenesis10GC,speed10GB,
            fundProvider10GD,settlement10GC,cycle10GC);
        var toStone10GE=new SuefLocalOccupationOrder(founderOwner,first09L,Id(deposit10GC.Node),PhysicalWorkerOccupation.Mining,stone10GB);
        var stoneClose10GE=mineralSwitch10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toStone10GE});
        Assert.Equal(stone10GB,Assert.Single(stoneClose10GE.Witness.Supply).Commodity);
        var backToOre10GE=toStone10GE with { Commodity=oreItem10GC };
        var oreClose10GE=mineralSwitch10GE.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{backToOre10GE});
        Assert.Equal(expected10GC,Assert.Single(oreClose10GE.Witness.Supply).CapacityMicroPerTurn);
        Console.WriteLine("LAB10G-E local_occupation=true commodity_switch=true demand_profile=true exact_presence=true replay_equal=true");

        // LAB10G-F1: opt-in bounded idle allocation, explicit orders take
        // precedence, no additional clearing and exact policy-bound replay.
        var idleRoster10GF=new PhysicalWorkerRuntimeState(primaryRoster10GB.Workers.Select(w=>w.Id==first09L
            ? w.WithTacticalLocationAndActivity(w.TacticalTileId!.Value,w.CellId,PhysicalWorkerActivity.Other):w),true,true);
        var idleGenesis10GF=SuefGenesisExploration.Create(preparedWorld,roster09L,idleRoster10GF);
        var autoProvider10GF=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true);
        var auto10GF=new SuefConsecutiveEconomicSession(idleGenesis10GF,speed10GB,
            autoProvider10GF,settlement10GB,cycle10GB);
        var expectedOrder10GF=Assert.Single(SuefIdleLocalAllocation.Plan(idleGenesis10GF.Current,
            primary10GB,demand10GB,new HashSet<PhysicalWorkerId>()));
        var autoClose10GF=auto10GF.Advance(Array.Empty<SuefFounderStep>());
        var autoWorker10GF=Assert.Single(autoClose10GF.State.Workers.Workers,w=>w.Id==first09L);
        Assert.Equal(PhysicalWorkerActivity.Producing,autoWorker10GF.Activity);
        Assert.Equal(expectedOrder10GF.Commodity,autoWorker10GF.Commodity);
        Assert.Equal(expectedOrder10GF.Occupation,autoWorker10GF.Occupation);
        Assert.Equal(Id(source10GB),autoWorker10GF.TacticalTileId);
        Assert.Contains(autoClose10GF.Witness.Supply,l=>l.Owner==founderOwner&&l.Commodity==autoWorker10GF.Commodity);
        Assert.Equal(3_000_000UL,autoClose10GF.Witness.Timeline.Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
        var explicit10GF=new SuefConsecutiveEconomicSession(idleGenesis10GF,speed10GB,
            autoProvider10GF,settlement10GB,cycle10GB);
        var explicitClose10GF=explicit10GF.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toWood10GE});
        Assert.Equal(wood10GB,Assert.Single(explicitClose10GF.State.Workers.Workers,w=>w.Id==first09L).Commodity);
        var manual10GF=new SuefConsecutiveEconomicSession(idleGenesis10GF,speed10GB,provider10GB,settlement10GB,cycle10GB);
        var manualClose10GF=manual10GF.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(manualClose10GF.State.Workers.Workers,w=>w.Id==first09L).Activity);
        Assert.Throws<InvalidOperationException>(()=>SuefIdleLocalAllocation.Plan(idleGenesis10GF.Current,
            primary10GB,occupationDemand10GE,new HashSet<PhysicalWorkerId>()));
        using var autoArchive10GF=new MemoryStream();
        SuefEconomicReplayArchive.Write(autoArchive10GF,auto10GF);
        var autoRestored10GF=SuefEconomicReplayArchive.Read(new MemoryStream(autoArchive10GF.ToArray()),
            preparedWorld,speed10GB,autoProvider10GF,settlement10GB,cycle10GB);
        Assert.Equal(autoClose10GF.Hash,genesisHasher.Compute(autoRestored10GF.Current));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(autoArchive10GF.ToArray()),
            preparedWorld,speed10GB,provider10GB,settlement10GB,cycle10GB));
        Assert.Equal(auto10GF.Advance(Array.Empty<SuefFounderStep>()).Hash,
            autoRestored10GF.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine($"LAB10G-F1 idle_allocated={autoWorker10GF.Commodity.Value} explicit_priority=true exact_presence=true replay_equal=true");

        // LAB10G-F2: explicit trigger, strictly positive net marginal
        // change after removing incumbent supply, no routine active scan.
        var reassessDemand10GF2=new FoundationActivityCommodityDemandPolicy(items10GB,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>items10GB.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,i==wood10GB?100_000_000UL:1_000_000UL))));
        var reassessSettlement10GF2=new FoundationAuthoritativeEconomicSettlementPolicy(reassessDemand10GF2,cargo10GB,tax09Q);
        var reassess10GF2=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            autoProvider10GF,reassessSettlement10GF2,cycle10GB);
        var unchanged10GF2=reassess10GF2.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(maize10GB,Assert.Single(unchanged10GF2.State.Workers.Workers,w=>w.Id==first09L).Commodity);
        var planned10GF2=SuefIdleLocalAllocation.Plan(unchanged10GF2.State,primary10GB,
            reassessDemand10GF2,new HashSet<PhysicalWorkerId>(),true);
        Assert.Equal(wood10GB,Assert.Single(planned10GF2,o=>o.Worker==first09L).Commodity);
        var reallocated10GF2=reassess10GF2.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true);
        Assert.True(reallocated10GF2.Witness.ReassessActive);
        var changedWorker10GF2=Assert.Single(reallocated10GF2.State.Workers.Workers,w=>w.Id==first09L);
        Assert.Equal(wood10GB,changedWorker10GF2.Commodity);
        Assert.Equal(Id(source10GB),changedWorker10GF2.TacticalTileId);
        Assert.Equal(3_000_000UL,reallocated10GF2.Witness.Timeline.Aggregate(0UL,(sum,s)=>sum+s.DurationMicro));
        Assert.DoesNotContain(reallocated10GF2.Witness.Supply,l=>l.Commodity==maize10GB);
        var stable10GF2=reassess10GF2.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true);
        Assert.Equal(wood10GB,Assert.Single(stable10GF2.State.Workers.Workers,w=>w.Id==first09L).Commodity);
        var explicitHold10GF2=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            autoProvider10GF,reassessSettlement10GF2,cycle10GB);
        var stop10GF2=new SuefLocalActivityOrder(founderOwner,first09L,Id(source10GB),PhysicalWorkerActivity.Other);
        var stopped10GF2=explicitHold10GF2.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{stop10GF2},reassessActive:true);
        Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(stopped10GF2.State.Workers.Workers,w=>w.Id==first09L).Activity);
        var disabled10GF2=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            provider10GB,reassessSettlement10GF2,cycle10GB);
        Assert.Throws<InvalidOperationException>(()=>disabled10GF2.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true));
        using var reassessArchive10GF2=new MemoryStream();
        SuefEconomicReplayArchive.Write(reassessArchive10GF2,reassess10GF2);
        var reassessRestored10GF2=SuefEconomicReplayArchive.Read(new MemoryStream(reassessArchive10GF2.ToArray()),
            preparedWorld,speed10GB,autoProvider10GF,reassessSettlement10GF2,cycle10GB);
        Assert.Equal(stable10GF2.Hash,genesisHasher.Compute(reassessRestored10GF2.Current));
        Assert.Equal(reassess10GF2.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true).Hash,
            reassessRestored10GF2.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true).Hash);
        Console.WriteLine("LAB10G-F2 active_reallocation=true explicit_trigger=true opportunity_cost=true manual_priority=true replay_equal=true");

        // LAB10G-F3: derive sparse local triggers from accepted events,
        // not from reservation, caller-provided dirty nodes or routine turns.
        Assert.Empty(SuefLocalEconomicEvents.AffectedNodes(beforeBuild10GD2));
        Assert.Equal(new[]{Id(deposit10GC.Node)},SuefLocalEconomicEvents.AffectedNodes(built10GD2));
        Assert.Empty(SuefLocalEconomicEvents.AffectedNodes(benefited10GD2));
        Assert.Equal(new[]{Id(source10GB),Id(target10GB)}.OrderBy(n=>n.FineStrategicCellId.Value).ToArray(),
            SuefLocalEconomicEvents.AffectedNodes(moved10GB));
        Assert.Empty(SuefIdleLocalAllocation.Plan(unchanged10GF2.State,primary10GB,reassessDemand10GF2,
            new HashSet<PhysicalWorkerId>(),affectedNodes:new HashSet<PhysicalTacticalTileId>{Id(target10GB)}));
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticLocalEvents:true));
        var eventProvider10GF3=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true);
        var eventSession10GF3=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            eventProvider10GF3,reassessSettlement10GF2,cycle10GB);
        var otherMove10GF3=move10GB with { Worker=new PhysicalWorkerId(2UL),Owner=otherOwner09L };
        var arrived10GF3=eventSession10GF3.Advance(new[]{otherMove10GF3});
        Assert.Empty(arrived10GF3.Witness.LocalEventNodes);
        Assert.Equal(maize10GB,Assert.Single(arrived10GF3.State.Workers.Workers,w=>w.Id==first09L).Commodity);
        var triggered10GF3=eventSession10GF3.Advance(Array.Empty<SuefFounderStep>());
        Assert.False(triggered10GF3.Witness.ReassessActive);
        Assert.Equal(new[]{Id(source10GB),Id(target10GB)}.OrderBy(n=>n.FineStrategicCellId.Value).ToArray(),
            triggered10GF3.Witness.LocalEventNodes.ToArray());
        Assert.Equal(wood10GB,Assert.Single(triggered10GF3.State.Workers.Workers,w=>w.Id==first09L).Commodity);
        var quiet10GF3=eventSession10GF3.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(quiet10GF3.Witness.LocalEventNodes);
        Assert.Equal(wood10GB,Assert.Single(quiet10GF3.State.Workers.Workers,w=>w.Id==first09L).Commodity);
        using var eventArchive10GF3=new MemoryStream();
        SuefEconomicReplayArchive.Write(eventArchive10GF3,eventSession10GF3);
        var eventRestored10GF3=SuefEconomicReplayArchive.Read(new MemoryStream(eventArchive10GF3.ToArray()),
            preparedWorld,speed10GB,eventProvider10GF3,reassessSettlement10GF2,cycle10GB);
        Assert.Equal(quiet10GF3.Hash,genesisHasher.Compute(eventRestored10GF3.Current));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(eventArchive10GF3.ToArray()),
            preparedWorld,speed10GB,autoProvider10GF,reassessSettlement10GF2,cycle10GB));
        Assert.Equal(eventSession10GF3.Advance(Array.Empty<SuefFounderStep>()).Hash,
            eventRestored10GF3.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine("LAB10G-F3 local_events=true activation_only=true arrival_scope=true quiet_turn=true replay_equal=true");

        // LAB10H-A: commercial sight belongs to the seller, not the buyer,
        // service owner or route candidate. It expires at the next close.
        var sightSession10H=new SuefConsecutiveEconomicSession(initial10C,speed10C,provider09P,settlement09Q,cyclePolicy09Q);
        var initialSight10H=sightSession10H.VisibilityFor(founderOwner);
        Assert.Empty(initialSight10H.CommercialVisible);
        Assert.Equal(initialSight10H.UnitVisible.ToArray(),initialSight10H.Visible.ToArray());
        var seen10H=sightSession10H.Advance(Array.Empty<SuefFounderStep>());
        Assert.NotEmpty(seen10H.Economic.Result.Market.Sales);
        var sight10H=sightSession10H.VisibilityFor(founderOwner);
        Assert.NotEmpty(sight10H.CommercialVisible);
        Assert.Same(sight10H,sightSession10H.VisibilityFor(founderOwner));
        Assert.Empty(sightSession10H.VisibilityFor(otherOwner09L).CommercialVisible);
        Assert.All(seen10H.Economic.Result.Market.Sales.Where(s=>s.Seller==founderOwner),s=>
        {
            Assert.Contains(s.Source,sight10H.CommercialVisible);
            Assert.Contains(s.Destination,sight10H.CommercialVisible);
        });
        var paused10H=sightSession10H.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{stop10GA});
        Assert.Empty(paused10H.Economic.Result.Market.Sales);
        var expired10H=sightSession10H.VisibilityFor(founderOwner);
        Assert.Empty(expired10H.CommercialVisible);
        Assert.Equal(expired10H.UnitVisible.ToArray(),expired10H.Visible.ToArray());
        Assert.Equal(sight10H.KnownByScouts.ToArray(),expired10H.KnownByScouts.ToArray());
        Assert.Equal(seen10H.State.SuefExploration!.KnownByOwner(founderOwner).ToArray(),expired10H.KnownByScouts.ToArray());

        // The previously verified paid river crossing has actual foreign
        // seller cargo and a separate infrastructure owner. Project all
        // real physical route positions, including incident river banks.
        var riverSight10H=SuefVisibilitySnapshot.Build(paidBuild10F.State,preparedWorld,paidBuild10F);
        var foreignSales10H=paidBuild10F.Economic.Result.Market.Sales.Where(s=>s.Seller==otherOwner09L).ToArray();
        Assert.Contains(foreignSales10H,s=>s.Route.Links.Any(l=>l.A.Kind==FoundationMixedLocationKind.RiverEdge ||
            l.B.Kind==FoundationMixedLocationKind.RiverEdge));
        foreach(var civ10H in roster09L.Civilizations)
        {
            var expected10H=new HashSet<PhysicalTacticalTileId>();
            foreach(var sale10H in paidBuild10F.Economic.Result.Market.Sales.Where(s=>s.Seller==civ10H))
            {
                expected10H.Add(sale10H.Source); expected10H.Add(sale10H.Destination);
                foreach(var location10H in sale10H.Route.Links.SelectMany(l=>new[]{l.A,l.B}))
                    if(location10H.Kind==FoundationMixedLocationKind.RiverEdge)
                        foreach(var bank10H in topology.Edges[checked((int)location10H.Ordinal-1)].IncidentCellIds)
                            expected10H.Add(Id(bank10H));
                    else expected10H.Add(Id(new StrategicCellId(location10H.Ordinal)));
            }
            var actual10H=riverSight10H.For(civ10H);
            Assert.Equal(expected10H.OrderBy(n=>n.FineStrategicCellId.Value).ToArray(),actual10H.CommercialVisible.ToArray());
            Assert.Equal(actual10H.UnitVisible.Concat(actual10H.CommercialVisible).Distinct()
                .OrderBy(n=>n.FineStrategicCellId.Value).ToArray(),actual10H.Visible.ToArray());
        }
        // REC-E2: use already accepted mixed routes; no new world or close.
        var tradeCartographyE2=new SuefPlayerCartography(preparedWorld);
        foreach(var ownerE2 in roster09L.Civilizations)
        {
            var disclosedE2=riverSight10H.For(ownerE2).Visible.Select(t=>t.FineStrategicCellId).ToHashSet();
            var actualE2=tradeCartographyE2.ReadTradeSegments(ownerE2,disclosedE2,paidBuild10F);
            var expectedE2=new Dictionary<(FoundationMixedLocation,FoundationMixedLocation,FoundationMixedFreightLinkKind),System.Numerics.BigInteger>();
            foreach(var sale in paidBuild10F.Economic.Result.Market.Sales.Where(s=>s.Seller==ownerE2&&s.GoodsMicro>0UL))
            {
                var cargo=paidBuild10F.Economic.Policy.Cargo.CargoMicro(sale.Commodity,sale.GoodsMicro);
                if(cargo==0UL) continue;
                foreach(var routeLinkE2 in sale.Route.Links)
                {
                    bool ordered=(byte)routeLinkE2.A.Kind<(byte)routeLinkE2.B.Kind || (routeLinkE2.A.Kind==routeLinkE2.B.Kind&&routeLinkE2.A.Ordinal<routeLinkE2.B.Ordinal);
                    var key=ordered?(routeLinkE2.A,routeLinkE2.B,routeLinkE2.Kind):(routeLinkE2.B,routeLinkE2.A,routeLinkE2.Kind);
                    expectedE2[key]=expectedE2.GetValueOrDefault(key)+cargo;
                }
            }
            Assert.Equal(expectedE2.Count,actualE2.Count);
            Assert.All(actualE2,s=>{
                Assert.Equal(expectedE2[(s.A.Location,s.B.Location,s.Kind)],s.CargoMicro);
                foreach(var point in new[]{s.A,s.B})
                    if(point.Location.Kind==FoundationMixedLocationKind.RiverEdge)
                    {
                        Assert.Null(point.Tile);
                        Assert.NotNull(point.From); Assert.NotNull(point.To);
                        var ends=topology.Edges[checked((int)point.Location.Ordinal-1)].IncidentCellIds;
                        Assert.All(ends,id=>Assert.Contains(id,disclosedE2));
                        var shared=preparedWorld.PhysicalGeometry.GetCell(ends[0]).BoundaryVertexIds
                            .Intersect(preparedWorld.PhysicalGeometry.GetCell(ends[1]).BoundaryVertexIds)
                            .OrderBy(v=>v.Value).ToArray();
                        Assert.Equal(shared[0],point.From!.Value);
                        Assert.Equal(shared[1],point.To!.Value);
                    }
                    else Assert.Contains(point.Tile!.Value.FineStrategicCellId,disclosedE2);
            });
            Assert.Empty(tradeCartographyE2.ReadTradeSegments(ownerE2,new HashSet<StrategicCellId>(),paidBuild10F));
            Assert.Empty(tradeCartographyE2.ReadTradeSegments(ownerE2,disclosedE2,null));
        }
        Assert.Empty(tradeCartographyE2.ReadTradeSegments(founderOwner,
            expired10H.Visible.Select(t=>t.FineStrategicCellId).ToHashSet(),paused10H));
        Console.WriteLine("RECE2 accepted_links=true owner_only=true cargo=true river_geometry=true fog=true expiry=true");
        Assert.Throws<InvalidOperationException>(()=>SuefVisibilitySnapshot.Build(paidBuild10F.State,preparedWorld,paidFirst10F));
        using var sightArchive10H=new MemoryStream();
        SuefEconomicReplayArchive.Write(sightArchive10H,sightSession10H);
        var sightRestored10H=SuefEconomicReplayArchive.Read(new MemoryStream(sightArchive10H.ToArray()),
            preparedWorld,speed10C,provider09P,settlement09Q,cyclePolicy09Q);
        Assert.Equal(expired10H.Visible.ToArray(),sightRestored10H.VisibilityFor(founderOwner).Visible.ToArray());
        var renewed10H=sightSession10H.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{resume10GA});
        var renewedReplay10H=sightRestored10H.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{resume10GA});
        Assert.Equal(renewed10H.Hash,renewedReplay10H.Hash);
        Assert.NotEmpty(sightSession10H.VisibilityFor(founderOwner).CommercialVisible);
        Assert.Equal(sightSession10H.VisibilityFor(founderOwner).Visible.ToArray(),
            sightRestored10H.VisibilityFor(founderOwner).Visible.ToArray());
        Console.WriteLine("LAB10H-A seller_sight=true actual_route_footprint=true expiry=true scout_knowledge_unchanged=true replay_equal=true");

        // LAB10G-F4: real settled supplier prices/demand, significant
        // changes and the opening marginal correction; no market re-solve.
        Assert.False(SuefMarketSignals.Significant(100,1,104,1,500U));
        Assert.True(SuefMarketSignals.Significant(100,1,105,1,500U));
        Assert.True(SuefMarketSignals.Significant(100,1,95,1,500U));
        Assert.False(SuefMarketSignals.Significant(100,2,150,3,500U));
        Assert.True(SuefMarketSignals.Significant(0,1,1,1,500U));
        var marketSeen10GF4=SuefMarketSignals.From(seen10H.Witness.Demand,seen10H.Witness.Supply,seen10H.Witness.Lines);
        var marketPaused10GF4=SuefMarketSignals.From(paused10H.Witness.Demand,paused10H.Witness.Supply,paused10H.Witness.Lines);
        Assert.Empty(marketSeen10GF4.ChangedNodes(marketSeen10GF4,500U));
        Assert.Contains(Id(coast10C),marketPaused10GF4.ChangedNodes(marketSeen10GF4,500U));
        Assert.Contains(Id(coast10C),marketSeen10GF4.ChangedNodes(marketPaused10GF4,500U));
        var marketSale10GF4=seen10H.Witness.Lines.First(l=>l.Seller==founderOwner);
        var marketKey10GF4=(marketSale10GF4.SourceTile,marketSale10GF4.Commodity);
        var sellerRows10GF4=seen10H.Witness.Lines.Where(l=>l.Seller==founderOwner&&
            (l.SourceTile,l.Commodity)==marketKey10GF4).ToArray();
        ulong sold10GF4=sellerRows10GF4.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
        ulong supply10GF4=seen10H.Witness.Supply.Where(s=>(s.Tile,s.Commodity)==marketKey10GF4)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
        ulong demandLocal10GF4=seen10H.Witness.Demand.Where(d=>(d.Tile,d.Commodity)==marketKey10GF4)
            .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro));
        var localPrice10GF4=FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            (System.Numerics.BigInteger)demandLocal10GF4*1_000_000UL*1_000_000UL/supply10GF4);
        var expectedNet10GF4=sellerRows10GF4.Aggregate(System.Numerics.BigInteger.Zero,
            (sum,l)=>sum+l.GrossScaled-l.PhysicalFreightScaled-l.ExternalTollsScaled);
        var anchor10GF4=(System.Numerics.BigInteger)sold10GF4*localPrice10GF4;
        Assert.True(anchor10GF4>0);
        Assert.Equal(expectedNet10GF4/10_000U,marketSeen10GF4.Adjust(founderOwner,marketKey10GF4.SourceTile,
            marketKey10GF4.Commodity,anchor10GF4));
        Assert.Equal(anchor10GF4,marketSeen10GF4.Adjust(otherOwner09L,marketKey10GF4.SourceTile,
            marketKey10GF4.Commodity,anchor10GF4));
        Assert.Throws<ArgumentException>(()=>new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,marketEventThresholdBasisPoints:500U));
        var marketProvider10GF4=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,marketEventThresholdBasisPoints:500U);
        var marketSession10GF4=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            marketProvider10GF4,settlement10GB,cycle10GB);
        var marketFirst10GF4=marketSession10GF4.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(marketFirst10GF4.Witness.MarketEventNodes);
        var marketChanged10GF4=marketSession10GF4.Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{toWood10GE});
        Assert.Contains(Id(source10GB),marketChanged10GF4.Witness.MarketEventNodes);
        var marketNext10GF4=marketSession10GF4.Advance(Array.Empty<SuefFounderStep>());
        Assert.Contains(Id(source10GB),marketNext10GF4.Witness.LocalEventNodes);
        Assert.False(marketNext10GF4.Witness.ReassessActive);
        using var marketArchive10GF4=new MemoryStream();
        SuefEconomicReplayArchive.Write(marketArchive10GF4,marketSession10GF4);
        var marketRestored10GF4=SuefEconomicReplayArchive.Read(new MemoryStream(marketArchive10GF4.ToArray()),
            preparedWorld,speed10GB,marketProvider10GF4,settlement10GB,cycle10GB);
        Assert.Equal(marketNext10GF4.Hash,genesisHasher.Compute(marketRestored10GF4.Current));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(marketArchive10GF4.ToArray()),
            preparedWorld,speed10GB,eventProvider10GF3,settlement10GB,cycle10GB));
        Assert.Equal(marketSession10GF4.Advance(Array.Empty<SuefFounderStep>()).Hash,
            marketRestored10GF4.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine("LAB10G-F4 market_events=true seller_price_anchor=true threshold=true next_turn_scope=true replay_equal=true");

        // LAB10G-F5: actual route footprint changes and completed logistics
        // assets invalidate source nodes independently of a price threshold.
        var remote10GF5=groundBuilt10FB.Economic.Result.Market.Sales.Where(s=>s.Source!=s.Destination).ToArray();
        Assert.NotEmpty(remote10GF5);
        var expectedLost10GF5=remote10GF5.Select(s=>s.Source).Distinct().OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
        Assert.Equal(expectedLost10GF5,SuefLogisticsEconomicEvents.ChangedSources(remote10GF5,Array.Empty<FoundationRiverShadowSale>()));
        Assert.Equal(expectedLost10GF5,SuefLogisticsEconomicEvents.ChangedSources(Array.Empty<FoundationRiverShadowSale>(),remote10GF5));
        Assert.Empty(SuefLogisticsEconomicEvents.ChangedSources(remote10GF5,remote10GF5.Reverse()));
        Assert.Empty(SuefLogisticsEconomicEvents.ChangedSources(remote10GF5,remote10GF5.Select(s=>s with { GoodsMicro=1UL })));
        var changedCorridor10GF5=remote10GF5.Select(s=>s with { Route=s.Route with { Links=Array.Empty<FoundationSpillMixedLink>() }}).ToArray();
        Assert.Equal(expectedLost10GF5,SuefLogisticsEconomicEvents.ChangedSources(remote10GF5,changedCorridor10GF5));
        PhysicalTacticalTileId[] Logistics10GF5(SuefFirstEconomicPublication prior,SuefFirstEconomicPublication next)=>
            SuefLogisticsEconomicEvents.AffectedNodes(preparedWorld,prior,next.State,next.Witness.Timeline,
                next.Economic.Result.Market.Sales,next.Witness.ServiceOrders);
        Assert.Contains(Id(coast10C),Logistics10GF5(coastPending10E,coastComplete10E));
        Assert.Contains(Id(bankA10CB),Logistics10GF5(groundReserved10FB,groundBuilt10FB));
        Assert.Contains(Id(bankB10CB),Logistics10GF5(groundReserved10FB,groundBuilt10FB));
        Assert.Contains(Id(bankB10CB),Logistics10GF5(built10FC,revoke10FC));
        Assert.Empty(groundBuilt10FB.Witness.LogisticsEventNodes); // feature disabled

        var logisticsProvider10GF5=new SuefBoundNaturalLogistics(preparedWorld,fundingProvider10D.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,
            marketEventThresholdBasisPoints:500U);
        var logisticsSession10GF5=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            logisticsProvider10GF5,settlement10GB,cycle10GB);
        var logisticsFirst10GF5=logisticsSession10GF5.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(logisticsFirst10GF5.Witness.LogisticsEventNodes);
        var crossing10GF5=topology.Edges.Single(e=>e.IncidentCellIds.Contains(source10GB)&&e.IncidentCellIds.Contains(target10GB));
        var logisticsOrder10GF5=new SuefEdgeFundingOrder(founderOwner,new PhysicalTacticalEdgeId(topology.Parameters,crossing10GF5.Id),1UL);
        var logisticsPending10GF5=logisticsSession10GF5.Advance(Array.Empty<SuefFounderStep>(),new[]{logisticsOrder10GF5});
        Assert.False(Assert.Single(logisticsPending10GF5.State.Constructions.Projects).IsActivated);
        var logisticsBuilt10GF5=logisticsSession10GF5.Advance(Array.Empty<SuefFounderStep>(),
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)});
        Assert.True(Assert.Single(logisticsBuilt10GF5.State.Constructions.Projects).IsActivated);
        Assert.Contains(Id(source10GB),logisticsBuilt10GF5.Witness.LogisticsEventNodes);
        Assert.Contains(Id(target10GB),logisticsBuilt10GF5.Witness.LogisticsEventNodes);
        var logisticsNext10GF5=logisticsSession10GF5.Advance(Array.Empty<SuefFounderStep>());
        Assert.Contains(Id(source10GB),logisticsNext10GF5.Witness.LocalEventNodes);
        Assert.Contains(Id(target10GB),logisticsNext10GF5.Witness.LocalEventNodes);
        Assert.False(logisticsNext10GF5.Witness.ReassessActive);
        using var logisticsArchive10GF5=new MemoryStream();
        SuefEconomicReplayArchive.Write(logisticsArchive10GF5,logisticsSession10GF5);
        var logisticsRestored10GF5=SuefEconomicReplayArchive.Read(new MemoryStream(logisticsArchive10GF5.ToArray()),
            preparedWorld,speed10GB,logisticsProvider10GF5,settlement10GB,cycle10GB);
        Assert.Equal(logisticsNext10GF5.Hash,genesisHasher.Compute(logisticsRestored10GF5.Current));
        Assert.Equal(logisticsSession10GF5.Advance(Array.Empty<SuefFounderStep>()).Hash,
            logisticsRestored10GF5.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine("LAB10G-F5 corridor_change=true actual_commission=true service_scope=true next_opening=true replay_equal=true");

        // LAB10G-G1: reuse the established economic opportunity comparison
        // with actual accepted own receipts and the legal SUEF crossing.
        var migration10GG=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            provider10GB,settlement10GB,cycle10GB);
        Assert.Throws<InvalidOperationException>(()=>migration10GG.AssessMigration(move10GB,10_000_000UL,0));
        var migrationOpening10GG=migration10GG.Advance(Array.Empty<SuefFounderStep>());
        var migrationBefore10GG=genesisHasher.Compute(migration10GG.Current);
        var migrationAssessment10GG=migration10GG.AssessMigration(move10GB,10_000_000UL,0);
        Assert.Equal(move10GB,migrationAssessment10GG.Step);
        Assert.Equal(500_000UL,migrationAssessment10GG.Estimate.Edge.CrossingTimeMicro);
        Assert.True(migrationAssessment10GG.CashReserveSatisfied);
        Assert.False(migrationAssessment10GG.CompleteItemEvidence); // own wood price missing
        Assert.True(migrationAssessment10GG.Estimate.SourceUnknownItems>0);
        var migrationQuote10GG=migrationAssessment10GG.Estimate.Quote!;
        Assert.NotNull(migrationQuote10GG);
        Assert.Equal(System.Numerics.BigInteger.Zero,migrationQuote10GG.UpfrontMoneyScaled);
        Assert.Equal(migrationAssessment10GG.Estimate.SourceNet!.Value,migrationQuote10GG.ForgoneNetIncomePerTurnScaled);
        Assert.Equal(migrationAssessment10GG.Estimate.DestinationNet!.Value-migrationAssessment10GG.Estimate.SourceNet.Value,
            migrationQuote10GG.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(migrationQuote10GG.IncrementalNetIncomePerTurnScaled*9_500_000UL-
            migrationQuote10GG.ForgoneNetIncomePerTurnScaled*500_000UL,
            migrationAssessment10GG.Score!.IncrementalMoneyNumerator);
        var shortHorizon10GG=migration10GG.AssessMigration(move10GB,500_000UL,0);
        Assert.Equal(-migrationQuote10GG.ForgoneNetIncomePerTurnScaled*500_000UL,
            shortHorizon10GG.Score!.IncrementalMoneyNumerator);
        Assert.False(migration10GG.AssessMigration(move10GB,10_000_000UL,
            migration10GG.Current.Treasury.Get(founderOwner).CashScaled+1).CashReserveSatisfied);
        Assert.Throws<ArgumentException>(()=>migration10GG.AssessMigration(move10GB with { Owner=otherOwner09L },10_000_000UL,0));
        Assert.Throws<ArgumentException>(()=>migration10GG.AssessMigration(move10GB with { Target=Id(water10GB) },10_000_000UL,0));
        Assert.Throws<ArgumentException>(()=>migration10GG.AssessMigration(move10GB,0UL,0));
        Assert.Equal(migrationBefore10GG,genesisHasher.Compute(migration10GG.Current));
        Assert.Same(migrationOpening10GG.State,migration10GG.Current);
        using var migrationArchive10GG=new MemoryStream();
        SuefEconomicReplayArchive.Write(migrationArchive10GG,migration10GG);
        var migrationRestored10GG=SuefEconomicReplayArchive.Read(new MemoryStream(migrationArchive10GG.ToArray()),
            preparedWorld,speed10GB,provider10GB,settlement10GB,cycle10GB);
        Assert.Equal(migrationAssessment10GG,migrationRestored10GG.AssessMigration(move10GB,10_000_000UL,0));
        Console.WriteLine("LAB10G-G1 migration_evidence=true actual_delay=true opportunity_cost=true cash_reserve=true partial_explicit=true read_only=true replay_equal=true");

        // LAB10G-G2: transfer the same real worker's demand and production
        // between the authorized nodes, preserving the native local price law.
        var marginal10GG2=migration10GG.AssessMarginalMigration(move10GB,10_000_000UL,0);
        var stayRows10GG2=marginal10GG2.Stay.Markets;
        var travelRows10GG2=marginal10GG2.Travel.Markets;
        var arriveRows10GG2=marginal10GG2.Arrive.Markets;
        foreach(var item in items10GB)
        {
            var a=Assert.Single(stayRows10GG2,r=>r.Node==Id(source10GB)&&r.Item==item);
            var b=Assert.Single(arriveRows10GG2,r=>r.Node==Id(source10GB)&&r.Item==item);
            var c=Assert.Single(travelRows10GG2,r=>r.Node==Id(source10GB)&&r.Item==item);
            var d=Assert.Single(stayRows10GG2,r=>r.Node==Id(target10GB)&&r.Item==item);
            var e=Assert.Single(arriveRows10GG2,r=>r.Node==Id(target10GB)&&r.Item==item);
            Assert.Equal(a.DemandMicro,c.DemandMicro);
            Assert.Equal(900_000UL,a.DemandMicro-b.DemandMicro);
            Assert.Equal(900_000UL,e.DemandMicro-d.DemandMicro);
            Assert.Equal(a.DemandMicro+d.DemandMicro,b.DemandMicro+e.DemandMicro);
            Assert.Equal(c.TotalSupplyMicro,b.TotalSupplyMicro);
            Assert.Equal(c.OwnSupplyMicro,b.OwnSupplyMicro);
            Assert.Equal(d.TotalSupplyMicro+(item==maize10GB?CropAt10GB(target10GB):0UL),e.TotalSupplyMicro);
        }
        var travelCrop10GG2=Assert.Single(travelRows10GG2,r=>r.Node==Id(source10GB)&&r.Item==maize10GB);
        Assert.Equal(0UL,travelCrop10GG2.TotalSupplyMicro);
        var localSignals10GG2=SuefMarketSignals.From(migrationOpening10GG.Witness.Demand,
            migrationOpening10GG.Witness.Supply,migrationOpening10GG.Witness.Lines);
        foreach(var scenario in new[]{marginal10GG2.Stay,marginal10GG2.Travel,marginal10GG2.Arrive})
        {
            var expected=scenario.Markets.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>
                sum+localSignals10GG2.Adjust(founderOwner,r.Node,r.Item,
                    FoundationLocalBaseCalendarPlanner.LocalMarginalGross(r.DemandMicro,r.TotalSupplyMicro-r.OwnSupplyMicro,0UL,r.OwnSupplyMicro))*10_000U);
            Assert.Equal(expected,scenario.OwnReceiptProxyScaled);
        }
        Assert.NotNull(marginal10GG2.Score);
        Assert.Equal(marginal10GG2.Stay.OwnReceiptProxyScaled-marginal10GG2.Travel.OwnReceiptProxyScaled,
            marginal10GG2.Score!.Quote.ForgoneNetIncomePerTurnScaled);
        Assert.Equal(marginal10GG2.Arrive.OwnReceiptProxyScaled-marginal10GG2.Stay.OwnReceiptProxyScaled,
            marginal10GG2.Score.Quote.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(marginal10GG2.Score.Quote.IncrementalNetIncomePerTurnScaled*9_500_000UL-
            marginal10GG2.Score.Quote.ForgoneNetIncomePerTurnScaled*500_000UL,
            marginal10GG2.Score.IncrementalMoneyNumerator);
        var marginalReplay10GG2=migrationRestored10GG.AssessMarginalMigration(move10GB,10_000_000UL,0);
        Assert.Equal(marginal10GG2.Score,marginalReplay10GG2.Score);
        Assert.Equal(stayRows10GG2.ToArray(),marginalReplay10GG2.Stay.Markets.ToArray());
        Assert.Equal(arriveRows10GG2.ToArray(),marginalReplay10GG2.Arrive.Markets.ToArray());
        Assert.Throws<ArgumentException>(()=>migration10GG.AssessMarginalMigration(move10GB with { Owner=otherOwner09L },10_000_000UL,0));
        Assert.Equal(migrationBefore10GG,genesisHasher.Compute(migration10GG.Current));
        Console.WriteLine("LAB10G-G2 demand_transfer=true production_transfer=true transit_demand=true local_opportunity=true exact_replay=true");

        // LAB10G-G3: actual terrain yields identify a positive single-worker
        // opportunity, not a hard-coded target or production balance change.
        var roles10GG3=cropItems10GB.Values.Select(i=>(Role:PhysicalWorkerOccupation.Agriculture,Item:i))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:wood10GB))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:stone10GB)).ToArray();
        (PhysicalWorkerOccupation Role,CommodityId Item,ulong Goods) Best10GG3(StrategicCellId cell)=>
            roles10GG3.Select(c=>(c.Role,c.Item,Goods:primary10GB.Quote(Id(cell),c.Role,c.Item).WholeTurnOutput))
                .OrderByDescending(c=>c.Goods).ThenBy(c=>c.Role).ThenBy(c=>c.Item.Value).First();
        var migrationPair10GG3=(from c in topology.Cells where Land(c.Id)
            let a=Best10GG3(c.Id)
            from n in Adjacent(c.Id) where Land(n)
            let b=Best10GG3(n)
            where b.Goods>a.Goods+a.Goods/10UL && a.Goods>0UL &&
                primary10GB.Quote(Id(c.Id),b.Role,b.Item).WholeTurnOutput>0UL &&
                new SuefMovementExplorationCandidate(surface,Id(c.Id)).KnownStepEffort(Id(c.Id),Id(n)).HasValue
            select (Source:c.Id,Target:n,Choice:b)).First();
        var foreignNode10GG3=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&
            c!=migrationPair10GG3.Source&&!Adjacent(migrationPair10GG3.Source).Contains(c)&&
            primary10GB.Quote(Id(c),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput>0UL);
        var regionOwn10GG3=boards.First(p=>p.Value.Contains(migrationPair10GG3.Source)).Key;
        var regionForeign10GG3=boards.First(p=>p.Value.Contains(foreignNode10GG3)).Key;
        var migrationRoster10GG3=new PhysicalWorkerRuntimeState(new[]{
            new PhysicalWorkerRuntimeRecord(first09L,founderOwner,regionOwn10GG3,migrationPair10GG3.Choice.Item,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(migrationPair10GG3.Source),migrationPair10GG3.Choice.Role),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(2UL),otherOwner09L,regionForeign10GG3,wood10GB,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(foreignNode10GG3),PhysicalWorkerOccupation.Forestry)},true,true);
        var migrationGenesis10GG3=SuefGenesisExploration.Create(preparedWorld,roster09L,migrationRoster10GG3);
        // Isolated own agricultural producer, existing G48, explicit H
        // profile and paid-growth planner. Compare its only possible origin
        // against a hand-derived marginal receipt calculation.
        var ownFoodA3=new PhysicalWorkerRuntimeRecord(first09L,founderOwner,region10GB,maize10GB,1UL,
            PhysicalWorkerActivity.Producing,900_000U,Id(source10GB),PhysicalWorkerOccupation.Agriculture);
        var foreignFoodNodeA3=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&c!=source10GB&&
            !Adjacent(source10GB).Contains(c)&&primary10GB.Quote(Id(c),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput>0UL);
        var rosterA3=new PhysicalWorkerRuntimeState(new[]{ownFoodA3,new PhysicalWorkerRuntimeRecord(
            new PhysicalWorkerId(2UL),otherOwner09L,boards.First(p=>p.Value.Contains(foreignFoodNodeA3)).Key,
            wood10GB,1UL,PhysicalWorkerActivity.Producing,900_000U,Id(foreignFoodNodeA3),PhysicalWorkerOccupation.Forestry)},true,true);
        var genesisA3=SuefGenesisExploration.Create(preparedWorld,roster09L,rosterA3,nutritionPolicyA2);
        var providerA3=new SuefBoundNaturalLogistics(preparedWorld,
            provider09P.Policy with { ConstructionMoneyMicroPerWholeWork=1_000_000UL },
            primaryProduction:primary10GB,automaticIdleAllocation:true,purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var sessionA3=new SuefConsecutiveEconomicSession(genesisA3,speed10GB,providerA3,settlement10GB,cycle10GB);
        var openingA3=sessionA3.Advance(Array.Empty<SuefFounderStep>());
        var stateA3=openingA3.State;
        var parentHA3=stateA3.HumanEfficiency!.ReadProductionEfficiency(ownFoodA3,1UL);
        Assert.True(parentHA3.Sign>0);
        var growthA3=sessionA3.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,1);
        Assert.Equal(SuefAiGrowthEvidence.Complete,growthA3.Assessment!.Evidence);
        var nodeA3=Assert.Single(growthA3.Assessment.Nodes);
        var signalA3=SuefMarketSignals.From(openingA3.Witness.Demand,openingA3.Witness.Supply,openingA3.Witness.Lines);
        ulong EffectiveA3(PhysicalWorkerOccupation role,CommodityId item)=>checked((ulong)
            FoundationRootNutritionFixedPoint.ProjectGoods(primary10GB.QuoteWithCapital(stateA3,founderOwner,Id(source10GB),role,item).WholeTurnOutput,
                1_000_000UL,parentHA3));
        ulong supplyA3=EffectiveA3(PhysicalWorkerOccupation.Agriculture,maize10GB);
        System.Numerics.BigInteger AdjustA3(CommodityId item,System.Numerics.BigInteger gross)=>
            signalA3.Adjust(founderOwner,Id(source10GB),item,gross)*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        var demandGainA3=AdjustA3(maize10GB,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(1_900_000UL,0UL,0UL,supplyA3))-
            AdjustA3(maize10GB,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(900_000UL,0UL,0UL,supplyA3));
        var bestGainA3=roles10GG3.Select(choice=>{
            ulong q=choice.Item==maize10GB?supplyA3:0UL;
            return AdjustA3(choice.Item,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(1_900_000UL,q,q,EffectiveA3(choice.Role,choice.Item)));
        }).Append(System.Numerics.BigInteger.Zero).Max();
        Assert.Equal(demandGainA3+bestGainA3,nodeA3.IncrementalReceiptProxyScaled);
        Assert.Equal(nodeA3.IncrementalReceiptProxyScaled,growthA3.Assessment.GrowthQuote!.IncrementalNetIncomePerTurnScaled);
        Assert.Same(stateA3,sessionA3.Current);
        Console.WriteLine("RECA3A production_prior_h=true growth_current_parent_h=true read_only=true");

        // REC-A3B: reuse the isolated H-active opening. The single own
        // producer makes the capital gain and residual loss auditable.
        Assert.NotEqual(new System.Numerics.BigInteger(1_000_000UL),parentHA3);
        ulong capitalMoneyA3B=Math.Min(500_000UL,checked((ulong)(stateA3.Treasury.Get(founderOwner).CashScaled/
            GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)));
        Assert.True(capitalMoneyA3B>0UL);
        var capitalPlanA3B=sessionA3.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,1,
            productiveMoneyMicro:capitalMoneyA3B,maxProductiveChecks:1);
        var capitalCandidateA3B=capitalPlanA3B.ProductiveCandidate;
        Assert.NotNull(capitalCandidateA3B);
        var targetA3B=new FoundationProductiveTarget(Id(source10GB),FoundationProductiveActivity.Agriculture);
        Assert.Equal(targetA3B,capitalCandidateA3B!.Funding.Target);
        Assert.Equal(first09L,capitalCandidateA3B.Builder);
        Assert.Equal(capitalMoneyA3B,capitalCandidateA3B.RequiredWorkMicro);
        var capitalLedgerA3B=stateA3.ProductiveInfrastructure.IsInitialized?stateA3.ProductiveInfrastructure:
            FoundationProductiveInfrastructureRuntimeState.CreateEmpty(primary10GB.CapitalReferences());
        var stockA3B=capitalLedgerA3B.Read(targetA3B);
        ulong technicalA3B=primary10GB.QuoteWithCapital(stateA3,founderOwner,Id(source10GB),
            PhysicalWorkerOccupation.Agriculture,maize10GB).WholeTurnOutput;
        ulong improvedA3B=FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(
            CropAt10GB(source10GB),stockA3B.ActivatedCapitalMoneyMicro+capitalMoneyA3B,stockA3B.ReferenceMoneyMicro);
        ulong GoodsA3B(ulong technical,ulong duration)=>checked((ulong)
            FoundationRootNutritionFixedPoint.ProjectGoods(technical,duration,parentHA3));
        System.Numerics.BigInteger ReceiptA3B(ulong goods)=>AdjustA3(maize10GB,
            FoundationLocalBaseCalendarPlanner.LocalMarginalGross(900_000UL,0UL,0UL,goods));
        var beforeReceiptA3B=ReceiptA3B(GoodsA3B(technicalA3B,1_000_000UL));
        Assert.Equal(ReceiptA3B(GoodsA3B(improvedA3B,1_000_000UL))-beforeReceiptA3B,
            capitalCandidateA3B.Score.Quote.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(beforeReceiptA3B-ReceiptA3B(GoodsA3B(technicalA3B,1_000_000UL-capitalCandidateA3B.RequiredWorkMicro)),
            capitalCandidateA3B.Score.Quote.ForgoneNetIncomePerTurnScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(capitalMoneyA3B),capitalCandidateA3B.Score.Quote.UpfrontMoneyScaled);
        Assert.Same(stateA3,sessionA3.Current);

        // Exact threshold boundary, both zero transitions, unchanged H and
        // no configured threshold. No synthetic world or extra market solve.
        Assert.False(SuefAiGrowthEventGate.MaterialNutritionChange(1_000_000,1_000_000,500U));
        Assert.False(SuefAiGrowthEventGate.MaterialNutritionChange(1_000_000,950_001,500U));
        Assert.True(SuefAiGrowthEventGate.MaterialNutritionChange(1_000_000,950_000,500U));
        Assert.True(SuefAiGrowthEventGate.MaterialNutritionChange(1_000_000,1_050_000,500U));
        Assert.False(SuefAiGrowthEventGate.MaterialNutritionChange(1_000_000,900_000,null));
        Assert.True(SuefAiGrowthEventGate.MaterialNutritionChange(1_000_000,0,null));
        Assert.True(SuefAiGrowthEventGate.MaterialNutritionChange(0,1,null));
        Assert.False(SuefAiGrowthEventGate.MaterialNutritionChange(0,0,null));
        // Real consecutive A2 openings, only continuing own workers.
        bool expectedNutritionA3B=firstA2.State.Workers.Workers.Where(w=>w.Owner==founderOwner).Any(w=>{
            var next=Assert.Single(secondA2.State.Workers.Workers,n=>n.Id==w.Id);
            return SuefAiGrowthEventGate.MaterialNutritionChange(
                ledgerA2.ReadProductionEfficiency(w,1UL),closeLedgerA2.ReadProductionEfficiency(next,2UL),500U);
        });
        var nutritionEventA3B=SuefAiGrowthEventGate.Detect(secondA2.State,firstA2.State,secondA2,
            founderOwner,new SuefPurchasedGrowthPricePolicy(1UL),0,false,nutritionThresholdBasisPoints:500U);
        Assert.Equal(expectedNutritionA3B,nutritionEventA3B.HasFlag(SuefAiGrowthTrigger.NutritionChanged));
        Console.WriteLine("RECA3B productive_prior_h=true residual_h=true exact_debit_quote=true nutrition_event_boundary=true read_only=true");

        // REC-A3C: submit the already audited productive candidate through
        // the ordinary collective close, without forcing it to beat growth.
        var builtA3C=sessionA3.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{capitalCandidateA3B.Funding},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(capitalCandidateA3B.Builder,1UL)});
        var builtProjectA3C=Assert.Single(builtA3C.State.ProductiveInfrastructure.Projects);
        Assert.True(builtProjectA3C.IsActivated);
        Assert.Equal(targetA3B,builtProjectA3C.Target);
        Assert.Equal(capitalCandidateA3B.RequiredWorkMicro,builtProjectA3C.CompletedWorkMicro);
        Assert.Equal(capitalCandidateA3B.Funding,Assert.Single(builtA3C.Witness.ProductiveFunding));
        Assert.Equal(capitalCandidateA3B.Builder,Assert.Single(builtA3C.Witness.ProductiveConstruction).Worker);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(capitalMoneyA3B),
            builtA3C.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        var residualA3C=Assert.Single(builtA3C.Witness.Supply,l=>l.Owner==founderOwner);
        Assert.Equal(maize10GB,residualA3C.Commodity);
        Assert.Equal(GoodsA3B(technicalA3B,1_000_000UL-capitalCandidateA3B.RequiredWorkMicro),
            residualA3C.CapacityMicroPerTurn);
        Console.WriteLine("RECA3C productive_actual_activation=true opening_capital=true residual_prior_h=true exact_debit=true");

        // Actual terrain opportunity with an agricultural origin that can
        // feed its producer. Preserve G3's real geography and bounded search.
        var pairA3C=(from c in topology.Cells where Land(c.Id)
            let a=Best10GG3(c.Id)
            from n in Adjacent(c.Id) where Land(n)
            let b=Best10GG3(n)
            where b.Role==PhysicalWorkerOccupation.Agriculture &&
                b.Goods>a.Goods+a.Goods/10UL && a.Goods>0UL &&
                primary10GB.Quote(Id(c.Id),b.Role,b.Item).WholeTurnOutput>0UL &&
                new SuefMovementExplorationCandidate(surface,Id(c.Id)).KnownStepEffort(Id(c.Id),Id(n)).HasValue
            select (Source:c.Id,Target:n,Choice:b)).First();
        var foreignA3C=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&c!=pairA3C.Source&&
            !Adjacent(pairA3C.Source).Contains(c)&&
            primary10GB.Quote(Id(c),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput>0UL);
        var personA3C=new PhysicalWorkerRuntimeRecord(first09L,founderOwner,
            boards.First(p=>p.Value.Contains(pairA3C.Source)).Key,pairA3C.Choice.Item,1UL,
            PhysicalWorkerActivity.Producing,900_000U,Id(pairA3C.Source),pairA3C.Choice.Role);
        var rosterA3C=new PhysicalWorkerRuntimeState(new[]{personA3C,new PhysicalWorkerRuntimeRecord(
            new PhysicalWorkerId(2UL),otherOwner09L,boards.First(p=>p.Value.Contains(foreignA3C)).Key,
            wood10GB,1UL,PhysicalWorkerActivity.Producing,900_000U,Id(foreignA3C),PhysicalWorkerOccupation.Forestry)},true,true);
        var migrationGenesisA3C=SuefGenesisExploration.Create(preparedWorld,roster09L,rosterA3C,nutritionPolicyA2);
        var migrationProviderA3C=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(ulong.MaxValue));
        var migrationSessionA3C=new SuefConsecutiveEconomicSession(migrationGenesisA3C,
            new SuefPhysicalCalendarPolicy(uint.MaxValue),migrationProviderA3C,settlement10GB,cycle10GB);
        var migrationOpeningA3C=migrationSessionA3C.Advance(Array.Empty<SuefFounderStep>());
        var hA3C=migrationOpeningA3C.State.HumanEfficiency!.ReadProductionEfficiency(personA3C,1UL);
        Assert.True(hA3C.Sign>0);
        Assert.NotEqual(new System.Numerics.BigInteger(1_000_000UL),hA3C);
        var migrationPlanA3C=migrationSessionA3C.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,1,maxMigrationChecks:8);
        var candidateA3C=migrationPlanA3C.MigrationCandidate;
        Assert.NotNull(candidateA3C);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,migrationPlanA3C.Assessment!.Evidence);
        Assert.Equal(candidateA3C!.Step,migrationPlanA3C.SelectedMigration!.Value);
        Assert.Equal(candidateA3C.Score,migrationSessionA3C.AssessMarginalMigration(candidateA3C.Step,ulong.MaxValue,0).Score);
        var arriveA3C=Assert.Single(candidateA3C.Arrive.Markets,m=>m.Node==candidateA3C.Step.Target&&m.Item==personA3C.Commodity);
        var technicalArrivalA3C=primary10GB.QuoteWithCapital(migrationOpeningA3C.State,founderOwner,
            candidateA3C.Step.Target,personA3C.Occupation!.Value,personA3C.Commodity).WholeTurnOutput;
        Assert.Equal(checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(technicalArrivalA3C,1_000_000UL,hA3C)),
            arriveA3C.OwnSupplyMicro);
        Assert.Same(migrationOpeningA3C.State,migrationSessionA3C.Current);
        var migratedA3C=migrationSessionA3C.AdvanceWithAiGrowth(new[]{
            new SuefAiGrowthRequest(founderOwner,ulong.MaxValue,0,1,MaxMigrationChecks:8)},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>());
        Assert.Equal(candidateA3C.Step,Assert.Single(migratedA3C.Publication.Witness.Commands));
        Assert.Equal(candidateA3C.Step.Target,Assert.Single(migratedA3C.Publication.State.Workers.Workers,w=>w.Id==first09L).TacticalTileId);
        Assert.Empty(migratedA3C.Publication.Witness.GrowthOrders);
        Console.WriteLine("RECA3C migration_joint_h=true destination_prior_h=true actual_move=true exclusive_action=true");

        // REC-A5B: basic agricultural migration remains available with
        // the mineral catalog enabled. No ore is forecast at an empty tile.
        // Low diagnostic ore demand isolates the same agricultural choice.
        var demandA5B=new FoundationActivityCommodityDemandPolicy(allItems10GC,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>allItems10GC.Select(i=>
                new FoundationActivityCommodityDemandCoefficient(p,i,
                    FoundationMineralCommodityCatalog.TryGetMineral(i,out _)?1_000UL:1_000_000UL))));
        var settlementA5B=new FoundationAuthoritativeEconomicSettlementPolicy(demandA5B,cargo10GC,tax09Q);
        var providerA5B=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:mineralPrimary10GC,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(ulong.MaxValue));
        var migrationA5B=new SuefConsecutiveEconomicSession(migrationGenesisA3C,
            new SuefPhysicalCalendarPolicy(uint.MaxValue),providerA5B,settlementA5B,cycle10GC);
        var openingA5B=migrationA5B.Advance(Array.Empty<SuefFounderStep>());
        var hA5B=openingA5B.State.HumanEfficiency!.ReadProductionEfficiency(personA3C,1UL);
        Assert.True(hA5B.Sign>0);
        var planA5B=migrationA5B.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,1,maxMigrationChecks:8);
        var candidateA5B=planA5B.MigrationCandidate;
        Assert.NotNull(candidateA5B);
        Assert.Equal(candidateA5B!.Step,planA5B.SelectedMigration!.Value);
        Assert.True(SuefMigrationAssessment.HasLocalMineralEvidence(openingA5B.State,founderOwner,candidateA5B.Step.Origin));
        Assert.False(SuefMigrationAssessment.HasLocalMineralEvidence(openingA5B.State,founderOwner,candidateA5B.Step.Target));
        Assert.All(candidateA5B.Arrive.Markets.Where(m=>m.Node==candidateA5B.Step.Target&&
            FoundationMineralCommodityCatalog.TryGetMineral(m.Item,out _)),m=>Assert.Equal(0UL,m.OwnSupplyMicro));
        var arrivedA5B=Assert.Single(candidateA5B.Arrive.Markets,m=>m.Node==candidateA5B.Step.Target&&m.Item==personA3C.Commodity);
        Assert.Equal(checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
            mineralPrimary10GC.QuoteWithCapital(openingA5B.State,founderOwner,candidateA5B.Step.Target,
                personA3C.Occupation!.Value,personA3C.Commodity).WholeTurnOutput,1_000_000UL,hA5B)),arrivedA5B.OwnSupplyMicro);
        Assert.Same(openingA5B.State,migrationA5B.Current);
        var movedA5B=migrationA5B.AdvanceWithAiGrowth(new[]{
            new SuefAiGrowthRequest(founderOwner,ulong.MaxValue,0,1,MaxMigrationChecks:8)},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>());
        Assert.Equal(candidateA5B.Step,Assert.Single(movedA5B.Publication.Witness.Commands));
        Assert.Equal(candidateA5B.Step.Target,Assert.Single(movedA5B.Publication.State.Workers.Workers,w=>w.Id==first09L).TacticalTileId);
        Assert.True(SuefMigrationAssessment.HasLocalMineralEvidence(movedA5B.Publication.State,founderOwner,candidateA5B.Step.Target));
        Assert.Empty(movedA5B.Publication.Witness.GrowthOrders);
        Console.WriteLine("RECA5B basic_migration_minerals=true destination_prior_h=true remote_ore_not_forecast=true actual_move=true residence_after_arrival=true");



        var migrationPolicy10GG3=new SuefAutomaticMigrationPolicy(founderOwner,100_000_000UL,0UL,8);
        var migrationProvider10GG3=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,
            marketEventThresholdBasisPoints:500U,automaticMigration:migrationPolicy10GG3);
        var fast10GG3=new SuefPhysicalCalendarPolicy(uint.MaxValue);
        var autoMigration10GG3=new SuefConsecutiveEconomicSession(migrationGenesis10GG3,fast10GG3,
            migrationProvider10GG3,settlement10GB,cycle10GB);
        var baseline10GG3=autoMigration10GG3.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(baseline10GG3.Witness.AutomaticMigrationCommands);
        var quiet10GG3=autoMigration10GG3.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(quiet10GG3.Witness.AutomaticMigrationCommands);
        var selected10GG3=autoMigration10GG3.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true);
        var step10GG3=Assert.Single(selected10GG3.Witness.AutomaticMigrationCommands);
        Assert.Empty(selected10GG3.Witness.Commands);
        Assert.Equal(first09L,step10GG3.Worker);
        Assert.Equal(founderOwner,step10GG3.Owner);
        Assert.Equal(step10GG3.Target,Assert.Single(selected10GG3.State.Workers.Workers,w=>w.Id==first09L).TacticalTileId);
        Assert.Contains(selected10GG3.Witness.MotionEvents,e=>e.Step==step10GG3&&e.Kind==SuefCalendarMotionKind.Arrive);
        var manualMigration10GG3=new SuefConsecutiveEconomicSession(migrationGenesis10GG3,fast10GG3,
            migrationProvider10GG3,settlement10GB,cycle10GB);
        manualMigration10GG3.Advance(Array.Empty<SuefFounderStep>());
        var manualStop10GG3=new SuefLocalActivityOrder(founderOwner,first09L,Id(migrationPair10GG3.Source),PhysicalWorkerActivity.Other);
        var manualClose10GG3=manualMigration10GG3.Advance(Array.Empty<SuefFounderStep>(),activityOrders:new[]{manualStop10GG3},reassessActive:true);
        Assert.Empty(manualClose10GG3.Witness.AutomaticMigrationCommands);
        Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(manualClose10GG3.State.Workers.Workers,w=>w.Id==first09L).Activity);
        var reserveProvider10GG3=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,
            marketEventThresholdBasisPoints:500U,automaticMigration:migrationPolicy10GG3 with { MinimumCashMoneyMicro=ulong.MaxValue });
        var reserveMigration10GG3=new SuefConsecutiveEconomicSession(migrationGenesis10GG3,fast10GG3,
            reserveProvider10GG3,settlement10GB,cycle10GB);
        reserveMigration10GG3.Advance(Array.Empty<SuefFounderStep>());
        Assert.Empty(reserveMigration10GG3.Advance(Array.Empty<SuefFounderStep>(),reassessActive:true).Witness.AutomaticMigrationCommands);
        using var autoMigrationArchive10GG3=new MemoryStream();
        SuefEconomicReplayArchive.Write(autoMigrationArchive10GG3,autoMigration10GG3);
        var autoMigrationRestored10GG3=SuefEconomicReplayArchive.Read(new MemoryStream(autoMigrationArchive10GG3.ToArray()),
            preparedWorld,fast10GG3,migrationProvider10GG3,settlement10GB,cycle10GB);
        Assert.Equal(selected10GG3.Hash,genesisHasher.Compute(autoMigrationRestored10GG3.Current));
        Assert.Equal(new[]{step10GG3},autoMigrationRestored10GG3.Accepted.Last().Witness.AutomaticMigrationCommands.ToArray());
        Assert.Equal(autoMigration10GG3.Advance(Array.Empty<SuefFounderStep>()).Hash,
            autoMigrationRestored10GG3.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine("LAB10G-G3 bounded_migration=true explicit_priority=true reserve=true actual_arrival=true replay_equal=true");

        // LAB10G-H1: cadence is independent of physical turn accounting
        // and existing R239C/D individual weights. Detached planning only.
        Assert.Throws<ArgumentOutOfRangeException>(()=>new SuefDemographicCadence(0U));
        var every10GH1=new SuefDemographicCadence(1U);
        var slow10GH1=new SuefDemographicCadence(12U);
        Assert.Equal(24,Enumerable.Range(1,24).Count(t=>every10GH1.IsBirthClose((ulong)t)));
        Assert.Equal(new[]{12,24},Enumerable.Range(1,24).Where(t=>slow10GH1.IsBirthClose((ulong)t)).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(()=>slow10GH1.IsBirthClose(0UL));
        var weightedRoster10GH1=new PhysicalWorkerRuntimeState(primaryRoster10GB.Workers
            .Select(w=>w.WithBirthWaitTurns(w.Id==first09L?5UL:w.Owner==otherOwner09L?2UL:0UL)),true,true);
        var weightedGenesis10GH1=SuefGenesisExploration.Create(preparedWorld,roster09L,weightedRoster10GH1);
        var demographic10GH1=new SuefConsecutiveEconomicSession(weightedGenesis10GH1,speed10GB,provider10GB,settlement10GB,cycle10GB);
        Assert.Throws<InvalidOperationException>(()=>demographic10GH1.PlanLastBirths(every10GH1));
        var demographicClose10GH1=demographic10GH1.Advance(new[]{move10GB});
        var skipped10GH1=demographic10GH1.PlanLastBirths(slow10GH1);
        Assert.False(skipped10GH1.BirthOpportunity);
        Assert.Empty(skipped10GH1.Births);
        Assert.All(skipped10GH1.AgedWorkers,w=>Assert.Equal(
            weightedRoster10GH1.Workers.Single(p=>p.Id==w.Id).BirthWaitTurns!.Value+1UL,w.BirthWaitTurns!.Value));
        var due10GH1=demographic10GH1.PlanLastBirths(every10GH1);
        Assert.True(due10GH1.BirthOpportunity);
        Assert.False(due10GH1.GlobalPool);
        Assert.Equal(2,due10GH1.Births.Count);
        Assert.Equal(Id(target10GB),Assert.Single(due10GH1.Births,b=>b.Parent==first09L).Birth.NatalNode);
        Assert.Equal(0UL,Assert.Single(due10GH1.AgedWorkers,w=>w.Id==first09L).BirthWaitTurns!.Value);
        Assert.Equal(0UL,Assert.Single(due10GH1.AgedWorkers,w=>w.Owner==otherOwner09L).BirthWaitTurns!.Value);
        Assert.Equal(1UL,Assert.Single(due10GH1.AgedWorkers,w=>w.Id.Value==3UL).BirthWaitTurns!.Value);
        Assert.Same(demographicClose10GH1.State,demographic10GH1.Current);
        Assert.Equal(3,demographic10GH1.Current.Workers.Workers.Count);
        var zeroRoster10GH1=new PhysicalWorkerRuntimeState(primaryRoster10GB.Workers
            .Select(w=>w.WithBirthWaitTurns(0UL)),true,true);
        var zeroGenesis10GH1=SuefGenesisExploration.Create(preparedWorld,roster09L,zeroRoster10GH1);
        var zeroDemographic10GH1=new SuefConsecutiveEconomicSession(zeroGenesis10GH1,speed10GB,provider10GB,settlement10GB,cycle10GB);
        zeroDemographic10GH1.Advance(Array.Empty<SuefFounderStep>());
        var zeroPlan10GH1=zeroDemographic10GH1.PlanLastBirths(every10GH1);
        Assert.Empty(zeroPlan10GH1.Births);
        Assert.All(zeroPlan10GH1.AgedWorkers,w=>Assert.Equal(1UL,w.BirthWaitTurns!.Value));
        using var demographicArchive10GH1=new MemoryStream();
        SuefEconomicReplayArchive.Write(demographicArchive10GH1,demographic10GH1);
        var demographicRestored10GH1=SuefEconomicReplayArchive.Read(new MemoryStream(demographicArchive10GH1.ToArray()),
            preparedWorld,speed10GB,provider10GB,settlement10GB,cycle10GB);
        var restoredPlan10GH1=demographicRestored10GH1.PlanLastBirths(every10GH1);
        Assert.Equal(due10GH1.Births.ToArray(),restoredPlan10GH1.Births.ToArray());
        Assert.Equal(due10GH1.AgedWorkers.ToArray(),restoredPlan10GH1.AgedWorkers.ToArray());
        Console.WriteLine("LAB10G-H1 explicit_cadence=true native_weights=true land_presence=true zero_skip=true counter_projection=true replay_equal=true");

        // LAB10G-H3: no waiting weights, uniform draws with replacement,
        // actual pre-sale cash and competing construction reservation.
        var purchaseLedger10GH3=FoundationPurchasedDemographyRuntimeState.CreateOpening(
            roster09L.Civilizations.Select(c=>(c,(ulong)founders10C.Workers.Count(w=>w.Owner==c))),1UL,1UL);
        var purchaseRequests10GH3=new[]{new SuefGrowthPurchaseOrder(founderOwner,3UL)};
        Assert.Throws<InvalidOperationException>(()=>SuefPurchasedGrowthAdmission.Plan(
            probeFirst10E.Physical,preparedWorld,purchaseLedger10GH3,purchaseRequests10GH3));
        var purchasePlan10GH3=SuefPurchasedGrowthAdmission.Plan(
            probePending10E.Physical,preparedWorld,purchaseLedger10GH3,purchaseRequests10GH3);
        var reservation10GH3=Assert.Single(purchasePlan10GH3.Reservations);
        Assert.Equal(new System.Numerics.BigInteger(7),reservation10GH3.MoneyMicro);
        Assert.Equal(0UL,reservation10GH3.PreviousPurchases);
        Assert.Equal(3,reservation10GH3.Parents.Count);
        Assert.All(reservation10GH3.Parents,p=>
        {
            Assert.Equal(first09L,p.Worker);
            Assert.Equal(Id(coast10C),p.Node);
        });
        Assert.Equal(0UL,purchaseLedger10GH3.Get(founderOwner).PurchasedWorkers);
        Assert.Equal(3UL,purchasePlan10GH3.NextLedger.Get(founderOwner).PurchasedWorkers);
        Assert.Equal(0UL,purchasePlan10GH3.NextLedger.Get(otherOwner09L).PurchasedWorkers);
        var splitPurchase10GH3=SuefPurchasedGrowthAdmission.Plan(probePending10E.Physical,preparedWorld,
            purchaseLedger10GH3,new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL),new SuefGrowthPurchaseOrder(founderOwner,2UL)});
        Assert.Equal(reservation10GH3.MoneyMicro,Assert.Single(splitPurchase10GH3.Reservations).MoneyMicro);
        Assert.Equal(reservation10GH3.Parents.ToArray(),Assert.Single(splitPurchase10GH3.Reservations).Parents.ToArray());
        var repeatedPurchase10GH3=SuefPurchasedGrowthAdmission.Plan(probePending10E.Physical,preparedWorld,
            purchasePlan10GH3.NextLedger,new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)});
        Assert.Equal(new System.Numerics.BigInteger(8),Assert.Single(repeatedPurchase10GH3.Reservations).MoneyMicro);
        var exactOpeningCash10GH3=checked((ulong)(probePending10E.Physical.Beginning.Treasury.Get(founderOwner).CashScaled/
            GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        Assert.True(exactOpeningCash10GH3>0UL);
        var expensiveLedger10GH3=FoundationPurchasedDemographyRuntimeState.CreateOpening(
            roster09L.Civilizations.Select(c=>(c,(ulong)founders10C.Workers.Count(w=>w.Owner==c))),exactOpeningCash10GH3,1UL);
        Assert.Throws<InvalidOperationException>(()=>SuefPurchasedGrowthAdmission.Plan(probePending10E.Physical,preparedWorld,
            expensiveLedger10GH3,new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)}));
        var purchaseTravel10GH3=SuefPhysicalCalendar.Evaluate(forkFirst10E,new[]{move10C},
            new SuefPhysicalCalendarPolicy(1U),demand09Q);
        if(purchaseTravel10GH3.Ending.EdgeTravels.Pending.Any(p=>p.Worker==first09L))
            Assert.Throws<InvalidOperationException>(()=>SuefPurchasedGrowthAdmission.Plan(purchaseTravel10GH3,preparedWorld,
                purchaseLedger10GH3,new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)}));
        var purchaseArrival10GH3=SuefPhysicalCalendar.Evaluate(forkFirst10E,new[]{move10C},speed10C,demand09Q);
        var arrivalPurchase10GH3=SuefPurchasedGrowthAdmission.Plan(purchaseArrival10GH3,preparedWorld,
            purchaseLedger10GH3,new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)});
        Assert.Equal(Id(neighbor10C),Assert.Single(Assert.Single(arrivalPurchase10GH3.Reservations).Parents).Node);
        Assert.Throws<ArgumentException>(()=>SuefPurchasedGrowthAdmission.Plan(probePending10E.Physical,preparedWorld,
            purchaseLedger10GH3,new[]{new SuefGrowthPurchaseOrder(founderOwner,0UL)}));
        Assert.Same(pubFirst10E.State,forkFirst10E.Current);
        Assert.Equal(2,probePending10E.Physical.Ending.Workers.Workers.Count);
        Assert.All(probePending10E.Physical.Ending.Workers.Workers,w=>Assert.Null(w.BirthWaitTurns));
        Console.WriteLine("LAB10G-H3 uniform_replacement=true no_wait=true batch_price=true pre_sale_cash=true arrival_site=true detached=true");

        // LAB10G-H4: authoritative purchase, exact reconciliation and replay
        // after an acquired worker moves on the actual physical geography.
        var growthProvider10GH4=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var growth10GH4=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,growthProvider10GH4,settlement10GB,cycle10GB);
        Assert.Throws<InvalidOperationException>(()=>growth10GH4.Advance(Array.Empty<SuefFounderStep>(),
            growthOrders:new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)}));
        Assert.Equal(0UL,growth10GH4.Current.Revision);
        var openingBudget10GH5=growth10GH4.PreviewGrowthBudget(founderOwner);
        Assert.Equal(0UL,openingBudget10GH5.MaximumPurchasableQuantity);
        Assert.False(openingBudget10GH5.Quote(0UL).CanAddOne);
        Assert.Equal(new System.Numerics.BigInteger(1),openingBudget10GH5.Quote(0UL).NextPrice.ExactMoneyMicro);
        var growthFirst10GH4=growth10GH4.Advance(Array.Empty<SuefFounderStep>());
        var budget10GH5=growth10GH4.PreviewGrowthBudget(founderOwner);
        Assert.Equal(1UL,budget10GH5.OpeningRevision);
        Assert.Equal(2,budget10GH5.EligibleWorkerCount);
        Assert.Equal(0UL,budget10GH5.LifetimePurchases);
        Assert.True(budget10GH5.MaximumPurchasableQuantity>=3UL);
        Assert.Equal(new System.Numerics.BigInteger(3),budget10GH5.Quote(2UL).PendingMoneyMicro);
        Assert.Equal(new System.Numerics.BigInteger(4),budget10GH5.Quote(2UL).NextPrice.ExactMoneyMicro);
        Assert.Equal(budget10GH5.AvailableCashScaled-GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            budget10GH5.Quote(2UL).RemainingCashScaled);
        Assert.Equal(new SuefGrowthPurchaseOrder(founderOwner,3UL),budget10GH5.Order(3UL));
        Assert.False(budget10GH5.Quote(budget10GH5.MaximumPurchasableQuantity).CanAddOne);
        Assert.Throws<ArgumentOutOfRangeException>(()=>budget10GH5.Quote(budget10GH5.MaximumPurchasableQuantity+1UL));
        Assert.Throws<ArgumentException>(()=>growth10GH4.PreviewGrowthBudget(founderOwner,new[]{move10GB with { Owner=otherOwner09L }}));
        Assert.Same(growthFirst10GH4.State,growth10GH4.Current);
        Assert.True(growthFirst10GH4.State.PurchasedDemography.IsInitialized);
        Assert.Equal(0UL,growthFirst10GH4.State.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        var growthControl10GH4=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,growthProvider10GH4,settlement10GB,cycle10GB);
        growthControl10GH4.Advance(Array.Empty<SuefFounderStep>());
        var noBuy10GH4=growthControl10GH4.Advance(Array.Empty<SuefFounderStep>());
        var bought10GH4=growth10GH4.Advance(Array.Empty<SuefFounderStep>(),growthOrders:new[]{budget10GH5.Order(3UL)});
        Assert.Equal(6,bought10GH4.State.Workers.Workers.Count);
        var afterBudget10GH5=growth10GH4.PreviewGrowthBudget(founderOwner);
        Assert.Equal(3UL,afterBudget10GH5.LifetimePurchases);
        Assert.Equal(5,afterBudget10GH5.EligibleWorkerCount);
        Assert.Equal(new System.Numerics.BigInteger(8),afterBudget10GH5.Quote(0UL).NextPrice.ExactMoneyMicro);
        // LAB10G-H13: actual accepted newborn opening, including idle
        // residents that may change occupation in the reference calendar.
        // Same prepared G48 fixture: no new world, turn, or CI class.
        var fastPreview10GH13=GateBMeasure(()=>growth10GH4.PreviewGrowthBudget(founderOwner));
        var referencePreview10GH13=GateBMeasure(()=>growth10GH4.PreviewGrowthBudget(founderOwner,auditCalendar:true));
        Assert.Equal(referencePreview10GH13.Value.EligibleWorkerCount,fastPreview10GH13.Value.EligibleWorkerCount);
        Assert.Equal(referencePreview10GH13.Value.AvailableCashScaled,fastPreview10GH13.Value.AvailableCashScaled);
        Assert.Equal(referencePreview10GH13.Value.LifetimePurchases,fastPreview10GH13.Value.LifetimePurchases);
        Assert.Equal(referencePreview10GH13.Value.MaximumPurchasableQuantity,fastPreview10GH13.Value.MaximumPurchasableQuantity);
        Assert.Equal(referencePreview10GH13.Value.Quote(0UL),fastPreview10GH13.Value.Quote(0UL));
        Assert.Equal(referencePreview10GH13.Value.Quote(fastPreview10GH13.Value.MaximumPurchasableQuantity),
            fastPreview10GH13.Value.Quote(fastPreview10GH13.Value.MaximumPurchasableQuantity));
        Assert.Same(bought10GH4.State,growth10GH4.Current);
        Console.WriteLine(FormattableString.Invariant(
            $"LAB10G-H13 stationary_preview_ms={fastPreview10GH13.Ms:F4} stationary_preview_bytes={fastPreview10GH13.Bytes} calendar_preview_ms={referencePreview10GH13.Ms:F4} calendar_preview_bytes={referencePreview10GH13.Bytes} workers={bought10GH4.State.Workers.Workers.Count} exact_quote=true"));
        Assert.Equal(0UL,budget10GH5.LifetimePurchases); // immutable old quote
        Assert.Equal(3UL,bought10GH4.State.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Assert.Equal(0UL,bought10GH4.State.PurchasedDemography.Get(otherOwner09L).PurchasedWorkers);
        Assert.Equal(noBuy10GH4.Witness.Lines.ToArray(),bought10GH4.Witness.Lines.ToArray());
        Assert.Equal(noBuy10GH4.Witness.Demand.ToArray(),bought10GH4.Witness.Demand.ToArray());
        Assert.Equal(noBuy10GH4.Witness.Supply.ToArray(),bought10GH4.Witness.Supply.ToArray());
        var paid10GH4=bought10GH4.State.Treasury.Get(founderOwner);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(7UL),paid10GH4.TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(noBuy10GH4.State.Treasury.Get(founderOwner).CashScaled-paid10GH4.TotalDemographicPurchaseDebitsScaled,paid10GH4.CashScaled);
        Assert.Equal(paid10GH4.TotalSettledEconomicIncomeScaled,paid10GH4.CashScaled+paid10GH4.TotalInfrastructureInvestmentScaled+
            paid10GH4.TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefPurchasedGrowthFormatVersion,bought10GH4.Hash.FormatVersion);
        var children10GH4=bought10GH4.State.Workers.Workers.Where(w=>w.Id.Value>3UL).ToArray();
        Assert.Equal(3,children10GH4.Length);
        Assert.All(children10GH4,w=>
        {
            Assert.Null(w.BirthWaitTurns);
            Assert.Equal(PhysicalWorkerActivity.Other,w.Activity);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned,w.Occupation);
            Assert.Equal(1_000_000U,w.DemandMultiplierMicro);
            Assert.Equal(Id(source10GB),w.NatalNode);
            Assert.Equal(w.NatalNode,w.TacticalTileId);
            var observation=Assert.Single(bought10GH4.State.SuefExploration!.Observations,o=>o.Worker==w.Id);
            Assert.Equal(0,observation.StepCount);
            Assert.Equal(w.TacticalTileId,observation.Position);
            Assert.DoesNotContain(bought10GH4.Witness.Timeline,s=>s.Worker==w.Id);
        });
        Assert.Throws<InvalidOperationException>(()=>growth10GH4.Advance(Array.Empty<SuefFounderStep>(),
            growthOrders:new[]{new SuefGrowthPurchaseOrder(founderOwner,ulong.MaxValue)}));
        Assert.Same(bought10GH4.State,growth10GH4.Current);
        var nextBuy10GH4=growth10GH4.Advance(Array.Empty<SuefFounderStep>(),growthOrders:new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)});
        Assert.Equal(new System.Numerics.BigInteger(8),Assert.Single(nextBuy10GH4.Witness.GrowthReservations).MoneyMicro);
        Assert.Equal(4UL,nextBuy10GH4.State.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Assert.Contains(Id(source10GB),nextBuy10GH4.Witness.LocalEventNodes);
        Assert.All(children10GH4,w=>Assert.Contains(nextBuy10GH4.Witness.Timeline,s=>s.Worker==w.Id));
        var childMove10GH4=move10GB with { Worker=children10GH4[0].Id };
        var movedChild10GH4=growth10GH4.Advance(new[]{childMove10GH4});
        Assert.Equal(Id(target10GB),Assert.Single(movedChild10GH4.State.Workers.Workers,w=>w.Id==childMove10GH4.Worker).TacticalTileId);
        using var growthArchive10GH4=new MemoryStream();
        SuefEconomicReplayArchive.Write(growthArchive10GH4,growth10GH4);
        var growthRestored10GH4=SuefEconomicReplayArchive.Read(new MemoryStream(growthArchive10GH4.ToArray()),
            preparedWorld,speed10GB,growthProvider10GH4,settlement10GB,cycle10GB);
        Assert.Equal(movedChild10GH4.Hash,genesisHasher.Compute(growthRestored10GH4.Current));
        Assert.Equal(growth10GH4.Advance(Array.Empty<SuefFounderStep>()).Hash,
            growthRestored10GH4.Advance(Array.Empty<SuefFounderStep>()).Hash);
        Console.WriteLine("LAB10G-H4 atomic_birth=true exact_debit=true lifetime_history=true child_scout=true next_turn_work=true replay_equal=true");

        // LAB10G-H5: quote with own planned funding and closed-form capacity.
        var budgetProvider10GH5=new SuefBoundNaturalLogistics(preparedWorld,fundingProvider10D.Policy,
            primaryProduction:primary10GB,purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var budgetSession10GH5=new SuefConsecutiveEconomicSession(primaryGenesis10GB,speed10GB,
            budgetProvider10GH5,settlement10GB,cycle10GB);
        var fundedOpening10GH5=budgetSession10GH5.Advance(Array.Empty<SuefFounderStep>());
        var freeBudget10GH5=budgetSession10GH5.PreviewGrowthBudget(founderOwner);
        var fundedBudget10GH5=budgetSession10GH5.PreviewGrowthBudget(founderOwner,funding:new[]{logisticsOrder10GF5});
        Assert.Equal(freeBudget10GH5.AvailableCashScaled-GlobalArenaMoneyScale.FromMoneyMicro(1UL),fundedBudget10GH5.AvailableCashScaled);
        Assert.Equal(budgetSession10GH5.PreviewGrowthBudget(founderOwner,auditCalendar:true).Quote(0UL),
            freeBudget10GH5.Quote(0UL));
        Assert.Equal(budgetSession10GH5.PreviewGrowthBudget(founderOwner,funding:new[]{logisticsOrder10GF5},
            auditCalendar:true).Quote(0UL),fundedBudget10GH5.Quote(0UL));
        Assert.Same(fundedOpening10GH5.State,budgetSession10GH5.Current);
        // LAB10G-H6: immutable pending purchases, exact plan binding and
        // collective submission without another market or lottery on clicks.
        var emptyDraft10GH6=budgetSession10GH5.PrepareGrowthDraft(founderOwner);
        var oneDraft10GH6=emptyDraft10GH6.TryAddOne()!;
        var twoDraft10GH6=oneDraft10GH6.TryAddOne()!;
        Assert.Equal(0UL,emptyDraft10GH6.PendingQuantity);
        Assert.Equal(1UL,oneDraft10GH6.PendingQuantity);
        Assert.Equal(2UL,twoDraft10GH6.PendingQuantity);
        Assert.Equal(new System.Numerics.BigInteger(3),twoDraft10GH6.Quote.PendingMoneyMicro);
        Assert.Equal(1UL,twoDraft10GH6.RemoveOne().PendingQuantity);
        Assert.Equal(0UL,twoDraft10GH6.CancelAll().PendingQuantity);
        Assert.Same(twoDraft10GH6.Budget,twoDraft10GH6.RemoveOne().Budget);
        Assert.Null(emptyDraft10GH6.WithQuantity(emptyDraft10GH6.Budget.MaximumPurchasableQuantity).TryAddOne());
        var fundingControl10GH11=new SuefHumanGrowthControl(budgetSession10GH5,founderOwner);
        Assert.True(fundingControl10GH11.TryAddOne());
        fundingControl10GH11.ReplacePlan(funding:new[]{logisticsOrder10GF5});
        Assert.Equal(1UL,fundingControl10GH11.View.PendingQuantity);
        Assert.Equal(fundedBudget10GH5.AvailableCashScaled-GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            fundingControl10GH11.View.RemainingCashScaled);
        var fundedDraft10GH6=oneDraft10GH6.WithPlan(funding:new[]{logisticsOrder10GF5});
        Assert.Equal(1UL,fundedDraft10GH6.PendingQuantity);
        Assert.Equal(fundedBudget10GH5.AvailableCashScaled,fundedDraft10GH6.Budget.AvailableCashScaled);
        var allCash10GH6=checked((ulong)(freeBudget10GH5.AvailableCashScaled/
            GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        var allFunding10GH6=logisticsOrder10GF5 with { MoneyMicro=allCash10GH6 };
        Assert.Equal(0UL,budgetSession10GH5.PreviewGrowthBudget(founderOwner,
            funding:new[]{allFunding10GH6}).MaximumPurchasableQuantity);
        Assert.Throws<InvalidOperationException>(()=>oneDraft10GH6.WithPlan(funding:new[]{allFunding10GH6}));
        var retainedView10GH11=fundingControl10GH11.View;
        Assert.Throws<InvalidOperationException>(()=>fundingControl10GH11.ReplacePlan(funding:new[]{allFunding10GH6}));
        Assert.Equal(retainedView10GH11,fundingControl10GH11.View);
        Assert.Equal(1UL,oneDraft10GH6.PendingQuantity);
        Assert.Throws<InvalidOperationException>(()=>budgetSession10GH5.AdvanceWithGrowthDrafts(
            new[]{fundedDraft10GH6},Array.Empty<SuefFounderStep>()));
        Assert.Throws<ArgumentException>(()=>budgetSession10GH5.AdvanceWithGrowthDrafts(
            new[]{oneDraft10GH6,twoDraft10GH6},Array.Empty<SuefFounderStep>()));
        Assert.Same(fundedOpening10GH5.State,budgetSession10GH5.Current);
        Assert.True(fundedDraft10GH6.IsCurrent);
        var otherDraft10GH6=budgetSession10GH5.PrepareGrowthDraft(otherOwner09L);
        var purchasedWithFunding10GH5=budgetSession10GH5.AdvanceWithGrowthDrafts(
            new[]{otherDraft10GH6,fundedDraft10GH6},Array.Empty<SuefFounderStep>(),new[]{logisticsOrder10GF5});
        Assert.False(fundedDraft10GH6.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>fundedDraft10GH6.TryAddOne());
        Assert.Throws<InvalidOperationException>(()=>budgetSession10GH5.AdvanceWithGrowthDrafts(
            new[]{fundedDraft10GH6},Array.Empty<SuefFounderStep>(),new[]{logisticsOrder10GF5}));
        Assert.Same(purchasedWithFunding10GH5.State,budgetSession10GH5.Current);
        Assert.Equal(0UL,budgetSession10GH5.PrepareGrowthDraft(founderOwner).PendingQuantity);
        Assert.Equal(1UL,budgetSession10GH5.Current.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Assert.Throws<ArgumentException>(()=>growth10GH4.AdvanceWithGrowthDrafts(
            new[]{fundedDraft10GH6},Array.Empty<SuefFounderStep>()));
        Console.WriteLine("LAB10G-H6 pending_clicks=true cancel=true plan_revalidation=true stale_rejection=true collective_submit=true");
        Assert.Equal(fundedBudget10GH5.Quote(1UL).PendingMoneyMicro,Assert.Single(purchasedWithFunding10GH5.Witness.GrowthReservations).MoneyMicro);
        var syntheticAccount10GH5=new FoundationPurchasedDemographyAccount(founderOwner,1UL,3UL);
        var syntheticBudget10GH5=new SuefGrowthPurchaseBudget(founderOwner,1UL,new SuefPurchasedGrowthPricePolicy(1UL),
            syntheticAccount10GH5,GlobalArenaMoneyScale.FromMoneyMicro(56UL),1);
        Assert.Equal(3UL,syntheticBudget10GH5.MaximumPurchasableQuantity);
        Assert.Equal(System.Numerics.BigInteger.Zero,syntheticBudget10GH5.Quote(3UL).RemainingCashScaled);
        Assert.Equal(new System.Numerics.BigInteger(64),syntheticBudget10GH5.Quote(3UL).NextPrice.ExactMoneyMicro);
        var emptyBudget10GH5=new SuefGrowthPurchaseBudget(founderOwner,1UL,new SuefPurchasedGrowthPricePolicy(1UL),
            syntheticAccount10GH5,GlobalArenaMoneyScale.FromMoneyMicro(56UL),0);
        Assert.Equal(3UL,emptyBudget10GH5.MaximumAffordableQuantity);
        Assert.Equal(0UL,emptyBudget10GH5.MaximumPurchasableQuantity);
        var hugeHistory10GH5=new SuefGrowthPurchaseBudget(founderOwner,1UL,new SuefPurchasedGrowthPricePolicy(1UL),
            syntheticAccount10GH5 with { PurchasedWorkers=1_000_000_000UL },GlobalArenaMoneyScale.FromMoneyMicro(56UL),1);
        Assert.False(hugeHistory10GH5.Quote(0UL).CanAddOne);
        Assert.Equal(1_000_000_000UL,hugeHistory10GH5.Quote(0UL).NextPrice.Exponent);
        Assert.Null(hugeHistory10GH5.Quote(0UL).NextPrice.ExactMoneyMicro);
        Console.WriteLine("LAB10G-H5 owner_budget=true exact_click_quote=true competing_funding=true no_parent_leak=true immutable=true");

        // LAB10G-H7: expected return over the actual uniform birth pool,
        // comparative capital decision, and ordinary authoritative purchase.
        var aiGrowthProvider10GH7=new SuefBoundNaturalLogistics(preparedWorld,provider09P.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var aiGrowth10GH7=new SuefConsecutiveEconomicSession(migrationGenesis10GG3,speed10GB,
            aiGrowthProvider10GH7,settlement10GB,cycle10GB);
        Assert.Equal(SuefAiGrowthEvidence.NoAcceptedClose,
            aiGrowth10GH7.AssessGrowthOpportunity(founderOwner,10_000_000UL,0,2).Evidence);
        var beforeClose10GH8=aiGrowth10GH7.PlanGrowthOnEvents(founderOwner,100_000_000UL,0,2);
        Assert.Equal(SuefAiGrowthTrigger.None,beforeClose10GH8.Triggers);
        Assert.Null(beforeClose10GH8.Assessment);
        var aiOpening10GH7=aiGrowth10GH7.Advance(Array.Empty<SuefFounderStep>());
        var firstPlan10GH8=aiGrowth10GH7.PlanGrowthOnEvents(founderOwner,100_000_000UL,0,2);
        Assert.True(firstPlan10GH8.Triggers.HasFlag(SuefAiGrowthTrigger.FirstAcceptedClose));
        Assert.NotNull(firstPlan10GH8.Assessment!.PurchaseDraft);
        var shortAi10GH7=aiGrowth10GH7.AssessGrowthOpportunity(founderOwner,1_000_000UL,0,2);
        Assert.Equal(SuefAiGrowthEvidence.Complete,shortAi10GH7.Evidence);
        Assert.Null(shortAi10GH7.PurchaseDraft);
        var longAi10GH7=aiGrowth10GH7.AssessGrowthOpportunity(founderOwner,100_000_000UL,0,2);
        Assert.Equal(SuefAiGrowthEvidence.Complete,longAi10GH7.Evidence);
        var nodeAi10GH7=Assert.Single(longAi10GH7.Nodes);
        Assert.Equal(Id(migrationPair10GG3.Source),nodeAi10GH7.Node);
        Assert.Equal(1,nodeAi10GH7.EligibleWorkers);
        Assert.True(nodeAi10GH7.IncrementalReceiptProxyScaled.Sign>0);
        Assert.Equal(nodeAi10GH7.IncrementalReceiptProxyScaled,longAi10GH7.GrowthQuote!.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),longAi10GH7.GrowthQuote.UpfrontMoneyScaled);
        Assert.Equal(FoundationEconomicOpportunityKind.DemographicGrowth,longAi10GH7.Preferred!.Quote.Kind);
        Assert.NotNull(longAi10GH7.PurchaseDraft);
        var betterCapital10GH7=longAi10GH7.GrowthQuote with {
            Kind=FoundationEconomicOpportunityKind.ProductiveCapital,
            IncrementalNetIncomePerTurnScaled=longAi10GH7.GrowthQuote.IncrementalNetIncomePerTurnScaled+1 };
        var investInstead10GH7=aiGrowth10GH7.AssessGrowthOpportunity(founderOwner,100_000_000UL,0,2,new[]{betterCapital10GH7});
        Assert.Equal(betterCapital10GH7,investInstead10GH7.Preferred!.Quote);
        Assert.Null(investInstead10GH7.PurchaseDraft);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,aiGrowth10GH7.AssessGrowthOpportunity(founderOwner,
            100_000_000UL,aiOpening10GH7.State.Treasury.Get(founderOwner).CashScaled,2).Evidence);
        Assert.Same(aiOpening10GH7.State,aiGrowth10GH7.Current);
        // LAB10G-H9: independent AI owners share one accepted opening.
        var founderRequest10GH9=new SuefAiGrowthRequest(founderOwner,100_000_000UL,0,2);
        var otherRequest10GH9=new SuefAiGrowthRequest(otherOwner09L,100_000_000UL,
            aiOpening10GH7.State.Treasury.Get(otherOwner09L).CashScaled,2);
        Assert.Throws<ArgumentException>(()=>aiGrowth10GH7.PlanAiGrowthBatch(
            new[]{founderRequest10GH9,founderRequest10GH9}));
        var batch10GH9=aiGrowth10GH7.PlanAiGrowthBatch(new[]{otherRequest10GH9,founderRequest10GH9});
        Assert.Equal(new[]{founderOwner,otherOwner09L}.OrderBy(o=>o.Value).ToArray(),
            batch10GH9.Decisions.Select(d=>d.Owner).ToArray());
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,
            Assert.Single(batch10GH9.Decisions,d=>d.Owner==otherOwner09L).Result.Assessment!.Evidence);
        var winningDraft10GH9=Assert.Single(batch10GH9.PurchaseDrafts);
        Assert.Equal(founderOwner,winningDraft10GH9.Owner);
        Assert.True(batch10GH9.IsCurrent);
        Assert.Same(aiOpening10GH7.State,aiGrowth10GH7.Current);
        // LAB10G-H10: actual mixed human/AI turn. A human's batch may
        // contain multiple acquisitions while the AI uses H7's estimate.
        // LAB10G-H11: UI-neutral controller bound to one owner/opening.
        var control10GH11=new SuefHumanGrowthControl(aiGrowth10GH7,otherOwner09L);
        var initialView10GH11=control10GH11.View;
        Assert.Equal(otherOwner09L,initialView10GH11.Owner);
        Assert.Equal(0UL,initialView10GH11.PendingQuantity);
        Assert.True(initialView10GH11.CanAddOne);
        Assert.False(initialView10GH11.CanRemoveOne);
        Assert.Equal(new System.Numerics.BigInteger(1),initialView10GH11.NextPrice.ExactMoneyMicro);
        Assert.True(control10GH11.TryAddOne());
        Assert.True(control10GH11.TryAddOne());
        Assert.Equal(2UL,control10GH11.View.PendingQuantity);
        Assert.Equal(new System.Numerics.BigInteger(3),control10GH11.View.PendingMoneyMicro);
        Assert.Equal(new System.Numerics.BigInteger(4),control10GH11.View.NextPrice.ExactMoneyMicro);
        Assert.True(control10GH11.View.CanRemoveOne);
        Assert.True(control10GH11.RemoveOne());
        Assert.Equal(1UL,control10GH11.View.PendingQuantity);
        control10GH11.CancelAll();
        Assert.False(control10GH11.RemoveOne());
        Assert.Equal(0UL,control10GH11.View.PendingQuantity);
        Assert.True(control10GH11.TryAddOne());
        Assert.True(control10GH11.TryAddOne());
        Assert.Same(aiOpening10GH7.State,aiGrowth10GH7.Current);
        var human10GH10=control10GH11.DraftForSubmission();
        Assert.Throws<ArgumentException>(()=>aiGrowth10GH7.AdvanceWithAiGrowth(
            new[]{founderRequest10GH9,otherRequest10GH9},new[]{human10GH10},Array.Empty<SuefFounderStep>()));
        Assert.Same(aiOpening10GH7.State,aiGrowth10GH7.Current);
        var mixed10GH10=aiGrowth10GH7.AdvanceWithAiGrowth(new[]{founderRequest10GH9},
            new[]{human10GH10},Array.Empty<SuefFounderStep>());
        var aiBought10GH7=mixed10GH10.Publication;
        Assert.Empty(mixed10GH10.DeferredOwners);
        Assert.Equal(founderOwner,Assert.Single(mixed10GH10.Decisions).Owner);
        Assert.Equal(2UL,aiBought10GH7.State.PurchasedDemography.Get(otherOwner09L).PurchasedWorkers);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            aiBought10GH7.State.Treasury.Get(otherOwner09L).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(2,aiBought10GH7.Witness.GrowthReservations.Count);
        Assert.Equal(aiOpening10GH7.State.Revision+1UL,aiBought10GH7.State.Revision);
        Assert.False(human10GH10.IsCurrent);
        Assert.False(control10GH11.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>{ _=control10GH11.View; });
        Assert.Throws<InvalidOperationException>(()=>control10GH11.TryAddOne());
        Assert.Throws<InvalidOperationException>(()=>control10GH11.DraftForSubmission());
        control10GH11.BeginNewOpening();
        Assert.True(control10GH11.IsCurrent);
        Assert.Equal(0UL,control10GH11.View.PendingQuantity);
        Assert.Equal(2UL,control10GH11.View.LifetimePurchases);
        Assert.Equal(new System.Numerics.BigInteger(4),control10GH11.View.NextPrice.ExactMoneyMicro);
        Assert.Throws<InvalidOperationException>(()=>control10GH11.BeginNewOpening());
        Assert.Same(aiBought10GH7.State,aiGrowth10GH7.Current);
        Console.WriteLine("LAB10G-H11 owner_view=true click_curve=true cancel=true stale_guard=true new_opening=true no_mutation=true");
        Assert.False(batch10GH9.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>{ _=batch10GH9.PurchaseDrafts; });
        Assert.Equal(1UL,aiBought10GH7.State.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            aiBought10GH7.State.Treasury.Get(founderOwner).TotalDemographicPurchaseDebitsScaled);
        Console.WriteLine("LAB10G-H7 expected_birth_return=true common_comparator=true capital_alternative=true cash_reserve=true ordinary_purchase=true");

        // LAB10G-H8: only accepted economic events trigger the expensive
        // assessment; initial opening and explicit planner changes are separate.
        var afterBirth10GH8=aiGrowth10GH7.PlanGrowthOnEvents(founderOwner,100_000_000UL,0,2);
        Assert.True(afterBirth10GH8.Triggers.HasFlag(SuefAiGrowthTrigger.WorkforceChanged));
        Assert.True(afterBirth10GH8.Triggers.HasFlag(SuefAiGrowthTrigger.LocalEconomicEvent));
        Assert.NotNull(afterBirth10GH8.Assessment);
        Assert.False(firstPlan10GH8.Assessment!.PurchaseDraft!.IsCurrent);
        Assert.Same(aiBought10GH7.State,aiGrowth10GH7.Current);
        var quiet10GH8=growthControl10GH4.PlanGrowthOnEvents(founderOwner,100_000_000UL,0,2);
        Assert.Equal(SuefAiGrowthTrigger.None,quiet10GH8.Triggers);
        Assert.Null(quiet10GH8.Assessment);
        var changedPlan10GH8=growthControl10GH4.PlanGrowthOnEvents(founderOwner,100_000_000UL,0,2,
            planningInputsChanged:true);
        Assert.Equal(SuefAiGrowthTrigger.PlanningInputsChanged,changedPlan10GH8.Triggers);
        Assert.NotNull(changedPlan10GH8.Assessment);
        Assert.Same(noBuy10GH4.State,growthControl10GH4.Current);
        Console.WriteLine("LAB10G-H8 first_close=true quiet_skip=true birth_event=true planner_change=true stale_draft=true detached=true");

        // Explicit same-owner work supersedes speculative growth without
        // blocking the existing turn. No hidden change to the lifetime ledger.
        var ownStop10GH10=new SuefLocalActivityOrder(founderOwner,first09L,
            Id(migrationPair10GG3.Source),PhysicalWorkerActivity.Other);
        // LAB10G-H12: the interaction host owns pending human intent and
        // remembers a deferred AI assessment across accepted openings.
        var interaction10GH12=new SuefDemographicInteractionHost(aiGrowth10GH7,otherOwner09L);
        Assert.Equal(2UL,interaction10GH12.Growth.LifetimePurchases);
        Assert.True(interaction10GH12.TryAddOne());
        var queued10GH12=interaction10GH12.Growth;
        Assert.Throws<ArgumentException>(()=>interaction10GH12.Advance(
            Array.Empty<SuefAiGrowthRequest>(),Array.Empty<SuefFounderStep>()));
        Assert.Equal(queued10GH12,interaction10GH12.Growth);
        Assert.Same(aiBought10GH7.State,aiGrowth10GH7.Current);
        interaction10GH12.CancelAll();
        var deferred10GH10=interaction10GH12.Advance(new[]{founderRequest10GH9},
            Array.Empty<SuefFounderStep>(),activityOrders:new[]{ownStop10GH10});
        Assert.Equal(founderOwner,Assert.Single(deferred10GH10.DeferredOwners));
        Assert.Empty(deferred10GH10.Decisions);
        Assert.Empty(deferred10GH10.Publication.Witness.GrowthOrders);
        Assert.Equal(ownStop10GH10,Assert.Single(deferred10GH10.Publication.Witness.ActivityOrders));
        Assert.Equal(1UL,deferred10GH10.Publication.State.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Console.WriteLine("LAB10G-H10 mixed_turn=true human_multi_buy=true role_overlap_rejected=true owner_deferral=true ordinary_close=true");
        Assert.Equal(deferred10GH10.Publication.State.Revision,interaction10GH12.Growth.OpeningRevision);
        Assert.Equal(0UL,interaction10GH12.Growth.PendingQuantity);
        Assert.True(interaction10GH12.TryAddOne());
        Assert.Equal(new System.Numerics.BigInteger(4),interaction10GH12.Growth.PendingMoneyMicro);
        var retried10GH12=interaction10GH12.Advance(new[]{founderRequest10GH9},Array.Empty<SuefFounderStep>());
        var retryDecision10GH12=Assert.Single(retried10GH12.Decisions);
        Assert.True(retryDecision10GH12.Result.Triggers.HasFlag(SuefAiGrowthTrigger.PlanningInputsChanged));
        Assert.Empty(retried10GH12.DeferredOwners);
        Assert.Equal(3UL,retried10GH12.Publication.State.PurchasedDemography.Get(otherOwner09L).PurchasedWorkers);
        Assert.Equal(0UL,interaction10GH12.Growth.PendingQuantity);
        Assert.Equal(new System.Numerics.BigInteger(8),interaction10GH12.Growth.NextPrice.ExactMoneyMicro);
        Assert.Same(retried10GH12.Publication.State,aiGrowth10GH7.Current);
        Console.WriteLine("LAB10G-H12 fixed_roles=true failed_turn_keeps_intent=true deferred_retry=true lazy_refresh=true ordinary_submission=true");

        // LAB10G-H14: real G3 terrain opportunity competes with growth
        // under the same horizon and reserve; use the ordinary turn path.
        var joint10GH14=new SuefConsecutiveEconomicSession(migrationGenesis10GG3,fast10GG3,
            aiGrowthProvider10GH7,settlement10GB,cycle10GB);
        var jointOpening10GH14=joint10GH14.Advance(Array.Empty<SuefFounderStep>());
        var jointRequest10GH14=founderRequest10GH9 with { MaxMigrationChecks=8 };
        var jointPlan10GH14=joint10GH14.PlanGrowthOnEvents(founderOwner,100_000_000UL,0,2,maxMigrationChecks:8);
        Assert.NotNull(jointPlan10GH14.MigrationCandidate);
        Assert.NotNull(jointPlan10GH14.Assessment!.GrowthQuote);
        var jointMigrationQuote10GH14=jointPlan10GH14.MigrationCandidate!.Score!.Quote;
        Assert.Equal(FoundationEconomicOpportunityComparison.Choose(new[]{
            jointMigrationQuote10GH14,jointPlan10GH14.Assessment.GrowthQuote!},100_000_000UL,
            jointOpening10GH14.State.Treasury.Get(founderOwner).CashScaled),jointPlan10GH14.Assessment.Preferred);
        var reserve10GH14=jointOpening10GH14.State.Treasury.Get(founderOwner).CashScaled;
        var reservedRequest10GH14=jointRequest10GH14 with { MinimumCashScaled=reserve10GH14 };
        var reservePlan10GH14=joint10GH14.PlanGrowthOnEvents(founderOwner,100_000_000UL,reserve10GH14,2,maxMigrationChecks:8);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,reservePlan10GH14.Assessment!.Evidence);
        Assert.NotNull(reservePlan10GH14.SelectedMigration);
        Assert.Null(reservePlan10GH14.Assessment.PurchaseDraft);
        var dominant10GH14=jointMigrationQuote10GH14 with {
            Kind=FoundationEconomicOpportunityKind.ProductiveCapital,
            IncrementalNetIncomePerTurnScaled=jointMigrationQuote10GH14.IncrementalNetIncomePerTurnScaled+1 };
        var advisory10GH14=joint10GH14.PlanGrowthOnEvents(founderOwner,100_000_000UL,reserve10GH14,2,
            new[]{dominant10GH14},maxMigrationChecks:8);
        Assert.Equal(dominant10GH14,advisory10GH14.Assessment!.Preferred!.Quote);
        Assert.Null(advisory10GH14.SelectedMigration);
        Assert.Same(jointOpening10GH14.State,joint10GH14.Current);
        var jointClosed10GH14=joint10GH14.AdvanceWithAiGrowth(new[]{reservedRequest10GH14},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>());
        Assert.Equal(reservePlan10GH14.SelectedMigration!.Value,Assert.Single(jointClosed10GH14.Publication.Witness.Commands));
        Assert.Empty(jointClosed10GH14.Publication.Witness.AutomaticMigrationCommands);
        Assert.Empty(jointClosed10GH14.Publication.Witness.GrowthOrders);
        Assert.Equal(0UL,jointClosed10GH14.Publication.State.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Assert.Equal(reservePlan10GH14.SelectedMigration.Value.Target,
            Assert.Single(jointClosed10GH14.Publication.State.Workers.Workers,w=>w.Id==first09L).TacticalTileId);
        Console.WriteLine("LAB10G-H14 shared_comparator=true cash_reserve=true advisory_priority=true actual_migration=true exclusive_purchase=true");

        // LAB10G-H15: real local capital opportunity under explicit
        // laboratory construction rate, with growth deliberately unaffordable.
        var capitalProvider10GH15=new SuefBoundNaturalLogistics(preparedWorld,
            provider09P.Policy with { ConstructionMoneyMicroPerWholeWork=1_000_000UL },
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(ulong.MaxValue));
        var capitalAi10GH15=new SuefConsecutiveEconomicSession(migrationGenesis10GG3,fast10GG3,
            capitalProvider10GH15,settlement10GB,cycle10GB);
        var capitalOpening10GH15=capitalAi10GH15.Advance(Array.Empty<SuefFounderStep>());
        ulong cashMicro10GH15=checked((ulong)(capitalOpening10GH15.State.Treasury.Get(founderOwner).CashScaled/
            GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        ulong amount10GH15=Math.Min(1_000_000UL,cashMicro10GH15);
        Assert.True(amount10GH15>0UL);
        var request10GH15=new SuefAiGrowthRequest(founderOwner,ulong.MaxValue,0,2,
            ProductiveMoneyMicro:amount10GH15,MaxProductiveChecks:2);
        var capitalPlan10GH15=capitalAi10GH15.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,2,
            productiveMoneyMicro:amount10GH15,maxProductiveChecks:2);
        var selected10GH15=capitalPlan10GH15.SelectedProductive;
        Assert.NotNull(selected10GH15);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,capitalPlan10GH15.Assessment!.Evidence);
        Assert.True(selected10GH15!.Score.Quote.IncrementalNetIncomePerTurnScaled.Sign>0);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(amount10GH15),selected10GH15.Score.Quote.UpfrontMoneyScaled);
        Assert.Same(capitalOpening10GH15.State,capitalAi10GH15.Current);
        var capitalClose10GH15=capitalAi10GH15.AdvanceWithAiGrowth(new[]{request10GH15},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>());
        var capitalProject10GH15=Assert.Single(capitalClose10GH15.Publication.State.ProductiveInfrastructure.Projects);
        Assert.True(capitalProject10GH15.IsActivated);
        Assert.Equal(selected10GH15.Funding.Target,capitalProject10GH15.Target);
        Assert.Equal(selected10GH15.RequiredWorkMicro,capitalProject10GH15.CompletedWorkMicro);
        Assert.Equal(selected10GH15.Funding,Assert.Single(capitalClose10GH15.Publication.Witness.ProductiveFunding));
        Assert.Equal(selected10GH15.Builder,Assert.Single(capitalClose10GH15.Publication.Witness.ProductiveConstruction).Worker);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(amount10GH15),
            capitalClose10GH15.Publication.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Empty(capitalClose10GH15.Publication.Witness.GrowthOrders);
        Console.WriteLine("LAB10G-H15 productive_quote=true native_work=true actual_activation=true exact_debit=true exclusive_action=true");

        // LAB10G-H16: actual cheap terrestrial trade between own adjacent
        // residents, no speculative traffic and no new world generation.
        var logisticsRoster10GH16=new PhysicalWorkerRuntimeState(migrationRoster10GG3.Workers.Concat(new[]{
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(3UL),founderOwner,
                boards.First(p=>p.Value.Contains(migrationPair10GG3.Target)).Key,
                migrationPair10GG3.Choice.Item,1UL,PhysicalWorkerActivity.Other,1_000_000U,
                Id(migrationPair10GG3.Target),PhysicalWorkerOccupation.Unassigned)}),true,true);
        var logisticsGenesis10GH16=SuefGenesisExploration.Create(preparedWorld,roster09L,logisticsRoster10GH16);
        var logisticsProvider10GH16=new SuefBoundNaturalLogistics(preparedWorld,
            provider09P.Policy with { Operating=new FoundationNaturalLogisticsCostPreview(1_000UL,0UL,0UL,100_000UL,125_000UL),
                ConstructionMoneyMicroPerWholeWork=1_000_000UL },
            primaryProduction:primary10GB,purchasedGrowth:new SuefPurchasedGrowthPricePolicy(ulong.MaxValue));
        var logisticsAi10GH16=new SuefConsecutiveEconomicSession(logisticsGenesis10GH16,fast10GG3,
            logisticsProvider10GH16,settlement10GB,cycle10GB);
        var logisticsOpening10GH16=logisticsAi10GH16.Advance(Array.Empty<SuefFounderStep>());
        var logisticsPlan10GH16=logisticsAi10GH16.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,2,
            logisticsMoneyMicro:100UL,maxLogisticsChecks:8);
        var chosen10GH16=logisticsPlan10GH16.SelectedLogistics;
        Assert.NotNull(chosen10GH16);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,logisticsPlan10GH16.Assessment!.Evidence);
        Assert.True(chosen10GH16!.ObservedOwnCargoMicro.Sign>0);
        Assert.True(chosen10GH16.FreeRateSavingMicro>0UL);
        Assert.Equal(chosen10GH16.ObservedOwnCargoMicro*chosen10GH16.FreeRateSavingMicro*
            FoundationPhysicalEconomicAccountingProposal.BasisPoints,chosen10GH16.Score.Quote.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(100UL,chosen10GH16.RequiredWorkMicro);
        Assert.Same(logisticsOpening10GH16.State,logisticsAi10GH16.Current);
        var reserved10GH16=logisticsAi10GH16.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,
            logisticsOpening10GH16.State.Treasury.Get(founderOwner).CashScaled,2,
            logisticsMoneyMicro:100UL,maxLogisticsChecks:8);
        Assert.Null(reserved10GH16.LogisticsCandidate);
        var logisticsClosed10GH16=logisticsAi10GH16.AdvanceWithAiGrowth(new[]{
            new SuefAiGrowthRequest(founderOwner,ulong.MaxValue,0,2,LogisticsMoneyMicro:100UL,MaxLogisticsChecks:8)},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>());
        var road10GH16=Assert.Single(logisticsClosed10GH16.Publication.State.Constructions.Projects);
        Assert.True(road10GH16.IsActivated);
        Assert.Equal(chosen10GH16.Funding.Edge,road10GH16.Edge);
        Assert.Equal(chosen10GH16.RequiredWorkMicro,road10GH16.CompletedWorkMicro);
        Assert.Equal(chosen10GH16.Builder,Assert.Single(logisticsClosed10GH16.Publication.Witness.Construction).Worker);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(100UL),
            logisticsClosed10GH16.Publication.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Empty(logisticsClosed10GH16.Publication.Witness.GrowthOrders);
        Console.WriteLine("LAB10G-H16 observed_own_cargo=true free_rate_saving=true reserve=true native_work=true actual_activation=true exact_debit=true");

        // REC-A3B: same known H16 trade, but canonical nutrition active.
        // Bootstrap production is neutral; current builder H is not.
        // Historical cargo/gross must not be multiplied by current H.
        var logisticsGenesisA3B=SuefGenesisExploration.Create(preparedWorld,roster09L,logisticsRoster10GH16,nutritionPolicyA2);
        var logisticsAiA3B=new SuefConsecutiveEconomicSession(logisticsGenesisA3B,fast10GG3,
            logisticsProvider10GH16,settlement10GB,cycle10GB);
        var logisticsOpeningA3B=logisticsAiA3B.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(logisticsOpening10GH16.Witness.Supply.ToArray(),logisticsOpeningA3B.Witness.Supply.ToArray());
        var logisticsPlanA3B=logisticsAiA3B.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,2,
            logisticsMoneyMicro:100UL,maxLogisticsChecks:8);
        var chosenA3B=logisticsPlanA3B.SelectedLogistics;
        Assert.NotNull(chosenA3B);
        Assert.Equal(chosen10GH16,chosenA3B);
        var builderA3B=Assert.Single(logisticsOpeningA3B.State.Workers.Workers,w=>w.Id==chosenA3B!.Builder);
        Assert.NotEqual(new System.Numerics.BigInteger(1_000_000UL),
            logisticsOpeningA3B.State.HumanEfficiency!.ReadProductionEfficiency(builderA3B,1UL));
        Assert.Equal(chosenA3B.ObservedOwnCargoMicro*chosenA3B.FreeRateSavingMicro*
            FoundationPhysicalEconomicAccountingProposal.BasisPoints,chosenA3B.Score.Quote.IncrementalNetIncomePerTurnScaled);
        Assert.Same(logisticsOpeningA3B.State,logisticsAiA3B.Current);
        var logisticsClosedA3B=logisticsAiA3B.AdvanceWithAiGrowth(new[]{
            new SuefAiGrowthRequest(founderOwner,ulong.MaxValue,0,2,LogisticsMoneyMicro:100UL,MaxLogisticsChecks:8)},
            Array.Empty<SuefGrowthPurchaseDraft>(),Array.Empty<SuefFounderStep>());
        var roadA3B=Assert.Single(logisticsClosedA3B.Publication.State.Constructions.Projects);
        Assert.True(roadA3B.IsActivated);
        Assert.Equal(chosenA3B.Funding.Edge,roadA3B.Edge);
        Assert.Equal(chosenA3B.RequiredWorkMicro,roadA3B.CompletedWorkMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(100UL),
            logisticsClosedA3B.Publication.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Console.WriteLine("RECA3B logistics_no_double_h=true physical_work_unscaled=true actual_activation=true exact_debit=true");

        // LAB10G-H17: all four investment categories must genuinely compete
        // on ONE accepted opening. Retain the isolated G3 migration producer,
        // and add a separate adjacent pair with complementary output.
        // Reuse the prepared G48 geography, not another generated world.
        var avoid10GH17=new[]{migrationPair10GG3.Source,migrationPair10GG3.Target,foreignNode10GG3}
            .SelectMany(n=>Adjacent(n).Append(n)).SelectMany(n=>Adjacent(n).Append(n)).ToHashSet();
        var tradePair10GH17=(from c in topology.Cells
            where Land(c.Id) && !avoid10GH17.Contains(c.Id) &&
                primary10GB.Quote(Id(c.Id),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput>10_000UL
            from n in Adjacent(c.Id)
            where Land(n) && !avoid10GH17.Contains(n) &&
                primary10GB.Quote(Id(n),PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput>10_000UL &&
                new SuefMovementExplorationCandidate(surface,Id(c.Id)).KnownStepEffort(Id(c.Id),Id(n)).HasValue
            select (Source:c.Id,Target:n)).First();
        var jointRoster10GH17=new PhysicalWorkerRuntimeState(migrationRoster10GG3.Workers.Concat(new[]{
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(3UL),founderOwner,
                boards.First(p=>p.Value.Contains(tradePair10GH17.Source)).Key,
                wood10GB,1UL,PhysicalWorkerActivity.Producing,900_000U,Id(tradePair10GH17.Source),PhysicalWorkerOccupation.Forestry),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(4UL),founderOwner,
                boards.First(p=>p.Value.Contains(tradePair10GH17.Target)).Key,
                stone10GB,1UL,PhysicalWorkerActivity.Producing,900_000U,Id(tradePair10GH17.Target),PhysicalWorkerOccupation.Mining)}),true,true);
        var jointGenesis10GH17=SuefGenesisExploration.Create(preparedWorld,roster09L,jointRoster10GH17);
        var jointProvider10GH17=new SuefBoundNaturalLogistics(preparedWorld,logisticsProvider10GH16.Policy,
            primaryProduction:primary10GB,automaticIdleAllocation:true,automaticLocalEvents:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var jointSession10GH17=new SuefConsecutiveEconomicSession(jointGenesis10GH17,fast10GG3,
            jointProvider10GH17,settlement10GB,cycle10GB);
        var opening10GH17=jointSession10GH17.Advance(Array.Empty<SuefFounderStep>());
        var cash10GH17=opening10GH17.State.Treasury.Get(founderOwner).CashScaled;
        ulong amount10GH17=Math.Min(1_000_000UL,checked((ulong)(cash10GH17/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro)));
        Assert.True(amount10GH17>=100UL);
        var request10GH17=new SuefAiGrowthRequest(founderOwner,ulong.MaxValue,0,3,
            MaxMigrationChecks:32,ProductiveMoneyMicro:amount10GH17,MaxProductiveChecks:8,
            LogisticsMoneyMicro:100UL,MaxLogisticsChecks:16);
        var batch10GH17=jointSession10GH17.PlanAiGrowthBatch(new[]{request10GH17});
        var result10GH17=Assert.Single(batch10GH17.Decisions).Result;
        Assert.Equal(SuefAiGrowthEvidence.Complete,result10GH17.Assessment!.Evidence);
        Assert.NotNull(result10GH17.Assessment.GrowthQuote);
        Assert.NotNull(result10GH17.MigrationCandidate);
        Assert.NotNull(result10GH17.ProductiveCandidate);
        Assert.NotNull(result10GH17.LogisticsCandidate);
        var quotes10GH17=new[]{result10GH17.Assessment.GrowthQuote!,
            result10GH17.MigrationCandidate!.Score!.Quote,result10GH17.ProductiveCandidate!.Score.Quote,
            result10GH17.LogisticsCandidate!.Score.Quote};
        Assert.Equal(4,quotes10GH17.Select(q=>q.Kind).Distinct().Count());
        var best10GH17=FoundationEconomicOpportunityComparison.Choose(quotes10GH17,request10GH17.HorizonMicro,cash10GH17);
        Assert.NotNull(best10GH17);
        Assert.Equal(best10GH17,result10GH17.Assessment.Preferred);
        Assert.Equal(1,new[]{result10GH17.Assessment.PurchaseDraft is not null,
            result10GH17.SelectedMigration.HasValue,result10GH17.SelectedProductive is not null,
            result10GH17.SelectedLogistics is not null}.Count(x=>x));
        // No investment is obligatory merely because all categories exist.
        var short10GH17=jointSession10GH17.PlanAiGrowthBatch(new[]{request10GH17 with { HorizonMicro=1UL }});
        Assert.Null(Assert.Single(short10GH17.Decisions).Result.Assessment!.Preferred);
        Assert.Empty(short10GH17.PurchaseDrafts);
        Assert.Same(opening10GH17.State,jointSession10GH17.Current);

        var host10GH17=new SuefDemographicInteractionHost(jointSession10GH17,otherOwner09L);
        Assert.True(host10GH17.TryAddOne());
        Assert.True(host10GH17.TryAddOne());
        jointSession10GH17.MeasureTurnPhases=true;
        var measured11A=GateBMeasure(()=>host10GH17.Advance(new[]{request10GH17},Array.Empty<SuefFounderStep>()));
        var close10GH17=measured11A.Value;
        var phase11A=jointSession10GH17.LastTurnPhaseMetrics!;
        Assert.NotNull(phase11A.Proposal);
        Assert.True(phase11A.Proposal.Value.AllocatedBytes>0L);
        Assert.True(phase11A.Verification.AllocatedBytes>0L);
        Console.WriteLine(FormattableString.Invariant(
            $"LAB11A existing_fixture=true total_ms={measured11A.Ms:F3} total_bytes={measured11A.Bytes} proposal_ms={phase11A.Proposal.Value.Milliseconds:F3} proposal_bytes={phase11A.Proposal.Value.AllocatedBytes} verify_ms={phase11A.Verification.Milliseconds:F3} verify_bytes={phase11A.Verification.AllocatedBytes} publish_ms={phase11A.Publication.Milliseconds:F3} publish_bytes={phase11A.Publication.AllocatedBytes}"));
        var witness10GH17=close10GH17.Publication.Witness;
        var state10GH17=close10GH17.Publication.State;
        Assert.Equal(best10GH17,Assert.Single(close10GH17.Decisions).Result.Assessment!.Preferred);
        Assert.Empty(close10GH17.DeferredOwners);
        Assert.Equal(1,witness10GH17.Commands.Count(s=>s.Owner==founderOwner)+
            witness10GH17.Funding.Count(s=>s.Investor==founderOwner)+
            witness10GH17.ProductiveFunding.Count(s=>s.Investor==founderOwner)+
            witness10GH17.GrowthOrders.Count(s=>s.Owner==founderOwner));
        Assert.Equal(best10GH17!.Quote.Kind==FoundationEconomicOpportunityKind.Expansion?1:0,
            witness10GH17.Commands.Count);
        Assert.Equal(best10GH17.Quote.Kind==FoundationEconomicOpportunityKind.Logistics?1:0,
            witness10GH17.Funding.Count);
        Assert.Equal(best10GH17.Quote.Kind==FoundationEconomicOpportunityKind.ProductiveCapital?1:0,
            witness10GH17.ProductiveFunding.Count);
        Assert.Equal(best10GH17.Quote.Kind==FoundationEconomicOpportunityKind.DemographicGrowth?1UL:0UL,
            state10GH17.PurchasedDemography.Get(founderOwner).PurchasedWorkers);
        Assert.Equal(best10GH17.Quote.UpfrontMoneyScaled,
            state10GH17.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled+
            state10GH17.Treasury.Get(founderOwner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(2UL,state10GH17.PurchasedDemography.Get(otherOwner09L).PurchasedWorkers);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            state10GH17.Treasury.Get(otherOwner09L).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(0UL,host10GH17.Growth.PendingQuantity);
        Assert.False(batch10GH17.IsCurrent);
        using var archive10GH17=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive10GH17,jointSession10GH17);
        var replay10GH17=SuefEconomicReplayArchive.Read(new MemoryStream(archive10GH17.ToArray()),
            preparedWorld,fast10GG3,jointProvider10GH17,settlement10GB,cycle10GB);
        Assert.Equal(close10GH17.Publication.Hash,genesisHasher.Compute(replay10GH17.Current));
        // LAB11D: independently calculate each individual sale's price
        // from final shared demand and delivery, including all buyers.
        // Reuse H17 close; do not introduce a new market solve.
        var sales11D=close10GH17.Publication.Economic.Result.Market.Sales;
        var sharedDemand11D=witness10GH17.Demand.GroupBy(d=>(d.Tile,d.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        var sharedDelivered11D=sales11D.GroupBy(s=>(s.Destination,s.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro)));
        foreach(var sale11D in sales11D)
        {
            var key11D=(sale11D.Destination,sale11D.Commodity);
            var expectedPrice11D=checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                new System.Numerics.BigInteger(sharedDemand11D[key11D])*1_000_000UL*1_000_000UL/sharedDelivered11D[key11D]));
            Assert.Equal(expectedPrice11D,sale11D.PriceMicro);
            Assert.Equal(new System.Numerics.BigInteger(sale11D.GoodsMicro)*expectedPrice11D*
                FoundationPhysicalEconomicAccountingProposal.BasisPoints,sale11D.GrossScaled);
        }
        Console.WriteLine($"LAB11D exact_shared_price=true sales={sales11D.Count} served_markets={sharedDelivered11D.Count} replay_equal=true");
        Console.WriteLine($"LAB10G-H17 four_real_quotes=true winner={best10GH17.Quote.Kind} exclusive_ai_action=true no_forced_investment=true human_multi_buy=true exact_debits=true replay_equal=true");

        // LAB12A: operate a genuine owner-scoped session from turn zero.
        // Reuse the prepared geography, roster and native policy from H17.
        var session12A=new SuefConsecutiveEconomicSession(jointGenesis10GH17,fast10GG3,
            jointProvider10GH17,settlement10GB,cycle10GB);
        var player12A=new SuefPlayerSession(session12A,founderOwner,new[]{
            new SuefAiGrowthRequest(otherOwner09L,1UL,0,2)});
        var turnZero12A=player12A.Snapshot();
        Assert.Equal(0UL,turnZero12A.Turn);
        Assert.Equal(System.Numerics.BigInteger.Zero,turnZero12A.CashScaled);
        Assert.Equal(3,turnZero12A.Workers.Count);
        Assert.DoesNotContain(turnZero12A.Workers,w=>w.Worker==new PhysicalWorkerId(2UL));
        Assert.Equal(session12A.VisibilityFor(founderOwner).KnownByScouts,
            turnZero12A.Tiles.Select(n=>n.Tile).ToArray());
        Assert.All(turnZero12A.Tiles,n=>Assert.Equal(surface.TerrainAt(n.Tile.FineStrategicCellId),n.Terrain));
        Assert.False(player12A.TryBuyWorker());
        Assert.Throws<ArgumentException>(()=>player12A.QueueMove(new PhysicalWorkerId(2UL),Id(migrationPair10GG3.Target)));
        Assert.Empty(player12A.Snapshot().PendingMoves);
        player12A.Advance();
        var opening12A=player12A.Snapshot();
        Assert.Equal(1UL,opening12A.Turn);
        Assert.Equal(session12A.Current.Treasury.Get(founderOwner).CashScaled,opening12A.CashScaled);
        Assert.Equal(session12A.VisibilityFor(founderOwner).KnownByScouts
            .Concat(session12A.VisibilityFor(founderOwner).Visible).Distinct()
            .OrderBy(n=>n.FineStrategicCellId.Value),opening12A.Tiles.Select(n=>n.Tile));
        Assert.True(player12A.TryBuyWorker());
        Assert.True(player12A.TryBuyWorker());
        var before12A=session12A.Current;
        player12A.QueueMove(first09L,Id(migrationPair10GG3.Target));
        Assert.Equal(Id(migrationPair10GG3.Source),Assert.Single(player12A.Snapshot().PendingMoves).Origin);
        Assert.Throws<ArgumentException>(()=>player12A.QueueMove(first09L,Id(migrationPair10GG3.Source)));
        Assert.Equal(Id(migrationPair10GG3.Target),Assert.Single(player12A.Snapshot().PendingMoves).Target);
        Assert.Equal(2UL,player12A.Growth.PendingQuantity);
        Assert.True(player12A.CancelMove(first09L));
        Assert.False(player12A.CancelMove(first09L));
        player12A.QueueMove(first09L,Id(migrationPair10GG3.Target));
        Assert.Same(before12A,session12A.Current);
        player12A.Advance();
        var accepted12A=player12A.Snapshot();
        Assert.Equal(2UL,accepted12A.Turn);
        Assert.Equal(5,accepted12A.Workers.Count);
        Assert.Equal(Id(migrationPair10GG3.Target),Assert.Single(accepted12A.Workers,w=>w.Worker==first09L).Tile);
        Assert.Empty(accepted12A.PendingMoves);
        Assert.Equal(0UL,player12A.Growth.PendingQuantity);
        Assert.Equal(2UL,player12A.Growth.LifetimePurchases);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),
            session12A.Current.Treasury.Get(founderOwner).TotalDemographicPurchaseDebitsScaled);
        Assert.Equal(0UL,turnZero12A.Turn);
        Assert.Equal(3,turnZero12A.Workers.Count);
        Console.WriteLine("LAB12A turn_zero=true owner_scope=true terrain_scope=true move_draft=true invalid_edit_preserved=true human_multi_buy=true ordinary_close=true immutable_snapshot=true");

        // LAB12B: composition is independent of fixture founder coordinates.
        // Reuse generated G48 geography; one actual first turn, no new world.
        var newOwners12B=Enumerable.Range(1,7).Select(i=>new CivilizationId((ulong)i)).ToArray();
        var newRoster12B=new CivilizationRuntimeState(newOwners12B.Reverse());
        var newSettlement12B=new FoundationAuthoritativeEconomicSettlementPolicy(demand10GB,cargo10GB,
            newOwners12B.Select(o=>new FoundationPhysicalEconomicTaxRate(o,100U)).ToArray());
        var newRules12B=new SuefNewGameRules(fast10GG3,jointProvider10GH17.Policy,primary10GB.References,
            newSettlement12B,cycle10GB,new SuefPurchasedGrowthPricePolicy(1UL),500U);
        var newAi12B=newOwners12B.Where(o=>o!=founderOwner)
            .Select(o=>new SuefAiGrowthRequest(o,1UL,0,2)).ToArray();
        var newGame12B=SuefNewGame.StartPrepared(preparedWorld,newRules12B,newRoster12B,founderOwner,newAi12B);
        var newOpening12B=newGame12B.Session.Current;
        Assert.Equal(0UL,newGame12B.Player.Snapshot().Turn);
        Assert.Single(newGame12B.Player.Snapshot().Workers);
        Assert.Equal(7,newOpening12B.Workers.Workers.Count);
        Assert.Equal(7,newOpening12B.Workers.Workers.Select(w=>w.TacticalTileId).Distinct().Count());
        Assert.All(newOpening12B.Workers.Workers,w=>{
            Assert.True(Land(w.TacticalTileId!.Value.FineStrategicCellId));
            Assert.Contains(w.TacticalTileId.Value.FineStrategicCellId,boards[w.CellId]);
            Assert.True(primary10GB.Quote(w.TacticalTileId.Value,w.Occupation!.Value,w.Commodity).WholeTurnOutput>0UL);
            Assert.False(w.BirthWaitTurns.HasValue);
        });
        var repeatedFounders12B=SuefNewGame.PlaceFounders(preparedWorld,primary10GB,new CivilizationRuntimeState(newOwners12B));
        Assert.Equal(newOpening12B.Workers.Workers.ToArray(),repeatedFounders12B.Workers.ToArray());
        Assert.Equal(newGame12B.Session.VisibilityFor(founderOwner).KnownByScouts,
            newGame12B.Player.Snapshot().Tiles.Select(n=>n.Tile).ToArray());
        newGame12B.Player.Advance();
        Assert.Equal(1UL,newGame12B.Player.Snapshot().Turn);
        Assert.Equal(7,newGame12B.Session.Current.Workers.Workers.Count);
        Assert.True(newGame12B.Player.Snapshot().CashScaled.Sign>0);
        Assert.Equal(0UL,newGame12B.Player.Growth.LifetimePurchases);
        Assert.Equal(7,Assert.Single(newGame12B.Session.Accepted).Witness.Supply.Count);
        Console.WriteLine("LAB12B procedural_founders=true civs=7 one_worker_each=true distinct_land=true deterministic=true scoped_fog=true first_economic_turn=true");

        // REC-A4A: real procedural start with nutrition enabled, no second
        // geography generation. Each initially isolated founder can produce
        // an actual crop rather than relying on nonexistent imports.
        var nutritionRulesA4=newRules12B with { Nutrition=nutritionPolicyA2 };
        var nutritionGameA4=SuefNewGame.StartPrepared(preparedWorld,nutritionRulesA4,newRoster12B,founderOwner,newAi12B);
        var genesisStateA4=nutritionGameA4.Session.Current;
        var foundersA4=genesisStateA4.Workers.Workers;
        Assert.Null(newOpening12B.HumanEfficiency);
        Assert.Null(Assert.Single(newGame12B.Player.Snapshot().Workers).HumanEfficiencyMicro);
        var ownOpeningA4=Assert.Single(nutritionGameA4.Player.Snapshot().Workers);
        Assert.Equal<System.Numerics.BigInteger?>(new System.Numerics.BigInteger(1_000_000UL),ownOpeningA4.HumanEfficiencyMicro);
        Assert.Equal(founderOwner,nutritionGameA4.Player.Snapshot().Owner);
        Assert.Equal(0UL,nutritionGameA4.Player.Snapshot().Turn);
        Assert.Equal(7,foundersA4.Count);
        Assert.Equal(7,foundersA4.Select(w=>w.TacticalTileId).Distinct().Count());
        Assert.Equal(newOwners12B,foundersA4.Select(w=>w.Owner));
        Assert.Equal(0UL,genesisStateA4.HumanEfficiency!.SourceCycle);
        Assert.All(foundersA4,w=>{
            Assert.Equal(PhysicalWorkerOccupation.Agriculture,w.Occupation);
            Assert.Equal(new System.Numerics.BigInteger(1_000_000UL),
                genesisStateA4.HumanEfficiency.ReadProductionEfficiency(w,0UL));
            var node=w.TacticalTileId!.Value;
            Assert.True(Land(node.FineStrategicCellId));
            ulong best=primary10GB.Crops.Values.Max(item=>
                primary10GB.Quote(node,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput);
            Assert.True(best>0UL);
            Assert.Equal(best,primary10GB.Quote(node,PhysicalWorkerOccupation.Agriculture,w.Commodity).WholeTurnOutput);
        });
        var repeatedA4=SuefNewGame.PlaceFounders(preparedWorld,primary10GB,
            new CivilizationRuntimeState(newOwners12B),requireAgriculturalStart:true);
        Assert.Equal(foundersA4.ToArray(),repeatedA4.Workers.ToArray());
        using var zeroArchiveA4=new MemoryStream();
        SuefEconomicReplayArchive.Write(zeroArchiveA4,nutritionGameA4.Session);
        var zeroRestoredA4=SuefEconomicReplayArchive.Read(new MemoryStream(zeroArchiveA4.ToArray()),
            preparedWorld,nutritionRulesA4.Time,nutritionGameA4.Session.CurrentProvider,
            nutritionRulesA4.Settlement,nutritionRulesA4.Cycle);
        Assert.Equal(genesisHasher.Compute(genesisStateA4),genesisHasher.Compute(zeroRestoredA4.Current));

        nutritionGameA4.Player.Advance();
        var firstA4=Assert.Single(nutritionGameA4.Session.Accepted);
        Assert.Equal(1UL,nutritionGameA4.Player.Snapshot().Turn);
        var hFirstA4=firstA4.State.HumanEfficiency!;
        Assert.Equal(7,hFirstA4.Records.Count);
        var ownFirstA4=Assert.Single(nutritionGameA4.Player.Snapshot().Workers);
        Assert.Equal(ownOpeningA4.Worker,ownFirstA4.Worker);
        Assert.Equal<System.Numerics.BigInteger?>(Assert.Single(hFirstA4.Records,r=>r.Worker==ownFirstA4.Worker).EfficiencyMicro,
            ownFirstA4.HumanEfficiencyMicro);
        Assert.All(hFirstA4.Records,r=>Assert.True(r.EfficiencyMicro.Sign>0,
            $"Founder {r.Worker.Value} had no actual food after first close."));
        Assert.Equal(7,firstA4.Witness.Supply.Count);
        Assert.All(firstA4.Witness.Supply,l=>Assert.Equal(
            primary10GB.Quote(l.Tile,PhysicalWorkerOccupation.Agriculture,l.Commodity).WholeTurnOutput,
            l.CapacityMicroPerTurn));
        var intakeA4=firstA4.ReadNutrition(1_000_000UL,11UL,25UL);
        Assert.Equal(hFirstA4.Records.ToArray(),intakeA4.Records.ToArray());
        Assert.All(foundersA4,w=>Assert.Contains(intakeA4.Intake,i=>i.Worker==w.Id&&i.ConsumedMicro>0UL));

        nutritionGameA4.Player.Advance();
        var secondA4=nutritionGameA4.Session.Accepted[1];
        Assert.Equal(2UL,nutritionGameA4.Player.Snapshot().Turn);
        Assert.Equal(7,secondA4.State.Workers.Workers.Count);
        var ownSecondA4=Assert.Single(nutritionGameA4.Player.Snapshot().Workers);
        Assert.Equal(ownOpeningA4.Worker,ownSecondA4.Worker);
        Assert.Equal<System.Numerics.BigInteger?>(Assert.Single(secondA4.State.HumanEfficiency!.Records,r=>r.Worker==ownSecondA4.Worker).EfficiencyMicro,
            ownSecondA4.HumanEfficiencyMicro);
        Assert.All(secondA4.State.HumanEfficiency!.Records,r=>Assert.True(r.EfficiencyMicro.Sign>0,
            $"Founder {r.Worker.Value} had no actual food after second close."));
        Assert.Empty(secondA4.Witness.Commands);
        Assert.Empty(secondA4.Witness.GrowthOrders);
        Assert.Empty(secondA4.Witness.ProductiveFunding);
        Assert.Empty(secondA4.Witness.Funding);
        var expectedA4=secondA4.Witness.Timeline.Where(t=>t.Activity==PhysicalWorkerActivity.Producing)
            .GroupBy(t=>(t.Worker,t.Node,t.Occupation))
            .Select(g=>{
                // Stationary allocation can change occupation at time zero.
                var worker=Assert.Single(secondA4.State.Workers.Workers,w=>w.Id==g.Key.Worker);
                var technical=primary10GB.QuoteWithCapital(firstA4.State,worker.Owner,g.Key.Node,
                    g.Key.Occupation,worker.Commodity).WholeTurnOutput;
                ulong duration=g.Aggregate(0UL,(sum,t)=>checked(sum+t.DurationMicro));
                return (worker.Owner,g.Key.Node,worker.Commodity,Goods:checked((ulong)
                    FoundationRootNutritionFixedPoint.ProjectGoods(technical,duration,
                        hFirstA4.ReadProductionEfficiency(worker,1UL))));
            }).Where(x=>x.Goods>0UL).GroupBy(x=>(x.Owner,x.Node,x.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,x)=>checked(sum+x.Goods)));
        Assert.Equal(expectedA4.Count,secondA4.Witness.Supply.Count);
        Assert.All(secondA4.Witness.Supply,l=>Assert.Equal(expectedA4[(l.Owner,l.Tile,l.Commodity)],l.CapacityMicroPerTurn));
        Console.WriteLine($"RECA4A procedural_food_start=true civs=7 first_positive_h=true second_positive_h=true prior_h_supply=true zero_turn_replay=true first_h_min={hFirstA4.Records.Min(r=>r.EfficiencyMicro)} second_h_min={secondA4.State.HumanEfficiency.Records.Min(r=>r.EfficiencyMicro)}");


        // LAB15A: opt-in mineral composition reuses G48 and complete
        // economy. Founders retain basic roles and identical placement.
        var mineralRules15A=newRules12B with {
            Settlement=new FoundationAuthoritativeEconomicSettlementPolicy(demand10GC,cargo10GC,
                newOwners12B.Select(o=>new FoundationPhysicalEconomicTaxRate(o,100U)).ToArray()),
            Cycle=cycle10GC,MineralYieldMicro=1_250_000UL};
        Assert.Throws<ArgumentException>(()=>SuefNewGame.StartPrepared(preparedWorld,
            newRules12B with {MineralYieldMicro=1_250_000UL},newRoster12B,founderOwner,newAi12B));
        var mineralGame15A=SuefNewGame.StartPrepared(preparedWorld,mineralRules15A,newRoster12B,founderOwner,newAi12B);
        var configuredPrimary15A=mineralGame15A.Session.CurrentProvider.PrimaryProduction!;
        Assert.NotNull(configuredPrimary15A.Minerals);
        Assert.Equal(minerals10GC.Digest,configuredPrimary15A.Minerals!.Digest);
        Assert.Equal(newOpening12B.Workers.Workers.ToArray(),mineralGame15A.Session.Current.Workers.Workers.ToArray());
        var viable15A=(from cell in topology.Cells where Land(cell.Id)
            let best=roles14C2.OrderByDescending(r=>primary10GB.Quote(Id(cell.Id),r.Role,r.Item).WholeTurnOutput).First()
            where primary10GB.Quote(Id(cell.Id),best.Role,best.Item).WholeTurnOutput>0UL
            from mineral in FoundationMineralCommodityCatalog.Minerals
            where minerals10GC.Quote(Id(cell.Id),mineral).WholeTurnOutput>0UL
            select (Node:cell.Id,Role:best.Role,Item:best.Item,Mineral:mineral)).First();
        var ore15A=FoundationMineralCommodityCatalog.CommodityFor(viable15A.Mineral);
        var oreRoster15A=new PhysicalWorkerRuntimeState(new[]{
            new PhysicalWorkerRuntimeRecord(first09L,founderOwner,boards.First(p=>p.Value.Contains(viable15A.Node)).Key,
                viable15A.Item,1UL,PhysicalWorkerActivity.Producing,900_000U,Id(viable15A.Node),viable15A.Role),
            primaryRoster10GB.Workers.Single(w=>w.Owner==otherOwner09L)},true,true);
        var oreSession15A=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,oreRoster15A),speed10GB,
            mineralGame15A.Session.CurrentProvider,settlement10GC,cycle10GC);
        var orePlayer15A=new SuefPlayerSession(oreSession15A,founderOwner,new[]{
            new SuefAiGrowthRequest(otherOwner09L,1UL,0,2)});
        Assert.Empty(orePlayer15A.ProductionChoices(new PhysicalWorkerId(2UL)));
        var localOres15A=orePlayer15A.ProductionChoices(first09L)
            .Where(c=>FoundationMineralCommodityCatalog.TryGetMineral(c.Commodity,out _)).ToArray();
        Assert.Equal(FoundationMineralCommodityCatalog.Minerals.Where(m=>minerals10GC.Quote(Id(viable15A.Node),m).WholeTurnOutput>0UL)
            .Select(FoundationMineralCommodityCatalog.CommodityFor).OrderBy(c=>c.Value),
            localOres15A.Select(c=>c.Commodity));
        var before15A=oreSession15A.Current;
        orePlayer15A.QueueProduction(first09L,PhysicalWorkerOccupation.Mining,ore15A);
        Assert.Same(before15A,oreSession15A.Current);
        orePlayer15A.Advance();
        Assert.Equal(ore15A,Assert.Single(orePlayer15A.Snapshot().Workers).Commodity);
        Assert.Contains(Assert.Single(oreSession15A.Accepted).Witness.Supply,
            l=>l.Owner==founderOwner && l.Commodity==ore15A && l.CapacityMicroPerTurn>0UL);
        Assert.Empty(orePlayer15A.Snapshot().PendingProduction);
        Console.WriteLine("LAB15A opt_in=true founder_stable=true local_ore=true native_supply=true owner_scope=true");

        // LAB15B: reuse the accepted mineral player and existing funded
        // construction policy. Exact target identity survives cancel/requeue.
        var target15B=new FoundationProductiveTarget(Id(viable15A.Node),FoundationProductiveActivity.Mining,viable15A.Mineral);
        var choices15B=orePlayer15A.ProductiveFundingChoices(first09L);
        Assert.Contains(target15B,choices15B);
        Assert.Empty(orePlayer15A.ProductiveFundingChoices(new PhysicalWorkerId(2UL)));
        var absentMineral15B=FoundationMineralCommodityCatalog.Minerals.First(m=>
            !configuredPrimary15A.SupportsTarget(new(Id(viable15A.Node),FoundationProductiveActivity.Mining,m)));
        var absentTarget15B=new FoundationProductiveTarget(Id(viable15A.Node),FoundationProductiveActivity.Mining,absentMineral15B);
        Assert.DoesNotContain(absentTarget15B,choices15B);
        Assert.Throws<ArgumentException>(()=>orePlayer15A.QueueProductiveFunding(first09L,absentTarget15B,1UL));
        var secondTarget15B=choices15B.FirstOrDefault(c=>c!=target15B && c.Activity==FoundationProductiveActivity.Mining);
        // The geography need not expose two ores at every deposit; use a
        // distinct supported local activity if there is no second mining pool.
        if(!secondTarget15B.IsValid) secondTarget15B=choices15B.First(c=>c!=target15B);
        var opening15B=oreSession15A.Current;
        var initialQuote15B=configuredPrimary15A.QuoteWithCapital(opening15B,founderOwner,target15B.Node,
            PhysicalWorkerOccupation.Mining,ore15A).WholeTurnOutput;
        var stoneQuote15B=configuredPrimary15A.QuoteWithCapital(opening15B,founderOwner,target15B.Node,
            PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput;
        orePlayer15A.QueueProductiveFunding(first09L,secondTarget15B,1UL);
        orePlayer15A.QueueProductiveFunding(first09L,target15B,1UL);
        orePlayer15A.QueueProductiveWork(first09L,target15B);
        orePlayer15A.CancelProductiveFunding(first09L,secondTarget15B);
        Assert.Equal(target15B,Assert.Single(orePlayer15A.Snapshot().PendingProductiveFunding).Target);
        Assert.Equal(target15B,Assert.Single(orePlayer15A.Snapshot().PendingProductiveWork).Target);
        orePlayer15A.CancelProductiveFunding(first09L,target15B);
        Assert.Empty(orePlayer15A.Snapshot().PendingProductiveWork);
        orePlayer15A.QueueProductiveFunding(first09L,target15B,1UL);
        orePlayer15A.QueueProductiveWork(first09L,target15B);
        Assert.Same(opening15B,oreSession15A.Current);
        orePlayer15A.Advance();
        var completed15B=Assert.Single(orePlayer15A.Snapshot().OwnProductiveProjects);
        Assert.Equal(target15B,completed15B.Target);
        Assert.True(completed15B.IsActivated);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
            oreSession15A.Current.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(1UL,oreSession15A.Current.ProductiveInfrastructure.Read(target15B).ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL,oreSession15A.Current.ProductiveInfrastructure.Read(secondTarget15B).ActivatedCapitalMoneyMicro);
        Assert.Equal(stoneQuote15B,configuredPrimary15A.QuoteWithCapital(oreSession15A.Current,founderOwner,target15B.Node,
            PhysicalWorkerOccupation.Mining,stone10GB).WholeTurnOutput);
        Assert.True(configuredPrimary15A.QuoteWithCapital(oreSession15A.Current,founderOwner,target15B.Node,
            PhysicalWorkerOccupation.Mining,ore15A).WholeTurnOutput>=initialQuote15B);
        Assert.Contains(orePlayer15A.Map(1L).ProductiveAssets,a=>a.Target==target15B && a.Phase==SuefInfrastructurePhase.Active);
        Assert.Empty(orePlayer15A.Snapshot().PendingProductiveFunding);
        Assert.Empty(orePlayer15A.Snapshot().PendingProductiveWork);
        Console.WriteLine("LAB15B mineral_target=true independent_pool=true cancel=true native_activation=true exact_debit=true");

        // LAB15C: owner-local assessment only; no geology from scout or
        // trade visibility alone, no independent discovery state or turn.
        var assessment15C=orePlayer15A.Snapshot();
        var assessedTile15C=Assert.Single(assessment15C.Tiles,n=>n.Tile==target15B.Node);
        Assert.NotNull(assessedTile15C.LocalMinerals);
        Assert.Contains(assessedTile15C.LocalMinerals!,m=>m.Mineral==viable15A.Mineral && m.ExtractionViable);
        Assert.DoesNotContain(assessedTile15C.LocalMinerals!,m=>m.Mineral==absentMineral15B);
        Assert.Equal(FoundationMineralCommodityCatalog.Minerals.Where(m=>
            configuredPrimary15A.SupportsTarget(new(target15B.Node,FoundationProductiveActivity.Mining,m))),
            assessedTile15C.LocalMinerals!.Select(m=>m.Mineral));
        Assert.All(assessedTile15C.LocalMinerals!,m=>Assert.Equal(
            configuredPrimary15A.QuoteWithCapital(oreSession15A.Current,founderOwner,target15B.Node,
                PhysicalWorkerOccupation.Mining,FoundationMineralCommodityCatalog.CommodityFor(m.Mineral)).WholeTurnOutput>0UL,
            m.ExtractionViable));
        Assert.Contains(assessment15C.Tiles,n=>n.Tile!=target15B.Node);
        Assert.All(assessment15C.Tiles.Where(n=>n.Tile!=target15B.Node),n=>Assert.Null(n.LocalMinerals));
        Assert.All(newGame12B.Player.Snapshot().Tiles,n=>Assert.Null(n.LocalMinerals));
        var beforeMap15C=oreSession15A.Current;
        var map15C=orePlayer15A.Map(1L);
        var mapAssessed15C=Assert.Single(map15C.Tiles,n=>n.State.Tile==target15B.Node);
        Assert.Equal(assessedTile15C.LocalMinerals!.ToArray(),mapAssessed15C.State.LocalMinerals!.ToArray());
        Assert.All(map15C.Tiles.Where(n=>n.State.Tile!=target15B.Node),n=>Assert.Null(n.State.LocalMinerals));
        Assert.Same(beforeMap15C,oreSession15A.Current);
        Console.WriteLine("LAB15C resident_scope=true absent_distinct=true viable_quote=true read_only=true map_scope=true");

        // REC-A4C: combined explicit mineral/nutrition composition. No
        // extra world generation, geological model, subsidy or new H law.
        var mineralNutritionRulesA4C=mineralRules15A with {Nutrition=nutritionPolicyA2};
        var mineralNutritionGameA4C=SuefNewGame.StartPrepared(preparedWorld,mineralNutritionRulesA4C,
            newRoster12B,founderOwner,newAi12B);
        var combinedOpeningA4C=mineralNutritionGameA4C.Session.Current;
        var combinedProviderA4C=mineralNutritionGameA4C.Session.CurrentProvider;
        Assert.Equal(foundersA4.ToArray(),combinedOpeningA4C.Workers.Workers.ToArray());
        Assert.Equal(minerals10GC.Digest,combinedProviderA4C.PrimaryProduction!.Minerals!.Digest);
        Assert.True(combinedOpeningA4C.HumanEfficiency!.AppliesToProduction);
        Assert.Equal(20,mineralNutritionRulesA4C.Settlement.Demand.Commodities.Count);
        Assert.Equal(7,combinedOpeningA4C.Workers.Workers.Count);
        Assert.Equal<System.Numerics.BigInteger?>(new System.Numerics.BigInteger(1_000_000UL),
            Assert.Single(mineralNutritionGameA4C.Player.Snapshot().Workers).HumanEfficiencyMicro);

        // Actual local deposit and positive crop on the same tile. One
        // foreign farmer supplies both residents; the other is explicitly
        // idle for the first turn. Demand/presence still exists, and the
        // idle buyer has neither sales receipts nor treasury cash.
        var depositA4C=(from cell in topology.Cells where Land(cell.Id)
            let crop=primary10GB.Crops.Values.OrderByDescending(item=>
                primary10GB.Quote(Id(cell.Id),PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)
                .ThenBy(item=>item.Value).First()
            where primary10GB.Quote(Id(cell.Id),PhysicalWorkerOccupation.Agriculture,crop).WholeTurnOutput>0UL
            from mineral in FoundationMineralCommodityCatalog.Minerals
            where minerals10GC.Quote(Id(cell.Id),mineral).WholeTurnOutput>0UL
            select (Node:cell.Id,Crop:crop,Mineral:mineral)).First();
        var nodeA4C=Id(depositA4C.Node);
        var oreA4C=FoundationMineralCommodityCatalog.CommodityFor(depositA4C.Mineral);
        var regionA4C=boards.First(p=>p.Value.Contains(depositA4C.Node)).Key;
        var minerA4C=new PhysicalWorkerRuntimeRecord(first09L,founderOwner,regionA4C,oreA4C,1UL,
            PhysicalWorkerActivity.Producing,900_000U,nodeA4C,PhysicalWorkerOccupation.Mining);
        var farmerA4C=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(2UL),otherOwner09L,regionA4C,
            depositA4C.Crop,1UL,PhysicalWorkerActivity.Producing,900_000U,nodeA4C,PhysicalWorkerOccupation.Agriculture);
        var peopleA4C=new PhysicalWorkerRuntimeState(new[]{minerA4C,farmerA4C},true,true);
        var accessSessionA4C=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,peopleA4C,nutritionPolicyA2),
            speed10GB,combinedProviderA4C,settlement10GC,cycle10GC);
        var idleA4C=accessSessionA4C.Advance(Array.Empty<SuefFounderStep>(),
            activityOrders:new[]{new SuefLocalActivityOrder(founderOwner,first09L,nodeA4C,PhysicalWorkerActivity.Other)});
        Assert.DoesNotContain(idleA4C.Witness.Supply,l=>l.Owner==founderOwner);
        Assert.DoesNotContain(idleA4C.Witness.Lines,l=>l.Seller==founderOwner);
        Assert.True(idleA4C.State.Treasury.Get(founderOwner).CashScaled.IsZero);
        Assert.Contains(idleA4C.Witness.Demand,d=>d.Owner==founderOwner&&d.Commodity==depositA4C.Crop&&d.DemandMicro>0UL);
        var receivedA4C=Assert.Single(idleA4C.Witness.Lines,l=>l.Buyer==founderOwner&&l.Commodity==depositA4C.Crop);
        Assert.Equal(otherOwner09L,receivedA4C.Seller);
        Assert.Equal(nodeA4C,receivedA4C.BuyerTile);
        Assert.True(receivedA4C.GoodsMicro>0UL);
        var idleFoodA4C=Assert.Single(idleA4C.ReadNutrition(1_000_000UL,11UL,25UL).Intake,
            i=>i.Worker==first09L&&i.Commodity==depositA4C.Crop);
        Assert.Equal(receivedA4C.GoodsMicro,idleFoodA4C.ConsumedMicro);
        var idleWorkerA4C=Assert.Single(idleA4C.State.Workers.Workers,w=>w.Id==first09L);
        var priorHA4C=idleA4C.State.HumanEfficiency!.ReadProductionEfficiency(idleWorkerA4C,1UL);
        Assert.True(priorHA4C.Sign>0);
        Assert.NotEqual(new System.Numerics.BigInteger(1_000_000UL),priorHA4C);
        Assert.Equal(PhysicalWorkerActivity.Other,idleWorkerA4C.Activity);

        // Resume mining through an ordinary occupation order; actual ore
        // output must be multiplied by the preceding settled food-derived H.
        var minedA4C=accessSessionA4C.Advance(Array.Empty<SuefFounderStep>(),
            occupationOrders:new[]{new SuefLocalOccupationOrder(founderOwner,first09L,nodeA4C,PhysicalWorkerOccupation.Mining,oreA4C)});
        var oreLotA4C=Assert.Single(minedA4C.Witness.Supply,l=>l.Owner==founderOwner&&l.Commodity==oreA4C);
        var technicalOreA4C=combinedProviderA4C.PrimaryProduction.QuoteWithCapital(idleA4C.State,founderOwner,
            nodeA4C,PhysicalWorkerOccupation.Mining,oreA4C).WholeTurnOutput;
        var expectedOreA4C=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(technicalOreA4C,1_000_000UL,priorHA4C));
        Assert.True(expectedOreA4C>0UL);
        Assert.Equal(expectedOreA4C,oreLotA4C.CapacityMicroPerTurn);
        Assert.Contains(minedA4C.Witness.Lines,l=>l.Buyer==founderOwner&&l.Seller==otherOwner09L&&
            l.Commodity==depositA4C.Crop&&l.GoodsMicro>0UL);
        Assert.True(minedA4C.State.HumanEfficiency!.ReadProductionEfficiency(
            Assert.Single(minedA4C.State.Workers.Workers,w=>w.Id==first09L),2UL).Sign>0);
        Console.WriteLine("RECA4C mineral_nutrition=true zero_cash_food=true zero_own_supply_food=true prior_h_ore=true actual_market=true");

        // REC-A5A: two own resident producers, one agricultural and one
        // mineral. Diagnostic demand makes the mineral opportunity visibly
        // win; it is not a production or default balance parameter.
        const ulong moneyA5=500_000UL;
        var localDepositA5=(from cell in topology.Cells where Land(cell.Id)
            let crop=primary10GB.Crops.Values.OrderByDescending(item=>
                primary10GB.Quote(Id(cell.Id),PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)
                .ThenBy(item=>item.Value).First()
            where primary10GB.Quote(Id(cell.Id),PhysicalWorkerOccupation.Agriculture,crop).WholeTurnOutput>0UL
            from mineral in FoundationMineralCommodityCatalog.Minerals
            let oreBeforeA5=minerals10GC.Quote(Id(cell.Id),mineral).WholeTurnOutput
            let oreAfterA5=minerals10GC.Quote(Id(cell.Id),mineral,moneyA5).WholeTurnOutput
            where oreBeforeA5>=10_000UL && oreAfterA5>=oreBeforeA5+1_000UL
            select (Node:cell.Id,Crop:crop,Mineral:mineral)).First();
        var nodeA5=Id(localDepositA5.Node);
        var oreA5=FoundationMineralCommodityCatalog.CommodityFor(localDepositA5.Mineral);
        var regionA5=boards.First(p=>p.Value.Contains(localDepositA5.Node)).Key;
        var foreignA5=topology.Cells.Select(c=>c.Id).First(c=>Land(c)&&c!=localDepositA5.Node&&
            !Adjacent(localDepositA5.Node).Contains(c)&&
            primary10GB.Quote(Id(c),PhysicalWorkerOccupation.Forestry,wood10GB).WholeTurnOutput>0UL);
        var peopleA5=new PhysicalWorkerRuntimeState(new[]{
            new PhysicalWorkerRuntimeRecord(first09L,founderOwner,regionA5,oreA5,1UL,
                PhysicalWorkerActivity.Producing,900_000U,nodeA5,PhysicalWorkerOccupation.Mining),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(2UL),founderOwner,regionA5,localDepositA5.Crop,1UL,
                PhysicalWorkerActivity.Producing,900_000U,nodeA5,PhysicalWorkerOccupation.Agriculture),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(3UL),otherOwner09L,
                boards.First(p=>p.Value.Contains(foreignA5)).Key,wood10GB,1UL,
                PhysicalWorkerActivity.Producing,900_000U,Id(foreignA5),PhysicalWorkerOccupation.Forestry)},true,true);
        ulong IntensityA5(CommodityId item)=>item==oreA5?1_000_000_000_000UL:1_000_000UL;
        var demandA5=new FoundationActivityCommodityDemandPolicy(allItems10GC,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(p=>allItems10GC.Select(item=>
                new FoundationActivityCommodityDemandCoefficient(p,item,IntensityA5(item)))));
        var settlementA5=new FoundationAuthoritativeEconomicSettlementPolicy(demandA5,cargo10GC,tax09Q);
        var providerA5=new SuefBoundNaturalLogistics(preparedWorld,
            provider09P.Policy with {ConstructionMoneyMicroPerWholeWork=1_000_000UL},
            primaryProduction:mineralPrimary10GC,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL));
        var sessionA5=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,peopleA5,nutritionPolicyA2),
            speed10GB,providerA5,settlementA5,cycle10GC);
        var firstA5=sessionA5.Advance(Array.Empty<SuefFounderStep>());
        var stateA5=firstA5.State;
        var ownA5=stateA5.Workers.Workers.Where(w=>w.Owner==founderOwner).ToArray();
        Assert.Equal(2,ownA5.Length);
        var hA5=stateA5.HumanEfficiency!;
        var minerAtA5=Assert.Single(ownA5,w=>w.Id==first09L);
        var parentHA5=hA5.ReadProductionEfficiency(minerAtA5,1UL);
        Assert.All(ownA5,w=>Assert.True(hA5.ReadProductionEfficiency(w,1UL).Sign>0));
        Assert.NotEqual(new System.Numerics.BigInteger(1_000_000UL),parentHA5);
        Assert.True(stateA5.Treasury.Get(founderOwner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(moneyA5));
        var sigA5=SuefMarketSignals.From(firstA5.Witness.Demand,firstA5.Witness.Supply,firstA5.Witness.Lines);
        ulong EffectiveA5(ulong technical,ulong duration=1_000_000UL)=>checked((ulong)
            FoundationRootNutritionFixedPoint.ProjectGoods(technical,duration,parentHA5));
        ulong TechnicalA5(PhysicalWorkerOccupation role,CommodityId item)=>
            mineralPrimary10GC.QuoteWithCapital(stateA5,founderOwner,nodeA5,role,item).WholeTurnOutput;
        ulong DemandA5(CommodityId item)=>checked((ulong)((UInt128)IntensityA5(item)*1_800_000UL/1_000_000UL));
        var supplyA5=ownA5.ToDictionary(w=>w.Commodity,w=>checked((ulong)
            FoundationRootNutritionFixedPoint.ProjectGoods(TechnicalA5(w.Occupation!.Value,w.Commodity),
                1_000_000UL,hA5.ReadProductionEfficiency(w,1UL))));
        System.Numerics.BigInteger AdjustA5(CommodityId item,System.Numerics.BigInteger gross)=>
            sigA5.Adjust(founderOwner,nodeA5,item,gross)*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        System.Numerics.BigInteger ReceiptA5(CommodityId item,ulong quantity,ulong demand)=>
            AdjustA5(item,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(demand,0UL,0UL,quantity));
        var growthA5=sessionA5.AssessGrowthOpportunity(founderOwner,ulong.MaxValue,0,1);
        Assert.Equal(SuefAiGrowthEvidence.Complete,growthA5.Evidence);
        var birthA5=Assert.Single(growthA5.Nodes);
        Assert.Equal(nodeA5,birthA5.Node);
        Assert.Equal(2,birthA5.EligibleWorkers);
        Assert.Equal(oreA5,birthA5.Commodity);
        var addedA5=supplyA5[oreA5];
        var demandGainA5=supplyA5.Aggregate(System.Numerics.BigInteger.Zero,(sum,p)=>sum+
            ReceiptA5(p.Key,p.Value,checked(DemandA5(p.Key)+IntensityA5(p.Key)))-ReceiptA5(p.Key,p.Value,DemandA5(p.Key)));
        var oreGainA5=ownA5.Aggregate(System.Numerics.BigInteger.Zero,(sum,w)=>sum+
            AdjustA5(oreA5,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(
                checked(DemandA5(oreA5)+IntensityA5(oreA5)),addedA5,addedA5,
                checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                    TechnicalA5(PhysicalWorkerOccupation.Mining,oreA5),1_000_000UL,
                    hA5.ReadProductionEfficiency(w,1UL))))));
        Assert.Equal(demandGainA5+oreGainA5/ownA5.Length,birthA5.IncrementalReceiptProxyScaled);
        Assert.Equal(birthA5.IncrementalReceiptProxyScaled,growthA5.GrowthQuote!.IncrementalNetIncomePerTurnScaled);

        var productiveA5=sessionA5.PlanGrowthOnEvents(founderOwner,ulong.MaxValue,0,1,
            productiveMoneyMicro:moneyA5,maxProductiveChecks:2).ProductiveCandidate;
        Assert.NotNull(productiveA5);
        var targetA5=new FoundationProductiveTarget(nodeA5,FoundationProductiveActivity.Mining,localDepositA5.Mineral);
        Assert.Equal(targetA5,productiveA5!.Funding.Target);
        Assert.Equal(first09L,productiveA5.Builder);
        Assert.Equal(moneyA5,productiveA5.RequiredWorkMicro);
        ulong improvedA5=EffectiveA5(minerals10GC.Quote(nodeA5,localDepositA5.Mineral,moneyA5).WholeTurnOutput);
        ulong residualA5=EffectiveA5(TechnicalA5(PhysicalWorkerOccupation.Mining,oreA5),1_000_000UL-moneyA5);
        Assert.Equal(ReceiptA5(oreA5,improvedA5,DemandA5(oreA5))-ReceiptA5(oreA5,addedA5,DemandA5(oreA5)),
            productiveA5.Score.Quote.IncrementalNetIncomePerTurnScaled);
        Assert.Equal(ReceiptA5(oreA5,addedA5,DemandA5(oreA5))-ReceiptA5(oreA5,residualA5,DemandA5(oreA5)),
            productiveA5.Score.Quote.ForgoneNetIncomePerTurnScaled);
        Assert.Same(stateA5,sessionA5.Current);
        // A visible but unoccupied adjacent tile is not mineral evidence.
        // Reject the ore-specific forecast, regardless of actual deposits.
        var remoteOreA5B=Adjacent(localDepositA5.Node).Where(Land)
            .Where(n=>new SuefMovementExplorationCandidate(surface,nodeA5).KnownStepEffort(nodeA5,Id(n)).HasValue)
            .Select(Id).First();
        Assert.True(SuefMigrationAssessment.HasLocalMineralEvidence(stateA5,founderOwner,nodeA5));
        Assert.False(SuefMigrationAssessment.HasLocalMineralEvidence(stateA5,founderOwner,remoteOreA5B));
        var oreMoveA5B=new SuefFounderStep(founderOwner,first09L,nodeA5,remoteOreA5B);
        Assert.Throws<ArgumentException>(()=>sessionA5.AssessMigration(oreMoveA5B,ulong.MaxValue,0));
        Assert.Throws<ArgumentException>(()=>sessionA5.AssessMarginalMigration(oreMoveA5B,ulong.MaxValue,0));
        Assert.Same(stateA5,sessionA5.Current);
        Console.WriteLine("RECA5B unassessed_ore_forecast_rejected=true origin_evidence=true read_only=true");
        var builtA5=sessionA5.Advance(Array.Empty<SuefFounderStep>(),productiveFunding:new[]{productiveA5.Funding},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(productiveA5.Builder,1UL)});
        var projectA5=Assert.Single(builtA5.State.ProductiveInfrastructure.Projects);
        Assert.True(projectA5.IsActivated);
        Assert.Equal(targetA5,projectA5.Target);
        Assert.Equal(moneyA5,builtA5.State.ProductiveInfrastructure.Read(targetA5).ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL,builtA5.State.ProductiveInfrastructure.Read(new(nodeA5,FoundationProductiveActivity.Mining)).ActivatedCapitalMoneyMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(moneyA5),
            builtA5.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(residualA5,Assert.Single(builtA5.Witness.Supply,l=>l.Owner==founderOwner&&l.Commodity==oreA5).CapacityMicroPerTurn);
        Assert.Equal(supplyA5[localDepositA5.Crop],
            Assert.Single(builtA5.Witness.Supply,l=>l.Owner==founderOwner&&l.Commodity==localDepositA5.Crop).CapacityMicroPerTurn);
        Console.WriteLine("RECA5A local_mineral_growth=true parent_h=true separate_capital_pool=true mineral_response=true actual_activation=true residual_h=true");

        // REC-B1: project accepted capital without changing any old close.
        // The diagnostic rate makes even the one-micro-money bank fixture
        // visible; the historical candidate is audited separately.
        var diagnosticB1=new FoundationInventoryDemandPolicy(
            Enum.GetValues<FoundationInventoryDemandSource>().Select(source=>
                new FoundationInventoryDemandCoefficient(source,wood10GB,2_000_000UL)));
        var bankOpeningB1=riverSession14C3.Current;
        var bankHashB1=genesisHasher.Compute(bankOpeningB1);
        var bankDemandB1=SuefInstalledDemand.Audit(bankOpeningB1,riverSession14C3.CurrentProvider,diagnosticB1);
        Assert.Equal(2,bankDemandB1.Contributions.Count);
        Assert.Equal(2,bankDemandB1.Demand.Count);
        Assert.All(bankDemandB1.Contributions,row=>{
            Assert.Equal(founderOwner,row.Owner);
            Assert.Equal(edge14C3,row.Edge);
            Assert.True(row.RiverBank.HasValue);
            Assert.Equal(row.RiverBank!.Value,row.Node.FineStrategicCellId);
            Assert.Equal(FoundationInventoryDemandSource.PortLogistics,row.Source);
            Assert.Equal(1UL,row.InstalledMoneyMicro);
            Assert.Equal(2UL,row.DemandMicro);
        });
        Assert.Empty(SuefInstalledDemand.Audit(beforeRiver14C3,riverSession14C3.CurrentProvider,diagnosticB1).Demand);
        Assert.Equal(bankHashB1,genesisHasher.Compute(bankOpeningB1));
        var coastDemandB1=SuefInstalledDemand.Audit(coastPlayerSession14C2.Current,
            coastPlayerSession14C2.CurrentProvider,diagnosticB1);
        var coastRowB1=Assert.Single(coastDemandB1.Contributions);
        Assert.Equal(Id(coast14C2.Node),coastRowB1.Node);
        Assert.Equal(FoundationInventoryDemandSource.PortLogistics,coastRowB1.Source);
        Assert.Null(coastRowB1.RiverBank);
        Assert.Equal(2UL,coastRowB1.DemandMicro);
        var groundDemandB1=SuefInstalledDemand.Audit(groundBuilt10FB.State,groundProvider10FB,diagnosticB1);
        Assert.Equal(2,groundDemandB1.Contributions.Count);
        Assert.All(groundDemandB1.Contributions,row=>{
            Assert.Equal(FoundationInventoryDemandSource.GroundLogistics,row.Source);
            Assert.Null(row.RiverBank);
            Assert.Equal(row.InstalledMoneyMicro,row.DemandMicro);
        });
        Assert.Equal(2,groundDemandB1.Contributions.Select(r=>r.Node).Distinct().Count());

        var policyB1=FoundationInventoryDemandPolicy.CreateMaturingCandidate();
        Assert.Empty(SuefInstalledDemand.Project(stateA5,providerA5,policyB1).Demand);
        var installedB1=SuefInstalledDemand.Project(builtA5.State,providerA5,policyB1);
        Assert.NotEmpty(installedB1.Demand);
        Assert.All(installedB1.Contributions,row=>{
            Assert.Equal(targetA5,row.Target);
            Assert.Equal(founderOwner,row.Owner);
            Assert.Equal(moneyA5,row.InstalledMoneyMicro);
            Assert.Null(row.Edge);
        });
        foreach(var group in installedB1.Contributions.GroupBy(r=>(r.Owner,r.Node,r.Commodity)))
        {
            var floor=checked((ulong)(group.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.Numerator)/
                installedB1.Denominator));
            Assert.Equal(floor,group.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
            if(floor>0UL) Assert.Equal(floor,Assert.Single(installedB1.Demand,d=>
                d.Owner==group.Key.Owner&&d.Node==group.Key.Node&&d.Commodity==group.Key.Commodity).DemandMicro);
        }
        Assert.Equal(builtA5.Hash,genesisHasher.Compute(builtA5.State));
        Console.WriteLine("RECB1 installed_demand=true pending_excluded=true bank_identity=true coastal_land=true ground_split=true exact_floor=true read_only=true");

        // REC-B2: identical native scenario, explicit historical candidate
        // basket, actual market participation only after activation.
        var weightsC3B=policyB1.Coefficients.Select(r=>(r.Source,r.Commodity))
            .Concat(policyB1.Transitions.Select(r=>(r.Source,r.Commodity))).Distinct()
            .Select(r=>new SuefCapitalLossAudit.Weight(r.Source,r.Commodity,1UL)).ToArray();
        var inertiaC3B=new SuefCapitalDegradationResponse.Inertia(1UL,10UL);
        var lossPolicyC5B=new SuefCapitalLossPreviewPolicy(weightsC3B,inertiaC3B);
        SuefBoundNaturalLogistics ProviderC5B(SuefCapitalLossPreviewPolicy? loss)=>new(preparedWorld,providerA5.Policy,
            primaryProduction:mineralPrimary10GC,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:policyB1,
            capitalTrackingInertiaDenominator:10UL,capitalLossPreviewPolicy:loss);
        var providerB2=ProviderC5B(lossPolicyC5B);
        var sessionB2=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,peopleA5,nutritionPolicyA2),
            speed10GB,providerB2,settlementA5,cycle10GC);
        var firstB2=sessionB2.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(firstA5.Witness.Demand.ToArray(),firstB2.Witness.Demand.ToArray());
        Assert.Equal(firstA5.Witness.Supply.ToArray(),firstB2.Witness.Supply.ToArray());
        Assert.Equal(firstA5.Witness.Lines.ToArray(),firstB2.Witness.Lines.ToArray());
        Assert.Equal(SuefAiGrowthEvidence.UnsupportedProfile,
            sessionB2.AssessGrowthOpportunity(founderOwner,ulong.MaxValue,0,1).Evidence);
        var commissionedB2=sessionB2.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{productiveA5.Funding},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(productiveA5.Builder,1UL)});
        Assert.True(Assert.Single(commissionedB2.State.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(builtA5.Witness.Demand.ToArray(),commissionedB2.Witness.Demand.ToArray());
        Assert.Equal(builtA5.Witness.Supply.ToArray(),commissionedB2.Witness.Supply.ToArray());
        var inventoryB2=SuefInstalledDemand.Project(commissionedB2.State,providerB2,policyB1);
        Assert.NotEmpty(inventoryB2.Demand);
        var thirdB2=sessionB2.Advance(Array.Empty<SuefFounderStep>());
        var workerDemandB2=commissionedB2.Witness.Demand.ToDictionary(d=>(d.Owner,d.Tile,d.Commodity),d=>d.DemandMicro);
        var assetDemandB2=inventoryB2.Demand.ToDictionary(d=>(d.Owner,d.Node,d.Commodity),d=>d.DemandMicro);
        Assert.Equal(workerDemandB2.Keys.Union(assetDemandB2.Keys).Count(),thirdB2.Witness.Demand.Count);
        Assert.All(thirdB2.Witness.Demand,row=>{
            var key=(row.Owner,row.Tile,row.Commodity);
            Assert.Equal(checked(workerDemandB2.GetValueOrDefault(key)+assetDemandB2.GetValueOrDefault(key)),row.DemandMicro);
            Assert.Equal(commissionedB2.Witness.Demand.Single(d=>(d.Owner,d.Tile,d.Commodity)==key).WorkerCount,row.WorkerCount);
        });
        Assert.Equal(thirdB2.Witness.Supply.Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn)),
            thirdB2.Witness.Lines.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)));
        Assert.Equal(commissionedB2.State.Treasury.Get(founderOwner).CashScaled+
            thirdB2.Witness.Accounts.Where(a=>a.Civilization==founderOwner)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,a)=>sum+a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled),
            thirdB2.State.Treasury.Get(founderOwner).CashScaled);
        Assert.Equal(thirdB2.State.HumanEfficiency!.Records.ToArray(),
            thirdB2.ReadNutrition(1_000_000UL,11UL,25UL).Records.ToArray());
        Assert.False(SuefEconomicReplayArchive.PolicyDigest(speed10GB,providerA5,settlementA5,cycle10GC)
            .SequenceEqual(SuefEconomicReplayArchive.PolicyDigest(speed10GB,providerB2,settlementA5,cycle10GC)));
        using var archiveB2=new MemoryStream();
        SuefEconomicReplayArchive.Write(archiveB2,sessionB2);
        var restoredB2=SuefEconomicReplayArchive.Read(new MemoryStream(archiveB2.ToArray()),
            preparedWorld,speed10GB,providerB2,settlementA5,cycle10GC);
        Assert.Equal(thirdB2.Hash,genesisHasher.Compute(restoredB2.Current));
        Assert.Equal(thirdB2.Witness.Demand.ToArray(),restoredB2.Accepted[^1].Witness.Demand.ToArray());
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(archiveB2.ToArray()),
            preparedWorld,speed10GB,providerA5,settlementA5,cycle10GC));
        Console.WriteLine("RECB2 native_market=true opening_stock_only=true worker_count_preserved=true all_sold=true nutrition=true no_debit=true replay=true");

        // REC-C1: derive maintenance from the same accepted receipts, with
        // no new close and no state or money mutation.
        Assert.Null(firstA5.Maintenance);
        Assert.NotNull(firstB2.Maintenance);
        Assert.All(commissionedB2.Maintenance!.Buckets,b=>Assert.All(b.Shares,
            share=>Assert.True(share.Asset.Worker.HasValue)));
        var maintenanceC1=thirdB2.Maintenance!;
        Assert.Equal(thirdB2.Economic.Ordinal,maintenanceC1.SourceCycle);
        Assert.Equal(thirdB2.Witness.Demand.Count,maintenanceC1.Buckets.Count);
        Assert.Contains(maintenanceC1.Buckets,b=>b.Market.UnmetMicro>0UL);
        Assert.Contains(maintenanceC1.Buckets,b=>b.Market.MaintainedMicro>0UL);
        Assert.Contains(maintenanceC1.Buckets,b=>b.Shares.Any(sh=>sh.Asset.Target==targetA5));
        foreach(var bucket in maintenanceC1.Buckets)
        {
            var d=Assert.Single(thirdB2.Witness.Demand,r=>r.Owner==bucket.Owner&&r.Tile==bucket.Node&&r.Commodity==bucket.Item);
            var lines=thirdB2.Witness.Lines.Where(l=>l.Buyer==bucket.Owner&&l.BuyerTile==bucket.Node&&l.Commodity==bucket.Item).ToArray();
            ulong received=lines.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
            ulong maintained=Math.Min(d.DemandMicro,received);
            Assert.Equal(d.DemandMicro,bucket.Market.DemandMicro);
            Assert.Equal(received,bucket.Market.ReceivedMicro);
            Assert.Equal(maintained,bucket.Market.MaintainedMicro);
            Assert.Equal(d.DemandMicro-maintained,bucket.Market.UnmetMicro);
            Assert.Equal(received-maintained,bucket.Market.ExcessMicro);
            Assert.Equal(maintained==0UL?System.Numerics.BigInteger.Zero:
                (System.Numerics.BigInteger)maintained*lines[0].MarketPriceMicroPerWholeGood*
                FoundationPhysicalEconomicAccountingProposal.BasisPoints,bucket.Market.BurdenScaled);
            Assert.Equal(assetDemandB2.GetValueOrDefault((bucket.Owner,bucket.Node,bucket.Item)),
                bucket.Shares.Where(sh=>sh.Asset.Target.HasValue||sh.Asset.Edge.HasValue)
                    .Aggregate(0UL,(sum,sh)=>checked(sum+sh.Asset.DemandMicro)));
            Assert.Equal(workerDemandB2.GetValueOrDefault((bucket.Owner,bucket.Node,bucket.Item)),
                bucket.Shares.Where(sh=>sh.Asset.Worker.HasValue).Aggregate(0UL,(sum,sh)=>checked(sum+sh.Asset.DemandMicro)));
            Assert.Equal((System.Numerics.BigInteger)d.DemandMicro*maintained,
                bucket.Shares.Aggregate(System.Numerics.BigInteger.Zero,(sum,sh)=>sum+sh.MaintainedNumerator));
            Assert.Equal((System.Numerics.BigInteger)d.DemandMicro*bucket.Market.UnmetMicro,
                bucket.Shares.Aggregate(System.Numerics.BigInteger.Zero,(sum,sh)=>sum+sh.UnmetNumerator));
            Assert.Equal(d.DemandMicro*bucket.Market.BurdenScaled,
                bucket.Shares.Aggregate(System.Numerics.BigInteger.Zero,(sum,sh)=>sum+sh.BurdenNumerator));
        }
        var replayMaintenanceC1=restoredB2.Accepted[^1].Maintenance!;
        Assert.Equal(maintenanceC1.SourceCycle,replayMaintenanceC1.SourceCycle);
        Assert.Equal(maintenanceC1.Buckets.Count,replayMaintenanceC1.Buckets.Count);
        for(int iC1=0;iC1<maintenanceC1.Buckets.Count;iC1++)
        {
            var bC1=maintenanceC1.Buckets[iC1]; var rC1=replayMaintenanceC1.Buckets[iC1];
            Assert.Equal(bC1 with {Shares=rC1.Shares},rC1);
            Assert.Equal(bC1.Shares.ToArray(),rC1.Shares.ToArray());
        }
        Assert.Equal(thirdB2.Hash,genesisHasher.Compute(thirdB2.State));

        // Ground crossing and bank at the same endpoint have separate
        // asset identity even if they consume the same good.
        var edgeAssetC1=new SuefRealizedMaintenance.Asset(founderOwner,Id(bankA14C3),wood10GB,
            null,null,edge14C3,null,3UL);
        var bankAssetC1=edgeAssetC1 with {RiverBank=bankA14C3,DemandMicro=7UL};
        var assetsC1=new[]{edgeAssetC1,bankAssetC1};
        foreach(ulong receivedC1 in new[]{0UL,4UL,10UL,20UL})
        {
            var marketC1=FoundationRealizedMaintenance.Evaluate(10UL,receivedC1,receivedC1==0UL?null:123UL);
            var sharesC1=SuefRealizedMaintenance.Attribute(marketC1,assetsC1);
            Assert.Equal(2,sharesC1.Length);
            Assert.Equal((System.Numerics.BigInteger)3UL*marketC1.MaintainedMicro,sharesC1[0].MaintainedNumerator);
            Assert.Equal((System.Numerics.BigInteger)7UL*marketC1.UnmetMicro,sharesC1[1].UnmetNumerator);
            Assert.Equal(7UL*marketC1.BurdenScaled,sharesC1[1].BurdenNumerator);
            Assert.Equal(sharesC1.Reverse().ToArray(),SuefRealizedMaintenance.Attribute(marketC1,assetsC1.Reverse()));
        }
        Assert.Throws<InvalidOperationException>(()=>SuefRealizedMaintenance.Attribute(
            FoundationRealizedMaintenance.Evaluate(6UL,3UL,123UL),new[]{edgeAssetC1,edgeAssetC1}));
        Console.WriteLine("RECC1 actual_maintenance=true exact_asset_shares=true no_missing_price_charge=true separate_bank=true replay=true read_only=true");

        // REC-C2: no extra market close; use the verified B2 history.
        Assert.Null(firstA5.Sustainability);
        var pressureC2=thirdB2.Sustainability!;
        Assert.Equal(thirdB2.Economic.Ordinal,pressureC2.SourceCycle);
        Assert.Equal(roster09L.Civilizations.Count,pressureC2.Finances.Count);
        foreach(var financeC2 in pressureC2.Finances)
        {
            var accountC2=Assert.Single(thirdB2.Witness.Accounts,a=>a.Civilization==financeC2.Owner);
            var burdenC2=maintenanceC1.Buckets.Where(b=>b.Owner==financeC2.Owner)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
            Assert.Equal(commissionedB2.State.Treasury.Get(financeC2.Owner).CashScaled,financeC2.CashBeforeCreditScaled);
            Assert.Equal(accountC2.SellerNetScaled+accountC2.RevenueTaxScaled+accountC2.TollIncomeScaled,financeC2.CreditScaled);
            Assert.Equal(System.Numerics.BigInteger.Zero,financeC2.ReservedGrowthScaled);
            Assert.Equal(burdenC2,financeC2.BurdenScaled);
            Assert.Equal(thirdB2.State.Treasury.Get(financeC2.Owner).CashScaled,financeC2.AvailableScaled);
            Assert.Equal(financeC2.CreditScaled-burdenC2,financeC2.OperatingResultScaled);
            Assert.Equal(System.Numerics.BigInteger.Min(financeC2.AvailableScaled,burdenC2),financeC2.CoveredScaled);
            Assert.Equal(financeC2.AvailableScaled-financeC2.CoveredScaled,financeC2.RemainingScaled);
            Assert.Equal(burdenC2-financeC2.CoveredScaled,financeC2.UncoveredScaled);
        }
        Assert.All(firstB2.Sustainability!.Finances,f=>Assert.Equal(System.Numerics.BigInteger.Zero,f.CashBeforeCreditScaled));
        Assert.Equal(firstB2.State.Treasury.Get(founderOwner).CashScaled-GlobalArenaMoneyScale.FromMoneyMicro(moneyA5),
            Assert.Single(commissionedB2.Sustainability!.Finances,f=>f.Owner==founderOwner).CashBeforeCreditScaled);
        Assert.Contains(pressureC2.Materials,m=>m.Asset.Target==targetA5);
        Assert.Contains(pressureC2.Materials,m=>m.UnmetNumerator.Sign>0);
        Assert.All(pressureC2.Materials,m=>{
            var shares=maintenanceC1.Buckets.SelectMany(b=>b.Shares).Where(sh=>
                sh.Asset.Owner==m.Asset.Owner&&sh.Asset.Worker==m.Asset.Worker&&sh.Asset.Target==m.Asset.Target&&
                sh.Asset.Edge==m.Asset.Edge&&sh.Asset.RiverBank==m.Asset.RiverBank&&sh.Asset.Item==m.Item).ToArray();
            Assert.NotEmpty(shares);
            Assert.Equal(shares.Aggregate(System.Numerics.BigInteger.Zero,(sum,sh)=>sum+sh.Asset.DemandMicro),m.DemandMicro);
            Assert.Equal(m.Denominator,m.FulfilledNumerator+m.UnmetNumerator);
            // Independent common-denominator reconciliation.
            var common=shares.Aggregate(System.Numerics.BigInteger.One,(p,sh)=>p*sh.Denominator);
            var fulfilled=shares.Aggregate(System.Numerics.BigInteger.Zero,(sum,sh)=>sum+sh.MaintainedNumerator*(common/sh.Denominator));
            Assert.Equal(fulfilled*m.Denominator,m.FulfilledNumerator*common*m.DemandMicro);
        });
        Assert.Equal(pressureC2.Materials.ToArray(),restoredB2.Accepted[^1].Sustainability!.Materials.ToArray());
        Assert.Equal(pressureC2.Finances.ToArray(),restoredB2.Accepted[^1].Sustainability!.Finances.ToArray());
        Assert.Equal(thirdB2.Hash,genesisHasher.Compute(thirdB2.State));

        // Detached arithmetic: no cash cannot manufacture material loss;
        // no delivery cannot manufacture a financial obligation.
        var insolventC2=SuefSustainabilityPressure.EvaluateFinance(founderOwner,0,0,0,100);
        Assert.Equal(new System.Numerics.BigInteger(100),insolventC2.UncoveredScaled);
        var absentGoodsC2=SuefSustainabilityPressure.EvaluateFinance(founderOwner,100,0,0,0);
        Assert.Equal(System.Numerics.BigInteger.Zero,absentGoodsC2.UncoveredScaled);
        Assert.Equal(new System.Numerics.BigInteger(100),absentGoodsC2.RemainingScaled);
        var reservedC2=SuefSustainabilityPressure.EvaluateFinance(founderOwner,100,20,90,70);
        Assert.Equal(new System.Numerics.BigInteger(30),reservedC2.CoveredScaled);
        Assert.Equal(new System.Numerics.BigInteger(40),reservedC2.UncoveredScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,reservedC2.RemainingScaled);
        Assert.Throws<ArgumentException>(()=>SuefSustainabilityPressure.EvaluateFinance(founderOwner,10,100,11,0));

        // Same good at two endpoints: 1+4 fulfilled out of 3+7 need,
        // not an unweighted mean of local fulfillment ratios. A bank
        // and another commodity remain distinct material rows.
        var edgeOtherC2=edgeAssetC1 with {Node=Id(bankB14C3),DemandMicro=7UL};
        var itemOtherC2=edgeAssetC1 with {Item=stone10GB,DemandMicro=2UL};
        var materialSharesC2=new[]{
            new SuefRealizedMaintenance.Share(edgeAssetC1,9UL,9,18,0),
            new SuefRealizedMaintenance.Share(edgeOtherC2,14UL,56,42,0),
            new SuefRealizedMaintenance.Share(bankAssetC1,7UL,49,0,0),
            new SuefRealizedMaintenance.Share(itemOtherC2,2UL,0,4,0)};
        var materialRowsC2=SuefSustainabilityPressure.ReadMaterials(materialSharesC2);
        Assert.Equal(3,materialRowsC2.Length);
        var edgeWoodC2=Assert.Single(materialRowsC2,m=>m.Asset.Edge==edge14C3&&!m.Asset.RiverBank.HasValue&&m.Item==wood10GB);
        Assert.Equal(new System.Numerics.BigInteger(10),edgeWoodC2.DemandMicro);
        Assert.Equal(System.Numerics.BigInteger.One,edgeWoodC2.FulfilledNumerator);
        Assert.Equal(new System.Numerics.BigInteger(2),edgeWoodC2.Denominator);
        Assert.Equal(System.Numerics.BigInteger.One,Assert.Single(materialRowsC2,m=>m.Asset.RiverBank.HasValue).FulfilledNumerator);
        Assert.Equal(System.Numerics.BigInteger.Zero,Assert.Single(materialRowsC2,m=>m.Item==stone10GB).FulfilledNumerator);
        Assert.Equal(materialRowsC2,SuefSustainabilityPressure.ReadMaterials(materialSharesC2.Reverse()));
        Console.WriteLine("RECC2 same_good_exact=true separate_finance=true reserved_growth=true no_duplicate_debit=true replay=true read_only=true");

        // REC-C3B: explicit diagnostic equal weights and inertia, never
        // selected as a gameplay default. Only accepted opening capital
        // and actual settled asset ratios enter this detached reading.
        // The explicit diagnostic basket and inertia are bound to providerB2 above.
        Assert.Empty(SuefCapitalLossAudit.Read(commissionedB2,weightsC3B,inertiaC3B).Assets);
        Assert.Throws<InvalidOperationException>(()=>SuefCapitalLossAudit.Read(firstA5,weightsC3B,inertiaC3B));
        var lossC3B=SuefCapitalLossAudit.Read(thirdB2,weightsC3B,inertiaC3B);
        Assert.Equal(thirdB2.Economic.Ordinal,lossC3B.SourceCycle);
        var mineC3B=Assert.Single(lossC3B.Assets);
        Assert.Equal(targetA5,mineC3B.Asset.Target);
        Assert.True(mineC3B.HasPositiveDemand);
        Assert.Equal(moneyA5,mineC3B.Step.OpeningCapitalMicro);
        Assert.True(mineC3B.Response.IntensityScaled.Sign>0);
        Assert.Equal(moneyA5,mineC3B.Step.SurvivingCapitalMicro+mineC3B.Step.LostCapitalMicro);
        Assert.Equal(moneyA5,thirdB2.State.ProductiveInfrastructure.Read(targetA5).ActivatedCapitalMoneyMicro);
        Assert.Equal(lossC3B.Assets.ToArray(),
            SuefCapitalLossAudit.Read(restoredB2.Accepted[^1],weightsC3B.Reverse(),inertiaC3B).Assets.ToArray());
        Assert.Throws<ArgumentException>(()=>SuefCapitalLossAudit.Read(thirdB2,
            Array.Empty<SuefCapitalLossAudit.Weight>(),inertiaC3B));
        Assert.Equal(thirdB2.Hash,genesisHasher.Compute(thirdB2.State));

        // Two additional native closes: commission an ordinary ground
        // edge and purchase one worker, then observe its actual demand.
        var edgeC3B=new PhysicalTacticalEdgeId(topology.Parameters,topology.Edges.Single(e=>
            e.IncidentCellIds.Contains(nodeA5.FineStrategicCellId)&&
            e.IncidentCellIds.Contains(remoteOreA5B.FineStrategicCellId)).Id);
        const ulong groundMoneyC3B=100_000UL;
        var fourthC3B=sessionB2.Advance(Array.Empty<SuefFounderStep>(),
            funding:new[]{new SuefEdgeFundingOrder(founderOwner,edgeC3B,groundMoneyC3B)},
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)},
            growthOrders:new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)});
        Assert.True(Assert.Single(fourthC3B.State.Constructions.Projects).IsActivated);
        Assert.Equal(thirdB2.State.Workers.Workers.Count+1,fourthC3B.State.Workers.Workers.Count);
        var purchasedC3B=Assert.Single(fourthC3B.Witness.GrowthReservations);
        var financeC3B=Assert.Single(fourthC3B.Sustainability!.Finances,f=>f.Owner==founderOwner);
        Assert.Equal(purchasedC3B.MoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,financeC3B.ReservedGrowthScaled);
        Assert.True(financeC3B.ReservedGrowthScaled.Sign>0);
        Assert.Equal(thirdB2.State.Treasury.Get(founderOwner).CashScaled-
            GlobalArenaMoneyScale.FromMoneyMicro(groundMoneyC3B),financeC3B.CashBeforeCreditScaled);
        Assert.Equal(fourthC3B.State.Treasury.Get(founderOwner).CashScaled,financeC3B.AvailableScaled);
        Assert.DoesNotContain(SuefCapitalLossAudit.Read(fourthC3B,weightsC3B,inertiaC3B).Assets,
            a=>a.Asset.Edge==edgeC3B);
        var fifthC3B=sessionB2.Advance(Array.Empty<SuefFounderStep>());
        var edgeSharesC3B=fifthC3B.Maintenance!.Buckets.SelectMany(b=>b.Shares)
            .Where(sh=>sh.Asset.Edge==edgeC3B).ToArray();
        Assert.NotEmpty(edgeSharesC3B);
        Assert.Equal(2,edgeSharesC3B.Select(sh=>sh.Asset.Node).Distinct().Count());
        var edgeLossC3B=Assert.Single(SuefCapitalLossAudit.Read(fifthC3B,weightsC3B,inertiaC3B).Assets,
            a=>a.Asset.Edge==edgeC3B);
        Assert.Equal(FoundationInventoryDemandSource.GroundLogistics,edgeLossC3B.Source);
        Assert.Equal(groundMoneyC3B,edgeLossC3B.Step.OpeningCapitalMicro);
        Assert.True(edgeLossC3B.HasPositiveDemand);
        Assert.Equal(groundMoneyC3B,edgeLossC3B.Step.LostCapitalMicro+edgeLossC3B.Step.SurvivingCapitalMicro);
        Assert.Equal(groundMoneyC3B,Assert.Single(fifthC3B.State.Constructions.Projects).FundedMoneyMicro);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(fifthC3B.State));
        Console.WriteLine("RECC3B actual_capital=true opening_only=true actual_ground_maintenance=true actual_growth_reservation=true loss_audit=true read_only=true");

        // REC-C3C2: canonical opt-in tracks consecutive accepted closes,
        // while loss authority stays locked. No additional market solve.
        Assert.Null(firstA5.State.SuefCapitalTracking);
        Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefNutritionFormatVersion,firstA5.Hash.FormatVersion);
        var expectedDenominatorC3C2=SuefCapitalDegradationResponse.Scale*10UL;
        foreach(var closeC3C2 in new[]{firstB2,commissionedB2,thirdB2,fourthC3B,fifthC3B})
        {
            var ledgerC3C2=closeC3C2.State.SuefCapitalTracking!;
            Assert.NotNull(ledgerC3C2);
            Assert.Equal(closeC3C2.State.Revision,ledgerC3C2.SourceCycle);
            Assert.Equal(expectedDenominatorC3C2,ledgerC3C2.ResidualDenominator);
            Assert.Empty(ledgerC3C2.Entries);
            Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefCapitalTrackingFormatVersion,closeC3C2.Hash.FormatVersion);
            Assert.Equal(closeC3C2.Hash,genesisHasher.Compute(closeC3C2.State));
        }
        var currentLedgerC3C2=fifthC3B.State.SuefCapitalTracking!;
        var stocksC3C2=SuefSurvivingCapitalLedger.Commissioned(fifthC3B.State.Constructions,fifthC3B.State.ProductiveInfrastructure);
        Assert.Equal(2,stocksC3C2.Count);
        Assert.All(stocksC3C2,p=>{
            var stock=currentLedgerC3C2.Read(p.Key,p.Value);
            Assert.Equal(p.Value,stock.SurvivingMoneyMicro);
            Assert.Equal(0UL,stock.CumulativeLossMoneyMicro);
        });
        Assert.Equal(3UL,restoredB2.Current.SuefCapitalTracking!.SourceCycle);
        Assert.Equal(expectedDenominatorC3C2,restoredB2.Current.SuefCapitalTracking!.ResidualDenominator);
        Assert.Empty(restoredB2.Current.SuefCapitalTracking!.Entries);
        var untrackedC3C2=new SuefBoundNaturalLogistics(preparedWorld,providerA5.Policy,
            primaryProduction:mineralPrimary10GC,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:policyB1);
        Assert.False(SuefEconomicReplayArchive.PolicyDigest(speed10GB,providerB2,settlementA5,cycle10GC)
            .SequenceEqual(SuefEconomicReplayArchive.PolicyDigest(speed10GB,untrackedC3C2,settlementA5,cycle10GC)));
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(archiveB2.ToArray()),
            preparedWorld,speed10GB,untrackedC3C2,settlementA5,cycle10GC));
        Console.WriteLine("RECC3C2 canonical_tracking=true consecutive=true commissioning=true growth=true replay=true opt_in=true loss_locked=true");

        // REC-C4A: characterize a detached 90% loss on the accepted
        // mineral and ground assets; never install hypothetical damage.
        var mineKeyC4A=new SuefCapitalAssetKey(founderOwner,targetA5,null,null);
        var groundKeyC4A=new SuefCapitalAssetKey(founderOwner,null,edgeC3B,null);
        var emptyC4A=new Dictionary<SuefCapitalAssetKey,ulong>();
        var baselineC4A=SuefSurvivingCapitalLedger.Create(expectedDenominatorC3C2)
            .Advance(1UL,emptyC4A,stocksC3C2,Array.Empty<SuefSurvivingCapitalLedger.Loss>());
        var loss90C4A=baselineC4A.Advance(2UL,stocksC3C2,stocksC3C2,stocksC3C2.Select(p=>
            new SuefSurvivingCapitalLedger.Loss(p.Key,p.Value*9UL/10UL,System.Numerics.BigInteger.Zero)));
        var loss100C4A=baselineC4A.Advance(2UL,stocksC3C2,stocksC3C2,stocksC3C2.Select(p=>
            new SuefSurvivingCapitalLedger.Loss(p.Key,p.Value,System.Numerics.BigInteger.Zero)));
        var primaryC4A=providerB2.PrimaryProduction!;
        var fullC4A=primaryC4A.QuoteWithCapital(fifthC3B.State,founderOwner,nodeA5,PhysicalWorkerOccupation.Mining,oreA5);
        Assert.Equal(minerals10GC.Quote(nodeA5,localDepositA5.Mineral,moneyA5),fullC4A);
        var reducedC4A=primaryC4A.AuditQuoteWithCapital(fifthC3B.State,founderOwner,nodeA5,
            PhysicalWorkerOccupation.Mining,oreA5,loss90C4A);
        Assert.Equal(minerals10GC.Quote(nodeA5,localDepositA5.Mineral,moneyA5/10UL),reducedC4A);
        Assert.Equal(primaryC4A.Quote(nodeA5,PhysicalWorkerOccupation.Mining,oreA5),
            primaryC4A.AuditQuoteWithCapital(fifthC3B.State,founderOwner,nodeA5,
                PhysicalWorkerOccupation.Mining,oreA5,loss100C4A));
        Assert.Equal(primaryC4A.Quote(nodeA5,PhysicalWorkerOccupation.Mining,oreA5),
            primaryC4A.AuditQuoteWithCapital(fifthC3B.State,otherOwner09L,nodeA5,
                PhysicalWorkerOccupation.Mining,oreA5,loss90C4A));
        Assert.True(reducedC4A.WholeTurnOutput<=fullC4A.WholeTurnOutput);
        var demandFullC4A=SuefInstalledDemand.Project(fifthC3B.State,providerB2,policyB1);
        var demandReducedC4A=SuefInstalledDemand.Audit(fifthC3B.State,providerB2,policyB1,loss90C4A);
        Assert.NotEmpty(demandReducedC4A.Contributions);
        Assert.All(demandReducedC4A.Contributions,r=>{
            var key=new SuefCapitalAssetKey(r.Owner,r.Target,r.Edge,r.RiverBank);
            Assert.Equal(stocksC3C2[key]/10UL,r.InstalledMoneyMicro);
            var original=Assert.Single(demandFullC4A.Contributions,b=>b.Owner==r.Owner&&b.Target==r.Target&&
                b.Edge==r.Edge&&b.RiverBank==r.RiverBank&&b.Node==r.Node&&b.Commodity==r.Commodity);
            Assert.True(r.Numerator<=original.Numerator);
        });
        Assert.Contains(demandReducedC4A.Contributions,r=>r.Target==targetA5);
        Assert.Contains(demandReducedC4A.Contributions,r=>r.Edge==edgeC3B);
        Assert.Equal(moneyA5/10UL,loss90C4A.Read(mineKeyC4A,moneyA5).SurvivingMoneyMicro);
        Assert.Equal(groundMoneyC3B/10UL,loss90C4A.Read(groundKeyC4A,groundMoneyC3B).SurvivingMoneyMicro);
        var destroyedDemandC4A=SuefInstalledDemand.Audit(fifthC3B.State,providerB2,policyB1,loss100C4A);
        Assert.Empty(destroyedDemandC4A.Demand);
        Assert.Empty(destroyedDemandC4A.Contributions);
        Assert.Equal(moneyA5,fifthC3B.State.ProductiveInfrastructure.Read(targetA5).ActivatedCapitalMoneyMicro);
        Assert.Same(currentLedgerC3C2,fifthC3B.State.SuefCapitalTracking);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(fifthC3B.State));
        Console.WriteLine("RECC4A surviving_production=true surviving_demand=true zero_primitive=true no_duplicate_penalty=true read_only=true");

        // REC-C4B: the actual shared resource capture uses surviving stock,
        // with the native quartic law and no second traffic allocation.
        var fullLogisticsC4B=sessionB2.AuditCapitalLogistics(baselineC4A);
        var reducedLogisticsC4B=sessionB2.AuditCapitalLogistics(loss90C4A);
        var destroyedLogisticsC4B=sessionB2.AuditCapitalLogistics(loss100C4A);
        var groundResourceC4B=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
            edgeC3B.FineStrategicEdgeId.Value);
        FoundationLogisticsResourceProfile ReadProfileC4B(SuefBoundNaturalLogistics.Opening capture,
            FoundationLogisticsResourceKey resource)=>Assert.Single(capture.Shared.ReadProfiles(),p=>p.Resource==resource);
        var fullGroundC4B=ReadProfileC4B(fullLogisticsC4B,groundResourceC4B);
        var reducedGroundC4B=ReadProfileC4B(reducedLogisticsC4B,groundResourceC4B);
        var destroyedGroundC4B=ReadProfileC4B(destroyedLogisticsC4B,groundResourceC4B);
        Assert.Equal(groundMoneyC3B,fullGroundC4B.ActivatedCapitalMoneyMicro);
        Assert.Equal(groundMoneyC3B/10UL,reducedGroundC4B.ActivatedCapitalMoneyMicro);
        Assert.Equal(0UL,destroyedGroundC4B.ActivatedCapitalMoneyMicro);
        var naturalGroundC4B=providerB2.NaturalStock(edgeC3B);
        Assert.Equal(checked(2UL*FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(
            naturalGroundC4B with {CommittedInvestmentMoneyMicro=groundMoneyC3B/10UL})),
            reducedGroundC4B.ForwardFreeHalfMicro);
        Assert.Equal(checked(2UL*FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(naturalGroundC4B)),
            destroyedGroundC4B.ForwardFreeHalfMicro);
        Assert.True(fullGroundC4B.ForwardFreeHalfMicro<=reducedGroundC4B.ForwardFreeHalfMicro);
        Assert.True(reducedGroundC4B.ForwardFreeHalfMicro<=destroyedGroundC4B.ForwardFreeHalfMicro);
        var loadC4B=fullGroundC4B.NaturalReferenceCargoMicro;
        FoundationLogisticsResourceQuote QuoteC4B(FoundationLogisticsResourceProfile p)=>
            Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(new[]{p},
                new[]{new FoundationLogisticsResourceLoad(p.Resource,loadC4B)},1U));
        var fullQuoteC4B=QuoteC4B(fullGroundC4B);
        var reducedQuoteC4B=QuoteC4B(reducedGroundC4B);
        var destroyedQuoteC4B=QuoteC4B(destroyedGroundC4B);
        Assert.Equal(fullGroundC4B.NaturalReferenceCargoMicro,destroyedQuoteC4B.EffectiveReferenceCargoMicro);
        Assert.Equal(FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(
            reducedGroundC4B.NaturalReferenceCargoMicro,groundMoneyC3B/10UL,
            reducedGroundC4B.ReferenceConstructionMoneyMicro!.Value),reducedQuoteC4B.EffectiveReferenceCargoMicro);
        Assert.True(fullQuoteC4B.EffectiveReferenceCargoMicro>=reducedQuoteC4B.EffectiveReferenceCargoMicro);
        Assert.True(reducedQuoteC4B.EffectiveReferenceCargoMicro>=destroyedQuoteC4B.EffectiveReferenceCargoMicro);
        Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
            reducedGroundC4B.ForwardFreeHalfMicro,0UL,loadC4B,reducedQuoteC4B.EffectiveReferenceCargoMicro,
            reducedGroundC4B.PrimitiveSensitivityMicro,1U,groundMoneyC3B/10UL,
            reducedGroundC4B.ReferenceConstructionMoneyMicro),reducedQuoteC4B.ForwardNextSurchargeHalfMicro);

        // Reuse completed one-micro-money port fixtures. Destroy one bank
        // without destroying the opposite bank or the transverse crossing.
        SuefSurvivingCapitalLedger DestroySelectedC4B(WorldState state,Func<SuefCapitalAssetKey,bool> select)
        {
            var gross=SuefSurvivingCapitalLedger.Commissioned(state.Constructions,state.ProductiveInfrastructure);
            return SuefSurvivingCapitalLedger.Create(expectedDenominatorC3C2)
                .Advance(1UL,emptyC4A,gross,Array.Empty<SuefSurvivingCapitalLedger.Loss>())
                .Advance(2UL,gross,gross,gross.Select(p=>new SuefSurvivingCapitalLedger.Loss(
                    p.Key,select(p.Key)?p.Value:0UL,System.Numerics.BigInteger.Zero)));
        }
        var coastLossC4B=DestroySelectedC4B(coastPlayerSession14C2.Current,k=>k.Edge==coastEdge14C2);
        var coastResourceC4B=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
            access14C2.Land.Value,access14C2.Water.Ordinal);
        var coastBeforeC4B=coastPlayerSession14C2.AuditCapitalLogistics(SuefSurvivingCapitalLedger.Create(expectedDenominatorC3C2));
        var coastAfterC4B=coastPlayerSession14C2.AuditCapitalLogistics(coastLossC4B);
        Assert.Equal(1UL,ReadProfileC4B(coastBeforeC4B,coastResourceC4B).ActivatedCapitalMoneyMicro);
        Assert.DoesNotContain(coastAfterC4B.Shared.ReadProfiles(),p=>p.Resource==coastResourceC4B&&p.ActivatedCapitalMoneyMicro!=0UL);
        var bankLossC4B=DestroySelectedC4B(riverSession14C3.Current,k=>k.Edge==edge14C3&&k.RiverBank==bankA14C3);
        var bankBeforeC4B=riverSession14C3.AuditCapitalLogistics(SuefSurvivingCapitalLedger.Create(expectedDenominatorC3C2));
        var bankAfterC4B=riverSession14C3.AuditCapitalLogistics(bankLossC4B);
        var resourceAC4B=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,bankA14C3.Value,edge14C3.FineStrategicEdgeId.Value);
        var resourceBC4B=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,bankB14C3.Value,edge14C3.FineStrategicEdgeId.Value);
        Assert.Equal(1UL,ReadProfileC4B(bankBeforeC4B,resourceAC4B).ActivatedCapitalMoneyMicro);
        Assert.DoesNotContain(bankAfterC4B.Shared.ReadProfiles(),p=>p.Resource==resourceAC4B&&p.ActivatedCapitalMoneyMicro!=0UL);
        Assert.Equal(ReadProfileC4B(bankBeforeC4B,resourceBC4B),ReadProfileC4B(bankAfterC4B,resourceBC4B));
        Assert.Equal(bankBeforeC4B.StateHash,bankAfterC4B.StateHash);
        Assert.Equal(coastBeforeC4B.StateHash,coastAfterC4B.StateHash);
        Assert.Equal(fifthC3B.Hash,reducedLogisticsC4B.StateHash);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        Console.WriteLine("RECC4B surviving_ground=true surviving_capacity=true quartic=true coast_zero=true bank_independent=true read_only=true");

        // REC-C4C: fixed prior surcharge and learning are state, not new
        // observations. Test downward rebase and sparse restore on the
        // actual accepted resource profiles without another market close.
        var learnedKeyC4C=FoundationUniversalUseConsolidationPreview.Finite(groundResourceC4B);
        var oldProfilesC4C=fullLogisticsC4B.Shared.ReadProfiles();
        var oldQuotesC4C=FoundationLogisticsResourceCongestionPreview.Next(oldProfilesC4C,
            Array.Empty<FoundationLogisticsResourceLoad>(),1U).Select(q=>q.Profile.Resource==groundResourceC4B
                ? q with {ObservedCargoMicro=loadC4B,ForwardNextSurchargeHalfMicro=1234UL,ReverseNextSurchargeHalfMicro=1234UL}
                : q).ToArray();
        var oldMemoryC4C=new Dictionary<FoundationUseConsolidationKey,uint>{{learnedKeyC4C,500_000U}};
        var oldRefsC4C=new Dictionary<FoundationUseConsolidationKey,ulong>{{learnedKeyC4C,fullGroundC4B.NaturalReferenceCargoMicro}};
        var oldHistoryC4C=new SuefAquaticResourceScope.Shared.History(fullLogisticsC4B.Shared,
            oldQuotesC4C,oldMemoryC4C,oldRefsC4C);
        var checkpointC4C=oldHistoryC4C.CaptureCheckpoint();
        foreach(var damagedCaptureC4C in new[]{reducedLogisticsC4B,destroyedLogisticsC4B})
        {
            var rebasedC4C=damagedCaptureC4C.Shared.Rebase(oldHistoryC4C);
            var restoredC4C=damagedCaptureC4C.Shared.Restore(checkpointC4C);
            var qC4C=Assert.Single(rebasedC4C.Quotes,q=>q.Profile.Resource==groundResourceC4B);
            var rqC4C=Assert.Single(restoredC4C.Quotes,q=>q.Profile.Resource==groundResourceC4B);
            Assert.Equal(ReadProfileC4B(damagedCaptureC4C,groundResourceC4B),qC4C.Profile);
            Assert.Equal(qC4C with {ObservedCargoMicro=0UL},rqC4C);
            Assert.Equal(1234UL,rqC4C.ForwardNextSurchargeHalfMicro);
            Assert.Equal(1234UL,rqC4C.ReverseNextSurchargeHalfMicro);
            Assert.Equal(500_000U,restoredC4C.Memory[learnedKeyC4C]);
            Assert.Equal(oldRefsC4C[learnedKeyC4C],restoredC4C.References[learnedKeyC4C]);
            Assert.Equal(checked(qC4C.Profile.ForwardFreeHalfMicro+1234UL),rqC4C.ForwardNextRateHalfMicro);
            // Only the next observation can relax the previous monetary
            // surcharge, including zero actual cargo. Check both outcomes.
            foreach(ulong nextCargoC4C in new[]{0UL,loadC4B})
            {
                var nextC4C=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(
                    new[]{rqC4C.Profile},new[]{new FoundationLogisticsResourceLoad(groundResourceC4B,nextCargoC4C)},
                    4U,new[]{rqC4C}));
                Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                    rqC4C.Profile.ForwardFreeHalfMicro,1234UL,nextCargoC4C,rqC4C.EffectiveReferenceCargoMicro,
                    rqC4C.Profile.PrimitiveSensitivityMicro,4U,rqC4C.Profile.ActivatedCapitalMoneyMicro,
                    rqC4C.Profile.ReferenceConstructionMoneyMicro),nextC4C.ForwardNextSurchargeHalfMicro);
                Assert.Equal(nextCargoC4C,nextC4C.ObservedCargoMicro);
                if(nextCargoC4C==0UL) Assert.True(nextC4C.ForwardNextSurchargeHalfMicro<1234UL);
            }
            // Rebase of the actual accepted checkpoint also preserves
            // its existing sparse congestion and consolidation memory.
            var acceptedPriorC4C=fifthC3B.Economic.History;
            var acceptedRebaseC4C=damagedCaptureC4C.Shared.Restore(acceptedPriorC4C);
            var acceptedQuoteC4C=Assert.Single(acceptedRebaseC4C.Quotes,q=>q.Profile.Resource==groundResourceC4B);
            Assert.Equal(acceptedPriorC4C.ReadSurcharges().GetValueOrDefault(groundResourceC4B).Forward,
                acceptedQuoteC4C.ForwardNextSurchargeHalfMicro);
        }
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        Console.WriteLine("RECC4C downward_rebase=true checkpoint=true lagged_surcharge=true learning_preserved=true single_relaxation=true read_only=true");

        // REC-C4D: owner-scoped stock presentation, without publishing loss.
        foreach(var detachedC4D in new[]{baselineC4A,loss90C4A,loss100C4A})
        {
            var ownC4D=SuefPlayerSession.ReadOwnCapital(fifthC3B.State,founderOwner,detachedC4D);
            Assert.Equal(2,ownC4D.Count);
            foreach(var stockC4D in ownC4D)
            {
                Assert.Equal(founderOwner,stockC4D.Asset.Owner);
                Assert.Equal(stocksC3C2[stockC4D.Asset],stockC4D.CommissionedMoneyMicro);
                Assert.Equal(detachedC4D.Read(stockC4D.Asset,stockC4D.CommissionedMoneyMicro).SurvivingMoneyMicro,
                    stockC4D.SurvivingMoneyMicro);
            }
            Assert.DoesNotContain(SuefPlayerSession.ReadOwnCapital(fifthC3B.State,otherOwner09L,detachedC4D),
                p=>p.Asset==mineKeyC4A||p.Asset==groundKeyC4A);
        }
        var bankSnapshotC4D=riverPlayer14C3.Snapshot();
        Assert.Equal(2,bankSnapshotC4D.OwnCapital.Count);
        Assert.All(bankSnapshotC4D.OwnCapital,p=>Assert.Equal(1UL,p.SurvivingMoneyMicro));
        var bankDamagedC4D=bankSnapshotC4D with {OwnCapital=SuefPlayerSession.ReadOwnCapital(
            riverSession14C3.Current,founderOwner,bankLossC4B)};
        Assert.Equal(0UL,Assert.Single(bankDamagedC4D.OwnCapital,p=>p.Asset.RiverBank==bankA14C3).SurvivingMoneyMicro);
        var bankMapC4D=new SuefPlayerCartography(preparedWorld).Project(bankDamagedC4D,long.MaxValue);
        Assert.DoesNotContain(bankMapC4D.EdgeAssets,a=>a.Edge==edge14C3&&a.RiverBank==bankA14C3&&a.Phase==SuefInfrastructurePhase.Active);
        Assert.Equal(SuefInfrastructurePhase.Active,Assert.Single(bankMapC4D.EdgeAssets,a=>a.Edge==edge14C3&&a.RiverBank==bankB14C3).Phase);
        Assert.Equal(SuefInfrastructurePhase.Funded,Assert.Single(bankMapC4D.EdgeAssets,a=>a.Edge==edge14C3&&!a.RiverBank.HasValue).Phase);
        Assert.Equal(3,bankDamagedC4D.OwnGroundProjects.Count);
        Assert.Equal(1UL,Assert.Single(coastPlayer14C2.Snapshot().OwnCapital).SurvivingMoneyMicro);
        Assert.Equal(0UL,Assert.Single(SuefPlayerSession.ReadOwnCapital(coastPlayerSession14C2.Current,founderOwner,coastLossC4B)).SurvivingMoneyMicro);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        Console.WriteLine("RECC4D own_stock=true historical_funding=true zero_glyph=false bank_independent=true pending_preserved=true read_only=true");

        // REC-C5A: bind a detached next-ledger candidate to the exact
        // accepted opening and actual settled maintenance, never publish it.
        var commissionCandidateC5A=SuefVerifiedCapitalLossTransition.Preview(firstB2.State,
            commissionedB2,weightsC3B,inertiaC3B);
        Assert.Empty(commissionCandidateC5A.Entries);
        Assert.Equal(commissionedB2.Economic.Ordinal,commissionCandidateC5A.SourceCycle);
        var thirdCandidateC5A=SuefVerifiedCapitalLossTransition.Preview(commissionedB2.State,
            thirdB2,weightsC3B,inertiaC3B);
        Assert.Equal(mineC3B.Step.LostCapitalMicro,thirdCandidateC5A.Read(mineKeyC4A,moneyA5).CumulativeLossMoneyMicro);
        Assert.Equal(mineC3B.Step.Residual.Numerator,thirdCandidateC5A.Read(mineKeyC4A,moneyA5).ResidualNumerator);
        var fourthCandidateC5A=SuefVerifiedCapitalLossTransition.Preview(thirdB2.State,
            fourthC3B,weightsC3B,inertiaC3B);
        Assert.Equal(groundMoneyC3B,fourthCandidateC5A.Read(groundKeyC4A,groundMoneyC3B).SurvivingMoneyMicro);
        var fifthCandidateC5A=SuefVerifiedCapitalLossTransition.Preview(fourthC3B.State,
            fifthC3B,weightsC3B,inertiaC3B);
        Assert.Equal(edgeLossC3B.Step.LostCapitalMicro,fifthCandidateC5A.Read(groundKeyC4A,groundMoneyC3B).CumulativeLossMoneyMicro);
        Assert.Equal(edgeLossC3B.Step.Residual.Numerator,fifthCandidateC5A.Read(groundKeyC4A,groundMoneyC3B).ResidualNumerator);
        Assert.Equal(fifthCandidateC5A.Entries.ToArray(),SuefVerifiedCapitalLossTransition.Preview(
            fourthC3B.State,fifthC3B,weightsC3B.Reverse(),inertiaC3B).Entries.ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefVerifiedCapitalLossTransition.Preview(
            thirdB2.State,fifthC3B,weightsC3B,inertiaC3B));
        Assert.Throws<InvalidOperationException>(()=>SuefVerifiedCapitalLossTransition.Preview(
            fourthC3B.State,fifthC3B,weightsC3B,new(1UL,11UL)));
        Assert.Throws<ArgumentException>(()=>SuefVerifiedCapitalLossTransition.Preview(
            fourthC3B.State,fifthC3B,Array.Empty<SuefCapitalLossAudit.Weight>(),inertiaC3B));
        Assert.Empty(fifthC3B.State.SuefCapitalTracking!.Entries);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        Console.WriteLine("RECC5A exact_opening=true actual_receipts=true commissioning_exempt=true deterministic=true detached=true read_only=true");

        // REC-C5B: bind explicit diagnostic parameters to replay identity
        // without enabling any canonical loss or adding a market close.
        Assert.Same(lossPolicyC5B,providerB2.CapitalLossPreviewPolicy);
        Assert.Same(lossPolicyC5B,providerB2.ApplyServiceOrders(fifthC3B.State.Civilizations.Civilizations,
            new[]{new SuefPaidServiceOrder(founderOwner,otherOwner09L,SuefPaidServiceKind.Ground,1UL)}).CapitalLossPreviewPolicy);
        Assert.Equal(fifthCandidateC5A.Entries.ToArray(),SuefVerifiedCapitalLossTransition.Preview(
            fourthC3B.State,fifthC3B).Entries.ToArray());
        Assert.Equal(thirdCandidateC5A.Entries.ToArray(),SuefVerifiedCapitalLossTransition.Preview(
            restoredB2.Accepted[1].State,restoredB2.Accepted[2]).Entries.ToArray());
        var reorderedC5B=new SuefCapitalLossPreviewPolicy(weightsC3B.Reverse(),inertiaC3B);
        Assert.Equal(lossPolicyC5B.Weights.ToArray(),reorderedC5B.Weights.ToArray());
        var mutableWeightsC5B=weightsC3B.ToArray();
        var immutableC5B=new SuefCapitalLossPreviewPolicy(mutableWeightsC5B,inertiaC3B);
        mutableWeightsC5B[0]=mutableWeightsC5B[0] with {Value=99UL};
        Assert.Equal(lossPolicyC5B.Weights.ToArray(),immutableC5B.Weights.ToArray());
        Assert.Throws<ArgumentException>(()=>new SuefCapitalLossPreviewPolicy(weightsC3B.Append(weightsC3B[0]),inertiaC3B));
        Assert.Throws<ArgumentException>(()=>new SuefCapitalLossPreviewPolicy(weightsC3B,new(0UL,10UL)));
        Assert.Throws<ArgumentException>(()=>new SuefCapitalLossPreviewPolicy(weightsC3B.Skip(1),inertiaC3B).RequireBasket(policyB1));
        var digestC5B=SuefEconomicReplayArchive.PolicyDigest(speed10GB,providerB2,settlementA5,cycle10GC);
        Assert.Equal(digestC5B,SuefEconomicReplayArchive.PolicyDigest(speed10GB,ProviderC5B(reorderedC5B),settlementA5,cycle10GC));
        foreach(var differentC5B in new SuefCapitalLossPreviewPolicy?[]{null,
            new(weightsC3B,new(2UL,10UL)),
            new(weightsC3B.Select((w,i)=>i==0?w with {Value=2UL}:w),inertiaC3B)})
        {
            var changedC5B=ProviderC5B(differentC5B);
            Assert.False(digestC5B.SequenceEqual(SuefEconomicReplayArchive.PolicyDigest(speed10GB,changedC5B,settlementA5,cycle10GC)));
            Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(archiveB2.ToArray()),
                preparedWorld,speed10GB,changedC5B,settlementA5,cycle10GC));
        }
        Assert.Throws<ArgumentException>(()=>ProviderC5B(new(weightsC3B,new(1UL,11UL))));
        Assert.Empty(fifthC3B.State.SuefCapitalTracking!.Entries);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        Console.WriteLine("RECC5B bound_policy=true exact_basket=true immutable=true replay_bound=true service_copy=true loss_locked=true");

        // REC-C5C: one additional native branch is essential: a detached
        // preview cannot demonstrate that the next actual market sees loss.
        var livePolicyC5C=new SuefCapitalLossPreviewPolicy(weightsC3B,inertiaC3B,applyExperimentalLoss:true);
        var liveProviderC5C=ProviderC5B(livePolicyC5C);
        Assert.False(digestC5B.SequenceEqual(SuefEconomicReplayArchive.PolicyDigest(speed10GB,liveProviderC5C,settlementA5,cycle10GC)));
        var liveC5C=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,peopleA5,nutritionPolicyA2),
            speed10GB,liveProviderC5C,settlementA5,cycle10GC);
        var liveFirstC5C=liveC5C.Advance(Array.Empty<SuefFounderStep>());
        var liveBuiltC5C=liveC5C.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{productiveA5.Funding},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(productiveA5.Builder,1UL)});
        Assert.Empty(liveBuiltC5C.State.SuefCapitalTracking!.Entries);
        var liveThirdC5C=liveC5C.Advance(Array.Empty<SuefFounderStep>());
        var actualStockC5C=liveThirdC5C.State.SuefCapitalTracking!.Read(mineKeyC4A,moneyA5);
        Assert.Equal(thirdCandidateC5A.Read(mineKeyC4A,moneyA5),actualStockC5C);
        Assert.True(actualStockC5C.SurvivingMoneyMicro<moneyA5);
        Assert.Equal(thirdB2.Witness.Lines.ToArray(),liveThirdC5C.Witness.Lines.ToArray());
        Assert.Equal(thirdB2.State.Treasury.Get(founderOwner).CashScaled,liveThirdC5C.State.Treasury.Get(founderOwner).CashScaled);
        Assert.Equal(moneyA5,liveThirdC5C.State.ProductiveInfrastructure.Read(targetA5).ActivatedCapitalMoneyMicro);
        Assert.Equal(liveThirdC5C.State.SuefCapitalTracking.Entries.ToArray(),
            SuefVerifiedCapitalLossTransition.Preview(liveBuiltC5C.State,liveThirdC5C).Entries.ToArray());
        var liveFourthC5C=liveC5C.Advance(Array.Empty<SuefFounderStep>(),
            funding:new[]{new SuefEdgeFundingOrder(founderOwner,edgeC3B,groundMoneyC3B)},
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,1UL)});
        Assert.NotEmpty(liveFourthC5C.OpeningInstalledDemand!.Contributions);
        Assert.All(liveFourthC5C.OpeningInstalledDemand.Contributions,r=>
            Assert.Equal(actualStockC5C.SurvivingMoneyMicro,r.InstalledMoneyMicro));
        Assert.Equal(liveFourthC5C.State.SuefCapitalTracking!.Entries.ToArray(),
            SuefVerifiedCapitalLossTransition.Preview(liveThirdC5C.State,liveFourthC5C).Entries.ToArray());
        Assert.Equal(liveFourthC5C.Hash,genesisHasher.Compute(liveC5C.Current));
        // REC-C5D: commission ground during the already required fourth
        // close, observe canonical loss at the fifth, reinvest at the sixth.
        var builtGroundC5D=Assert.Single(liveFourthC5C.State.Constructions.Projects);
        Assert.True(builtGroundC5D.IsActivated);
        Assert.Equal(groundMoneyC3B,liveFourthC5C.State.SuefCapitalTracking!.Read(groundKeyC4A,groundMoneyC3B).SurvivingMoneyMicro);
        var liveFifthC5D=liveC5C.Advance(Array.Empty<SuefFounderStep>());
        var groundNeedC5D=liveFifthC5D.OpeningInstalledDemand!.Contributions.Where(r=>r.Edge==edgeC3B).ToArray();
        Assert.NotEmpty(groundNeedC5D);
        Assert.All(groundNeedC5D,r=>Assert.Equal(groundMoneyC3B,r.InstalledMoneyMicro));
        Assert.Equal(2,groundNeedC5D.Select(r=>r.Node).Distinct().Count());
        var groundDamagedC5D=liveFifthC5D.State.SuefCapitalTracking!.Read(groundKeyC4A,groundMoneyC3B);
        Assert.True(groundDamagedC5D.CumulativeLossMoneyMicro>0UL);
        Assert.True(groundDamagedC5D.SurvivingMoneyMicro<groundMoneyC3B);
        Assert.Equal(groundDamagedC5D,SuefVerifiedCapitalLossTransition.Preview(
            liveFourthC5C.State,liveFifthC5D).Read(groundKeyC4A,groundMoneyC3B));
        var oldQuoteC5D=Assert.Single(liveFifthC5D.Economic.Result.NextAquaticHistory.Quotes,
            q=>q.Profile.Resource==groundResourceC4B);
        Assert.Equal(groundMoneyC3B,oldQuoteC5D.Profile.ActivatedCapitalMoneyMicro);
        // Reuse the live ledger in the existing read-only capture diagnostic
        // to inspect the downward rebase before adding any new construction.
        var damagedCaptureC5D=liveC5C.AuditCapitalLogistics(liveFifthC5D.State.SuefCapitalTracking);
        var damagedProfileC5D=ReadProfileC4B(damagedCaptureC5D,groundResourceC4B);
        Assert.Equal(groundDamagedC5D.SurvivingMoneyMicro,damagedProfileC5D.ActivatedCapitalMoneyMicro);
        var rebasedC5D=damagedCaptureC5D.Shared.Restore(liveFifthC5D.Economic.History);
        var damagedQuoteC5D=Assert.Single(rebasedC5D.Quotes,q=>q.Profile.Resource==groundResourceC4B);
        Assert.True(damagedProfileC5D.ForwardFreeHalfMicro>=oldQuoteC5D.Profile.ForwardFreeHalfMicro);
        Assert.True(damagedQuoteC5D.EffectiveReferenceCargoMicro<=oldQuoteC5D.EffectiveReferenceCargoMicro);
        var oldSurchargeC5D=liveFifthC5D.Economic.History.ReadSurcharges().GetValueOrDefault(groundResourceC4B);
        Assert.Equal(oldSurchargeC5D.Forward,damagedQuoteC5D.ForwardNextSurchargeHalfMicro);
        Assert.Equal(oldSurchargeC5D.Reverse,damagedQuoteC5D.ReverseNextSurchargeHalfMicro);
        Assert.Equal(liveFifthC5D.Economic.History.ReadResiduals().GetValueOrDefault(learnedKeyC4C),
            rebasedC5D.Memory.GetValueOrDefault(learnedKeyC4C));
        const ulong rebuildC5D=groundMoneyC3B;
        var liveSixthC5D=liveC5C.Advance(Array.Empty<SuefFounderStep>(),
            funding:new[]{new SuefEdgeFundingOrder(founderOwner,edgeC3B,rebuildC5D)},
            construction:new[]{new FoundationConstructionWorkerAssignment(first09L,2UL)});
        Assert.Equal(2,liveSixthC5D.State.Constructions.Projects.Count);
        Assert.All(liveSixthC5D.State.Constructions.Projects,p=>Assert.True(p.IsActivated));
        ulong grossC5D=checked(groundMoneyC3B+rebuildC5D);
        Assert.Equal(grossC5D,liveSixthC5D.State.Constructions.Projects.Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro)));
        var rebuiltC5D=liveSixthC5D.State.SuefCapitalTracking!.Read(groundKeyC4A,grossC5D);
        Assert.True(rebuiltC5D.CumulativeLossMoneyMicro>=groundDamagedC5D.CumulativeLossMoneyMicro);
        Assert.Equal(checked(groundDamagedC5D.SurvivingMoneyMicro+rebuildC5D)-
            (rebuiltC5D.CumulativeLossMoneyMicro-groundDamagedC5D.CumulativeLossMoneyMicro),rebuiltC5D.SurvivingMoneyMicro);
        Assert.True(rebuiltC5D.SurvivingMoneyMicro>groundDamagedC5D.SurvivingMoneyMicro);
        var rebuildingNeedC5D=liveSixthC5D.OpeningInstalledDemand!.Contributions.Where(r=>r.Edge==edgeC3B).ToArray();
        Assert.NotEmpty(rebuildingNeedC5D);
        Assert.All(rebuildingNeedC5D,r=>Assert.Equal(groundDamagedC5D.SurvivingMoneyMicro,r.InstalledMoneyMicro));
        var rebuiltQuoteC5D=Assert.Single(liveSixthC5D.Economic.Result.NextAquaticHistory.Quotes,
            q=>q.Profile.Resource==groundResourceC4B);
        Assert.Equal(checked(groundDamagedC5D.SurvivingMoneyMicro+rebuildC5D),rebuiltQuoteC5D.Profile.ActivatedCapitalMoneyMicro);
        Assert.Equal(rebuiltC5D,SuefVerifiedCapitalLossTransition.Preview(
            liveFifthC5D.State,liveSixthC5D).Read(groundKeyC4A,grossC5D));
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(rebuildC5D),
            liveSixthC5D.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled-
            liveFifthC5D.State.Treasury.Get(founderOwner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(liveSixthC5D.Hash,genesisHasher.Compute(liveC5C.Current));
        using var liveArchiveC5C=new MemoryStream();
        SuefEconomicReplayArchive.Write(liveArchiveC5C,liveC5C);
        var liveReplayC5C=SuefEconomicReplayArchive.Read(new MemoryStream(liveArchiveC5C.ToArray()),
            preparedWorld,speed10GB,liveProviderC5C,settlementA5,cycle10GC);
        Assert.Equal(liveC5C.Accepted.Select(p=>p.Hash).ToArray(),liveReplayC5C.Accepted.Select(p=>p.Hash).ToArray());
        Assert.Equal(liveSixthC5D.State.SuefCapitalTracking.Entries.ToArray(),liveReplayC5C.Current.SuefCapitalTracking!.Entries.ToArray());
        Assert.Equal(rebuiltC5D,liveReplayC5C.Current.SuefCapitalTracking.Read(groundKeyC4A,grossC5D));
        Console.WriteLine("RECC5D actual_ground_loss=true downward_rebase=true history_preserved=true reinvestment=true opening_only=true replay=true");
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(liveArchiveC5C.ToArray()),
            preparedWorld,speed10GB,providerB2,settlementA5,cycle10GC));
        Assert.Empty(fifthC3B.State.SuefCapitalTracking!.Entries);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        Console.WriteLine("RECC5C experimental_loss=true next_opening=true carry=true no_extra_debit=true replay=true default_unchanged=true");

        // REC-C6A: independent explicit financial opt-in, same prepared
        // world. Two real closes and their replay establish consecutive cash.
        var financeProviderC6A=new SuefBoundNaturalLogistics(preparedWorld,providerA5.Policy,
            primaryProduction:mineralPrimary10GC,automaticIdleAllocation:true,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:policyB1,
            settleExperimentalMaintenance:true);
        Assert.True(financeProviderC6A.ApplyServiceOrders(firstB2.State.Civilizations.Civilizations,
            new[]{new SuefPaidServiceOrder(founderOwner,otherOwner09L,SuefPaidServiceKind.Ground,1UL)}).SettleExperimentalMaintenance);
        var financeSessionC6A=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,peopleA5,nutritionPolicyA2),
            speed10GB,financeProviderC6A,settlementA5,cycle10GC);
        var financeFirstC6A=financeSessionC6A.Advance(Array.Empty<SuefFounderStep>());
        Assert.Equal(firstB2.Witness.Lines.ToArray(),financeFirstC6A.Witness.Lines.ToArray());
        Assert.Equal(firstB2.Sustainability!.Materials.ToArray(),financeFirstC6A.Sustainability!.Materials.ToArray());
        Assert.Contains(financeFirstC6A.Sustainability.Finances,f=>f.CoveredScaled.Sign>0);
        var financeSecondC6A=financeSessionC6A.Advance(Array.Empty<SuefFounderStep>());
        foreach(var close in new[]{financeFirstC6A,financeSecondC6A})
        {
            Assert.Equal(close.Economic.Ordinal,close.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
            Assert.Equal(GlobalArena.Simulation.CanonicalWorldStateHasher.SuefSignedMaintenanceSettlementFormatVersion,close.Hash.FormatVersion);
            foreach(var row in close.Sustainability!.Finances)
            {
                var account=close.State.Treasury.Get(row.Owner);
                var previous=close==financeFirstC6A?System.Numerics.BigInteger.Zero:
                    financeFirstC6A.State.Treasury.Get(row.Owner).TotalSuefMaintenanceDebitsScaled;
                Assert.Equal(row.NetBalanceScaled,account.CashScaled);
                Assert.Equal(previous+row.BurdenScaled,account.TotalSuefMaintenanceDebitsScaled);
                Assert.Equal(account.TotalSettledEconomicIncomeScaled,account.CashScaled+
                    account.TotalInfrastructureInvestmentScaled+account.TotalDemographicPurchaseDebitsScaled+
                    account.TotalSuefMaintenanceDebitsScaled);
                Assert.Equal(row.BurdenScaled,row.CoveredScaled+row.UncoveredScaled);
            }
            Assert.Null(close.State.SuefCapitalTracking);
        }
        using var financeArchiveC6A=new MemoryStream();
        SuefEconomicReplayArchive.Write(financeArchiveC6A,financeSessionC6A);
        var financeReplayC6A=SuefEconomicReplayArchive.Read(new MemoryStream(financeArchiveC6A.ToArray()),
            preparedWorld,speed10GB,financeProviderC6A,settlementA5,cycle10GC);
        Assert.Equal(financeSessionC6A.Accepted.Select(p=>p.Hash).ToArray(),financeReplayC6A.Accepted.Select(p=>p.Hash).ToArray());
        Assert.Equal(financeSecondC6A.State.Treasury.Accounts.ToArray(),financeReplayC6A.Current.Treasury.Accounts.ToArray());
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(new MemoryStream(financeArchiveC6A.ToArray()),
            preparedWorld,speed10GB,untrackedC3C2,settlementA5,cycle10GC));
        Assert.Null(fifthC3B.State.Treasury.LastSuefMaintenanceSettlementCycleOrdinal);
        Assert.Equal(fifthC3B.Hash,genesisHasher.Compute(sessionB2.Current));
        // Signed budget is displayed, but affordability is zero, including
        // the no-order quote; authoritative admission cannot use later sales.
        var negativeBudgetC6B=new SuefGrowthPurchaseBudget(founderOwner,financeSecondC6A.State.Revision,
            new SuefPurchasedGrowthPricePolicy(1UL),financeSecondC6A.State.PurchasedDemography.Get(founderOwner),
            -GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,1);
        Assert.Equal(0UL,negativeBudgetC6B.MaximumPurchasableQuantity);
        Assert.False(negativeBudgetC6B.Quote(0).CanAddOne);
        Assert.Equal(-GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,negativeBudgetC6B.Quote(0).RemainingCashScaled);
        Assert.Throws<ArgumentOutOfRangeException>(()=>negativeBudgetC6B.Order(1));
        var signedC6B=SuefSustainabilityPressure.EvaluateFinance(founderOwner,-100,70,0,20);
        Assert.Equal(new System.Numerics.BigInteger(-50),signedC6B.NetBalanceScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,signedC6B.CoveredScaled);
        Assert.Equal(new System.Numerics.BigInteger(20),signedC6B.UncoveredScaled);
        Assert.Throws<ArgumentException>(()=>SuefSustainabilityPressure.EvaluateFinance(founderOwner,-100,200,1,0));
        foreach(var row in financeSecondC6A.State.Treasury.Accounts)
        {
            var quote=financeSessionC6A.PreviewGrowthBudget(row.Civilization).Quote(0);
            Assert.Equal(row.CashScaled,quote.RemainingCashScaled);
            if(row.CashScaled.Sign<=0) Assert.False(quote.CanAddOne);
        }
        Console.WriteLine("RECC6B signed_balance=true full_burden=true blocked_budget=true recovery_contract=true replay=true opt_in=true");

        // REC-C6C: reuse the known co-located foreign food supplier and
        // idle buyer scenario. Both experimental authorities are enabled;
        // actual receipts, not a synthetic negative cash setter, create debt.
        var coupledProviderC6C=new SuefBoundNaturalLogistics(preparedWorld,providerA5.Policy,
            primaryProduction:mineralPrimary10GC,
            purchasedGrowth:new SuefPurchasedGrowthPricePolicy(1UL),inventoryDemand:policyB1,
            capitalTrackingInertiaDenominator:10UL,capitalLossPreviewPolicy:livePolicyC5C,
            settleExperimentalMaintenance:true);
        var coupledC6C=new SuefConsecutiveEconomicSession(
            SuefGenesisExploration.Create(preparedWorld,roster09L,peopleA4C,nutritionPolicyA2),
            speed10GB,coupledProviderC6C,settlement10GC,cycle10GC);
        var coupledFirstC6C=coupledC6C.Advance(Array.Empty<SuefFounderStep>(),
            activityOrders:new[]{new SuefLocalActivityOrder(founderOwner,first09L,nodeA4C,PhysicalWorkerActivity.Other)});
        Assert.Equal(idleA4C.Witness.Lines.ToArray(),coupledFirstC6C.Witness.Lines.ToArray());
        var debtorC6C=coupledFirstC6C.State.Treasury.Get(founderOwner);
        Assert.True(debtorC6C.CashScaled.Sign<0);
        Assert.Equal(-debtorC6C.TotalSuefMaintenanceDebitsScaled,debtorC6C.CashScaled);
        Assert.Empty(coupledFirstC6C.State.SuefCapitalTracking!.Entries);
        var farmC6C=new FoundationProductiveTarget(nodeA4C,FoundationProductiveActivity.Agriculture);
        var mineC6C=new FoundationProductiveTarget(nodeA4C,FoundationProductiveActivity.Mining,depositA4C.Mineral);
        Assert.False(coupledC6C.PreviewGrowthBudget(founderOwner).Quote(0).CanAddOne);
        Assert.Throws<InvalidOperationException>(()=>coupledC6C.Advance(Array.Empty<SuefFounderStep>(),
            growthOrders:new[]{new SuefGrowthPurchaseOrder(founderOwner,1UL)}));
        Assert.Throws<InvalidOperationException>(()=>coupledC6C.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{new SuefProductiveFundingOrder(founderOwner,mineC6C,1UL)}));
        Assert.Same(coupledFirstC6C.State,coupledC6C.Current);
        // The foreign supplier earned a surplus from the actual foreign
        // receipts. Use at most its earned budget; no opening subsidy.
        var supplierCashC6C=coupledFirstC6C.State.Treasury.Get(otherOwner09L).CashScaled;
        ulong farmMoneyC6C=checked((ulong)System.Numerics.BigInteger.Min(100_000UL,
            supplierCashC6C/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        Assert.True(farmMoneyC6C>=1_000UL);
        var coupledSecondC6C=coupledC6C.Advance(Array.Empty<SuefFounderStep>(),
            productiveFunding:new[]{new SuefProductiveFundingOrder(otherOwner09L,farmC6C,farmMoneyC6C)},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(farmerA4C.Id,1UL)});
        Assert.True(Assert.Single(coupledSecondC6C.State.ProductiveInfrastructure.Projects).IsActivated);
        var farmKeyC6C=new SuefCapitalAssetKey(otherOwner09L,farmC6C,null,null);
        Assert.Equal(farmMoneyC6C,coupledSecondC6C.State.SuefCapitalTracking!.Read(farmKeyC6C,farmMoneyC6C).SurvivingMoneyMicro);
        Assert.True(coupledSecondC6C.State.Treasury.Get(founderOwner).CashScaled.Sign<0);
        var coupledThirdC6C=coupledC6C.Advance(Array.Empty<SuefFounderStep>(),
            occupationOrders:new[]{new SuefLocalOccupationOrder(founderOwner,first09L,nodeA4C,
                PhysicalWorkerOccupation.Mining,oreA4C)});
        Assert.Contains(coupledThirdC6C.Witness.Supply,l=>l.Owner==founderOwner&&l.Commodity==oreA4C&&l.CapacityMicroPerTurn>0UL);
        Assert.Contains(coupledThirdC6C.Witness.Lines,l=>l.Buyer==founderOwner&&l.Seller==otherOwner09L&&
            l.Commodity==depositA4C.Crop&&l.GoodsMicro>0UL);
        var farmStockC6C=coupledThirdC6C.State.SuefCapitalTracking!.Read(farmKeyC6C,farmMoneyC6C);
        Assert.True(farmStockC6C.CumulativeLossMoneyMicro>0UL);
        var farmAuditC6C=Assert.Single(SuefCapitalLossAudit.Read(coupledThirdC6C,weightsC3B,inertiaC3B).Assets,
            a=>a.Asset.Target==farmC6C&&a.Asset.Owner==otherOwner09L);
        Assert.Equal(farmAuditC6C.Step.LostCapitalMicro,farmStockC6C.CumulativeLossMoneyMicro);
        Assert.Equal(farmAuditC6C.Step.Residual.Numerator,farmStockC6C.ResidualNumerator);
        Assert.Equal(coupledThirdC6C.State.SuefCapitalTracking.Entries.ToArray(),
            SuefVerifiedCapitalLossTransition.Preview(coupledSecondC6C.State,coupledThirdC6C).Entries.ToArray());
        // Exact per-cycle cash and capital conservation: material damage
        // is not a cash charge and operating deficit is not a second loss.
        System.Numerics.BigInteger PriorMaintenanceC6C(CivilizationId owner,int i)=>
            i==0?System.Numerics.BigInteger.Zero:coupledC6C.Accepted[i-1].State.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled;
        for(int i=0;i<coupledC6C.Accepted.Count;i++)
        {
            var close=coupledC6C.Accepted[i];
            foreach(var f in close.Sustainability!.Finances)
            {
                var a=close.State.Treasury.Get(f.Owner);
                Assert.Equal(f.NetBalanceScaled,a.CashScaled);
                Assert.Equal(f.BurdenScaled,a.TotalSuefMaintenanceDebitsScaled-PriorMaintenanceC6C(f.Owner,i));
                Assert.Equal(a.TotalSettledEconomicIncomeScaled,a.CashScaled+a.TotalInfrastructureInvestmentScaled+
                    a.TotalDemographicPurchaseDebitsScaled+a.TotalSuefMaintenanceDebitsScaled);
            }
        }
        using var coupledArchiveC6C=new MemoryStream();
        SuefEconomicReplayArchive.Write(coupledArchiveC6C,coupledC6C);
        var coupledReplayC6C=SuefEconomicReplayArchive.Read(new MemoryStream(coupledArchiveC6C.ToArray()),
            preparedWorld,speed10GB,coupledProviderC6C,settlement10GC,cycle10GC);
        Assert.Equal(coupledC6C.Accepted.Select(p=>p.Hash).ToArray(),coupledReplayC6C.Accepted.Select(p=>p.Hash).ToArray());
        Assert.Equal(coupledThirdC6C.State.Treasury.Accounts.ToArray(),coupledReplayC6C.Current.Treasury.Accounts.ToArray());
        Assert.Equal(coupledThirdC6C.State.SuefCapitalTracking.Entries.ToArray(),coupledReplayC6C.Current.SuefCapitalTracking!.Entries.ToArray());
        Console.WriteLine("RECC6C actual_negative=true spending_blocked=true production_resumed=true material_loss=true full_burden=true no_double_penalty=true coupled_replay=true");

        // REC-C7A: report from the exact existing accepted closes, owner
        // isolated. No new market, calendar, or world generation.
        foreach(var ownerC7A in new[]{founderOwner,otherOwner09L})
        {
            var reportC7A=SuefPlayerEconomicReport.Read(ownerC7A,coupledC6C.Accepted);
            var replayReportC7A=SuefPlayerEconomicReport.Read(ownerC7A,coupledReplayC6C.Accepted);
            Assert.Equal(reportC7A.History.ToArray(),replayReportC7A.History.ToArray());
            Assert.Equal(reportC7A.Commodities.ToArray(),replayReportC7A.Commodities.ToArray());
            System.Numerics.BigInteger cashC7A=0,lossC7A=0;
            for(int i=0;i<reportC7A.History.Count;i++)
            {
                var row=reportC7A.History[i];
                var close=coupledC6C.Accepted[i];
                var finance=Assert.Single(close.Sustainability!.Finances,f=>f.Owner==ownerC7A);
                Assert.True(row.MaintenanceSettled);
                Assert.Equal(finance.BurdenScaled,row.MaintenanceDebitScaled);
                Assert.Equal<System.Numerics.BigInteger?>(finance.BurdenScaled,row.ObservedMaintenanceBurdenScaled);
                Assert.Equal(finance.OperatingResultScaled,row.OperatingResultScaled);
                Assert.Equal(cashC7A+row.OperatingResultScaled-row.InfrastructureDebitScaled-row.GrowthDebitScaled,row.CashScaled);
                Assert.Equal(row.CommissionedCapitalMicro-row.CumulativeCapitalLossMicro,row.SurvivingCapitalMicro);
                Assert.Equal(row.CumulativeCapitalLossMicro-lossC7A,row.CapitalLossMicro);
                cashC7A=row.CashScaled; lossC7A=row.CumulativeCapitalLossMicro;
            }
            var last=reportC7A.History[^1];
            if(ownerC7A==otherOwner09L)
            {
                Assert.Equal(new System.Numerics.BigInteger(farmMoneyC6C),last.CommissionedCapitalMicro);
                Assert.Equal(new System.Numerics.BigInteger(farmStockC6C.SurvivingMoneyMicro),last.SurvivingCapitalMicro);
                Assert.Equal(new System.Numerics.BigInteger(farmStockC6C.CumulativeLossMoneyMicro),last.CapitalLossMicro);
            }
            else
            {
                Assert.True(reportC7A.History[0].CashScaled.Sign<0);
                Assert.Equal(System.Numerics.BigInteger.Zero,last.CommissionedCapitalMicro);
                Assert.Equal(System.Numerics.BigInteger.Zero,last.CapitalLossMicro);
            }
            foreach(var row in reportC7A.Commodities)
            {
                var domesticCrossing=coupledThirdC6C.Witness.Lines.Where(l=>l.Seller==ownerC7A&&l.Buyer==ownerC7A&&
                    l.Commodity==row.Item&&l.SourceTile!=l.BuyerTile).ToArray();
                Assert.Equal(domesticCrossing.Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),row.DomesticIntertileSoldMicro);
                Assert.Equal(domesticCrossing.Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled),row.DomesticIntertileFreightScaled);
                Assert.True(row.DomesticIntertileSoldMicro<=row.DomesticSoldMicro);
                var buckets=coupledThirdC6C.Maintenance!.Buckets.Where(b=>b.Owner==ownerC7A&&b.Item==row.Item).ToArray();
                Assert.Equal<System.Numerics.BigInteger?>(buckets.Aggregate(System.Numerics.BigInteger.Zero,(sum,b)=>sum+b.Market.ReceivedMicro),row.ReceivedMicro);
                Assert.Equal<System.Numerics.BigInteger?>(buckets.Aggregate(System.Numerics.BigInteger.Zero,(sum,b)=>sum+b.Market.MaintainedMicro),row.MaintainedMicro);
                Assert.Equal(row.DemandMicro,row.MaintainedMicro!.Value+row.UnmetMicro!.Value);
                Assert.Equal(row.ReceivedMicro!.Value,row.MaintainedMicro.Value+row.ExcessMicro!.Value);
            }
        }
        var shadowReportC7A=SuefPlayerEconomicReport.Read(founderOwner,sessionB2.Accepted);
        Assert.False(shadowReportC7A.History[^1].MaintenanceSettled);
        Assert.Equal(System.Numerics.BigInteger.Zero,shadowReportC7A.History[^1].MaintenanceDebitScaled);
        Assert.Equal<System.Numerics.BigInteger?>(Assert.Single(fifthC3B.Sustainability!.Finances,f=>f.Owner==founderOwner).BurdenScaled,
            shadowReportC7A.History[^1].ObservedMaintenanceBurdenScaled);
        Assert.All(shadowReportC7A.Commodities,r=>Assert.NotNull(r.MaintainedMicro));
        Assert.Equal(coupledThirdC6C.Hash,genesisHasher.Compute(coupledC6C.Current));
        Console.WriteLine("RECC7A owner_only=true signed_cash=true actual_debit=true capital_loss=true material_receipts=true replay_equal=true read_only=true");

        // REC-C7B: use the actual prepared new-game composition, with
        // the same tested diagnostic inventory, weights and inertia.
        var integratedRulesC7B=mineralNutritionRulesA4C with {
            InventoryDemand=policyB1,CapitalLossPolicy=livePolicyC5C,SettleExperimentalMaintenance=true
        };
        var integratedGameC7B=SuefNewGame.StartPrepared(preparedWorld,integratedRulesC7B,
            newRoster12B,founderOwner,newAi12B);
        Assert.Same(policyB1,integratedGameC7B.Session.CurrentProvider.InventoryDemand);
        Assert.Same(livePolicyC5C,integratedGameC7B.Session.CurrentProvider.CapitalLossPreviewPolicy);
        Assert.True(integratedGameC7B.Session.CurrentProvider.SettleExperimentalMaintenance);
        Assert.Equal<ulong?>(10UL,integratedGameC7B.Session.CurrentProvider.CapitalTrackingInertiaDenominator);
        Assert.Equal(mineralNutritionGameA4C.Session.Current.Workers.Workers.ToArray(),
            integratedGameC7B.Session.Current.Workers.Workers.ToArray());
        Assert.Null(mineralNutritionGameA4C.Session.CurrentProvider.InventoryDemand);
        Assert.Null(mineralNutritionGameA4C.Session.CurrentProvider.CapitalLossPreviewPolicy);
        Assert.False(mineralNutritionGameA4C.Session.CurrentProvider.SettleExperimentalMaintenance);
        Assert.Throws<ArgumentException>(()=>SuefNewGame.StartPrepared(preparedWorld,
            mineralNutritionRulesA4C with {SettleExperimentalMaintenance=true},newRoster12B,founderOwner,newAi12B));
        Console.WriteLine("RECC7B composition=true explicit_opt_in=true default_unchanged=true no_new_world=true");















        // LAB16A: project the actual accepted mineral history and compare
        // commodity rows to the authoritative owner-filtered close.
        var report16A=orePlayer15A.EconomicReport();
        Assert.Same(report16A,orePlayer15A.EconomicReport());
        Assert.Equal(2,report16A.History.Count);
        Assert.Equal(20,report16A.Commodities.Count);
        Assert.All(report16A.Commodities,r=>Assert.Null(r.MaintainedMicro));
        Assert.All(report16A.History,r=>Assert.Null(r.ObservedMaintenanceBurdenScaled));
        Assert.Equal(oreSession15A.Current.Treasury.Get(founderOwner).CashScaled,report16A.History[^1].CashScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),report16A.History[^1].InfrastructureDebitScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,report16A.History[0].InfrastructureDebitScaled);
        var witness16A=oreSession15A.Accepted[^1].Witness;
        foreach(var commodity16A in report16A.Commodities)
        {
            var item16A=commodity16A.Item;
            Assert.Equal(witness16A.Supply.Where(l=>l.Owner==founderOwner && l.Commodity==item16A)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.CapacityMicroPerTurn),commodity16A.ProducedMicro);
            Assert.Equal(witness16A.Lines.Where(l=>l.Seller==founderOwner && l.Commodity==item16A)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled),commodity16A.SellerNetScaled);
            Assert.Equal(witness16A.Lines.Where(l=>l.Buyer==founderOwner && l.Seller!=founderOwner && l.Commodity==item16A)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro),commodity16A.ImportedMicro);
        }
        Assert.Empty(mineralGame15A.Player.EconomicReport().History);
        Assert.Empty(mineralGame15A.Player.EconomicReport().Commodities);
        Assert.Same(beforeMap15C,oreSession15A.Current);
        Console.WriteLine("LAB16A accepted_history=true owner_flows=true exact_debit=true empty_genesis=true read_only=true");

        // LAB12C: reuse actual accepted player snapshots; no new turns/world.
        var mapState12C=newGame12B.Player.Snapshot();
        var map12C=newGame12B.Player.Map(1L);
        Assert.Equal(mapState12C.Turn,map12C.Turn);
        Assert.Equal(topology.Parameters,map12C.Physical);
        Assert.Equal(regions.Parameters,map12C.Regional);
        Assert.Equal(mapState12C.Tiles.ToArray(),map12C.Tiles.Select(x=>x.State).ToArray());
        var known12C=mapState12C.Tiles.Select(x=>x.Tile.FineStrategicCellId).ToHashSet();
        Assert.True(map12C.Tiles.Count<topology.Cells.Count);
        Assert.Equal(map12C.Tiles.Count,map12C.Tiles.Select(x=>x.State.Tile).Distinct().Count());
        foreach(var tile12C in map12C.Tiles)
        {
            var id12C=tile12C.State.Tile.FineStrategicCellId;
            var actualGeometry12C=preparedWorld.PhysicalGeometry.GetCell(id12C);
            Assert.Equal(actualGeometry12C.Center,tile12C.Center);
            Assert.Equal(actualGeometry12C.BoundaryVertexIds,tile12C.Boundary);
            Assert.Equal(boards.Where(b=>b.Value.Contains(id12C)).Select(b=>b.Key).OrderBy(id=>id.Value),tile12C.Regions);
            foreach(var region12C in tile12C.Regions)
                Assert.Contains(tile12C.State.Tile,Assert.Single(map12C.Regions,r=>r.Id==region12C).DisclosedTiles);
        }
        Assert.All(map12C.Regions,r=>Assert.Equal(boards[r.Id].Where(known12C.Contains).OrderBy(id=>id.Value),
            r.DisclosedTiles.Select(x=>x.FineStrategicCellId)));
        Assert.Equal(map12C.Tiles.SelectMany(x=>x.Boundary).Distinct().OrderBy(x=>x.Value),
            map12C.PhysicalVertices.Select(x=>x.Id));
        Assert.All(map12C.PhysicalVertices,v=>Assert.Equal(preparedWorld.PhysicalGeometry.GetVertex(v.Id).Position,v.Position));
        Assert.All(map12C.RegionalVertices,v=>Assert.Equal(preparedWorld.RegionalGeometry.GetVertex(v.Id).Position,v.Position));
        var expectedRivers12C=surface.MaterializedRivers(1L).Where(r=>
            topology.Edges[checked((int)r.Residual.Edge.Value-1)].IncidentCellIds.All(known12C.Contains))
            .OrderBy(r=>r.Residual.Edge.Value).ToArray();
        Assert.Equal(expectedRivers12C.Select(r=>r.Residual.Edge.Value),map12C.Rivers.Select(r=>r.Edge.FineStrategicEdgeId.Value));
        Assert.Equal(expectedRivers12C.Select(r=>(r.Residual.From,r.Residual.To,r.Residual.FlowRaw,r.Role)),
            map12C.Rivers.Select(r=>(r.From,r.To,r.FlowRaw,r.Role)));
        Assert.Throws<ArgumentOutOfRangeException>(()=>newGame12B.Player.Map(0L));
        Assert.Empty(newGame12B.Player.Map(long.MaxValue).Rivers);
        Assert.Same(preparedWorld.PhysicalGeometry,preparedWorld.PhysicalGeometry);
        Console.WriteLine($"LAB12C owner_scope=true exact_physical_geometry=true shared_memberships=true river_scope=true tiles={map12C.Tiles.Count} regions={map12C.Regions.Count} rivers={map12C.Rivers.Count}");



        // LAB11A: explicitly requested workload measurement only. Reuse
        // the current G48 world; no extended run in the ordinary CI gate.
        if(Environment.GetEnvironmentVariable("GA_SUEF_PROFILE_WORKERS_PER_CIV") is { } countText11A)
        {
            int perCiv11A=int.Parse(countText11A,System.Globalization.CultureInfo.InvariantCulture);
            int turns11A=int.Parse(Environment.GetEnvironmentVariable("GA_SUEF_PROFILE_TURNS")??"5",
                System.Globalization.CultureInfo.InvariantCulture);
            if(perCiv11A is <1 or >128 || turns11A is <2 or >20)
                throw new ArgumentException("Profile requires 1..128 workers/civilization and 2..20 turns.");
            var owners11A=Enumerable.Range(1,7).Select(i=>new CivilizationId((ulong)i)).ToArray();
            var regionByTile11A=boards.OrderBy(p=>p.Key.Value).SelectMany(p=>p.Value.Select(n=>(Node:n,Region:p.Key)))
                .GroupBy(p=>p.Node).ToDictionary(g=>g.Key,g=>g.First().Region);
            var occupied11A=new HashSet<StrategicCellId>();
            var people11A=new List<PhysicalWorkerRuntimeRecord>();
            // Deterministic separated clusters with real land adjacency.
            // One worker per occupied node, best viable output from the
            // eight basic goods; deliberately fixed initial population.
            var viable11A=topology.Cells.Where(c=>Land(c.Id)).Select(c=>(Node:c.Id,Best:Best10GG3(c.Id)))
                .Where(p=>p.Best.Goods>0UL).ToDictionary(p=>p.Node,p=>p.Best);
            foreach(var owner11A in owners11A)
            {
                var seed11A=viable11A.Keys.Where(n=>!occupied11A.Contains(n))
                    .OrderBy(n=>n.Value).First();
                var queue11A=new Queue<StrategicCellId>();
                var visited11A=new HashSet<StrategicCellId>{seed11A};
                queue11A.Enqueue(seed11A);
                int placed11A=0;
                while(queue11A.Count>0 && placed11A<perCiv11A)
                {
                    var n=queue11A.Dequeue();
                    if(!viable11A.TryGetValue(n,out var best) || occupied11A.Contains(n)) continue;
                    occupied11A.Add(n);
                    people11A.Add(new(new PhysicalWorkerId((ulong)people11A.Count+1UL),owner11A,
                        regionByTile11A[n],best.Item,1UL,PhysicalWorkerActivity.Producing,1_000_000U,Id(n),best.Role));
                    placed11A++;
                    foreach(var neighbor in Adjacent(n).OrderBy(v=>v.Value))
                        if(visited11A.Add(neighbor) && viable11A.ContainsKey(neighbor) && !occupied11A.Contains(neighbor))
                            queue11A.Enqueue(neighbor);
                }
                // Small islands may exhaust a cluster. Continue on the next
                // unclaimed viable land node without adding artificial routes.
                foreach(var n in viable11A.Keys.Where(n=>!occupied11A.Contains(n)).OrderBy(n=>n.Value).Take(perCiv11A-placed11A).ToArray())
                {
                    var best=viable11A[n]; occupied11A.Add(n);
                    people11A.Add(new(new PhysicalWorkerId((ulong)people11A.Count+1UL),owner11A,
                        regionByTile11A[n],best.Item,1UL,PhysicalWorkerActivity.Producing,1_000_000U,Id(n),best.Role));
                }
            }
            Assert.Equal(7*perCiv11A,people11A.Count);
            var profileGenesis11A=SuefGenesisExploration.Create(preparedWorld,new CivilizationRuntimeState(owners11A),
                new PhysicalWorkerRuntimeState(people11A,true,true));
            var profileSettlement11A=new FoundationAuthoritativeEconomicSettlementPolicy(demand10GB,cargo10GB,
                owners11A.Select(o=>new FoundationPhysicalEconomicTaxRate(o,100U)).ToArray());
            var profile11A=new SuefConsecutiveEconomicSession(profileGenesis11A,fast10GG3,jointProvider10GH17,
                profileSettlement11A,cycle10GB) { MeasureTurnPhases=true };
            Console.WriteLine($"LAB11A_PROFILE env_os={System.Runtime.InteropServices.RuntimeInformation.OSDescription} runtime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} cpus={Environment.ProcessorCount} seed={world.Seed} tiles={topology.Cells.Count} civs=7 workers={people11A.Count} occupied={occupied11A.Count} turns={turns11A} fixed_population=true commands=none");
            for(int turn11A=1;turn11A<=turns11A;turn11A++)
            {
                // Inclusive subphase samples span proposal AND independent
                // verification. Opt-in only; do not sum nested samples.
                using var detail11E=FoundationTurnProfiler.Begin(
                    Environment.GetEnvironmentVariable("GA_SUEF_PROFILE_DETAIL")=="1");
                var measured=GateBMeasure(()=>profile11A.Advance(Array.Empty<SuefFounderStep>()));
                var p=profile11A.LastTurnPhaseMetrics!;
                var publication=measured.Value;
                var profileKnownTiles11A=owners11A.SelectMany(o=>profile11A.VisibilityFor(o).KnownByScouts).Distinct().Count();
                var sales=publication.Economic.Result.Market.Sales;
                using var process=System.Diagnostics.Process.GetCurrentProcess();
                Console.WriteLine(FormattableString.Invariant(
                    $"LAB11A_PROFILE turn={turn11A} warmup={turn11A==1} total_ms={measured.Ms:F3} total_bytes={measured.Bytes} proposal_ms={p.Proposal!.Value.Milliseconds:F3} verify_ms={p.Verification.Milliseconds:F3} publish_ms={p.Publication.Milliseconds:F3} proposal_bytes={p.Proposal.Value.AllocatedBytes} verify_bytes={p.Verification.AllocatedBytes} publish_bytes={p.Publication.AllocatedBytes} known_tiles={profileKnownTiles11A} demand_rows={publication.Witness.Demand.Count} supply_lots={publication.Witness.Supply.Count} sales={sales.Count} remote_sales={sales.Count(s=>s.Source!=s.Destination)} route_hops={sales.Sum(s=>(long)s.Route.Links.Count)} sold_micro={publication.Economic.Result.Market.SoldGoodsMicro} history_quotes={publication.Economic.Result.NextAquaticHistory.Quotes.Count} working_set_bytes={process.WorkingSet64} peak_working_set_bytes={process.PeakWorkingSet64} hash={publication.Hash}"));
                if(detail11E is not null)
                    foreach(var sample11E in detail11E.Read())
                        Console.WriteLine(FormattableString.Invariant(
                            $"LAB11E_DETAIL turn={turn11A} phase={sample11E.Phase} calls={sample11E.Calls} elapsed_us={sample11E.ElapsedMicroseconds} bytes={sample11E.AllocatedBytes} inclusive=true"));
                Assert.Equal((ulong)turn11A,publication.State.Revision);
            }
        }

        // Two real birth nodes, with unequal parent counts. No uniform
        // averaging by geography and no partial estimate under a tight budget.
        var targetRegion10GH9=boards.First(p=>p.Value.Contains(migrationPair10GG3.Target)).Key;
        var unequalRoster10GH9=new PhysicalWorkerRuntimeState(migrationRoster10GG3.Workers.Concat(new[]{
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(3UL),founderOwner,regionOwn10GG3,
                migrationPair10GG3.Choice.Item,1UL,PhysicalWorkerActivity.Producing,900_000U,
                Id(migrationPair10GG3.Source),migrationPair10GG3.Choice.Role),
            new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(4UL),founderOwner,targetRegion10GH9,
                migrationPair10GG3.Choice.Item,1UL,PhysicalWorkerActivity.Producing,900_000U,
                Id(migrationPair10GG3.Target),migrationPair10GG3.Choice.Role)}),true,true);
        var unequalGenesis10GH9=SuefGenesisExploration.Create(preparedWorld,roster09L,unequalRoster10GH9);
        var unequalSession10GH9=new SuefConsecutiveEconomicSession(unequalGenesis10GH9,speed10GB,
            aiGrowthProvider10GH7,settlement10GB,cycle10GB);
        var unequalOpening10GH9=unequalSession10GH9.Advance(Array.Empty<SuefFounderStep>());
        var bounded10GH9=unequalSession10GH9.AssessGrowthOpportunity(founderOwner,100_000_000UL,0,1);
        Assert.Equal(SuefAiGrowthEvidence.NodeBudgetExceeded,bounded10GH9.Evidence);
        Assert.Empty(bounded10GH9.Nodes);
        Assert.Null(bounded10GH9.GrowthQuote);
        Assert.Null(bounded10GH9.PurchaseDraft);
        var unequal10GH9=unequalSession10GH9.AssessGrowthOpportunity(founderOwner,100_000_000UL,0,2);
        Assert.Equal(SuefAiGrowthEvidence.Complete,unequal10GH9.Evidence);
        Assert.Equal(2,unequal10GH9.Nodes.Count);
        var sourceEstimate10GH9=Assert.Single(unequal10GH9.Nodes,n=>n.Node==Id(migrationPair10GG3.Source));
        var targetEstimate10GH9=Assert.Single(unequal10GH9.Nodes,n=>n.Node==Id(migrationPair10GG3.Target));
        Assert.Equal(2,sourceEstimate10GH9.EligibleWorkers);
        Assert.Equal(1,targetEstimate10GH9.EligibleWorkers);
        var numerator10GH9=2*sourceEstimate10GH9.IncrementalReceiptProxyScaled+
            targetEstimate10GH9.IncrementalReceiptProxyScaled;
        var expected10GH9=System.Numerics.BigInteger.DivRem(numerator10GH9,3,out var remainder10GH9);
        if(remainder10GH9.Sign<0) expected10GH9--;
        Assert.Equal(expected10GH9,unequal10GH9.GrowthQuote!.IncrementalNetIncomePerTurnScaled);
        Assert.Same(unequalOpening10GH9.State,unequalSession10GH9.Current);
        Console.WriteLine("LAB10G-H9 owner_batch=true owner_reserve=true unique_owners=true stale_batch=true weighted_nodes=true node_budget=true");
















        var incident = regions.Cells.Where(c => boards[c.Id].Contains(start)).ToArray();
        Assert.NotEmpty(incident);
        var nearby = incident.SelectMany(c => c.AdjacentCellIds.Append(c.Id)).ToHashSet();
        var selected = regions.Cells.Select(c => c.Id)
            .OrderByDescending(nearby.Contains).ThenBy(c => c.Value).ToArray();
        StrategicCellId[] crossing = Array.Empty<StrategicCellId>();
        StrategicCellId from = default, to = default;
        foreach (var a in selected)
        {
            foreach (var b in regions.Cells[checked((int)a.Value - 1)].AdjacentCellIds
                .Where(boards.ContainsKey).OrderBy(c => c.Value))
            {
                var left = boards[a].ToHashSet();
                var right = boards[b].ToHashSet();
                var union = left.Concat(right).ToHashSet();
                crossing = FindPath(left.Except(right).Where(Land),
                    c => right.Contains(c) && !left.Contains(c), Adjacent,
                    c => union.Contains(c) && Land(c));
                if (crossing.Length == 0) continue;
                from = a; to = b; break;
            }
            if (crossing.Length > 0) break;
        }
        Assert.NotEmpty(crossing);
        Assert.Contains(crossing[0], boards[from]);
        Assert.DoesNotContain(crossing[0], boards[to]);
        Assert.Contains(crossing[^1], boards[to]);
        Assert.DoesNotContain(crossing[^1], boards[from]);
        var scout = new SuefMovementExplorationCandidate(surface, Id(crossing[0]));
        var sourceAnchor = Id(crossing[0]);
        var destinationAnchor = Id(crossing[^1]);
        Assert.Null(scout.DeriveKnownRegionalConnection(regions, from, to, sourceAnchor, destinationAnchor));
        // Knowing the next tile does not by itself count as reaching it.
        foreach (var c in crossing.Skip(1))
        {
            Assert.Null(scout.DeriveKnownRegionalConnection(regions, from, to, sourceAnchor, destinationAnchor));
            Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(Id(c)));
        }
        var knownBeforeLink = scout.KnownTiles.ToArray();
        long effortBeforeLink = scout.EffortSpent;
        var link = scout.DeriveKnownRegionalConnection(regions, from, to, sourceAnchor, destinationAnchor);
        Assert.NotNull(link);
        Assert.Equal(from, link.FromRegion);
        Assert.Equal(to, link.ToRegion);
        Assert.Equal(sourceAnchor, link.PhysicalRoute[0]);
        Assert.Equal(destinationAnchor, link.PhysicalRoute[^1]);
        Assert.All(link.PhysicalRoute, c => Assert.Contains(c, knownBeforeLink));
        Assert.Equal(RouteEffort(scout, link.PhysicalRoute), link.Effort);
        Assert.Equal(RouteEffort(scout, scout.PlanKnownRoute(sourceAnchor)), link.Effort);
        var reverse = scout.DeriveKnownRegionalConnection(regions, to, from, destinationAnchor, sourceAnchor);
        Assert.NotNull(reverse);
        Assert.Equal(link.Effort, reverse.Effort);
        Assert.Equal(link.PhysicalRoute.Reverse().ToArray(), reverse.PhysicalRoute.ToArray());
        Assert.Null(scout.DeriveKnownRegionalConnection(regions, from, to, destinationAnchor, sourceAnchor));
        Assert.Null(scout.DeriveKnownRegionalConnection(regions, from, from, sourceAnchor, destinationAnchor));
        Assert.Equal(knownBeforeLink, scout.KnownTiles.ToArray());
        Assert.Equal(effortBeforeLink, scout.EffortSpent);
        Console.WriteLine($"LAB05A regions={from.Value}->{to.Value} anchors={sourceAnchor.FineStrategicCellId.Value}->{destinationAnchor.FineStrategicCellId.Value} edges={link.PhysicalRoute.Count - 1} effort={link.Effort}");
        // LAB09M: reuse the actual board crossing, preserving individual facts.
        var crossFounder09M=new PhysicalWorkerRuntimeRecord(first09L,founderOwner,from,
            new CommodityId(1U),1_000_000UL,PhysicalWorkerActivity.Other,900_000U,Id(crossing[0]),
            PhysicalWorkerOccupation.Unassigned,natalNode:Id(crossing[0]),birthWaitTurns:3UL);
        var crossRoster09M=new PhysicalWorkerRuntimeState(new[]{crossFounder09M},true,true);
        var crossSession09M=SuefGenesisExploration.Create(preparedWorld,founderRoster,crossRoster09M);
        var commands09M=new List<SuefFounderStep>();
        for(int i09M=1;i09M<crossing.Length;i09M++)
        {
            var cmd=new SuefFounderStep(founderOwner,first09L,Id(crossing[i09M-1]),Id(crossing[i09M]));
            var prior09M=crossSession09M.Current.Workers.Workers.Single();
            Assert.Equal(SuefExplorationStepResult.Moved,crossSession09M.TryStep(cmd));
            commands09M.Add(cmd);
            var next09M=crossSession09M.Current.Workers.Workers.Single();
            var expectedRegion09M=boards[prior09M.CellId].Contains(crossing[i09M])
                ? prior09M.CellId : boards.Where(p=>p.Value.Contains(crossing[i09M])).OrderBy(p=>p.Key.Value).First().Key;
            Assert.Equal(expectedRegion09M,next09M.CellId);
            Assert.Equal(Id(crossing[i09M]),next09M.TacticalTileId!.Value);
            Assert.Equal(crossFounder09M.NatalNode,next09M.NatalNode);
            Assert.Equal(crossFounder09M.BirthWaitTurns,next09M.BirthWaitTurns);
            Assert.Equal(crossFounder09M.DemandMultiplierMicro,next09M.DemandMultiplierMicro);
            Assert.Equal(crossFounder09M.Activity,next09M.Activity);
            Assert.Equal(crossFounder09M.Occupation,next09M.Occupation);
        }
        Assert.NotEqual(from,crossSession09M.Current.Workers.Workers.Single().CellId);
        var crossReplay09M=SuefGenesisExploration.Replay(preparedWorld,founderRoster,crossRoster09M,commands09M);
        Assert.Equal(genesisHasher.Compute(crossSession09M.Current),genesisHasher.Compute(crossReplay09M.Current));
        Assert.Equal(crossFounder09M,crossSession09M.Genesis.Workers.Workers.Single());
        // Actual disk round-trip with optional natal/demographic facts.
        var file09O=Path.GetTempFileName();
        try
        {
            using(var output09O=File.Create(file09O))
                SuefExplorationReplayArchive.Write(output09O,crossSession09M);
            using var input09O=File.OpenRead(file09O);
            var disk09O=SuefExplorationReplayArchive.Read(input09O,preparedWorld);
            Assert.Equal(crossFounder09M,disk09O.Genesis.Workers.Workers.Single());
            Assert.Equal(genesisHasher.Compute(crossSession09M.Current),genesisHasher.Compute(disk09O.Current));
        }
        finally { File.Delete(file09O); }
        Console.WriteLine($"LAB09M canonical_position=true replay_hash_equal=true board_crossing_steps={commands09M.Count}");
        Assert.Equal(Id(crossing[^1]), scout.Position);
        Assert.Equal(crossing.Length - 1, scout.StepCount);
        Assert.Equal(scout.KnownTiles.Count, scout.KnownTiles.Distinct().Count());
        AuditMinimumEffort(scout, surface, topology);
        AuditFog(scout, topology, 4_000_000);
        AuditRiverCrossing(surface, topology);
        AuditAquaticInfrastructure(surface, topology);
        AuditAquaticContinuity(surface, topology);
        Console.WriteLine($"LAB04A G8/G48 seed={world.Seed} lake={lake.Value} detour_steps={around.Length-1} from_region={from.Value} to_region={to.Value} crossing_steps={scout.StepCount} explored={scout.KnownTiles.Count}");
        AuditPhysicalInfrastructure(surface, scout, crossing.Select(Id).ToArray());
        AuditMultipleAnchors(scout, topology, regions, boards, from, to,
            sourceAnchor, destinationAnchor, Land, Adjacent);
        AuditRegionalAlternativeComparison(surface, topology, regions, boards, Land, Adjacent);
        AuditMixedRegionalSurface(surface, topology, regions, boards, Land, Adjacent);
        // Explicit operator-only scale screen. Never skip the ordinary
        // regression, and never regenerate G96 in the daily CI.
        if (gateB)
        {
            Console.WriteLine($"GATEB environment={System.Runtime.InteropServices.RuntimeInformation.OSDescription} runtime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} processors={Environment.ProcessorCount} seed=20261013 samples=3");
            RunGateBScaleScreen(surface, regions, boards, generationMs, generationBytes, boardMs, boardBytes);
            var larger = GateBMeasure(() =>
            {
                var fine = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(96, 0));
                return SuefRetentionIntegratedCandidate.Generate(
                    SuefEdgeDrainageCandidate.Generate(SuefFineTerrainCandidate.Generate(fine, 20261013UL)),
                    new(500_000, 50_000), 500_000);
            });
            var largerBoards = GateBMeasure(() =>
            {
                var coarse = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12, 0));
                return (Regions: coarse, Boards: SuefGeometricIncidenceProbe.BoardTiles(
                    larger.Value.Source.World.PhysicalTopology, coarse, coarse.Cells.Select(c => c.Id).ToArray()));
            });
            RunGateBScaleScreen(larger.Value, largerBoards.Value.Regions, largerBoards.Value.Boards,
                larger.Ms, larger.Bytes, largerBoards.Ms, largerBoards.Bytes);
        }
    }

    private static (T Value, double Ms, long Bytes) GateBMeasure<T>(Func<T> action)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long at = System.Diagnostics.Stopwatch.GetTimestamp();
        T value = action();
        return (value, System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds,
            GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    // Operator-only Gate B scale screen. Full known terrestrial component
    // is a stress fixture, not starting-player visibility or an AI policy.
    // No new persistent or authoritative production graph.
    private static void RunGateBScaleScreen(SuefRetentionIntegratedCandidate surface,
        StrategicTopology regions, IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        double generationMs, long generationBytes, double boardMs, long boardBytes)
    {
        var topology = surface.Source.World.PhysicalTopology;
        string size = $"{regions.Cells.Count}/{topology.Cells.Count}";
        bool Land(StrategicCellId tile) => surface.SurfaceAt(tile) == FoundationFineSurfaceKind.Land;
        IReadOnlyList<StrategicCellId> Adj(StrategicCellId tile) =>
            topology.Cells[checked((int)tile.Value - 1)].AdjacentCellIds;
        PhysicalTacticalTileId Id(StrategicCellId tile) => new(topology.Parameters, tile);
        var centers = GateBMeasure(() => SuefRegionalCenterProbe.BoardCenterTiles(topology, regions, boards));
        var fixture = GateBMeasure(() =>
        {
            var remaining = topology.Cells.Where(c => Land(c.Id)).Select(c => c.Id).ToHashSet();
            var largest = new List<StrategicCellId>();
            foreach (var cell in topology.Cells)
            {
                if (!remaining.Remove(cell.Id)) continue;
                var component = new List<StrategicCellId> { cell.Id };
                for (int i = 0; i < component.Count; i++)
                    foreach (var next in Adj(component[i]))
                        if (remaining.Remove(next)) component.Add(next);
                if (component.Count > largest.Count) largest = component;
            }
            Assert.NotEmpty(largest);
            var unit = new SuefMovementExplorationCandidate(surface, Id(largest[0]));
            var visited = new HashSet<StrategicCellId> { largest[0] };
            var stack = new Stack<(StrategicCellId At, int Next)>();
            stack.Push((largest[0], 0));
            void Move(StrategicCellId tile)
            {
                if (unit.TryStep(Id(tile)) != SuefExplorationStepResult.Moved)
                    throw new InvalidOperationException("Fixture DFS attempted an invalid physical step.");
            }
            while (stack.TryPop(out var frame))
            {
                var neighbors = Adj(frame.At);
                if (frame.Next >= neighbors.Count)
                {
                    if (stack.TryPeek(out var parent)) Move(parent.At);
                    continue;
                }
                stack.Push((frame.At, frame.Next + 1));
                var next = neighbors[frame.Next];
                if (!Land(next) || !visited.Add(next)) continue;
                Move(next);
                stack.Push((next, 0));
            }
            Assert.Equal(largest.Count, visited.Count);
            var eligible = centers.Value.Values.Where(visited.Contains).Distinct().OrderBy(t => t.Value).ToArray();
            Assert.True(eligible.Length >= 5, "Scale fixture needs five reached regional centers.");
            // Fixed deterministic quantiles of reached center IDs; not a
            // distance distribution or a production demand sample.
            var endpoints = Enumerable.Range(0, 5)
                .Select(i => Id(eligible[i * (eligible.Length - 1) / 4])).ToArray();
            return (Scout: unit, Visited: visited.Count, Endpoints: endpoints);
        });
        var scout = fixture.Value.Scout;
        var terminals = fixture.Value.Endpoints;
        var known = scout.KnownTiles.ToArray();
        var prepared = GateBMeasure(() =>
        {
            var graph = known.ToDictionary(tile => tile,
                _ => new List<(PhysicalTacticalTileId To, int Cost)>());
            foreach (var tile in known)
            foreach (var neighbor in Adj(tile.FineStrategicCellId))
            {
                var next = Id(neighbor);
                if (neighbor.Value <= tile.FineStrategicCellId.Value || !graph.ContainsKey(next)) continue;
                var effort = scout.KnownStepEffort(tile, next);
                if (!effort.HasValue) continue;
                graph[tile].Add((next, effort.Value));
                graph[next].Add((tile, effort.Value));
            }
            return graph;
        });
        var adjacency = prepared.Value;
        var targets = terminals.Skip(1).ToArray();
        PhysicalTacticalTileId[][] RepeatedQueries() => targets.Select(t =>
            scout.PlanKnownAnchorConnector(terminals[0], t).ToArray()).ToArray();
        PhysicalTacticalTileId[][] SharedTree()
        {
            var distance = new Dictionary<PhysicalTacticalTileId, long> { [terminals[0]] = 0 };
            var previous = new Dictionary<PhysicalTacticalTileId, PhysicalTacticalTileId> { [terminals[0]] = terminals[0] };
            var queue = new PriorityQueue<PhysicalTacticalTileId, (long Effort, ulong Id)>();
            var pending = targets.ToHashSet();
            queue.Enqueue(terminals[0], (0, terminals[0].FineStrategicCellId.Value));
            while (queue.TryDequeue(out var tile, out var priority))
            {
                if (distance[tile] != priority.Effort) continue;
                pending.Remove(tile);
                if (pending.Count == 0) break;
                foreach (var edge in adjacency[tile])
                {
                    long effort = checked(priority.Effort + edge.Cost);
                    if (distance.TryGetValue(edge.To, out long old) && old <= effort) continue;
                    distance[edge.To] = effort;
                    previous[edge.To] = tile;
                    queue.Enqueue(edge.To, (effort, edge.To.FineStrategicCellId.Value));
                }
            }
            if (pending.Count != 0) throw new InvalidOperationException("Unreachable reached center.");
            return targets.Select(target =>
            {
                var route = new List<PhysicalTacticalTileId> { target };
                while (route[^1] != terminals[0]) route.Add(previous[route[^1]]);
                route.Reverse();
                return route.ToArray();
            }).ToArray();
        }
        var probe = new SuefPhysicalLoadProbe(surface, scout.RiverCutoffRaw);
        (int Finite, int Memory) ResourceUpdate(PhysicalTacticalTileId[][] routes)
        {
            var loads = probe.ProjectWithConsolidation(scout,
                routes.Select(r => new SuefGroundCargoLeg(r, 20UL)), Array.Empty<SuefAquaticCargoLeg>());
            var profiles = loads.Finite.Select(l => new FoundationLogisticsResourceProfile(
                l.Resource, 100_000UL, 100_000UL, 20UL, 50_000U)).ToArray();
            var quotes = FoundationLogisticsResourceCongestionPreview.Next(profiles, loads.Finite, 4U);
            var references = loads.Observed.Keys.ToDictionary(k => k, _ => 20UL);
            var memory = FoundationUniversalUseConsolidationPreview.Next(references, loads.Observed,
                new Dictionary<FoundationUseConsolidationKey, uint>(), 2U);
            return (quotes.Count, memory.Count);
        }
        // One warmup of each operation, three paired samples, no arbitrary
        // thresholds and no allocation measurements inside the assertions.
        _ = RepeatedQueries();
        var warm = SharedTree();
        _ = ResourceUpdate(warm);
        Console.WriteLine(FormattableString.Invariant(
            $"GATEB setup size={size} world_ms={generationMs:F3} world_bytes={generationBytes} boards_ms={boardMs:F3} boards_bytes={boardBytes} center_ms={centers.Ms:F3} center_bytes={centers.Bytes} explore_ms={fixture.Ms:F3} explore_bytes={fixture.Bytes} visited={fixture.Value.Visited} known={known.Length} graph_edges={adjacency.Values.Sum(x => x.Count) / 2} graph_ms={prepared.Ms:F3} graph_bytes={prepared.Bytes}"));
        for (int sample = 0; sample < 3; sample++)
        {
            var baseline = GateBMeasure(RepeatedQueries);
            var optimized = GateBMeasure(SharedTree);
            long effort = 0;
            int traversals = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                var route = optimized.Value[i];
                Assert.NotEmpty(baseline.Value[i]);
                Assert.Equal(terminals[0], route[0]);
                Assert.Equal(targets[i], route[^1]);
                long cost = RouteEffort(scout, route);
                Assert.Equal(RouteEffort(scout, baseline.Value[i]), cost);
                effort = checked(effort + cost);
                traversals += route.Length - 1;
            }
            var resources = GateBMeasure(() => ResourceUpdate(optimized.Value));
            Assert.Equal(resources.Value.Finite, resources.Value.Memory);
            Console.WriteLine(FormattableString.Invariant(
                $"GATEB sample={sample} size={size} routes={targets.Length} effort={effort} traversals={traversals} repeated_ms={baseline.Ms:F3} repeated_bytes={baseline.Bytes} shared_ms={optimized.Ms:F3} shared_bytes={optimized.Bytes} resources={resources.Value.Finite} update_ms={resources.Ms:F3} update_bytes={resources.Bytes}"));
        }
    }

    private static void AuditAquaticContinuity(SuefRetentionIntegratedCandidate surface,
        StrategicTopology topology)
    {
        const long cutoff = 4_000_000;
        var graph = new SuefAquaticContinuityProbe(surface, cutoff);
        const ulong seaRate = 100_000UL;
        var admission = new SuefKnownAquaticAdmission(surface, seaRate);
        var freight = admission.WaterFreight;
        var rivers = surface.MaterializedRivers(cutoff).Where(r =>
            topology.Edges[checked((int)r.Residual.Edge.Value - 1)].IncidentCellIds.All(
                x => surface.SurfaceAt(x) == FoundationFineSurfaceKind.Land)).ToArray();
        FoundationAquaticLocation River(StrategicEdgeId id) => FoundationAquaticLocation.River(id);
        FoundationAquaticLocation Water(StrategicCellId id) => FoundationAquaticLocation.Sea(id);
        var byEdge = rivers.ToDictionary(r => r.Residual.Edge);
        int mouths = 0, lakeContacts = 0, riverJoins = 0;
        bool mixedWitness = false;
        foreach (var river in rivers)
        {
            var flow = river.Residual;
            var edge = topology.Edges[checked((int)flow.Edge.Value - 1)];
            var here = River(edge.Id);
            foreach (var bank in edge.IncidentCellIds)
                Assert.True(graph.IsPotentialAccess(new(bank, here)));
            foreach (var vertexId in edge.IncidentVertexIds)
            {
                var vertex = topology.Vertices[checked((int)vertexId.Value - 1)];
                foreach (var other in vertex.IncidentEdgeIds.Where(e => e.Value > edge.Id.Value && byEdge.ContainsKey(e)))
                {
                    var join = graph.LinkBetween(here, River(other));
                    Assert.NotNull(join);
                    Assert.Equal(vertexId, join.Junction!.Value);
                    Assert.Equal(2, join.RiverHalves.Count);
                    Assert.Contains(new FoundationRiverHalfReachKey(edge.Id, vertexId), join.RiverHalves);
                    Assert.Contains(new FoundationRiverHalfReachKey(other, vertexId), join.RiverHalves);
                    Assert.Null(join.OpenWaterBorder);
                    var reverse = graph.LinkBetween(River(other), here);
                    Assert.NotNull(reverse);
                    Assert.Equal(join.RiverHalves.ToArray(), reverse.RiverHalves.ToArray());
                    var monetary = freight.QuoteWaterLink(here, River(other));
                    if (monetary is not null)
                    {
                        var r1 = freight.QuoteReach(edge.Id)!.Value;
                        var r2 = freight.QuoteReach(other)!.Value;
                        var f2 = byEdge[other].Residual;
                        Assert.Equal(checked((vertexId == flow.To ? r1.DownstreamUnitCostMicro : r1.UpstreamUnitCostMicro) +
                            (vertexId == f2.From ? r2.DownstreamUnitCostMicro : r2.UpstreamUnitCostMicro)), monetary.AtoBHalfMicro);
                        Assert.Equal(monetary.AtoBHalfMicro, freight.QuoteWaterLink(River(other), here)!.BtoAHalfMicro);
                    }
                    riverJoins++;
                }
                foreach (var cell in vertex.IncidentCellIds.Where(c =>
                    surface.SurfaceAt(c) == FoundationFineSurfaceKind.OpenWater))
                {
                    bool expected = vertexId == flow.To || (vertexId == flow.From && surface.IsProposedLake(cell));
                    var join = graph.LinkBetween(here, Water(cell));
                    if (!expected) { Assert.Null(join); continue; }
                    Assert.NotNull(join);
                    Assert.Equal(vertexId, join.Junction!.Value);
                    Assert.Equal(new FoundationRiverHalfReachKey(edge.Id, vertexId), Assert.Single(join.RiverHalves));
                    if (surface.IsProposedLake(cell)) { lakeContacts++; continue; }
                    mouths++;
                    if (mixedWitness) continue;
                    // Find a real consecutive open-water leg ending at a
                    // bank access. No diagonal teleport or coastal label.
                    var sea = topology.Cells[checked((int)cell.Value - 1)];
                    foreach (var next in sea.AdjacentCellIds.Where(c =>
                        surface.SurfaceAt(c) == FoundationFineSurfaceKind.OpenWater))
                    {
                        var endCell = topology.Cells[checked((int)next.Value - 1)];
                        var exit = endCell.AdjacentCellIds.FirstOrDefault(c =>
                            surface.SurfaceAt(c) == FoundationFineSurfaceKind.Land &&
                            !edge.IncidentCellIds.Contains(c));
                        if (!exit.IsValid) continue;
                        var entry = new FoundationAquaticBankAccess(edge.IncidentCellIds[0], here);
                        var destination = new FoundationAquaticBankAccess(exit, Water(next));
                        var itinerary = new[] { here, Water(cell), Water(next) };
                        Assert.True(graph.IsPotentialVoyage(entry, itinerary, destination));
                        Assert.True(graph.IsPotentialVoyage(destination, itinerary.Reverse().ToArray(), entry));
                        var waterJoin = graph.LinkBetween(Water(cell), Water(next));
                        Assert.NotNull(waterJoin);
                        Assert.NotNull(waterJoin.OpenWaterBorder);
                        Assert.Empty(waterJoin.RiverHalves);
                        Assert.False(graph.IsPotentialVoyage(entry, new[] { here, here, Water(cell), Water(next) }, destination));
                        Assert.False(graph.IsPotentialVoyage(entry, itinerary, destination with { Water = here }));
                        AuditSharedPhysicalLoad(surface, topology, edge, entry, itinerary, destination);
                        // LAB08G: natural directed costs on the same actual
                        // river/mouth/sea witness, exact two terminal charges.
                        var inPort = new FoundationAquaticPortQuote(entry, 500_000UL, 100UL, 1_000_000UL);
                        var outPort = new FoundationAquaticPortQuote(destination, 500_000UL, 100UL, 1_000_000UL);
                        var voyage = freight.QuoteVoyage(inPort, itinerary, outPort);
                        var reverseVoyage = freight.QuoteVoyage(outPort, itinerary.Reverse().ToArray(), inPort);
                        Assert.NotNull(voyage);
                        Assert.NotNull(reverseVoyage);
                        var rate = freight.QuoteReach(edge.Id)!.Value;
                        Assert.Equal(4, voyage.Links.Count);
                        Assert.Equal(checked(2_000_000UL + rate.DownstreamUnitCostMicro + 3UL * seaRate), voyage.CostHalfMicro);
                        Assert.Equal(checked(2_000_000UL + rate.UpstreamUnitCostMicro + 3UL * seaRate), reverseVoyage.CostHalfMicro);
                        Assert.True(reverseVoyage.CostHalfMicro >= voyage.CostHalfMicro);
                        var betterPort = inPort with { HypotheticalActivatedCapitalMicro = 300UL };
                        Assert.Equal(voyage.CostHalfMicro - 500_000UL,
                            freight.QuoteVoyage(betterPort, itinerary, outPort)!.CostHalfMicro);
                        var otherPort = inPort with { Access = new FoundationAquaticBankAccess(edge.IncidentCellIds[1], here) };
                        var ferry = freight.QuoteVoyage(inPort, new[] { here }, otherPort);
                        Assert.NotNull(ferry);
                        Assert.Equal(2, ferry.Links.Count);
                        Assert.Equal(2_000_000UL, ferry.CostHalfMicro);
                        Assert.Null(freight.QuoteVoyage(inPort, new[] { here, here, Water(cell), Water(next) }, outPort));
                        // LAB08H: graph admits explicit water links and the
                        // two known river banks, not the unknown distant port.
                        var localScout = new SuefMovementExplorationCandidate(surface,
                            new PhysicalTacticalTileId(topology.Parameters, entry.Land), cutoff);
                        var preparedLand = admission.LandTopology;
                        var crossingId = new PhysicalTacticalEdgeId(topology.Parameters, edge.Id);
                        var inventory = PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[]
                        {
                            new PhysicalTransportEdgeRuntimeRecord(crossingId, PhysicalTransportOwnershipKind.NoInfrastructure,
                                null, 1_500_000UL, 1_000_000UL, 0UL, 100UL)
                        });
                        var seller = new CivilizationId(1UL);
                        var frozenLand = new SuefPreparedLandFreight(preparedLand, inventory).Freeze(localScout,seller);
                        var allowed = itinerary.Zip(itinerary.Skip(1),(a,b) => new SuefAdmittedWaterLink(a,b)).ToArray();
                        var origin = FoundationMixedLocation.Ground(entry.Land);
                        var opposite = FoundationMixedLocation.Ground(otherPort.Access.Land);
                        var ocean = FoundationMixedLocation.Water(itinerary[^1]);
                        var mixed = new SuefFrozenMixedFreight(frozenLand,freight,new[] { inPort,otherPort },allowed);
                        var found = mixed.FindRoutes(origin,new[] { opposite,ocean,origin });
                        Assert.Equal(0UL,found[origin]!.CostHalfMicro);
                        Assert.Equal(ferry.CostHalfMicro,found[opposite]!.CostHalfMicro);
                        Assert.Equal(2,found[opposite]!.Links.Count);
                        Assert.All(found[opposite]!.Links,l => Assert.Equal(FoundationMixedFreightLinkKind.PortAccess,l.Kind));
                        Assert.Equal(voyage.CostHalfMicro - 1_000_000UL,found[ocean]!.CostHalfMicro);
                        Assert.Equal(reverseVoyage.CostHalfMicro - 1_000_000UL,mixed.FindRoutes(ocean,new[] { origin })[origin]!.CostHalfMicro);
                        var expensive = inPort with { NaturalUnitCostMicro = 1_500_000UL };
                        var expensiveOther = otherPort with { NaturalUnitCostMicro = 1_500_000UL };
                        var groundWins = new SuefFrozenMixedFreight(frozenLand,freight,new[] { expensive,expensiveOther },allowed);
                        var overland = groundWins.FindRoutes(origin,new[] { opposite })[opposite]!;
                        Assert.Equal(3_000_000UL,overland.CostHalfMicro);
                        Assert.Equal(FoundationMixedFreightLinkKind.Ground,Assert.Single(overland.Links).Kind);
                        var noWater = new SuefFrozenMixedFreight(frozenLand,freight,new[] { inPort },Array.Empty<SuefAdmittedWaterLink>());
                        Assert.Null(noWater.FindRoutes(origin,new[] { ocean })[ocean]);
                        Assert.Throws<ArgumentException>(() => new SuefFrozenMixedFreight(frozenLand,freight,
                            new[] { inPort,inPort },allowed));
                        var permuted = new SuefFrozenMixedFreight(frozenLand,freight,
                            new[] { otherPort,inPort },allowed.Reverse().Select(p => new SuefAdmittedWaterLink(p.B,p.A)));
                        Assert.Equal(mixed.Links.ToArray(),permuted.Links.ToArray());
                        Assert.Equal(found[ocean]!.Links.ToArray(),permuted.FindRoutes(origin,new[] { ocean })[ocean]!.Links.ToArray());
                        // LAB08I: selected route witnesses feed actual shared
                        // aquatic resources, then next opening can prefer land.
                        var scope = new SuefAquaticResourceScope(freight,new[] { inPort,otherPort },allowed,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL);
                        var baseGraph=scope.Freeze(frozenLand,null,0U);
                        var baseRoutes=baseGraph.FindRoutes(origin,new[] { opposite,ocean });
                        var history=scope.Next(baseGraph,new[]
                        {
                            (origin,baseRoutes[opposite]!,2_000_000UL),
                            (opposite,baseGraph.FindRoutes(opposite,new[] { origin })[origin]!,2_000_000UL),
                            (origin,baseRoutes[ocean]!,100_000UL)
                        },null,0U,4U,2U);
                        Assert.Equal(3,history.Quotes.Count);
                        var riverBank=history.Quotes.Single(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverBankAccess &&
                            q.Profile.Resource.Primary==entry.Land.Value);
                        Assert.Equal(4_100_000UL,riverBank.ObservedCargoMicro);
                        var secondBank=history.Quotes.Single(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverBankAccess &&
                            q.Profile.Resource.Primary==otherPort.Access.Land.Value);
                        Assert.Equal(4_000_000UL,secondBank.ObservedCargoMicro);
                        var riverHalf=Assert.Single(history.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverHalfReach);
                        Assert.Equal(100_000UL,riverHalf.ObservedCargoMicro);
                        Assert.Equal(5,history.Memory.Count);
                        var nextGraph=scope.Freeze(frozenLand,history,250_000U);
                        var nextRoute=nextGraph.FindRoutes(origin,new[] { opposite })[opposite]!;
                        Assert.Equal(3_000_000UL,nextRoute.CostHalfMicro);
                        Assert.Equal(FoundationMixedFreightLinkKind.Ground,Assert.Single(nextRoute.Links).Kind);
                        var nextOcean=nextGraph.FindRoutes(origin,new[] { ocean })[ocean]!;
                        Assert.True(nextOcean.CostHalfMicro>baseRoutes[ocean]!.CostHalfMicro);
                        Assert.Equal(2_000_000UL,baseGraph.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var idle=scope.Next(nextGraph,Array.Empty<(FoundationMixedLocation,FoundationSpillMixedRoute,ulong)>(),
                            history,250_000U,4U,2U);
                        Assert.All(idle.Quotes,q=>Assert.Equal(0UL,q.ObservedCargoMicro));
                        Assert.True(idle.Quotes.Single(q=>q.Profile.Resource==riverBank.Profile.Resource).ForwardNextSurchargeHalfMicro
                            <riverBank.ForwardNextSurchargeHalfMicro);
                        // LAB08J: real native allocation/accounting, not the
                        // prior one-lot probe or invented route load. Two
                        // productive lots and two owners at each destination.
                        var aTile = new PhysicalTacticalTileId(topology.Parameters,entry.Land);
                        var bTile = new PhysicalTacticalTileId(topology.Parameters,otherPort.Access.Land);
                        var item = new CommodityId(1U);
                        var otherOwner = new CivilizationId(2UL);
                        var sites = new[] { aTile,bTile }.OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
                        var demand = sites.SelectMany(t=>new[] { seller,otherOwner }.Select(owner=>
                            new FoundationPhysicalCommodityDemandLine(t,owner,item,1,8_000_000UL))).ToArray();
                        var destinations = sites.Select(t=>new FoundationPhysicalCommodityMarketDemand(t,item,2,16_000_000UL)).ToArray();
                        var lots = sites.Select(t=>new FoundationPhysicalSupplyLot(t,seller,
                            PhysicalWorkerOccupation.Agriculture,item,1,1_000_000UL)).ToArray();
                        var inputs = new FoundationPhysicalCommodityMarketInputs(demand,destinations,lots,
                            new[] { item },4,32_000_000UL,2_000_000UL);
                        var conversion = new FoundationCommodityCargoConversionPolicy("suef-lab08j-vector",
                            new[] { new FoundationCommodityCargoConversion(item,1_000_000UL) });
                        var taxes = new Dictionary<CivilizationId,uint> { [seller]=100U,[otherOwner]=100U };
                        FoundationRiverShadowArm AllocateOn(SuefFrozenMixedFreight g) =>
                            FoundationRiverShadowMarket.EvaluateSuefCandidate(inputs,conversion,taxes,
                                new Dictionary<CivilizationId,SuefFrozenMixedFreight> { [seller]=g });
                        var marketBefore=AllocateOn(baseGraph);
                        Assert.Equal(2_000_000UL,marketBefore.SoldGoodsMicro);
                        Assert.Equal(marketBefore.GrossScaled,marketBefore.FreightScaled+marketBefore.TreasuryCreditScaled);
                        Assert.True(marketBefore.RemoteGoodsMicro>0UL);
                        Assert.Equal(marketBefore.RemoteGoodsMicro,marketBefore.RiverGoodsMicro);
                        Assert.All(marketBefore.Sales.Where(s=>s.Source!=s.Destination),
                            s=>Assert.All(s.Route.Links,l=>Assert.Equal(FoundationMixedFreightLinkKind.PortAccess,l.Kind)));
                        foreach(var lot in lots)
                            Assert.Equal(lot.CapacityMicroPerTurn,marketBefore.Sales.Where(s=>s.Source==lot.Tile)
                                .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro)));
                        foreach(var group in marketBefore.Sales.GroupBy(s=>s.Destination))
                            Assert.Single(group.Select(s=>s.PriceMicro).Distinct());
                        Assert.Equal(2,marketBefore.Sales.Select(s=>s.Buyer).Distinct().Count());
                        var auditBefore=Assert.Single(marketBefore.RouteAudits);
                        Assert.Equal(2_000_000UL,auditBefore.DeliveredCargoMicro);
                        Assert.Equal(checked(2UL*marketBefore.RemoteGoodsMicro),auditBefore.TraversalCargoMicro);
                        var fromSales=scope.Next(baseGraph,marketBefore.Sales.Select(s=>(
                            FoundationMixedLocation.Ground(s.Source.FineStrategicCellId),s.Route,
                            conversion.CargoMicro(s.Commodity,s.GoodsMicro))),null,0U,4U,2U);
                        Assert.All(fromSales.Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverBankAccess),
                            q=>Assert.Equal(marketBefore.RemoteGoodsMicro,q.ObservedCargoMicro));
                        Assert.Equal(0UL,Assert.Single(fromSales.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverHalfReach).ObservedCargoMicro);
                        var marketAfter=AllocateOn(nextGraph);
                        Assert.Equal(2_000_000UL,marketAfter.SoldGoodsMicro);
                        Assert.Equal(marketAfter.GrossScaled,marketAfter.FreightScaled+marketAfter.TreasuryCreditScaled);
                        Assert.True(marketAfter.RemoteGoodsMicro>0UL);
                        Assert.Equal(0UL,marketAfter.RiverGoodsMicro);
                        Assert.All(marketAfter.Sales.Where(s=>s.Source!=s.Destination),
                            s=>Assert.Equal(FoundationMixedFreightLinkKind.Ground,Assert.Single(s.Route.Links).Kind));
                        // LAB08K: derive water adjacency from the existing
                        // scout's revealed physical cells, not the supplied
                        // LAB06E itinerary. Terminal eligibility stays explicit.
                        var knownServices = admission.Capture(localScout,new[] { inPort,otherPort });
                        Assert.Equal(2,knownServices.Ports.Count);
                        Assert.Contains(here,knownServices.Water);
                        var knownSet=localScout.KnownTiles.Select(t=>t.FineStrategicCellId).ToHashSet();
                        foreach(var wet in knownServices.Water)
                        {
                            if(wet.Kind==FoundationAquaticLocationKind.SeaTile)
                                Assert.Contains(new StrategicCellId(wet.Ordinal),knownSet);
                            else
                            {
                                var wetEdge=topology.Edges[checked((int)wet.Ordinal-1)];
                                Assert.All(wetEdge.IncidentCellIds,c=>Assert.Contains(c,knownSet));
                                Assert.All(wetEdge.IncidentVertexIds.SelectMany(v=>topology.Vertices[
                                    checked((int)v.Value-1)].IncidentCellIds),c=>Assert.Contains(c,knownSet));
                            }
                        }
                        Assert.All(knownServices.Links,l=>
                        {
                            Assert.Contains(l.A,knownServices.Water);
                            Assert.Contains(l.B,knownServices.Water);
                        });
                        var derivedGraph=new SuefFrozenMixedFreight(frozenLand,freight,knownServices.Ports,knownServices.Links);
                        var derivedMarket=AllocateOn(derivedGraph);
                        Assert.Equal(marketBefore.SoldGoodsMicro,derivedMarket.SoldGoodsMicro);
                        Assert.Equal(marketBefore.RiverGoodsMicro,derivedMarket.RiverGoodsMicro);
                        Assert.Equal(marketBefore.GrossScaled,derivedMarket.GrossScaled);
                        Assert.Equal(marketBefore.FreightScaled,derivedMarket.FreightScaled);
                        var unlicensed=admission.Capture(localScout,Array.Empty<FoundationAquaticPortQuote>());
                        Assert.Empty(unlicensed.Ports);
                        Assert.Equal(knownServices.Links.ToArray(),unlicensed.Links.ToArray());
                        var landOnly=new SuefFrozenMixedFreight(frozenLand,freight,unlicensed.Ports,unlicensed.Links);
                        Assert.Equal(3_000_000UL,landOnly.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var farLand=topology.Cells.First(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land &&
                            c.Id!=entry.Land && c.Id!=otherPort.Access.Land &&
                            !c.AdjacentCellIds.Contains(entry.Land) && !c.AdjacentCellIds.Contains(otherPort.Access.Land));
                        var distantScout=new SuefMovementExplorationCandidate(surface,
                            new PhysicalTacticalTileId(topology.Parameters,farLand.Id),cutoff);
                        var hiddenServices=admission.Capture(distantScout,new[] { inPort,otherPort });
                        Assert.Empty(hiddenServices.Ports);
                        Assert.DoesNotContain(here,hiddenServices.Water);
                        Assert.Equal(knownServices.Ports.ToArray(),
                            admission.Capture(localScout,new[] { otherPort,inPort }).Ports.ToArray());
                        Assert.Equal(0,localScout.StepCount);
                        // LAB08L: independent scopes, monotonic union, frozen
                        // openings and identical terrestrial/aquatic knowledge.
                        var sharedTerritory = new SuefCivilizationTerritoryCandidate(seller,distantScout);
                        var otherTerritory = new SuefCivilizationTerritoryCandidate(otherOwner,distantScout);
                        var opening = sharedTerritory.Freeze();
                        var landProvider = new SuefPreparedLandFreight(preparedLand,inventory);
                        var openingLand = opening.FreezeLand(landProvider);
                        Assert.Empty(opening.CaptureAquatic(admission,new[] { inPort,otherPort }).Ports);
                        Assert.Throws<ArgumentException>(() => sharedTerritory.Observe(otherOwner,localScout));
                        Assert.Equal(opening.Territory.KnownTiles.ToArray(),
                            sharedTerritory.Freeze().Territory.KnownTiles.ToArray());
                        sharedTerritory.Observe(seller,localScout);
                        sharedTerritory.Observe(seller,localScout);
                        var sharedOpening = sharedTerritory.Freeze();
                        var expectedKnown = distantScout.KnownTiles.Concat(localScout.KnownTiles)
                            .Distinct().OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
                        Assert.Equal(expectedKnown,sharedOpening.Territory.KnownTiles.ToArray());
                        var reverseTerritory = new SuefCivilizationTerritoryCandidate(seller,localScout);
                        reverseTerritory.Observe(seller,distantScout);
                        Assert.Equal(expectedKnown,reverseTerritory.Freeze().Territory.KnownTiles.ToArray());
                        Assert.Equal(distantScout.KnownTiles.ToArray(),opening.Territory.KnownTiles.ToArray());
                        Assert.Equal(distantScout.KnownTiles.ToArray(),otherTerritory.Freeze().Territory.KnownTiles.ToArray());
                        var sharedLand = sharedOpening.FreezeLand(landProvider);
                        Assert.Equal(seller,sharedLand.Seller);
                        Assert.True(sharedLand.KnownLandCount>openingLand.KnownLandCount);
                        Assert.Equal(0UL,sharedLand.FindRoutes(aTile,new[] { aTile })[aTile]!.CostHalfMicro);
                        Assert.Throws<ArgumentException>(() => openingLand.FindRoutes(aTile,new[] { aTile }));
                        var sharedWater = sharedOpening.CaptureAquatic(admission,new[] { inPort,otherPort });
                        Assert.Equal(knownServices.Ports.ToArray(),sharedWater.Ports.ToArray());
                        Assert.Empty(sharedOpening.CaptureAquatic(admission,Array.Empty<FoundationAquaticPortQuote>()).Ports);
                        Assert.Empty(otherTerritory.Freeze().CaptureAquatic(admission,new[] { inPort,otherPort }).Ports);
                        Assert.Empty(opening.CaptureAquatic(admission,new[] { inPort,otherPort }).Ports);
                        var sharedGraph = new SuefFrozenMixedFreight(sharedLand,freight,sharedWater.Ports,sharedWater.Links);
                        var sharedMarket = AllocateOn(sharedGraph);
                        Assert.Equal(derivedMarket.SoldGoodsMicro,sharedMarket.SoldGoodsMicro);
                        Assert.Equal(derivedMarket.RiverGoodsMicro,sharedMarket.RiverGoodsMicro);
                        Assert.Equal(derivedMarket.GrossScaled,sharedMarket.GrossScaled);
                        Assert.Equal(derivedMarket.FreightScaled,sharedMarket.FreightScaled);
                        Assert.Equal(0,localScout.StepCount);
                        Assert.Equal(0,distantScout.StepCount);
                        // LAB08M: previous closed economic work, not mere
                        // discovery or cumulative overlapping worker effort.
                        var potentialPorts = new[] { inPort,otherPort };
                        var priorRows = new List<FoundationPriorNodeWork>
                        {
                            new(aTile,seller,0U,500_000U),
                            new(aTile,otherOwner,500_000U,500_000U),
                            new(bTile,seller,0U,1_000_000U)
                        };
                        SuefPriorAquaticWork Work(ulong turn, ulong? priorTurn,
                            IEnumerable<FoundationPriorNodeWork>? rows, params CivilizationId[] owners) =>
                            new(admission,seller,turn,priorTurn,rows,owners);
                        var noPrior=Work(1UL,null,null,seller,otherOwner);
                        Assert.Empty(noPrior.Capture(sharedOpening,potentialPorts).Ports);
                        Assert.Empty(Work(4UL,2UL,priorRows,seller,otherOwner).Capture(sharedOpening,potentialPorts).Ports);
                        Assert.Empty(Work(3UL,3UL,priorRows,seller,otherOwner).Capture(sharedOpening,potentialPorts).Ports);
                        Assert.Empty(Work(3UL,4UL,priorRows,seller,otherOwner).Capture(sharedOpening,potentialPorts).Ports);
                        var ownOnly=Work(3UL,2UL,priorRows,seller).Capture(sharedOpening,potentialPorts);
                        Assert.Equal(otherPort,Assert.Single(ownOnly.Ports));
                        var overlapRows=new[]
                        {
                            new FoundationPriorNodeWork(aTile,seller,0U,500_000U),
                            new FoundationPriorNodeWork(aTile,otherOwner,0U,500_000U),
                            new FoundationPriorNodeWork(bTile,seller,0U,1_000_000U)
                        };
                        Assert.Equal(otherPort,Assert.Single(Work(3UL,2UL,overlapRows,seller,otherOwner)
                            .Capture(sharedOpening,potentialPorts).Ports));
                        var prior=Work(3UL,2UL,priorRows,seller,otherOwner);
                        priorRows.Clear();
                        var activated=prior.Capture(sharedOpening,potentialPorts);
                        Assert.Equal(sharedWater.Ports.ToArray(),activated.Ports.ToArray());
                        Assert.Equal(sharedWater.Links.ToArray(),activated.Links.ToArray());
                        Assert.Empty(prior.Capture(opening,potentialPorts).Ports);
                        Assert.Throws<ArgumentException>(() => prior.Capture(otherTerritory.Freeze(),potentialPorts));
                        Assert.Throws<ArgumentException>(() => prior.Capture(sharedOpening,new[] { betterPort }));
                        Assert.Throws<ArgumentException>(() => Work(3UL,2UL,new[]
                            { new FoundationPriorNodeWork(aTile,seller,999_999U,2U) },seller));
                        var priorGraph=new SuefFrozenMixedFreight(sharedLand,freight,activated.Ports,activated.Links);
                        var priorMarket=AllocateOn(priorGraph);
                        Assert.Equal(sharedMarket.SoldGoodsMicro,priorMarket.SoldGoodsMicro);
                        Assert.Equal(sharedMarket.RiverGoodsMicro,priorMarket.RiverGoodsMicro);
                        Assert.Equal(sharedMarket.GrossScaled,priorMarket.GrossScaled);
                        Assert.Equal(sharedMarket.FreightScaled,priorMarket.FreightScaled);
                        var closedGraph=new SuefFrozenMixedFreight(sharedLand,freight,ownOnly.Ports,ownOnly.Links);
                        Assert.Equal(3_000_000UL,closedGraph.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var closedMarket=AllocateOn(closedGraph);
                        Assert.Equal(0UL,closedMarket.RiverGoodsMicro);
                        Assert.Equal(activated.Ports.ToArray(),prior.Capture(sharedOpening,potentialPorts.Reverse()).Ports.ToArray());
                        // LAB08N: title and activated capital are separate
                        // from natural work, and foreign use is not free freight.
                        var naturalStock=new SuefAquaticTerminalStock(inPort,PhysicalTransportOwnershipKind.NoInfrastructure);
                        var ownStock=new SuefAquaticTerminalStock(inPort,PhysicalTransportOwnershipKind.Owned,seller,300UL);
                        var otherOwnStock=new SuefAquaticTerminalStock(otherPort,PhysicalTransportOwnershipKind.Owned,seller,300UL);
                        var foreignStock=ownStock with { Owner=otherOwner };
                        var unownedStock=ownStock with { Ownership=PhysicalTransportOwnershipKind.UnownedInfrastructure,Owner=null };
                        var ownBuilt=noPrior.CaptureTerminalRights(sharedOpening,new[] { ownStock,otherOwnStock });
                        Assert.All(ownBuilt.Rights,p=>Assert.Equal(SuefAquaticTerminalRight.OwnBuiltAllowed,p.Right));
                        Assert.Equal(2,ownBuilt.Services.Ports.Count);
                        var ownBuiltGraph=new SuefFrozenMixedFreight(sharedLand,freight,ownBuilt.Services.Ports,ownBuilt.Services.Links);
                        Assert.True(ownBuiltGraph.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro
                            <priorGraph.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var naturalDenied=noPrior.CaptureTerminalRights(sharedOpening,new[] { naturalStock,otherOwnStock });
                        Assert.Equal(SuefAquaticTerminalRight.NoNaturalCoverage,naturalDenied.Rights.Single(p=>p.Access==inPort.Access).Right);
                        var naturalAllowed=prior.CaptureTerminalRights(sharedOpening,new[] { naturalStock,otherOwnStock });
                        Assert.Equal(SuefAquaticTerminalRight.NaturalAllowed,naturalAllowed.Rights.Single(p=>p.Access==inPort.Access).Right);
                        var foreignRight=noPrior.CaptureTerminalRights(sharedOpening,new[] { foreignStock,otherOwnStock });
                        Assert.Equal(SuefAquaticTerminalRight.ForeignBuiltRequiresSettlement,foreignRight.Rights.Single(p=>p.Access==inPort.Access).Right);
                        Assert.Equal(otherPort.Access,Assert.Single(foreignRight.Services.Ports).Access);
                        var foreignGraph=new SuefFrozenMixedFreight(sharedLand,freight,foreignRight.Services.Ports,foreignRight.Services.Links);
                        Assert.Equal(3_000_000UL,foreignGraph.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var excluded=Work(3UL,2UL,overlapRows,seller).CaptureTerminalRights(sharedOpening,new[] { foreignStock });
                        Assert.Equal(SuefAquaticTerminalRight.ForeignBuiltExcluded,Assert.Single(excluded.Rights).Right);
                        Assert.Empty(excluded.Services.Ports);
                        var unowned=prior.CaptureTerminalRights(sharedOpening,new[] { unownedStock });
                        Assert.Equal(SuefAquaticTerminalRight.UnownedBuilt,Assert.Single(unowned.Rights).Right);
                        Assert.Empty(unowned.Services.Ports);
                        Assert.Empty(noPrior.CaptureTerminalRights(opening,new[] { ownStock }).Rights);
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureTerminalRights(sharedOpening,new[] { ownStock,foreignStock }));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureTerminalRights(sharedOpening,new[] { naturalStock with { ActivatedCapitalMicro=1UL } }));
                        Assert.Equal(ownBuilt.Rights.ToArray(),noPrior.CaptureTerminalRights(sharedOpening,new[] { otherOwnStock,ownStock }).Rights.ToArray());
                        // LAB08O: the mouth has a real land/open-water
                        // border distinct from the transverse river crossing.
                        var coastNatural=inPort with { Access=new FoundationAquaticBankAccess(entry.Land,Water(cell)) };
                        var coastEdge=admission.CoastalInventoryEdge(coastNatural.Access)!.Value;
                        Assert.NotEqual(crossingId,coastEdge);
                        Assert.Null(admission.CoastalInventoryEdge(inPort.Access));
                        var coastStock=new SuefAquaticTerminalStock(coastNatural,PhysicalTransportOwnershipKind.Owned,otherOwner,300UL);
                        PhysicalTransportInfrastructureRuntimeState CoastInventory(ulong tariff) =>
                            PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[]
                            {
                                new PhysicalTransportEdgeRuntimeRecord(coastEdge,PhysicalTransportOwnershipKind.Owned,
                                    otherOwner,coastNatural.NaturalUnitCostMicro,coastNatural.ReferenceCargoMicro,tariff,
                                    coastNatural.ReferenceConstructionMoneyMicro)
                            }).RecordMoneyInvestment(otherOwner,coastEdge,300UL);
                        SuefAquaticResourceScope PaidScope(SuefPriorAquaticWork work,
                            PhysicalTransportInfrastructureRuntimeState assets, params SuefAquaticTerminalStock[] stocks) =>
                            work.CapturePaidCoastalScope(sharedOpening,stocks,assets,
                                new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                                1_000_000L,1_000_000UL,500_000UL);
                        var paidScope=PaidScope(noPrior,CoastInventory(100_000UL),coastStock,otherOwnStock);
                        var paidGraph=paidScope.Freeze(sharedLand,null,0U);
                        var paidRoute=paidGraph.FindRoutes(origin,new[] { opposite })[opposite]!;
                        Assert.Equal(200_000UL,paidRoute.ExternalTariffHalfMicro);
                        Assert.Equal(checked(paidRoute.PhysicalHalfMicro+200_000UL),paidRoute.CostHalfMicro);
                        var paidLink=Assert.Single(paidRoute.Links,l=>l.SellerTariffHalfMicro!=0UL);
                        Assert.Equal(coastEdge,paidLink.InventoryEdge!.Value);
                        Assert.Equal(otherOwner,paidLink.InfrastructureOwner!.Value);
                        Assert.Equal(200_000UL,paidGraph.FindRoutes(opposite,new[] { origin })[origin]!.ExternalTariffHalfMicro);
                        var paidMarket=AllocateOn(paidGraph);
                        Assert.True(paidMarket.TollScaled.Sign>0);
                        Assert.Equal(paidMarket.GrossScaled,paidMarket.FreightScaled+paidMarket.TreasuryCreditScaled);
                        var paidAudit=Assert.Single(paidMarket.RouteAudits);
                        var ownerReceipt=Assert.Single(paidAudit.OwnerTolls);
                        Assert.Equal(otherOwner,ownerReceipt.Owner);
                        Assert.Equal(paidMarket.TollScaled,ownerReceipt.IncomeScaled);
                        var paidHistory=paidScope.Next(paidGraph,paidMarket.Sales.Select(s=>(
                            FoundationMixedLocation.Ground(s.Source.FineStrategicCellId),s.Route,
                            conversion.CargoMicro(s.Commodity,s.GoodsMicro))),null,0U,4U,2U);
                        var coastLoad=Assert.Single(paidHistory.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.MaritimeAccess);
                        Assert.Equal(paidMarket.RemoteGoodsMicro,coastLoad.ObservedCargoMicro);
                        Assert.Equal(200_000UL,Assert.Single(paidScope.Freeze(sharedLand,paidHistory,250_000U).Links,
                            l=>l.SellerTariffHalfMicro!=0UL).SellerTariffHalfMicro);
                        var expensiveCoast=PaidScope(noPrior,CoastInventory(2_000_000UL),coastStock,otherOwnStock).Freeze(sharedLand,null,0U);
                        Assert.Equal(3_000_000UL,expensiveCoast.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var zeroCoast=PaidScope(noPrior,CoastInventory(0UL),coastStock,otherOwnStock).Freeze(sharedLand,null,0U);
                        Assert.DoesNotContain(zeroCoast.Links,l=>l.PortAccess==coastNatural.Access);
                        var missingCoast=PaidScope(noPrior,inventory,coastStock,otherOwnStock).Freeze(sharedLand,null,0U);
                        Assert.DoesNotContain(missingCoast.Links,l=>l.PortAccess==coastNatural.Access);
                        var hostileCoast=PaidScope(Work(1UL,null,null,seller),CoastInventory(100_000UL),coastStock,otherOwnStock).Freeze(sharedLand,null,0U);
                        Assert.DoesNotContain(hostileCoast.Links,l=>l.PortAccess==coastNatural.Access);
                        Assert.Throws<ArgumentException>(()=>PaidScope(noPrior,CoastInventory(100_000UL),
                            coastStock with { ActivatedCapitalMicro=301UL },otherOwnStock));
                        Assert.Throws<ArgumentException>(()=>paidScope.Freeze(otherTerritory.Freeze().FreezeLand(landProvider),null,0U));
                        // LAB08U: stop rights are not transfer rights. A
                        // deserted known coast can offer a stationary stop
                        // even with no prior work, but cannot launch freight.
                        var naturalCoastStock=new SuefAquaticTerminalStock(coastNatural,
                            PhysicalTransportOwnershipKind.NoInfrastructure);
                        var naturalCoastInventory=PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[]
                        {
                            new PhysicalTransportEdgeRuntimeRecord(coastEdge,PhysicalTransportOwnershipKind.NoInfrastructure,
                                null,coastNatural.NaturalUnitCostMicro,coastNatural.ReferenceCargoMicro,0UL,
                                coastNatural.ReferenceConstructionMoneyMicro)
                        });
                        Assert.Empty(noPrior.CaptureTerminalRights(sharedOpening,new[]{naturalCoastStock}).Services.Ports);
                        var desertScale=Assert.Single(noPrior.CaptureCoastalScales(sharedOpening,
                            new[]{naturalCoastStock},naturalCoastInventory));
                        Assert.Equal(FoundationMixedLocation.Water(coastNatural.Access.Water),desertScale.At);
                        Assert.Equal(coastEdge,desertScale.InventoryEdge);
                        Assert.Equal(new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                            coastNatural.Access.Land.Value,coastNatural.Access.Water.Ordinal),desertScale.Resource);
                        Assert.Equal(freight.QuotePortAccess(coastNatural)!.AtoBHalfMicro,desertScale.TotalHalfMicro);
                        Assert.Equal(0UL,desertScale.TariffHalfMicro);
                        Assert.Null(desertScale.InfrastructureOwner);
                        var foreignScale=Assert.Single(noPrior.CaptureCoastalScales(sharedOpening,
                            new[]{coastStock},CoastInventory(100_000UL)));
                        Assert.Equal(desertScale.At,foreignScale.At);
                        Assert.Equal(desertScale.Resource,foreignScale.Resource);
                        Assert.Equal(paidLink.AtoBHalfMicro,foreignScale.PhysicalHalfMicro);
                        Assert.Equal(paidLink.SellerTariffHalfMicro,foreignScale.TariffHalfMicro);
                        Assert.Equal(otherOwner,foreignScale.InfrastructureOwner!.Value);
                        Assert.Equal(300UL,foreignScale.ActivatedCapitalMicro);
                        Assert.True(foreignScale.PhysicalHalfMicro<desertScale.PhysicalHalfMicro);
                        Assert.Empty(noPrior.CaptureCoastalScales(opening,new[]{naturalCoastStock},naturalCoastInventory));
                        Assert.Empty(noPrior.CaptureCoastalScales(sharedOpening,new[]{coastStock},CoastInventory(0UL)));
                        Assert.Empty(noPrior.CaptureCoastalScales(sharedOpening,new[]{coastStock},inventory));
                        Assert.Empty(Work(1UL,null,null,seller).CaptureCoastalScales(sharedOpening,
                            new[]{coastStock},CoastInventory(100_000UL)));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureCoastalScales(sharedOpening,
                            new[]{naturalCoastStock},CoastInventory(100_000UL)));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureCoastalScales(sharedOpening,
                            new[]{naturalStock},naturalCoastInventory));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureCoastalScales(sharedOpening,
                            new[]{coastStock with { ActivatedCapitalMicro=301UL }},CoastInventory(100_000UL)));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureCoastalScales(sharedOpening,
                            new[]{naturalCoastStock,naturalCoastStock},naturalCoastInventory));
                        Console.WriteLine($"LAB08U coast={coastEdge.FineStrategicEdgeId.Value} desert_half={desertScale.TotalHalfMicro} paid_half={foreignScale.TotalHalfMicro} no_transfer_license=true");
                        // LAB08P: each bank of the same physical reach
                        // owns independent capital and title; the transverse
                        // ground inventory remains untouched.
                        var bankKeyA=admission.RiverBankResource(inPort.Access)!.Value;
                        var bankKeyB=admission.RiverBankResource(otherPort.Access)!.Value;
                        Assert.Equal(FoundationLogisticsResourceKind.RiverBankAccess,bankKeyA.Kind);
                        Assert.Equal(edge.Id.Value,bankKeyA.Secondary);
                        Assert.Equal(bankKeyA.Secondary,bankKeyB.Secondary);
                        Assert.NotEqual(bankKeyA,bankKeyB);
                        Assert.NotEqual(new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                            edge.Id.Value),bankKeyA);
                        Assert.Null(admission.RiverBankResource(coastNatural.Access));
                        Assert.Null(admission.RiverBankResource(new FoundationAquaticBankAccess(farLand.Id,here)));
                        var bankRows=new List<SuefRiverBankStock>
                        {
                            new(ownStock,100_000UL),new(otherOwnStock with { ActivatedCapitalMicro=100UL },200_000UL)
                        };
                        var bankInventory=new SuefRiverBankInventory(admission,bankRows);
                        Assert.Equal(admission.LandTopology.Identity,bankInventory.Identity);
                        var oldBankOpening=noPrior.CaptureRiverBankRights(sharedOpening,bankInventory);
                        var ownA=oldBankOpening.Services.Ports.Single(p=>p.Access==inPort.Access);
                        var ownB=oldBankOpening.Services.Ports.Single(p=>p.Access==otherPort.Access);
                        Assert.Equal(300UL,ownA.HypotheticalActivatedCapitalMicro);
                        Assert.Equal(100UL,ownB.HypotheticalActivatedCapitalMicro);
                        bankRows[0]=bankRows[0] with { Stock=ownStock with { ActivatedCapitalMicro=800UL } };
                        var upgradedBankInventory=new SuefRiverBankInventory(admission,bankRows);
                        var upgradedBankOpening=noPrior.CaptureRiverBankRights(sharedOpening,upgradedBankInventory);
                        Assert.Equal(300UL,bankInventory.Read(inPort.Access)!.Stock.ActivatedCapitalMicro);
                        Assert.Equal(800UL,upgradedBankInventory.Read(inPort.Access)!.Stock.ActivatedCapitalMicro);
                        Assert.Equal(bankInventory.Read(otherPort.Access),upgradedBankInventory.Read(otherPort.Access));
                        Assert.Equal(ownB,upgradedBankOpening.Services.Ports.Single(p=>p.Access==otherPort.Access));
                        Assert.True(upgradedBankOpening.Services.Ports.Single(p=>p.Access==inPort.Access).EffectiveUnitCostMicro
                            <ownA.EffectiveUnitCostMicro);
                        var bankGraph=new SuefFrozenMixedFreight(sharedLand,freight,oldBankOpening.Services.Ports,oldBankOpening.Services.Links);
                        var upgradedBankGraph=new SuefFrozenMixedFreight(sharedLand,freight,upgradedBankOpening.Services.Ports,upgradedBankOpening.Services.Links);
                        Assert.Equal(Assert.Single(bankGraph.Links,l=>l.Kind==FoundationMixedFreightLinkKind.Ground),
                            Assert.Single(upgradedBankGraph.Links,l=>l.Kind==FoundationMixedFreightLinkKind.Ground));
                        Assert.All(upgradedBankGraph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess),
                            l=>Assert.Null(l.InventoryEdge));
                        Assert.Empty(noPrior.CaptureRiverBankRights(opening,bankInventory).Rights);
                        var foreignBanks=new SuefRiverBankInventory(admission,new[]
                        {
                            new SuefRiverBankStock(foreignStock,100_000UL),
                            new SuefRiverBankStock(otherOwnStock)
                        });
                        Assert.Equal(otherOwner,foreignBanks.Read(inPort.Access)!.Stock.Owner!.Value);
                        Assert.Equal(100_000UL,foreignBanks.Read(inPort.Access)!.ExternalTariffMicroPerWholeCargoUnit);
                        var foreignBankOpening=noPrior.CaptureRiverBankRights(sharedOpening,foreignBanks);
                        Assert.Equal(SuefAquaticTerminalRight.ForeignBuiltRequiresSettlement,
                            foreignBankOpening.Rights.Single(p=>p.Access==inPort.Access).Right);
                        Assert.Equal(otherPort.Access,Assert.Single(foreignBankOpening.Services.Ports).Access);
                        Assert.Equal(bankInventory.Rows.ToArray(),new SuefRiverBankInventory(admission,
                            bankInventory.Rows.Reverse()).Rows.ToArray());
                        Assert.Throws<ArgumentException>(()=>new SuefRiverBankInventory(admission,
                            new[] { bankRows[0],bankRows[0] }));
                        Assert.Throws<ArgumentException>(()=>new SuefRiverBankInventory(admission,
                            new[] { new SuefRiverBankStock(coastStock) }));
                        Assert.Throws<ArgumentException>(()=>new SuefRiverBankInventory(admission,
                            new[] { new SuefRiverBankStock(naturalStock,1UL) }));
                        // LAB08Q: both bank titles and the transverse
                        // crossing retain separate witnesses and accounts.
                        SuefAquaticResourceScope BankScope(SuefPriorAquaticWork work,SuefRiverBankInventory banks) =>
                            work.CapturePaidAquaticScope(sharedOpening,Array.Empty<SuefAquaticTerminalStock>(),
                                null,banks,new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                                1_000_000L,1_000_000UL,500_000UL);
                        var paidBankScope=BankScope(noPrior,foreignBanks);
                        var paidBankGraph=paidBankScope.Freeze(sharedLand,null,0U);
                        var bankRoute=paidBankGraph.FindRoutes(origin,new[] { opposite })[opposite]!;
                        Assert.Equal(200_000UL,bankRoute.ExternalTariffHalfMicro);
                        Assert.Equal(200_000UL,paidBankGraph.FindRoutes(opposite,new[] { origin })[origin]!.ExternalTariffHalfMicro);
                        var bankTollLink=Assert.Single(bankRoute.Links,l=>l.SellerTariffHalfMicro!=0UL);
                        Assert.Equal(inPort.Access,bankTollLink.PortAccess!.Value);
                        Assert.Null(bankTollLink.InventoryEdge);
                        Assert.Null(bankTollLink.GroundEdge);
                        Assert.Equal(otherOwner,bankTollLink.InfrastructureOwner!.Value);
                        var bankMarket=AllocateOn(paidBankGraph);
                        Assert.True(bankMarket.TollScaled.Sign>0);
                        Assert.Equal(bankMarket.RemoteGoodsMicro,bankMarket.RiverGoodsMicro);
                        Assert.Equal(bankMarket.GrossScaled,bankMarket.FreightScaled+bankMarket.TreasuryCreditScaled);
                        var bankAudit=Assert.Single(bankMarket.RouteAudits);
                        Assert.Equal(otherOwner,Assert.Single(bankAudit.OwnerTolls).Owner);
                        Assert.Equal(bankMarket.TollScaled,Assert.Single(bankAudit.OwnerTolls).IncomeScaled);
                        Assert.All(bankAudit.Deliveries.SelectMany(d=>d.Steps).Where(s=>s.TariffHalfMicro!=0UL),
                            s=>{ Assert.True(paidBankGraph.HasRiverBankTitle(s)); Assert.Null(s.InventoryEdge); });
                        var bankHistory=paidBankScope.Next(paidBankGraph,bankMarket.Sales.Select(s=>(
                            FoundationMixedLocation.Ground(s.Source.FineStrategicCellId),s.Route,
                            conversion.CargoMicro(s.Commodity,s.GoodsMicro))),null,0U,4U,2U);
                        Assert.Equal(bankMarket.RemoteGoodsMicro,Assert.Single(bankHistory.Quotes,q=>q.Profile.Resource==bankKeyA).ObservedCargoMicro);
                        Assert.Equal(bankMarket.RemoteGoodsMicro,Assert.Single(bankHistory.Quotes,q=>q.Profile.Resource==bankKeyB).ObservedCargoMicro);
                        Assert.Equal(200_000UL,Assert.Single(paidBankScope.Freeze(sharedLand,bankHistory,250_000U).Links,
                            l=>l.SellerTariffHalfMicro!=0UL).SellerTariffHalfMicro);
                        SuefRiverBankInventory ChangeBankTariff(ulong tariff) => new(admission,new[]
                            { new SuefRiverBankStock(foreignStock,tariff),new SuefRiverBankStock(otherOwnStock) });
                        var expensiveBank=BankScope(noPrior,ChangeBankTariff(2_000_000UL)).Freeze(sharedLand,null,0U);
                        Assert.Equal(3_000_000UL,expensiveBank.FindRoutes(origin,new[] { opposite })[opposite]!.CostHalfMicro);
                        var freeBank=BankScope(noPrior,ChangeBankTariff(0UL)).Freeze(sharedLand,null,0U);
                        Assert.DoesNotContain(freeBank.Links,l=>l.PortAccess==inPort.Access);
                        var hostileBank=BankScope(Work(1UL,null,null,seller),foreignBanks).Freeze(sharedLand,null,0U);
                        Assert.DoesNotContain(hostileBank.Links,l=>l.PortAccess==inPort.Access);
                        var selfBank=BankScope(noPrior,bankInventory).Freeze(sharedLand,null,0U);
                        Assert.All(selfBank.Links,l=>Assert.Equal(0UL,l.SellerTariffHalfMicro));
                        var combinedScope=noPrior.CapturePaidAquaticScope(sharedOpening,new[] { coastStock },
                            CoastInventory(100_000UL),foreignBanks,new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL);
                        Assert.Equal(2,combinedScope.Freeze(sharedLand,null,0U).Links.Count(l=>l.SellerTariffHalfMicro!=0UL));
                        Assert.Throws<ArgumentException>(()=>new SuefFrozenMixedFreight(sharedLand,freight.Identity,
                            paidBankGraph.Links.Where(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground)));
                        Assert.Throws<ArgumentException>(()=>new SuefFrozenMixedFreight(sharedLand,freight.Identity,
                            paidBankGraph.Links.Where(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground),ChangeBankTariff(1UL)));
                        // LAB08R: the native nonlinear frontier runs on
                        // the revealed SUEF physical subset, no signed graph.
                        const ulong autonomyReference=4UL;
                        const FoundationMaritimeAutonomyLaw autonomyLaw=FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
                        var ferryAutonomy=paidBankScope.FreezeAutonomy(sharedLand,autonomyReference,autonomyLaw);
                        var ferryAutoRoute=ferryAutonomy.FindRoute(entry.Land,otherPort.Access.Land)!.Route;
                        Assert.Equal(bankRoute.CostHalfMicro,ferryAutoRoute.CostHalfMicro);
                        var ferryAutoLeg=Assert.Single(ferryAutoRoute.Steps).MaritimeLeg!;
                        Assert.Equal(0UL,ferryAutoLeg.DistanceHalfEdges);
                        Assert.Equal(200_000UL,ferryAutoLeg.TariffHalfMicro);
                        Assert.Equal(FoundationMaritimeAutonomyPreview.Capability(300UL,100UL),ferryAutoLeg.OriginCapabilityMicro);
                        var deniedAutonomy=BankScope(Work(1UL,null,null,seller),foreignBanks).FreezeAutonomy(sharedLand,autonomyReference,autonomyLaw);
                        Assert.Equal(3_000_000UL,deniedAutonomy.FindRoute(entry.Land,otherPort.Access.Land)!.Route.CostHalfMicro);
                        // Reveal the distant real coastal destination before
                        // admitting the exact previously observed voyage.
                        var voyageScout=new SuefMovementExplorationCandidate(surface,
                            new PhysicalTacticalTileId(topology.Parameters,destination.Land),cutoff);
                        sharedTerritory.Observe(seller,voyageScout);
                        var voyageOpening=sharedTerritory.Freeze();
                        var voyageLand=voyageOpening.FreezeLand(landProvider);
                        var voyageKnown=voyageOpening.CaptureAquatic(admission,new[] { inPort,outPort });
                        Assert.Equal(2,voyageKnown.Ports.Count);
                        Assert.All(allowed,p=>Assert.Contains(voyageKnown.Links,l=>
                            (l.A==p.A&&l.B==p.B)||(l.A==p.B&&l.B==p.A)));
                        SuefAquaticResourceScope VoyageScope(FoundationAquaticPortQuote departure) =>
                            new(freight,new[] { departure,outPort },allowed,
                                new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                                1_000_000L,1_000_000UL,500_000UL);
                        var primitiveVoyage=VoyageScope(inPort).FreezeAutonomy(voyageLand,autonomyReference,autonomyLaw);
                        var fundedVoyage=VoyageScope(betterPort).FreezeAutonomy(voyageLand,autonomyReference,autonomyLaw);
                        var primitiveResult=primitiveVoyage.FindRoute(entry.Land,destination.Land)!.Route;
                        var fundedResult=fundedVoyage.FindRoute(entry.Land,destination.Land)!.Route;
                        var primitiveLeg=Assert.Single(primitiveResult.Steps).MaritimeLeg!;
                        var fundedLeg=Assert.Single(fundedResult.Steps).MaritimeLeg!;
                        Assert.Equal(3UL,primitiveLeg.DistanceHalfEdges);
                        Assert.Equal(primitiveLeg.DistanceHalfEdges,fundedLeg.DistanceHalfEdges);
                        Assert.Equal(rate.DownstreamUnitCostMicro,fundedLeg.RiverPhysicalHalfMicro);
                        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale,primitiveLeg.OriginCapabilityMicro);
                        Assert.Equal(FoundationMaritimeAutonomyPreview.Capability(300UL,100UL),fundedLeg.OriginCapabilityMicro);
                        Assert.Equal(FoundationMaritimeAutonomyPreview.Quote(seaRate,3UL,autonomyReference,
                            fundedLeg.OriginCapabilityMicro,autonomyLaw),fundedLeg.SeaPhysicalHalfMicro);
                        Assert.True(fundedLeg.SeaPhysicalHalfMicro<primitiveLeg.SeaPhysicalHalfMicro);
                        Assert.True(fundedResult.CostHalfMicro<primitiveResult.CostHalfMicro);
                        // Actual G48 beach admission: price competes with
                        // uninterrupted navigation; no cheaper artificial reset.
                        var realStopPreview=primitiveVoyage.PreviewCoastalScales(new[]{desertScale});
                        var realStopResult=realStopPreview.FindRoute(entry.Land,destination.Land)!.Route;
                        Assert.Equal(primitiveResult.CostHalfMicro,realStopResult.CostHalfMicro);
                        Assert.Empty(Assert.Single(realStopResult.Steps).MaritimeLeg!.CoastalScales);
                        var fundedReverse=fundedVoyage.FindRoute(destination.Land,entry.Land)!.Route;
                        var fundedReverseLeg=Assert.Single(fundedReverse.Steps).MaritimeLeg!;
                        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale,fundedReverseLeg.OriginCapabilityMicro);
                        Assert.Equal(rate.UpstreamUnitCostMicro,fundedReverseLeg.RiverPhysicalHalfMicro);
                        Assert.Equal(primitiveLeg.SeaPhysicalHalfMicro,fundedReverseLeg.SeaPhysicalHalfMicro);
                        Assert.Equal(fundedResult.CostHalfMicro,fundedLeg.TotalHalfMicro);
                        Assert.Equal(fundedResult.CostHalfMicro,fundedVoyage.FindRoutes(entry.Land,
                            new[] { entry.Land,destination.Land })[destination.Land]!.Route.CostHalfMicro);
                        Assert.Throws<ArgumentOutOfRangeException>(()=>VoyageScope(inPort).FreezeAutonomy(voyageLand,0UL,autonomyLaw));
                        Assert.Throws<ArgumentException>(()=>paidBankScope.FreezeAutonomy(
                            otherTerritory.Freeze().FreezeLand(landProvider),autonomyReference,autonomyLaw));
                        // LAB08S: nonlinear prices feed the real allocator
                        // and native independent monetary receipt audit.
                        FoundationRiverShadowArm AllocateAutonomy(FoundationPhysicalCommodityMarketInputs m,SuefAutonomyOpening o) =>
                            FoundationRiverShadowMarket.EvaluateSuefAutonomy(m,conversion,taxes,
                                new Dictionary<CivilizationId,SuefAutonomyOpening> { [seller]=o });
                        var autoBankMarket=AllocateAutonomy(inputs,ferryAutonomy);
                        Assert.Equal(bankMarket.SoldGoodsMicro,autoBankMarket.SoldGoodsMicro);
                        Assert.Equal(bankMarket.RemoteGoodsMicro,autoBankMarket.RemoteGoodsMicro);
                        Assert.Equal(bankMarket.FreightScaled,autoBankMarket.FreightScaled);
                        Assert.Equal(bankMarket.TollScaled,autoBankMarket.TollScaled);
                        Assert.Equal(bankMarket.GrossScaled,autoBankMarket.GrossScaled);
                        Assert.Equal(bankMarket.TreasuryCreditScaled,autoBankMarket.TreasuryCreditScaled);
                        Assert.All(autoBankMarket.Sales,s=>Assert.NotNull(s.AutonomyRoute));
                        Assert.Equal(otherOwner,Assert.Single(Assert.Single(autoBankMarket.RouteAudits).OwnerTolls).Owner);
                        var voyageDestinationTile=new PhysicalTacticalTileId(topology.Parameters,destination.Land);
                        var voyageSites=new[]{aTile,voyageDestinationTile}.OrderBy(t=>t.FineStrategicCellId.Value).ToArray();
                        var voyageInputs=new FoundationPhysicalCommodityMarketInputs(
                            voyageSites.SelectMany(t=>new[]{seller,otherOwner}.Select(owner=>
                                new FoundationPhysicalCommodityDemandLine(t,owner,item,1,8_000_000UL))).ToArray(),
                            voyageSites.Select(t=>new FoundationPhysicalCommodityMarketDemand(t,item,2,16_000_000UL)).ToArray(),
                            voyageSites.Select(t=>new FoundationPhysicalSupplyLot(t,seller,
                                PhysicalWorkerOccupation.Agriculture,item,1,1_000_000UL)).ToArray(),
                            new[]{item},4,32_000_000UL,2_000_000UL);
                        var primitiveAutoMarket=AllocateAutonomy(voyageInputs,primitiveVoyage);
                        var fundedAutoMarket=AllocateAutonomy(voyageInputs,fundedVoyage);
                        Assert.Equal(2_000_000UL,fundedAutoMarket.SoldGoodsMicro);
                        Assert.True(fundedAutoMarket.RemoteGoodsMicro>0UL);
                        Assert.True(fundedAutoMarket.RemoteGoodsMicro>=primitiveAutoMarket.RemoteGoodsMicro);
                        Assert.Equal(fundedAutoMarket.GrossScaled,fundedAutoMarket.FreightScaled+fundedAutoMarket.TreasuryCreditScaled);
                        Assert.Equal(0,fundedAutoMarket.TollScaled.Sign);
                        var fundedReceipts=Assert.Single(fundedAutoMarket.RouteAudits).Deliveries.ToDictionary(d=>d.DeliveryOrdinal);
                        foreach(var sale in fundedAutoMarket.Sales)
                        {
                            Assert.NotNull(sale.AutonomyRoute);
                            Assert.Equal(sale.FreightScaled,fundedReceipts[sale.Ordinal].PhysicalFreightScaled);
                            Assert.Equal(sale.Route.CostHalfMicro,sale.AutonomyRoute!.CostHalfMicro);
                            if(sale.Source!=sale.Destination)
                            {
                                var expectedVoyageRoute=sale.Source==aTile?fundedResult:fundedReverse;
                                Assert.Equal(expectedVoyageRoute.CostHalfMicro,sale.Route.CostHalfMicro);
                                Assert.Single(sale.AutonomyRoute.Steps);
                            }
                        }
                        var autonomyEvidence=new FoundationAutonomyDeliveryEvidence(1UL,item,1_000_000UL,
                            conversion.CargoUnitCode,origin,FoundationMixedLocation.Ground(destination.Land),fundedResult);
                        // LAB08W: independent accounting of one actual
                        // known paid stop on the mixed voyage. Construct a
                        // feasible but deliberately nonoptimal witness:
                        // audit validates its price, not route optimality.
                        var paidScaleOpening=primitiveVoyage.PreviewCoastalScales(new[]{foreignScale});
                        var scaledLeg=primitiveLeg with {
                            SeaPhysicalHalfMicro=checked(primitiveVoyage.SeaQuote(1UL,primitiveLeg.OriginCapabilityMicro)+
                                primitiveVoyage.SeaQuote(2UL,primitiveLeg.OriginCapabilityMicro)),
                            CoastalScales=new[]{new FoundationCoastalScaleWitness(1,foreignScale.Access,
                                foreignScale.PhysicalHalfMicro,foreignScale.TariffHalfMicro)} };
                        FoundationCoastalRouteResult ScaleRoute(FoundationMaritimeLegQuote leg)=>
                            primitiveResult with { CostHalfMicro=leg.TotalHalfMicro,
                                Steps=new[]{Assert.Single(primitiveResult.Steps) with
                                    { CostHalfMicro=leg.TotalHalfMicro,MaritimeLeg=leg }} };
                        var scaleEvidence=autonomyEvidence with { Route=ScaleRoute(scaledLeg) };
                        FoundationMixedRouteAuditResult ScaleAudit(FoundationAutonomyDeliveryEvidence evidence)=>
                            FoundationMixedRouteAuditor.AuditSuefCoastalScales(paidScaleOpening,
                                conversion.CargoUnitCode,new[]{evidence});
                        var auditedScale=ScaleAudit(scaleEvidence);
                        var scaleReceipt=Assert.Single(auditedScale.Deliveries);
                        var stationary=Assert.Single(scaleReceipt.CoastalScales);
                        Assert.Equal(2,stationary.AfterTraversalSteps);
                        Assert.Equal(foreignScale.InventoryEdge,stationary.InventoryEdge);
                        Assert.Equal(otherOwner,stationary.InfrastructureOwner!.Value);
                        Assert.Equal(4,scaleReceipt.Steps.Count);
                        Assert.All(scaleReceipt.Steps,s=>Assert.NotEqual(s.From,s.To));
                        Assert.Equal(4_000_000UL,auditedScale.TraversalCargoMicro);
                        Assert.Equal(1_000_000UL,auditedScale.CoastalScaleCargoMicro);
                        var scaleLoad=Assert.Single(auditedScale.CoastalScaleLoads);
                        Assert.Equal(foreignScale.Access,scaleLoad.Access);
                        Assert.Equal(1_000_000UL,scaleLoad.CargoMicro);
                        var scaleFactor=GlobalArenaMoneyScale.ExactScaledPerUnit/2_000_000_000_000UL;
                        Assert.Equal(scaleFactor*1_000_000UL*foreignScale.TariffHalfMicro,auditedScale.ExternalTollsScaled);
                        Assert.Equal(auditedScale.ExternalTollsScaled,Assert.Single(auditedScale.OwnerTolls).IncomeScaled);
                        Assert.Equal(otherOwner,Assert.Single(auditedScale.OwnerTolls).Owner);
                        Assert.Equal(scaleFactor*1_000_000UL*scaledLeg.PhysicalHalfMicro,auditedScale.PhysicalFreightScaled);
                        Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefAutonomy(
                            primitiveVoyage,conversion.CargoUnitCode,new[]{scaleEvidence}));
                        Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefCoastalScales(
                            realStopPreview,conversion.CargoUnitCode,new[]{scaleEvidence}));
                        var forgedStop=Assert.Single(scaledLeg.CoastalScales);
                        foreach(var altered in new[]{forgedStop with { AfterAquaticLinks=0 },
                            forgedStop with { AfterAquaticLinks=2 },forgedStop with { PhysicalHalfMicro=1UL },
                            forgedStop with { TariffHalfMicro=0UL }})
                            Assert.Throws<InvalidOperationException>(()=>ScaleAudit(scaleEvidence with
                                { Route=ScaleRoute(scaledLeg with { CoastalScales=new[]{altered} }) }));
                        Assert.Throws<InvalidOperationException>(()=>ScaleAudit(scaleEvidence with
                            { Route=ScaleRoute(scaledLeg with { CoastalScales=new[]{forgedStop,forgedStop} }) }));
                        Assert.Throws<ArgumentException>(()=>primitiveVoyage.PreviewCoastalScales(new[]{
                            foreignScale with { Seller=otherOwner }}));
                        // LAB08X: one shared finite profile for a paid
                        // coastal transfer and a stationary stop on that edge.
                        var coastalQuote=coastNatural with { HypotheticalOwner=otherOwner,
                            HypotheticalActivatedCapitalMicro=300UL };
                        var combinedHistoryScope=new SuefAquaticResourceScope(freight,
                            new[]{inPort,outPort,coastalQuote},allowed,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,
                            new Dictionary<FoundationAquaticBankAccess,FoundationSpillMixedLink>
                                { [coastNatural.Access]=paidLink },seller,coastalScales:new[]{foreignScale});
                        var sharedScaleOpening=combinedHistoryScope.FreezeCoastalScales(voyageLand,autonomyReference,autonomyLaw);
                        var transferCapability=FoundationMaritimeAutonomyPreview.Capability(300UL,100UL);
                        var transferLeg=new FoundationMaritimeLegQuote(coastNatural.Access,outPort.Access,2UL,
                            transferCapability,paidLink.AtoBHalfMicro,primitiveLeg.ArrivalPhysicalHalfMicro,
                            paidLink.SellerTariffHalfMicro,primitiveLeg.ArrivalTariffHalfMicro,
                            primitiveVoyage.SeaQuote(2UL,transferCapability),new[]{primitiveLeg.AquaticWitness.Last()});
                        var transferEvidence=autonomyEvidence with { DeliveryOrdinal=2UL,CargoMicro=2_000_000UL,
                            Route=ScaleRoute(transferLeg) };
                        var combinedHistory=combinedHistoryScope.NextCoastalScales(sharedScaleOpening,
                            conversion.CargoUnitCode,new[]{scaleEvidence,transferEvidence},4U,2U);
                        var sharedCoastalLoad=Assert.Single(combinedHistory.Quotes,q=>q.Profile.Resource==foreignScale.Resource);
                        Assert.Equal(3_000_000UL,sharedCoastalLoad.ObservedCargoMicro);
                        Assert.Equal(4,combinedHistory.Quotes.Count);
                        Assert.True(sharedCoastalLoad.ForwardNextSurchargeHalfMicro>0UL);
                        var coastMemoryKey=FoundationUniversalUseConsolidationPreview.Finite(foreignScale.Resource);
                        Assert.True(combinedHistory.Memory[coastMemoryKey]<FoundationGroundUseConsolidationPreview.ShareScale);
                        var sharedScaleNext=combinedHistoryScope.FreezeCoastalScales(voyageLand,autonomyReference,
                            autonomyLaw,combinedHistory,250_000U);
                        var nextScale=sharedScaleNext.Read(foreignScale.Access)!;
                        var nextTransfer=sharedScaleNext.Autonomy.Terminal(foreignScale.Access);
                        Assert.Equal(nextTransfer.AtoBHalfMicro,nextScale.PhysicalHalfMicro);
                        Assert.Equal(nextTransfer.BtoAHalfMicro,nextScale.PhysicalHalfMicro);
                        Assert.Equal(foreignScale.TariffHalfMicro,nextScale.TariffHalfMicro);
                        Assert.Equal(checked(FoundationUniversalUseConsolidationPreview.Quote(coastMemoryKey.Kind,
                            foreignScale.PhysicalHalfMicro,250_000U,combinedHistory.Memory[coastMemoryKey])+
                            sharedCoastalLoad.ForwardNextSurchargeHalfMicro),nextScale.PhysicalHalfMicro);
                        var idleScaleHistory=combinedHistoryScope.NextCoastalScales(sharedScaleNext,conversion.CargoUnitCode,
                            Array.Empty<FoundationAutonomyDeliveryEvidence>(),4U,2U);
                        var idleCoast=Assert.Single(idleScaleHistory.Quotes,q=>q.Profile.Resource==foreignScale.Resource);
                        Assert.Equal(0UL,idleCoast.ObservedCargoMicro);
                        Assert.True(idleCoast.ForwardNextSurchargeHalfMicro<sharedCoastalLoad.ForwardNextSurchargeHalfMicro);
                        Assert.True(idleScaleHistory.Memory.GetValueOrDefault(coastMemoryKey,FoundationGroundUseConsolidationPreview.ShareScale)>
                            combinedHistory.Memory[coastMemoryKey]);
                        Assert.Throws<ArgumentException>(()=>combinedHistoryScope.NextCoastalScales(paidScaleOpening,
                            conversion.CargoUnitCode,new[]{scaleEvidence},4U,2U));
                        var beachHistoryScope=new SuefAquaticResourceScope(freight,new[]{inPort,outPort},allowed,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,seller:seller,coastalScales:new[]{desertScale});
                        var beachHistoryOpening=beachHistoryScope.FreezeCoastalScales(voyageLand,autonomyReference,autonomyLaw);
                        Assert.DoesNotContain(beachHistoryOpening.Autonomy.Graph.Links,l=>l.PortAccess==desertScale.Access);
                        var beachLeg=scaledLeg with { CoastalScales=new[]{new FoundationCoastalScaleWitness(1,
                            desertScale.Access,desertScale.PhysicalHalfMicro,desertScale.TariffHalfMicro)} };
                        var beachHistory=beachHistoryScope.NextCoastalScales(beachHistoryOpening,conversion.CargoUnitCode,
                            new[]{scaleEvidence with { Route=ScaleRoute(beachLeg) }},4U,2U);
                        Assert.Equal(1_000_000UL,Assert.Single(beachHistory.Quotes,q=>q.Profile.Resource==desertScale.Resource).ObservedCargoMicro);
                        var beachNext=beachHistoryScope.FreezeCoastalScales(voyageLand,autonomyReference,autonomyLaw,beachHistory,250_000U);
                        Assert.DoesNotContain(beachNext.Autonomy.Graph.Links,l=>l.PortAccess==desertScale.Access);
                        Assert.Equal(0UL,beachNext.Read(desertScale.Access)!.TariffHalfMicro);
                        // LAB09A: independent edge-scan oracle only in the
                        // existing fixture. Production enumerates known land
                        // adjacency, never the whole physical planet.
                        var knownCoastTiles=voyageOpening.Territory.KnownTiles
                            .Select(tile=>tile.FineStrategicCellId).ToHashSet();
                        var expectedCoasts=topology.Edges.Where(e=>e.IncidentCellIds.All(knownCoastTiles.Contains) &&
                            e.IncidentCellIds.Count(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)==1 &&
                            e.IncidentCellIds.Count(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater)==1)
                            .Select(e=>new FoundationAquaticBankAccess(
                                e.IncidentCellIds.Single(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land),
                                Water(e.IncidentCellIds.Single(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater))))
                            .ToHashSet();
                        Assert.Contains(coastNatural.Access,expectedCoasts);
                        Assert.Contains(outPort.Access,expectedCoasts);
                        Assert.True(expectedCoasts.SetEquals(admission.KnownCoastalAccesses(voyageOpening.Territory)));
                        var ownCoastEdge=admission.CoastalInventoryEdge(outPort.Access)!.Value;
                        var coastalRows=expectedCoasts.Select(access=>
                        {
                            var physical=admission.CoastalInventoryEdge(access)!.Value;
                            var owner=physical==coastEdge?otherOwner:physical==ownCoastEdge?seller:(CivilizationId?)null;
                            return new PhysicalTransportEdgeRuntimeRecord(physical,
                                owner.HasValue?PhysicalTransportOwnershipKind.Owned:PhysicalTransportOwnershipKind.NoInfrastructure,
                                owner,500_000UL,1_000_000UL,physical==coastEdge?100_000UL:0UL,100UL);
                        }).ToArray();
                        var completeInventory=PhysicalTransportInfrastructureRuntimeState.CreateInitial(coastalRows)
                            .RecordMoneyInvestment(otherOwner,coastEdge,300UL)
                            .RecordMoneyInvestment(seller,ownCoastEdge,300UL);
                        var activeCoastal=new Dictionary<PhysicalTacticalEdgeId,ulong>
                            { [coastEdge]=300UL,[ownCoastEdge]=0UL };
                        var completeStock=noPrior.CaptureKnownCoastalStock(voyageOpening,completeInventory,activeCoastal);
                        Assert.True(expectedCoasts.SetEquals(completeStock.Select(p=>p.NaturalQuote.Access)));
                        Assert.Equal(expectedCoasts.Count,completeStock.Count);
                        Assert.Equal(0UL,Assert.Single(completeStock,p=>p.NaturalQuote.Access==outPort.Access).ActivatedCapitalMicro);
                        Assert.Equal(300UL,Assert.Single(completeStock,p=>p.NaturalQuote.Access==coastNatural.Access).ActivatedCapitalMicro);
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureKnownCoastalStock(voyageOpening,
                            completeInventory,new Dictionary<PhysicalTacticalEdgeId,ulong>{[coastEdge]=300UL}));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureKnownCoastalStock(voyageOpening,
                            completeInventory,new Dictionary<PhysicalTacticalEdgeId,ulong>{[coastEdge]=301UL,[ownCoastEdge]=0UL}));
                        Assert.Throws<ArgumentException>(()=>noPrior.CaptureKnownCoastalStock(voyageOpening,
                            PhysicalTransportInfrastructureRuntimeState.CreateInitial(coastalRows.Where(row=>row.Edge!=coastEdge)),activeCoastal));
                        SuefAquaticResourceScope CompleteScope(SuefPriorAquaticWork work)=>
                            work.CaptureCompleteCoastalScope(voyageOpening,completeInventory,activeCoastal,null,
                                new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                                1_000_000L,1_000_000UL,500_000UL);
                        var completeScope=CompleteScope(noPrior);
                        var completeOpening=completeScope.FreezeCoastalScales(voyageLand,autonomyReference,autonomyLaw);
                        Assert.True(expectedCoasts.SetEquals(completeScope.RepriceScales(null,0U).Select(p=>p.Access)));
                        Assert.Equal(2,completeOpening.Autonomy.Graph.Links.Count(l=>l.PortAccess.HasValue));
                        Assert.Equal(foreignScale.PhysicalHalfMicro,completeOpening.Read(coastNatural.Access)!.PhysicalHalfMicro);
                        Assert.Equal(foreignScale.TariffHalfMicro,completeOpening.Read(coastNatural.Access)!.TariffHalfMicro);
                        Assert.Equal(1_000_000UL,completeOpening.Read(outPort.Access)!.PhysicalHalfMicro);
                        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale,
                            completeOpening.Autonomy.OriginCapability(outPort.Access));
                        foreach(var natural in completeStock.Where(p=>p.Ownership==PhysicalTransportOwnershipKind.NoInfrastructure))
                        {
                            Assert.NotNull(completeOpening.Read(natural.NaturalQuote.Access));
                            Assert.DoesNotContain(completeOpening.Autonomy.Graph.Links,l=>l.PortAccess==natural.NaturalQuote.Access);
                        }
                        var hostileComplete=CompleteScope(Work(1UL,null,null,seller))
                            .FreezeCoastalScales(voyageLand,autonomyReference,autonomyLaw);
                        Assert.Null(hostileComplete.Read(coastNatural.Access));
                        Assert.DoesNotContain(hostileComplete.Autonomy.Graph.Links,l=>l.PortAccess==coastNatural.Access);
                        var earlierCoasts=admission.KnownCoastalAccesses(sharedOpening.Territory).ToHashSet();
                        Assert.True(earlierCoasts.IsSubsetOf(expectedCoasts));
                        Assert.True(earlierCoasts.SetEquals(noPrior.CaptureKnownCoastalStock(sharedOpening,
                            completeInventory,activeCoastal).Select(p=>p.NaturalQuote.Access)));
                        // LAB09B: the same physical coast is paid by the
                        // first seller and owned by the second. The second
                        // seller does not inherit the distant scout's map.
                        var secondVoyageTerritory=new SuefCivilizationTerritoryCandidate(otherOwner,localScout);
                        secondVoyageTerritory.Observe(otherOwner,voyageScout);
                        var secondVoyageSnapshot=secondVoyageTerritory.Freeze();
                        var secondVoyageLand=secondVoyageSnapshot.FreezeLand(landProvider);
                        var secondWork=new SuefPriorAquaticWork(admission,otherOwner,1UL,null,null,new[]{seller,otherOwner});
                        var ownScale=Assert.Single(secondWork.CaptureCoastalScales(secondVoyageSnapshot,
                            new[]{coastStock},CoastInventory(100_000UL)));
                        Assert.Equal(0UL,ownScale.TariffHalfMicro);
                        Assert.Equal(foreignScale.Resource,ownScale.Resource);
                        var secondScope=new SuefAquaticResourceScope(freight,new[]{coastalQuote,outPort},
                            new[]{allowed.Last()},new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,seller:otherOwner,coastalScales:new[]{ownScale});
                        var sellersForHistory=new Dictionary<CivilizationId,SuefAquaticResourceScope>
                            { [seller]=combinedHistoryScope,[otherOwner]=secondScope };
                        var landsForHistory=new Dictionary<CivilizationId,SuefFrozenLandFreight>
                            { [seller]=voyageLand,[otherOwner]=secondVoyageLand };
                        var sharedHistoryScope=new SuefAquaticResourceScope.Shared(sellersForHistory);
                        var bothOpening=sharedHistoryScope.Freeze(landsForHistory,autonomyReference,autonomyLaw);
                        var secondLeg=transferLeg with { DepartureTariffHalfMicro=0UL };
                        var secondEvidence=transferEvidence with { Route=ScaleRoute(secondLeg) };
                        var bothTraffic=new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
                            { [seller]=new[]{scaleEvidence},[otherOwner]=new[]{secondEvidence} };
                        var bothHistory=sharedHistoryScope.Next(bothOpening,conversion.CargoUnitCode,bothTraffic,4U,2U);
                        var bothCoast=Assert.Single(bothHistory.Quotes,q=>q.Profile.Resource==foreignScale.Resource);
                        Assert.Equal(3_000_000UL,bothCoast.ObservedCargoMicro);
                        Assert.Equal(sharedCoastalLoad,bothCoast);
                        Assert.Equal(combinedHistory.Memory[coastMemoryKey],bothHistory.Memory[coastMemoryKey]);
                        Assert.Equal(4,bothHistory.Quotes.Count);
                        var bothNext=sharedHistoryScope.Freeze(landsForHistory,autonomyReference,autonomyLaw,bothHistory,250_000U);
                        Assert.Equal(nextScale.PhysicalHalfMicro,bothNext.Sellers[seller].Read(foreignScale.Access)!.PhysicalHalfMicro);
                        Assert.Equal(nextScale.PhysicalHalfMicro,bothNext.Sellers[otherOwner].Read(foreignScale.Access)!.PhysicalHalfMicro);
                        Assert.Equal(foreignScale.TariffHalfMicro,bothNext.Sellers[seller].Read(foreignScale.Access)!.TariffHalfMicro);
                        Assert.Equal(0UL,bothNext.Sellers[otherOwner].Read(foreignScale.Access)!.TariffHalfMicro);
                        Assert.DoesNotContain(bothNext.Sellers[otherOwner].Autonomy.Prior!.Quotes,
                            q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverBankAccess);
                        var unknownSecond=topology.Cells.First(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land &&
                            !bothNext.Sellers[otherOwner].Autonomy.Graph.Locations.Contains(FoundationMixedLocation.Ground(c.Id))).Id;
                        Assert.Null(bothNext.Sellers[otherOwner].FindRoute(entry.Land,unknownSecond));
                        Assert.Equal(2,bothNext.Sellers[otherOwner].Autonomy.Prior!.Quotes.Count);
                        var idleBoth=new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
                            { [seller]=Array.Empty<FoundationAutonomyDeliveryEvidence>(),[otherOwner]=Array.Empty<FoundationAutonomyDeliveryEvidence>() };
                        var bothIdle=sharedHistoryScope.Next(bothNext,conversion.CargoUnitCode,idleBoth,4U,2U);
                        Assert.Equal(idleCoast,Assert.Single(bothIdle.Quotes,q=>q.Profile.Resource==foreignScale.Resource));
                        Assert.Throws<ArgumentException>(()=>sharedHistoryScope.Next(bothOpening,conversion.CargoUnitCode,
                            new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>{[seller]=new[]{scaleEvidence}},4U,2U));
                        Assert.Throws<ArgumentException>(()=>sharedHistoryScope.Next(bothOpening,conversion.CargoUnitCode,
                            new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
                                { [seller]=new[]{scaleEvidence},[otherOwner]=new[]{secondEvidence with { DeliveryOrdinal=1UL }} },4U,2U));
                        Assert.Throws<ArgumentException>(()=>new SuefAquaticResourceScope.Shared(sellersForHistory)
                            .Freeze(landsForHistory,autonomyReference,autonomyLaw,bothHistory));
                        var conflictingScope=new SuefAquaticResourceScope(freight,new[]{coastalQuote,outPort},
                            new[]{allowed.Last()},new FoundationLogisticsSensitivityReferences(50_000U,900_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,seller:otherOwner,coastalScales:new[]{ownScale});
                        Assert.Throws<ArgumentException>(()=>new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>
                                { [seller]=combinedHistoryScope,[otherOwner]=conflictingScope }));
                        // LAB09C: revoke the first seller's entire scope
                        // temporarily. History stays global but is not
                        // projected into the second seller's graph.
                        var secondOnly=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>{[otherOwner]=secondScope});
                        var secondLands=new Dictionary<CivilizationId,SuefFrozenLandFreight>{[otherOwner]=secondVoyageLand};
                        var dormantPrior=secondOnly.Rebase(bothHistory);
                        Assert.Equal(bothHistory.Quotes.ToArray(),dormantPrior.Quotes.ToArray());
                        Assert.Equal(bothHistory.Memory.Count,dormantPrior.Memory.Count);
                        var dormantOpening=secondOnly.Freeze(secondLands,autonomyReference,autonomyLaw,dormantPrior,250_000U);
                        Assert.Single(dormantOpening.Sellers);
                        Assert.Equal(2,dormantOpening.Sellers[otherOwner].Autonomy.Prior!.Quotes.Count);
                        Assert.DoesNotContain(dormantOpening.Sellers[otherOwner].Autonomy.Prior!.Quotes,
                            q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverBankAccess);
                        var dormantIdle=secondOnly.Next(dormantOpening,conversion.CargoUnitCode,
                            new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
                                {[otherOwner]=Array.Empty<FoundationAutonomyDeliveryEvidence>()},4U,2U);
                        Assert.Equal(bothIdle.Quotes.ToArray(),dormantIdle.Quotes.ToArray());
                        Assert.Equal(bothIdle.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary),
                            dormantIdle.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary));
                        var restoredPrior=sharedHistoryScope.Rebase(dormantIdle);
                        var restored=sharedHistoryScope.Freeze(landsForHistory,autonomyReference,autonomyLaw,restoredPrior,250_000U);
                        Assert.Equal(idleCoast.ForwardNextSurchargeHalfMicro,
                            Assert.Single(restored.Sellers[seller].Autonomy.Prior!.Quotes,q=>q.Profile.Resource==foreignScale.Resource)
                                .ForwardNextSurchargeHalfMicro);
                        Assert.Equal(bothIdle.Memory[coastMemoryKey],restoredPrior.Memory[coastMemoryKey]);

                        // Expanded known coast roster inherits existing
                        // physical memory and creates zero-load new rows.
                        var expandedHistoryScope=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>{[seller]=completeScope,[otherOwner]=secondScope});
                        var expandedPrior=expandedHistoryScope.Rebase(bothHistory);
                        var oldKeys=bothHistory.Quotes.Select(q=>q.Profile.Resource).ToHashSet();
                        var newlyKnown=expandedPrior.Quotes.Where(q=>!oldKeys.Contains(q.Profile.Resource)).ToArray();
                        Assert.NotEmpty(newlyKnown);
                        Assert.All(newlyKnown,q=>
                        {
                            Assert.Equal(0UL,q.ObservedCargoMicro);
                            Assert.Equal(0UL,q.ForwardNextSurchargeHalfMicro);
                            Assert.False(expandedPrior.Memory.ContainsKey(FoundationUniversalUseConsolidationPreview.Finite(q.Profile.Resource)));
                        });
                        var expandedOpening=expandedHistoryScope.Freeze(landsForHistory,autonomyReference,autonomyLaw,expandedPrior,250_000U);
                        Assert.Equal(nextScale.PhysicalHalfMicro,expandedOpening.Sellers[seller].Read(foreignScale.Access)!.PhysicalHalfMicro);
                        Assert.Equal(2,expandedOpening.Sellers[otherOwner].Autonomy.Prior!.Quotes.Count);
                        Assert.Equal(foreignScale.TariffHalfMicro,expandedOpening.Sellers[seller].Read(foreignScale.Access)!.TariffHalfMicro);

                        // Complete more capital on the owner's known coast.
                        // Preserve absolute prior surcharge, not old capacity
                        // or old base rate, and do not advance time twice.
                        var upgradedInventory=CoastInventory(100_000UL).RecordMoneyInvestment(otherOwner,coastEdge,500UL);
                        var upgradedScale=Assert.Single(secondWork.CaptureCoastalScales(secondVoyageSnapshot,
                            new[]{coastStock with { ActivatedCapitalMicro=800UL }},upgradedInventory));
                        var upgradedQuote=coastalQuote with { HypotheticalActivatedCapitalMicro=800UL };
                        var upgradedScope=new SuefAquaticResourceScope(freight,new[]{upgradedQuote,outPort},
                            new[]{allowed.Last()},new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,seller:otherOwner,coastalScales:new[]{upgradedScale});
                        var upgradedShared=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>{[otherOwner]=upgradedScope});
                        var upgradedPrior=upgradedShared.Rebase(bothHistory);
                        var upgradedCoast=Assert.Single(upgradedPrior.Quotes,q=>q.Profile.Resource==foreignScale.Resource);
                        Assert.Equal(800UL,upgradedCoast.Profile.ActivatedCapitalMoneyMicro);
                        Assert.True(upgradedCoast.EffectiveReferenceCargoMicro>bothCoast.EffectiveReferenceCargoMicro);
                        Assert.True(upgradedCoast.Profile.ForwardFreeHalfMicro<bothCoast.Profile.ForwardFreeHalfMicro);
                        Assert.Equal(bothCoast.ForwardNextSurchargeHalfMicro,upgradedCoast.ForwardNextSurchargeHalfMicro);
                        Assert.Equal(bothHistory.Memory[coastMemoryKey],upgradedPrior.Memory[coastMemoryKey]);
                        var upgradedOpening=upgradedShared.Freeze(secondLands,autonomyReference,autonomyLaw,upgradedPrior,250_000U);
                        Assert.Equal(checked(FoundationUniversalUseConsolidationPreview.Quote(coastMemoryKey.Kind,
                            upgradedScale.PhysicalHalfMicro,250_000U,bothHistory.Memory[coastMemoryKey])+
                            bothCoast.ForwardNextSurchargeHalfMicro),
                            upgradedOpening.Sellers[otherOwner].Read(foreignScale.Access)!.PhysicalHalfMicro);
                        Assert.Equal(FoundationMaritimeAutonomyPreview.Capability(800UL,100UL),
                            upgradedOpening.Sellers[otherOwner].Autonomy.OriginCapability(foreignScale.Access));
                        var upgradedIdle=upgradedShared.Next(upgradedOpening,conversion.CargoUnitCode,
                            new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
                                {[otherOwner]=Array.Empty<FoundationAutonomyDeliveryEvidence>()},4U,2U);
                        var upgradedDecay=Assert.Single(upgradedIdle.Quotes,q=>q.Profile.Resource==foreignScale.Resource);
                        Assert.True(upgradedDecay.ForwardNextSurchargeHalfMicro<upgradedCoast.ForwardNextSurchargeHalfMicro);
                        Assert.Equal(idleCoast.ForwardNextSurchargeHalfMicro,upgradedDecay.ForwardNextSurchargeHalfMicro);
                        Assert.Throws<ArgumentException>(()=>new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>{[otherOwner]=conflictingScope}).Rebase(bothHistory));
                        Console.WriteLine($"LAB09C new_resources={newlyKnown.Length} dormant={dormantPrior.Quotes.Count-2} old_capacity={bothCoast.EffectiveReferenceCargoMicro} activated_capacity={upgradedCoast.EffectiveReferenceCargoMicro} retained_surcharge={upgradedCoast.ForwardNextSurchargeHalfMicro}");
                        Console.WriteLine($"LAB09B sellers=2 shared_resources={bothHistory.Quotes.Count} coast_load={bothCoast.ObservedCargoMicro} shared_rate={nextScale.PhysicalHalfMicro}");
                        Console.WriteLine($"LAB09A known_coasts={expectedCoasts.Count} prior_known={earlierCoasts.Count} transfer_rights=2 scale_only={expectedCoasts.Count-2}");
                        // LAB08Y: use an explicitly favorable coastal quote
                        // on the same real G48 geometry, not a production
                        // calibration. Short autonomy makes the stop worthwhile.
                        var cheapNatural=coastNatural with { NaturalUnitCostMicro=50_000UL };
                        var cheapStock=coastStock with { NaturalQuote=cheapNatural };
                        var cheapInventory=PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[]
                        {
                            new PhysicalTransportEdgeRuntimeRecord(coastEdge,PhysicalTransportOwnershipKind.Owned,
                                otherOwner,cheapNatural.NaturalUnitCostMicro,cheapNatural.ReferenceCargoMicro,25_000UL,
                                cheapNatural.ReferenceConstructionMoneyMicro)
                        }).RecordMoneyInvestment(otherOwner,coastEdge,300UL);
                        var cheapScale=Assert.Single(noPrior.CaptureCoastalScales(voyageOpening,new[]{cheapStock},cheapInventory));
                        var scaleMarketScope=new SuefAquaticResourceScope(freight,new[]{inPort,outPort},allowed,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,seller:seller,coastalScales:new[]{cheapScale});
                        var scaleMarketOpening=scaleMarketScope.FreezeCoastalScales(voyageLand,1UL,autonomyLaw);
                        FoundationRiverShadowArm AllocateScales(FoundationPhysicalCommodityMarketInputs input,SuefCoastalScaleOpening openingScale)=>
                            FoundationRiverShadowMarket.EvaluateSuefCoastalScales(input,conversion,taxes,
                                new Dictionary<CivilizationId,SuefCoastalScaleOpening>{ [seller]=openingScale });
                        // High demand keeps both actual sale directions
                        // economically viable at the intentionally short range.
                        var scaleInputs=new FoundationPhysicalCommodityMarketInputs(
                            voyageSites.SelectMany(site=>new[]{seller,otherOwner}.Select(owner=>
                                new FoundationPhysicalCommodityDemandLine(site,owner,item,1,64_000_000UL))).ToArray(),
                            voyageSites.Select(site=>new FoundationPhysicalCommodityMarketDemand(site,item,2,128_000_000UL)).ToArray(),
                            voyageSites.Select(site=>new FoundationPhysicalSupplyLot(site,seller,
                                PhysicalWorkerOccupation.Agriculture,item,1,1_000_000UL)).ToArray(),
                            new[]{item},4,256_000_000UL,2_000_000UL);
                        var noScaleMarket=AllocateAutonomy(scaleInputs,scaleMarketOpening.Autonomy);
                        var withScaleMarket=AllocateScales(scaleInputs,scaleMarketOpening);
                        Assert.Equal(2_000_000UL,withScaleMarket.SoldGoodsMicro);
                        Assert.True(withScaleMarket.RemoteGoodsMicro>0UL);
                        Assert.True(withScaleMarket.RemoteGoodsMicro>=noScaleMarket.RemoteGoodsMicro);
                        Assert.Equal(withScaleMarket.GrossScaled,withScaleMarket.FreightScaled+withScaleMarket.TreasuryCreditScaled);
                        var withScaleAudit=Assert.Single(withScaleMarket.RouteAudits);
                        var actualStopLoad=Assert.Single(withScaleAudit.CoastalScaleLoads);
                        Assert.Equal(cheapScale.Access,actualStopLoad.Access);
                        Assert.Equal(withScaleMarket.RemoteGoodsMicro,actualStopLoad.CargoMicro);
                        Assert.Equal(scaleFactor*actualStopLoad.CargoMicro*cheapScale.TariffHalfMicro,withScaleMarket.TollScaled);
                        Assert.Equal(otherOwner,Assert.Single(withScaleAudit.OwnerTolls).Owner);
                        Assert.Equal(withScaleMarket.TollScaled,Assert.Single(withScaleAudit.OwnerTolls).IncomeScaled);
                        foreach(var sale in withScaleMarket.Sales.Where(x=>x.Source!=x.Destination))
                        {
                            var leg=Assert.Single(sale.AutonomyRoute!.Steps).MaritimeLeg!;
                            Assert.Single(leg.CoastalScales);
                            Assert.Equal(3UL,leg.DistanceHalfEdges);
                            Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale,leg.OriginCapabilityMicro);
                            Assert.Equal(leg.TotalHalfMicro,sale.Route.CostHalfMicro);
                            Assert.DoesNotContain(sale.Route.Links,l=>l.PortAccess==cheapScale.Access);
                            Assert.True(sale.Route.CostHalfMicro<scaleMarketOpening.Autonomy.FindRoute(
                                sale.Source.FineStrategicCellId,sale.Destination.FineStrategicCellId)!.Route.CostHalfMicro);
                        }
                        FoundationAutonomyDeliveryEvidence[] ScaleTraffic(FoundationRiverShadowArm arm)=>
                            arm.Sales.Select(sale=>new FoundationAutonomyDeliveryEvidence(sale.Ordinal,sale.Commodity,
                                conversion.CargoMicro(sale.Commodity,sale.GoodsMicro),conversion.CargoUnitCode,
                                FoundationMixedLocation.Ground(sale.Source.FineStrategicCellId),
                                FoundationMixedLocation.Ground(sale.Destination.FineStrategicCellId),sale.AutonomyRoute!)).ToArray();
                        var marketScaleHistory=scaleMarketScope.NextCoastalScales(scaleMarketOpening,conversion.CargoUnitCode,
                            ScaleTraffic(withScaleMarket),4U,2U);
                        Assert.Equal(actualStopLoad.CargoMicro,Assert.Single(marketScaleHistory.Quotes,
                            q=>q.Profile.Resource==cheapScale.Resource).ObservedCargoMicro);
                        var nextMarketScaleOpening=scaleMarketScope.FreezeCoastalScales(voyageLand,1UL,autonomyLaw,
                            marketScaleHistory,250_000U);
                        var nextScaleMarket=AllocateScales(scaleInputs,nextMarketScaleOpening);
                        Assert.Equal(2_000_000UL,nextScaleMarket.SoldGoodsMicro);
                        Assert.Equal(nextScaleMarket.GrossScaled,nextScaleMarket.FreightScaled+nextScaleMarket.TreasuryCreditScaled);
                        Assert.Equal(cheapScale.TariffHalfMicro,nextMarketScaleOpening.Read(cheapScale.Access)!.TariffHalfMicro);
                        Assert.Throws<ArgumentException>(()=>AllocateScales(scaleInputs,paidScaleOpening));
                        var unknownScaleTarget=topology.Cells.First(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land &&
                            !scaleMarketOpening.Autonomy.Graph.Locations.Contains(FoundationMixedLocation.Ground(c.Id))).Id;
                        Assert.Null(scaleMarketOpening.FindRoutes(entry.Land,new[]{destination.Land,unknownScaleTarget})[unknownScaleTarget]);
                        // LAB08Z matched ordinary-reference G48 control:
                        // one natural crossing is too expensive to reset
                        // a three-half-edge voyage. No artificial traffic,
                        // tariff, or coastal history should be created.
                        var ordinaryCoastMarket=AllocateScales(voyageInputs,beachHistoryOpening);
                        Assert.Equal(primitiveAutoMarket.SoldGoodsMicro,ordinaryCoastMarket.SoldGoodsMicro);
                        Assert.Equal(primitiveAutoMarket.RemoteGoodsMicro,ordinaryCoastMarket.RemoteGoodsMicro);
                        Assert.Equal(primitiveAutoMarket.GrossScaled,ordinaryCoastMarket.GrossScaled);
                        Assert.Equal(primitiveAutoMarket.FreightScaled,ordinaryCoastMarket.FreightScaled);
                        Assert.Equal(primitiveAutoMarket.TollScaled,ordinaryCoastMarket.TollScaled);
                        Assert.Equal(primitiveAutoMarket.TreasuryCreditScaled,ordinaryCoastMarket.TreasuryCreditScaled);
                        Assert.Empty(Assert.Single(ordinaryCoastMarket.RouteAudits).CoastalScaleLoads);
                        var ordinaryCoastHistory=beachHistoryScope.NextCoastalScales(beachHistoryOpening,
                            conversion.CargoUnitCode,ScaleTraffic(ordinaryCoastMarket),4U,2U);
                        Assert.Equal(0UL,Assert.Single(ordinaryCoastHistory.Quotes,
                            q=>q.Profile.Resource==desertScale.Resource).ObservedCargoMicro);
                        Assert.False(ordinaryCoastHistory.Memory.ContainsKey(
                            FoundationUniversalUseConsolidationPreview.Finite(desertScale.Resource)));
                        Console.WriteLine($"LAB08Z real_short_remote={ordinaryCoastMarket.RemoteGoodsMicro} ordinary_stop_cargo=0");
                        // LAB09D: one integrated allocation, native
                        // financial reconciliation and shared physical
                        // close, including idle owners of paid resources.
                        var closeOwnScale=Assert.Single(secondWork.CaptureCoastalScales(secondVoyageSnapshot,
                            new[]{cheapStock},cheapInventory));
                        var closeSecondScope=new SuefAquaticResourceScope(freight,new[]{inPort,outPort},allowed,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,seller:otherOwner,coastalScales:new[]{closeOwnScale});
                        var closeScope=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>
                                {[seller]=scaleMarketScope,[otherOwner]=closeSecondScope});
                        var closeOpening=closeScope.Freeze(landsForHistory,1UL,autonomyLaw);
                        var roster=new[]{seller,otherOwner};
                        SuefEconomicCloseResult Close(SuefAquaticResourceScope.Shared.Opening openingClose,
                            FoundationPhysicalCommodityMarketInputs input)=>
                            SuefEconomicClose.Evaluate(openingClose,input,conversion,taxes,roster,
                                input.TotalActiveCapacityMicroPerTurn,4U,2U);
                        var close=Close(closeOpening,scaleInputs);
                        Assert.False(close.Accounting.IsCommitted);
                        Assert.Equal(withScaleMarket.GrossScaled,close.Accounting.GrossSalesScaled);
                        Assert.Equal(withScaleMarket.FreightScaled,close.Accounting.PhysicalFreightScaled);
                        Assert.Equal(withScaleMarket.TollScaled,close.Accounting.ExternalTollsScaled);
                        Assert.Equal(withScaleMarket.TaxScaled,close.Accounting.RevenueTaxScaled);
                        Assert.Equal(withScaleMarket.NetScaled,close.Accounting.NetSellerReceiptsScaled);
                        Assert.Equal(2,close.Market.RouteAudits.Count);
                        Assert.Empty(Assert.Single(close.Market.RouteAudits,a=>a.Seller==otherOwner).Deliveries);
                        var idleOwnerAccount=Assert.Single(close.Accounting.Accounts,a=>a.Civilization==otherOwner);
                        Assert.Equal(System.Numerics.BigInteger.Zero,idleOwnerAccount.SalesGrossScaled);
                        Assert.Equal(withScaleMarket.TollScaled,idleOwnerAccount.TollIncomeScaled);
                        Assert.Equal(marketScaleHistory.Quotes.ToArray(),close.NextAquaticHistory.Quotes.ToArray());
                        var twoSellerInputs=new FoundationPhysicalCommodityMarketInputs(
                            scaleInputs.DemandByCivilization.ToArray(),scaleInputs.MarketDemand.ToArray(),
                            scaleInputs.SupplyLots.Select(l=>l.Tile==voyageDestinationTile?l with { Owner=otherOwner }:l).ToArray(),
                            new[]{item},4,256_000_000UL,2_000_000UL);
                        var twoClose=Close(closeOpening,twoSellerInputs);
                        Assert.Equal(2_000_000UL,twoClose.Market.SoldGoodsMicro);
                        Assert.All(twoClose.Market.RouteAudits,a=>Assert.NotEmpty(a.Deliveries));
                        var paidCloseAudit=Assert.Single(twoClose.Market.RouteAudits,a=>a.Seller==seller);
                        var ownCloseAudit=Assert.Single(twoClose.Market.RouteAudits,a=>a.Seller==otherOwner);
                        Assert.True(paidCloseAudit.CoastalScaleCargoMicro>0UL);
                        Assert.True(ownCloseAudit.CoastalScaleCargoMicro>0UL);
                        Assert.Equal(0,ownCloseAudit.ExternalTollsScaled.Sign);
                        Assert.Equal(twoClose.Market.TollScaled,paidCloseAudit.ExternalTollsScaled);
                        Assert.Equal(twoClose.Market.TollScaled,
                            Assert.Single(twoClose.Accounting.Accounts,a=>a.Civilization==otherOwner).TollIncomeScaled);
                        var bothActualCargo=checked(paidCloseAudit.CoastalScaleCargoMicro+ownCloseAudit.CoastalScaleCargoMicro);
                        Assert.Equal(bothActualCargo,Assert.Single(twoClose.NextAquaticHistory.Quotes,
                            q=>q.Profile.Resource==cheapScale.Resource).ObservedCargoMicro);
                        var closedNext=closeScope.Freeze(landsForHistory,1UL,autonomyLaw,twoClose.NextAquaticHistory,250_000U);
                        var idleInputs=new FoundationPhysicalCommodityMarketInputs(scaleInputs.DemandByCivilization.ToArray(),
                            scaleInputs.MarketDemand.ToArray(),Array.Empty<FoundationPhysicalSupplyLot>(),
                            new[]{item},4,256_000_000UL,0UL);
                        var idleClose=Close(closedNext,idleInputs);
                        Assert.Equal(0UL,idleClose.Market.SoldGoodsMicro);
                        Assert.Empty(idleClose.Accounting.Lines);
                        Assert.All(idleClose.Accounting.Accounts,a=>Assert.Equal(0,a.TollIncomeScaled.Sign));
                        Assert.All(idleClose.NextAquaticHistory.Quotes,q=>Assert.Equal(0UL,q.ObservedCargoMicro));
                        Assert.Throws<ArgumentException>(()=>SuefEconomicClose.Evaluate(closeOpening,scaleInputs,
                            conversion,taxes,roster,1UL,4U,2U));
                        Assert.Throws<ArgumentException>(()=>SuefEconomicClose.Evaluate(closeOpening,scaleInputs,
                            conversion,taxes,new[]{seller},2_000_000UL,4U,2U));
                        // LAB09E: same market close projects ground and
                        // aquatic resources through one shared physical union.
                        var fullScope=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>
                                {[seller]=scaleMarketScope,[otherOwner]=closeSecondScope},landsForHistory,50_000U);
                        var fullOpening=fullScope.Freeze(landsForHistory,1UL,autonomyLaw);
                        var groundResource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                            crossingId.FineStrategicEdgeId.Value);
                        var groundMemoryKey=FoundationUniversalUseConsolidationPreview.Finite(groundResource);
                        var fullSeaClose=Close(fullOpening,twoSellerInputs);
                        Assert.Equal(twoClose.Market.GrossScaled,fullSeaClose.Market.GrossScaled);
                        Assert.Equal(twoClose.Market.FreightScaled,fullSeaClose.Market.FreightScaled);
                        Assert.Equal(twoClose.NextAquaticHistory.Quotes.ToArray(),fullSeaClose.NextAquaticHistory.Quotes
                            .Where(q=>q.Profile.Resource.Kind!=FoundationLogisticsResourceKind.GroundCrossing).ToArray());
                        var groundSites=new[]{aTile,bTile}.OrderBy(tile=>tile.FineStrategicCellId.Value).ToArray();
                        var groundInputs=new FoundationPhysicalCommodityMarketInputs(
                            groundSites.SelectMany(site=>new[]{seller,otherOwner}.Select(owner=>
                                new FoundationPhysicalCommodityDemandLine(site,owner,item,1,64_000_000UL))).ToArray(),
                            groundSites.Select(site=>new FoundationPhysicalCommodityMarketDemand(site,item,2,128_000_000UL)).ToArray(),
                            groundSites.Select(site=>new FoundationPhysicalSupplyLot(site,site==aTile?seller:otherOwner,
                                PhysicalWorkerOccupation.Agriculture,item,1,1_000_000UL)).ToArray(),
                            new[]{item},4,256_000_000UL,2_000_000UL);
                        var fullGroundClose=Close(fullOpening,groundInputs);
                        var actualGroundCargo=fullGroundClose.Market.RouteAudits.SelectMany(a=>a.Loads)
                            .Where(row=>row.Kind==FoundationMixedFreightLinkKind.Ground)
                            .Aggregate(0UL,(sum,row)=>checked(sum+row.CargoMicro));
                        Assert.True(actualGroundCargo>0UL);
                        Assert.All(fullGroundClose.Market.RouteAudits,a=>Assert.Contains(a.Loads,
                            row=>row.Kind==FoundationMixedFreightLinkKind.Ground));
                        var groundQuote=Assert.Single(fullGroundClose.NextAquaticHistory.Quotes,q=>q.Profile.Resource==groundResource);
                        Assert.Equal(actualGroundCargo,groundQuote.ObservedCargoMicro);
                        Assert.True(groundQuote.ForwardNextSurchargeHalfMicro>0UL);
                        Assert.Equal(3_000_000UL,groundQuote.Profile.ForwardFreeHalfMicro);
                        Assert.True(fullGroundClose.NextAquaticHistory.Memory[groundMemoryKey]<
                            FoundationGroundUseConsolidationPreview.ShareScale);
                        var integratedNext=fullScope.Freeze(landsForHistory,1UL,autonomyLaw,
                            fullGroundClose.NextAquaticHistory,250_000U);
                        ulong expectedGroundRate=checked(FoundationUniversalUseConsolidationPreview.Quote(
                            groundMemoryKey.Kind,groundQuote.Profile.ForwardFreeHalfMicro,250_000U,
                            fullGroundClose.NextAquaticHistory.Memory[groundMemoryKey])+groundQuote.ForwardNextSurchargeHalfMicro);
                        foreach(var openingSeller in integratedNext.Sellers.Values)
                        {
                            var groundLink=Assert.Single(openingSeller.Autonomy.Graph.Links,
                                link=>link.GroundEdge==crossingId.FineStrategicEdgeId);
                            Assert.Equal(expectedGroundRate,groundLink.AtoBHalfMicro);
                            Assert.Equal(expectedGroundRate,groundLink.BtoAHalfMicro);
                        }
                        var integratedIdle=Close(integratedNext,idleInputs);
                        Assert.Equal(0UL,integratedIdle.Market.SoldGoodsMicro);
                        var idleGround=Assert.Single(integratedIdle.NextAquaticHistory.Quotes,q=>q.Profile.Resource==groundResource);
                        Assert.Equal(0UL,idleGround.ObservedCargoMicro);
                        Assert.True(idleGround.ForwardNextSurchargeHalfMicro<groundQuote.ForwardNextSurchargeHalfMicro);
                        Assert.Throws<ArgumentException>(()=>fullScope.Freeze(
                            new Dictionary<CivilizationId,SuefFrozenLandFreight>
                                {[seller]=voyageOpening.FreezeLand(landProvider),[otherOwner]=secondVoyageLand},1UL,autonomyLaw));
                        // LAB09F: native funding does not alter transport
                        // capital. Only activation calls RecordMoneyInvestment.
                        // Use a common mixed stock with real coastal tariffs.
                        var commonInventory=PhysicalTransportInfrastructureRuntimeState.CreateInitial(
                            coastalRows.Concat(inventory.Edges)).RecordMoneyInvestment(otherOwner,coastEdge,300UL);
                        var coastProject=new FoundationConstructionProject(1UL,coastEdge,otherOwner,300UL,300UL,300UL,true);
                        var groundProject=new FoundationConstructionProject(2UL,crossingId,seller,300UL,300UL,0UL);
                        SuefTransportCapitalOpening Capital(PhysicalTransportInfrastructureRuntimeState assets,
                            params FoundationConstructionProject[] projects)=>
                            SuefTransportCapitalOpening.Capture(assets,new FoundationConstructionRuntimeState(projects));
                        var fundedCapital=Capital(commonInventory,coastProject,groundProject);
                        var completedGround=groundProject with { CompletedWorkMicro=300UL };
                        var completedCapital=Capital(commonInventory,coastProject,completedGround);
                        var activeGround=completedGround with { IsActivated=true };
                        var activeInventory=commonInventory.RecordMoneyInvestment(seller,crossingId,300UL);
                        var activeCapital=Capital(activeInventory,coastProject,activeGround);
                        Assert.Equal(0UL,fundedCapital.ActivatedCapital.GetValueOrDefault(crossingId));
                        Assert.Equal(0UL,completedCapital.ActivatedCapital.GetValueOrDefault(crossingId));
                        Assert.Equal(300UL,activeCapital.ActivatedCapital[crossingId]);
                        Assert.Equal(300UL,activeCapital.ActivatedCapital[coastEdge]);
                        Assert.Throws<ArgumentException>(()=>Capital(commonInventory,coastProject,activeGround));
                        Assert.Throws<ArgumentException>(()=>Capital(activeInventory,coastProject,
                            activeGround with { Investor=otherOwner }));
                        Assert.Throws<ArgumentException>(()=>Capital(activeInventory,
                            coastProject with { FundedMoneyMicro=301UL },activeGround));
                        Assert.Throws<ArgumentException>(()=>SuefTransportCapitalOpening.Capture(
                            commonInventory,FoundationConstructionRuntimeState.Uninitialized));
                        // Legacy already active investment has no project
                        // row. Keep it rather than re-deriving total from
                        // the project subtotal or double-counting the latter.
                        var legacyCapital=Capital(activeInventory.RecordMoneyInvestment(seller,crossingId,100UL),
                            coastProject,activeGround);
                        Assert.Equal(400UL,legacyCapital.ActivatedCapital[crossingId]);

                        SuefFrozenLandFreight GroundFrom(SuefTransportCapitalOpening capitalOpening)=>
                            voyageOpening.FreezeLand(SuefPreparedLandFreight.FromCapitalOpening(preparedLand,capitalOpening));
                        var fundedGround=GroundFrom(fundedCapital);
                        var finishedGround=GroundFrom(completedCapital);
                        var commissionedGround=GroundFrom(activeCapital);
                        var fundedProfile=Assert.Single(fundedGround.GroundProfiles);
                        var commissionedProfile=Assert.Single(commissionedGround.GroundProfiles);
                        Assert.Equal(fundedProfile,Assert.Single(finishedGround.GroundProfiles));
                        Assert.Equal(0UL,fundedProfile.ActivatedCapitalMoneyMicro);
                        Assert.Equal(3_000_000UL,fundedProfile.ForwardFreeHalfMicro);
                        Assert.Equal(300UL,commissionedProfile.ActivatedCapitalMoneyMicro);
                        Assert.Equal(1_500_000UL,commissionedProfile.ForwardFreeHalfMicro);
                        Assert.Equal(groundResource,commissionedProfile.Resource);
                        Assert.Equal(3_000_000UL,Assert.Single(fundedGround.MixedGroundLinks).AtoBHalfMicro);
                        Assert.Equal(1_500_000UL,Assert.Single(commissionedGround.MixedGroundLinks).AtoBHalfMicro);
                        var sameCapitalCoast=noPrior.CaptureCompleteCoastalScope(voyageOpening,activeCapital,null,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL)
                            .FreezeCoastalScales(commissionedGround,autonomyReference,autonomyLaw);
                        Assert.Equal(foreignScale.PhysicalHalfMicro,sameCapitalCoast.Read(coastNatural.Access)!.PhysicalHalfMicro);
                        Assert.Equal(foreignScale.TariffHalfMicro,sameCapitalCoast.Read(coastNatural.Access)!.TariffHalfMicro);
                        Assert.Equal(1_500_000UL,Assert.Single(sameCapitalCoast.Autonomy.Graph.Links,
                            link=>link.GroundEdge==crossingId.FineStrategicEdgeId).AtoBHalfMicro);

                        // Rebase the already audited integrated history
                        // onto activated ground profiles, with identical
                        // aquatic scopes, to isolate the land transition.
                        var commissionedProvider=SuefPreparedLandFreight.FromCapitalOpening(preparedLand,activeCapital);
                        var commissionedLands=new Dictionary<CivilizationId,SuefFrozenLandFreight>
                            {[seller]=commissionedGround,[otherOwner]=secondVoyageSnapshot.FreezeLand(commissionedProvider)};
                        var commissionedShared=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>
                                {[seller]=scaleMarketScope,[otherOwner]=closeSecondScope},commissionedLands,50_000U);
                        var commissionedPrior=commissionedShared.Rebase(fullGroundClose.NextAquaticHistory);
                        var commissionedHistory=Assert.Single(commissionedPrior.Quotes,q=>q.Profile.Resource==groundResource);
                        Assert.Equal(2_000_000UL,commissionedHistory.EffectiveReferenceCargoMicro);
                        Assert.Equal(groundQuote.ForwardNextSurchargeHalfMicro,commissionedHistory.ForwardNextSurchargeHalfMicro);
                        Assert.Equal(fullGroundClose.NextAquaticHistory.Memory[groundMemoryKey],commissionedPrior.Memory[groundMemoryKey]);
                        var commissionedNext=commissionedShared.Freeze(commissionedLands,1UL,autonomyLaw,
                            commissionedPrior,250_000U);
                        ulong commissionedRate=checked(FoundationUniversalUseConsolidationPreview.Quote(
                            groundMemoryKey.Kind,1_500_000UL,250_000U,commissionedPrior.Memory[groundMemoryKey])+
                            groundQuote.ForwardNextSurchargeHalfMicro);
                        foreach(var openingSeller in commissionedNext.Sellers.Values)
                            Assert.Equal(commissionedRate,Assert.Single(openingSeller.Autonomy.Graph.Links,
                                link=>link.GroundEdge==crossingId.FineStrategicEdgeId).AtoBHalfMicro);
                        // LAB09G: a checkpoint contains only nontrivial
                        // physical memory, no seller graphs or old cargo.
                        var checkpoint=fullGroundClose.NextAquaticHistory.CaptureCheckpoint();
                        var savedSurcharges=checkpoint.ReadSurcharges();
                        var savedResiduals=checkpoint.ReadResiduals();
                        Assert.Equal(fullGroundClose.NextAquaticHistory.Quotes.Count(q=>
                            q.ForwardNextSurchargeHalfMicro!=0UL || q.ReverseNextSurchargeHalfMicro!=0UL),savedSurcharges.Count);
                        Assert.Equal(fullGroundClose.NextAquaticHistory.Memory.Count,savedResiduals.Count);
                        Assert.Equal(groundQuote.ForwardNextSurchargeHalfMicro,savedSurcharges[groundResource].Forward);
                        Assert.Equal(groundQuote.ReverseNextSurchargeHalfMicro,savedSurcharges[groundResource].Reverse);
                        Assert.Equal(fullGroundClose.NextAquaticHistory.Memory[groundMemoryKey],savedResiduals[groundMemoryKey]);
                        Assert.True(checkpoint.Profiles.Count<fullGroundClose.NextAquaticHistory.Quotes.Count);
                        var rebuiltScope=new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>
                                {[otherOwner]=closeSecondScope,[seller]=scaleMarketScope},commissionedLands,50_000U);
                        var rebuiltPrior=rebuiltScope.Restore(checkpoint);
                        var rebuiltGround=Assert.Single(rebuiltPrior.Quotes,q=>q.Profile.Resource==groundResource);
                        Assert.Equal(0UL,rebuiltGround.ObservedCargoMicro);
                        Assert.Equal(commissionedHistory.Profile,rebuiltGround.Profile);
                        Assert.Equal(commissionedHistory.EffectiveReferenceCargoMicro,rebuiltGround.EffectiveReferenceCargoMicro);
                        Assert.Equal(commissionedHistory.ForwardNextSurchargeHalfMicro,rebuiltGround.ForwardNextSurchargeHalfMicro);
                        var rebuiltOpening=rebuiltScope.Freeze(commissionedLands,1UL,autonomyLaw,rebuiltPrior,250_000U);
                        foreach(var civ in roster)
                            Assert.Equal(commissionedNext.Sellers[civ].Autonomy.Graph.Links.ToArray(),
                                rebuiltOpening.Sellers[civ].Autonomy.Graph.Links.ToArray());
                        var directAfterRestore=Close(commissionedNext,groundInputs);
                        var restoredAfterRestore=Close(rebuiltOpening,groundInputs);
                        Assert.Equal(directAfterRestore.Accounting.GrossSalesScaled,restoredAfterRestore.Accounting.GrossSalesScaled);
                        Assert.Equal(directAfterRestore.Accounting.PhysicalFreightScaled,restoredAfterRestore.Accounting.PhysicalFreightScaled);
                        Assert.Equal(directAfterRestore.NextAquaticHistory.Quotes.ToArray(),restoredAfterRestore.NextAquaticHistory.Quotes.ToArray());
                        var directCheckpoint=directAfterRestore.NextAquaticHistory.CaptureCheckpoint();
                        var restoredCheckpoint=restoredAfterRestore.NextAquaticHistory.CaptureCheckpoint();
                        Assert.Equal(directCheckpoint.ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary)
                            .ThenBy(p=>p.Key.Secondary).ToArray(),restoredCheckpoint.ReadSurcharges().OrderBy(p=>p.Key.Kind)
                            .ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
                        Assert.Equal(directCheckpoint.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary)
                            .ThenBy(p=>p.Key.Secondary).ToArray(),restoredCheckpoint.ReadResiduals().OrderBy(p=>p.Key.Kind)
                            .ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
                        // Dormant resources remain physical memory, not
                        // transfer rights. Restore into a smaller roster,
                        // recover once, then restore back to the full one.
                        var dormantCheckpoint=bothHistory.CaptureCheckpoint();
                        var restoredDormant=secondOnly.Restore(dormantCheckpoint);
                        var restoredDormantOpening=secondOnly.Freeze(secondLands,autonomyReference,autonomyLaw,
                            restoredDormant,250_000U);
                        Assert.Equal(dormantOpening.Sellers[otherOwner].Autonomy.Graph.Links.ToArray(),
                            restoredDormantOpening.Sellers[otherOwner].Autonomy.Graph.Links.ToArray());
                        var dormantFromCheckpoint=secondOnly.Next(restoredDormantOpening,conversion.CargoUnitCode,
                            new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
                                {[otherOwner]=Array.Empty<FoundationAutonomyDeliveryEvidence>()},4U,2U);
                        Assert.Equal(dormantIdle.Quotes.ToArray(),dormantFromCheckpoint.Quotes.ToArray());
                        var reappeared=sharedHistoryScope.Restore(dormantFromCheckpoint.CaptureCheckpoint());
                        var reappearedOpening=sharedHistoryScope.Freeze(landsForHistory,autonomyReference,autonomyLaw,
                            reappeared,250_000U);
                        foreach(var civ in roster)
                            Assert.Equal(restored.Sellers[civ].Autonomy.Graph.Links.ToArray(),
                                reappearedOpening.Sellers[civ].Autonomy.Graph.Links.ToArray());
                        Assert.Throws<ArgumentException>(()=>new SuefAquaticResourceScope.Shared(
                            new Dictionary<CivilizationId,SuefAquaticResourceScope>{[otherOwner]=conflictingScope})
                            .Restore(dormantCheckpoint));
                        // LAB09H: derive the next opening only from an
                        // actual preceding close and fixed logistics policy.
                        var cyclePolicy=new SuefEconomicCyclePolicy(conversion,
                            new FoundationLogisticsSensitivityReferences(50_000U,1_000_000U,500_000U),
                            1_000_000L,1_000_000UL,500_000UL,1UL,autonomyLaw,250_000U,4U,2U);
                        SuefEconomicCycle RunCycle(ulong ordinal,SuefEconomicCycle? preceding,
                            SuefEconomicCyclePolicy policyCycle,SuefAquaticResourceScope.Shared scopeCycle,
                            IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> landCycle,
                            FoundationPhysicalCommodityMarketInputs inputCycle)=>
                            SuefEconomicCycle.Close(ordinal,preceding,policyCycle,scopeCycle,landCycle,inputCycle,
                                taxes,roster,inputCycle.TotalActiveCapacityMicroPerTurn);
                        var cycleOne=RunCycle(1UL,null,cyclePolicy,fullScope,landsForHistory,groundInputs);
                        var manualOne=Close(fullScope.Freeze(landsForHistory,1UL,autonomyLaw,penalty:250_000U),groundInputs);
                        Assert.Equal(manualOne.Accounting.GrossSalesScaled,cycleOne.Result.Accounting.GrossSalesScaled);
                        Assert.Equal(manualOne.NextAquaticHistory.Quotes.ToArray(),cycleOne.Result.NextAquaticHistory.Quotes.ToArray());
                        var cycleTwo=RunCycle(2UL,cycleOne,cyclePolicy,commissionedShared,commissionedLands,groundInputs);
                        var manualTwoPrior=commissionedShared.Rebase(manualOne.NextAquaticHistory);
                        var manualTwo=Close(commissionedShared.Freeze(commissionedLands,1UL,autonomyLaw,manualTwoPrior,250_000U),groundInputs);
                        Assert.Equal(manualTwo.Accounting.GrossSalesScaled,cycleTwo.Result.Accounting.GrossSalesScaled);
                        Assert.Equal(manualTwo.Accounting.PhysicalFreightScaled,cycleTwo.Result.Accounting.PhysicalFreightScaled);
                        Assert.Equal(manualTwo.NextAquaticHistory.Quotes.ToArray(),cycleTwo.Result.NextAquaticHistory.Quotes.ToArray());
                        var replayTwo=RunCycle(2UL,cycleOne,cyclePolicy,rebuiltScope,commissionedLands,groundInputs);
                        Assert.Equal(cycleTwo.Result.Accounting.Lines.ToArray(),replayTwo.Result.Accounting.Lines.ToArray());
                        Assert.Equal(cycleTwo.Result.NextAquaticHistory.Quotes.ToArray(),replayTwo.Result.NextAquaticHistory.Quotes.ToArray());
                        Assert.Equal(cycleTwo.History.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary)
                            .ThenBy(p=>p.Key.Secondary).ToArray(),replayTwo.History.ReadResiduals().OrderBy(p=>p.Key.Kind)
                            .ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
                        var cycleThree=RunCycle(3UL,cycleTwo,cyclePolicy,commissionedShared,commissionedLands,idleInputs);
                        Assert.Equal(3UL,cycleThree.Ordinal);
                        Assert.Equal(0UL,cycleThree.Result.Market.SoldGoodsMicro);
                        Assert.All(cycleThree.Result.NextAquaticHistory.Quotes,q=>Assert.Equal(0UL,q.ObservedCargoMicro));
                        Assert.Throws<ArgumentException>(()=>RunCycle(2UL,null,cyclePolicy,fullScope,landsForHistory,groundInputs));
                        Assert.Throws<ArgumentException>(()=>RunCycle(3UL,cycleOne,cyclePolicy,fullScope,landsForHistory,groundInputs));
                        Assert.Throws<ArgumentException>(()=>RunCycle(1UL,cycleOne,cyclePolicy,fullScope,landsForHistory,groundInputs));
                        Assert.Throws<ArgumentException>(()=>RunCycle(2UL,cycleOne,cyclePolicy with { PenaltyMicro=0U },
                            fullScope,landsForHistory,groundInputs));
                        Assert.Throws<ArgumentException>(()=>RunCycle(2UL,cycleOne,cyclePolicy with { CongestionRelaxation=5U },
                            fullScope,landsForHistory,groundInputs));
                        Assert.Throws<ArgumentException>(()=>RunCycle(1UL,null,cyclePolicy with { SeaLearningCargoMicro=600_000UL },
                            fullScope,landsForHistory,groundInputs));
                        Assert.Throws<ArgumentException>(()=>RunCycle(1UL,null,cyclePolicy,closeScope,landsForHistory,groundInputs));
                        Console.WriteLine($"LAB09H consecutive={cycleThree.Ordinal} replay_equal=true idle_sold={cycleThree.Result.Market.SoldGoodsMicro}");
                        Console.WriteLine($"LAB09G sparse_surcharges={savedSurcharges.Count} sparse_residuals={savedResiduals.Count} active_profiles={fullGroundClose.NextAquaticHistory.Quotes.Count} dormant_surcharges={dormantCheckpoint.ReadSurcharges().Count} replay_equal=true");
                        Console.WriteLine($"LAB09F funded_free={fundedProfile.ForwardFreeHalfMicro} active_free={commissionedProfile.ForwardFreeHalfMicro} active_capacity={commissionedHistory.EffectiveReferenceCargoMicro} retained_surcharge={commissionedHistory.ForwardNextSurchargeHalfMicro}");
                        Console.WriteLine($"LAB09E ground_cargo={actualGroundCargo} ground_surcharge={groundQuote.ForwardNextSurchargeHalfMicro} next_ground={expectedGroundRate} sea_cargo={fullSeaClose.Market.RemoteGoodsMicro}");
                        Console.WriteLine($"LAB09D sold={twoClose.Market.SoldGoodsMicro} paid_stop_cargo={paidCloseAudit.CoastalScaleCargoMicro} own_stop_cargo={ownCloseAudit.CoastalScaleCargoMicro} shared_stop_cargo={bothActualCargo} idle_sold={idleClose.Market.SoldGoodsMicro}");
                        Console.WriteLine($"LAB08Y continuous_remote={noScaleMarket.RemoteGoodsMicro} scale_remote={withScaleMarket.RemoteGoodsMicro} stop_cargo={actualStopLoad.CargoMicro} next_remote={nextScaleMarket.RemoteGoodsMicro}");
                        Console.WriteLine($"LAB08X shared_coast_load={sharedCoastalLoad.ObservedCargoMicro} stop_only_load=1000000 shared_surcharge={sharedCoastalLoad.ForwardNextSurchargeHalfMicro} next_rate={nextScale.PhysicalHalfMicro}");
                        Console.WriteLine($"LAB08W scale_cargo={auditedScale.CoastalScaleCargoMicro} traversal_cargo={auditedScale.TraversalCargoMicro} owner_credit={auditedScale.ExternalTollsScaled}");
                        var tamperedLeg=fundedLeg with { OriginCapabilityMicro=primitiveLeg.OriginCapabilityMicro };
                        var tamperedStep=Assert.Single(fundedResult.Steps) with { MaritimeLeg=tamperedLeg };
                        Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefAutonomy(
                            fundedVoyage,conversion.CargoUnitCode,new[]{autonomyEvidence with
                                { Route=fundedResult with { Steps=new[]{tamperedStep} } }}));
                        Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefAutonomy(
                            primitiveVoyage,conversion.CargoUnitCode,new[]{autonomyEvidence}));
                        Assert.Null(ferryAutonomy.FindRoute(entry.Land,destination.Land));
                        // LAB08T: actual nonlinear receipts, not additive
                        // geometry prices, drive the next shared resource history.
                        var lagScope=VoyageScope(betterPort);
                        var lagInitial=lagScope.FreezeAutonomy(voyageLand,autonomyReference,autonomyLaw,null,250_000U);
                        var lagMarket=AllocateAutonomy(voyageInputs,lagInitial);
                        FoundationAutonomyDeliveryEvidence[] AutoTraffic(FoundationRiverShadowArm arm) =>
                            arm.Sales.Select(s=>new FoundationAutonomyDeliveryEvidence(s.Ordinal,s.Commodity,
                                conversion.CargoMicro(s.Commodity,s.GoodsMicro),conversion.CargoUnitCode,
                                FoundationMixedLocation.Ground(s.Source.FineStrategicCellId),
                                FoundationMixedLocation.Ground(s.Destination.FineStrategicCellId),s.AutonomyRoute!)).ToArray();
                        var lagEvidence=AutoTraffic(lagMarket);
                        var lagHistory=lagScope.NextAutonomy(lagInitial,conversion.CargoUnitCode,lagEvidence,4U,2U);
                        Assert.True(lagMarket.RemoteGoodsMicro>0UL);
                        Assert.Equal(3,lagHistory.Quotes.Count);
                        Assert.All(lagHistory.Quotes,q=>Assert.Equal(lagMarket.RemoteGoodsMicro,q.ObservedCargoMicro));
                        Assert.Equal(5,lagHistory.Memory.Count);
                        Assert.Contains(lagHistory.Memory,p=>p.Key.Kind==FoundationUseConsolidationKind.OpenSeaEdge);
                        Assert.Contains(lagHistory.Memory,p=>p.Key.Kind==FoundationUseConsolidationKind.MouthSeaHalf);
                        var lagNext=lagScope.FreezeAutonomy(voyageLand,autonomyReference,autonomyLaw,lagHistory,250_000U);
                        var lagRoute=lagNext.FindRoute(entry.Land,destination.Land)!.Route;
                        var lagLeg=Assert.Single(lagRoute.Steps).MaritimeLeg!;
                        Assert.Equal(fundedLeg.SeaPhysicalHalfMicro,lagLeg.SeaPhysicalHalfMicro);
                        Assert.True(lagLeg.SeaConsolidationHalfMicro>0UL);
                        Assert.Equal(3UL,lagLeg.DistanceHalfEdges);
                        var lagNextMarket=AllocateAutonomy(voyageInputs,lagNext);
                        Assert.Equal(lagNextMarket.GrossScaled,lagNextMarket.FreightScaled+lagNextMarket.TreasuryCreditScaled);
                        var idleLag=lagScope.NextAutonomy(lagNext,conversion.CargoUnitCode,
                            Array.Empty<FoundationAutonomyDeliveryEvidence>(),4U,2U);
                        Assert.All(idleLag.Quotes,q=>Assert.Equal(0UL,q.ObservedCargoMicro));
                        Assert.Throws<ArgumentException>(()=>VoyageScope(betterPort).NextAutonomy(lagInitial,
                            conversion.CargoUnitCode,lagEvidence,4U,2U));
                        Assert.Throws<InvalidOperationException>(()=>lagScope.NextAutonomy(lagInitial,conversion.CargoUnitCode,
                            new[]{autonomyEvidence with { Route=fundedResult with { Steps=new[]{tamperedStep} } }},4U,2U));
                        var bankLagScope=BankScope(noPrior,foreignBanks);
                        var bankLagOpening=bankLagScope.FreezeAutonomy(sharedLand,autonomyReference,autonomyLaw,null,250_000U);
                        var bankLagMarket=AllocateAutonomy(inputs,bankLagOpening);
                        var bankLagHistory=bankLagScope.NextAutonomy(bankLagOpening,conversion.CargoUnitCode,
                            AutoTraffic(bankLagMarket),4U,2U);
                        // The admitted graph includes idle longitudinal river
                        // resources. A same-reach ferry uses only its two banks.
                        Assert.True(bankLagMarket.RemoteGoodsMicro>0UL);
                        Assert.Equal(bankLagMarket.RemoteGoodsMicro,Assert.Single(bankLagHistory.Quotes,
                            q=>q.Profile.Resource==bankKeyA).ObservedCargoMicro);
                        Assert.Equal(bankLagMarket.RemoteGoodsMicro,Assert.Single(bankLagHistory.Quotes,
                            q=>q.Profile.Resource==bankKeyB).ObservedCargoMicro);
                        Assert.All(bankLagHistory.Quotes.Where(q=>q.Profile.Resource!=bankKeyA &&
                            q.Profile.Resource!=bankKeyB),q=>Assert.Equal(0UL,q.ObservedCargoMicro));
                        Assert.Equal(2,bankLagHistory.Quotes.Count(q=>q.ObservedCargoMicro>0UL));
                        var bankLagNext=bankLagScope.FreezeAutonomy(sharedLand,autonomyReference,autonomyLaw,bankLagHistory,250_000U);
                        Assert.Equal(200_000UL,Assert.Single(bankLagNext.Graph.Links,l=>l.SellerTariffHalfMicro!=0UL).SellerTariffHalfMicro);
                        Console.WriteLine($"LAB08T remote={lagMarket.RemoteGoodsMicro} next_remote={lagNextMarket.RemoteGoodsMicro} finite={lagHistory.Quotes.Count} memory={lagHistory.Memory.Count} sea_memory_half={lagLeg.SeaConsolidationHalfMicro}");
                        Console.WriteLine($"LAB08S sold={fundedAutoMarket.SoldGoodsMicro} primitive_remote={primitiveAutoMarket.RemoteGoodsMicro} funded_remote={fundedAutoMarket.RemoteGoodsMicro} paid_ferry_toll={autoBankMarket.TollScaled}");
                        Console.WriteLine($"LAB08R distance_half={fundedLeg.DistanceHalfEdges} primitive={primitiveResult.CostHalfMicro} funded={fundedResult.CostHalfMicro} reverse={fundedReverse.CostHalfMicro} ferry_tariff={ferryAutoLeg.TariffHalfMicro}");
                        Console.WriteLine($"LAB08Q bank={bankKeyA.Primary}/{bankKeyA.Secondary} tariff_half={bankRoute.ExternalTariffHalfMicro} owner_credit={bankMarket.TollScaled} river_goods={bankMarket.RiverGoodsMicro}");
                        Console.WriteLine($"LAB08P reach={edge.Id.Value} bank_a={bankKeyA.Primary} bank_b={bankKeyB.Primary} independent_capital=true ground_unchanged=true foreign_deferred=true");
                        Console.WriteLine($"LAB08O coast={coastEdge.FineStrategicEdgeId.Value} tariff_half={paidRoute.ExternalTariffHalfMicro} remote_goods={paidMarket.RemoteGoodsMicro} exact_owner_credit=true");
                        Console.WriteLine($"LAB08N own_built={ownBuilt.Services.Ports.Count} foreign_deferred={foreignRight.Rights.Count(p=>p.Right==SuefAquaticTerminalRight.ForeignBuiltRequiresSettlement)} foreign_executable={foreignRight.Services.Ports.Count(p=>p.Access==inPort.Access)}");
                        Console.WriteLine($"LAB08M prior=2 opening=3 eligible_ports={activated.Ports.Count} incomplete_ports={ownOnly.Ports.Count} ferry_goods={priorMarket.RiverGoodsMicro} blocked_ferry_goods={closedMarket.RiverGoodsMicro}");
                        Console.WriteLine($"LAB08L opening={opening.Territory.KnownTiles.Count} shared={expectedKnown.Length} seller={seller} ports={sharedWater.Ports.Count} market_parity=true");
                        Console.WriteLine($"LAB08K known_cells={knownSet.Count} water={knownServices.Water.Count} links={knownServices.Links.Count} admitted_ports={knownServices.Ports.Count} hidden_ports={hiddenServices.Ports.Count} ferry_goods={derivedMarket.RiverGoodsMicro}");
                        Console.WriteLine($"LAB08J sold={marketBefore.SoldGoodsMicro} ferry_goods={marketBefore.RiverGoodsMicro} ground_goods={marketAfter.RemoteGoodsMicro} exact_accounting=true native_allocator=true");
                        Console.WriteLine($"LAB08I shared_bank={riverBank.ObservedCargoMicro} river_half={riverHalf.ObservedCargoMicro} finite={history.Quotes.Count} learning={history.Memory.Count} next_ground_half={nextRoute.CostHalfMicro}");
                        Console.WriteLine($"LAB08H ferry_half={found[opposite]!.CostHalfMicro} ground_half={overland.CostHalfMicro} ocean_half={found[ocean]!.CostHalfMicro} indexed_locations={mixed.LocationCount} ground_tiles={topology.Cells.Count}");
                        Console.WriteLine($"LAB08G downstream_half={voyage.CostHalfMicro} upstream_half={reverseVoyage.CostHalfMicro} ferry_half={ferry.CostHalfMicro} terminal_links=2");
                        mixedWitness = true;
                        Console.WriteLine($"LAB06E mixed_witness river={edge.Id.Value} mouth={vertexId.Value} water={cell.Value}/{next.Value} banks={entry.Land.Value}/{destination.Land.Value}");
                        break;
                    }
                }
            }
        }
        var first = rivers[0].Residual.Edge;
        var distant = rivers.First(r => !topology.Edges[checked((int)first.Value - 1)].IncidentVertexIds
            .Intersect(topology.Edges[checked((int)r.Residual.Edge.Value - 1)].IncidentVertexIds).Any());
        Assert.Null(graph.LinkBetween(River(first), River(distant.Residual.Edge)));
        var frozen = topology.Cells.First(c => surface.SurfaceAt(c.Id) == FoundationFineSurfaceKind.FirmSeaIce);
        Assert.Null(graph.LinkBetween(River(first), Water(frozen.Id)));
        Assert.False(graph.IsPotentialAccess(new(frozen.Id, Water(frozen.Id))));
        Assert.Null(graph.LinkBetween(default, River(first)));
        Assert.True(riverJoins > 0);
        var belowMask = surface.Edges.Where(r => r.IsRiver && r.Residual.FlowRaw > 0 && r.Residual.FlowRaw < cutoff)
            .Select(r => r.Residual.Edge).FirstOrDefault(id => freight.QuoteReach(id).HasValue);
        Assert.True(belowMask.IsValid);
        var belowBank=topology.Edges[checked((int)belowMask.Value-1)].IncidentCellIds[0];
        var belowScout=new SuefMovementExplorationCandidate(surface,
            new PhysicalTacticalTileId(topology.Parameters,belowBank),cutoff);
        var belowKnowledge=admission.Capture(belowScout,Array.Empty<FoundationAquaticPortQuote>());
        Assert.Contains(River(belowMask),belowKnowledge.Water);
        Assert.Null(freight.QuoteWaterLink(River(first), Water(frozen.Id)));
        Assert.Null(freight.QuoteWaterLink(River(first), River(distant.Residual.Edge)));
        Console.WriteLine($"LAB08G below_visual_mask_quoted={belowMask.Value}");
        // A seed without a mixed witness is explicitly inconclusive, not
        // permission to invent a mouth or claim an operational voyage.
        Console.WriteLine($"LAB06E river_joins={riverJoins} ocean_mouth_contacts={mouths} lake_contacts={lakeContacts} mixed_witness={mixedWitness}");
    }

    private static void AuditSharedPhysicalLoad(SuefRetentionIntegratedCandidate surface,
        StrategicTopology topology, StrategicEdge river, FoundationAquaticBankAccess entry,
        FoundationAquaticLocation[] itinerary, FoundationAquaticBankAccess exit)
    {
        var probe = new SuefPhysicalLoadProbe(surface, 4_000_000);
        var a = new PhysicalTacticalTileId(topology.Parameters, river.IncidentCellIds[0]);
        var b = new PhysicalTacticalTileId(topology.Parameters, river.IncidentCellIds[1]);
        var scout = new SuefMovementExplorationCandidate(surface, a, 4_000_000);
        Assert.True(scout.KnownStepEffort(a, b).HasValue);
        var otherBank = new FoundationAquaticBankAccess(b.FineStrategicCellId, entry.Water);
        var ground = new[]
        {
            new SuefGroundCargoLeg(new[] { a, b }, 5UL),
            new SuefGroundCargoLeg(new[] { b, a }, 7UL),
            new SuefGroundCargoLeg(new[] { a, b, a }, 3UL)
        };
        var aquatic = new[]
        {
            new SuefAquaticCargoLeg(entry, itinerary, exit, 10UL),
            new SuefAquaticCargoLeg(exit, itinerary.Reverse().ToArray(), entry, 7UL),
            new SuefAquaticCargoLeg(entry, new[] { entry.Water }, otherBank, 4UL)
        };
        var result = probe.Project(scout, ground, aquatic);
        var rows = result.ToDictionary(x => x.Resource, x => x.CargoMicro);
        var junction = new SuefAquaticContinuityProbe(surface, 4_000_000)
            .LinkBetween(itinerary[0], itinerary[1])!;
        var half = Assert.Single(junction.RiverHalves);
        Assert.Equal(5, rows.Count);
        Assert.Equal(18UL, rows[new(FoundationLogisticsResourceKind.GroundCrossing, river.Id.Value)]);
        Assert.Equal(21UL, rows[new(FoundationLogisticsResourceKind.RiverBankAccess, entry.Land.Value, entry.Water.Ordinal)]);
        Assert.Equal(4UL, rows[new(FoundationLogisticsResourceKind.RiverBankAccess, otherBank.Land.Value, otherBank.Water.Ordinal)]);
        Assert.Equal(17UL, rows[new(FoundationLogisticsResourceKind.MaritimeAccess, exit.Land.Value, exit.Water.Ordinal)]);
        Assert.Equal(17UL, rows[new(FoundationLogisticsResourceKind.RiverHalfReach, half.Edge.Value, half.Endpoint.Value)]);
        Assert.Equal(result.ToArray(), probe.Project(scout, ground.Reverse(), aquatic.Reverse()).ToArray());
        Assert.Equal(a, scout.Position);
        Assert.Equal(0L, scout.EffortSpent);
        Assert.Throws<ArgumentException>(() => probe.Project(scout,
            new[] { new SuefGroundCargoLeg(new[] { a, a }, 1UL) }, Array.Empty<SuefAquaticCargoLeg>()));
        Assert.Throws<ArgumentException>(() => probe.Project(scout, ground,
            new[] { new SuefAquaticCargoLeg(entry, new[] { entry.Water, entry.Water }, exit, 1UL) }));
        Assert.Throws<OverflowException>(() => probe.Project(scout,
            new[] { new SuefGroundCargoLeg(new[] { a, b }, ulong.MaxValue),
                new SuefGroundCargoLeg(new[] { b, a }, 1UL) }, Array.Empty<SuefAquaticCargoLeg>()));
        Assert.Equal(result.ToArray(), probe.Project(scout, ground, aquatic).ToArray());
        Console.WriteLine($"LAB07A shared_ground=18 river_bank=21 opposite_bank=4 maritime_bank=17 mouth_half=17 finite_resources={rows.Count}");
        AuditPhysicalCongestion(result);
        var memory = probe.ProjectWithConsolidation(scout, ground, aquatic);
        Assert.Equal(result.ToArray(), memory.Finite.ToArray());
        Assert.Equal(memory.Observed.ToArray(), probe.ProjectWithConsolidation(
            scout, ground.Reverse(), aquatic.Reverse()).Observed.ToArray());
        AuditPhysicalConsolidation(memory.Observed, result, itinerary);
    }

    private static void AuditPhysicalConsolidation(
        IReadOnlyDictionary<FoundationUseConsolidationKey, ulong> observed,
        IReadOnlyList<FoundationLogisticsResourceLoad> finite,
        FoundationAquaticLocation[] itinerary)
    {
        const uint scale = FoundationGroundUseConsolidationPreview.ShareScale;
        const uint groundPenalty = 250_000U, relaxation = 2U;
        const ulong baseCost = 100_000UL, naturalCargo = 20UL;
        Assert.Equal(7, observed.Count);
        foreach (var row in finite)
            Assert.Equal(row.CargoMicro, observed[FoundationUniversalUseConsolidationPreview.Finite(row.Resource)]);
        var mouth = new FoundationUseConsolidationKey(FoundationUseConsolidationKind.MouthSeaHalf,
            itinerary[0].Ordinal, itinerary[1].Ordinal);
        var sea = new FoundationUseConsolidationKey(FoundationUseConsolidationKind.OpenSeaEdge,
            Math.Min(itinerary[1].Ordinal, itinerary[2].Ordinal), Math.Max(itinerary[1].Ordinal, itinerary[2].Ordinal));
        Assert.Equal(17UL, observed[mouth]);
        Assert.Equal(17UL, observed[sea]);
        var river = observed.Keys.Single(k => k.Kind == FoundationUseConsolidationKind.RiverHalfReach);
        Assert.Equal(17UL, observed[river]);
        var ground = observed.Keys.Single(k => k.Kind == FoundationUseConsolidationKind.GroundCrossing);

        // Explicit references for this small fixture, NOT ocean capacity or
        // calibrated geography. No second congestion resource for water.
        var references = observed.Keys.ToDictionary(k => k, _ => naturalCargo);
        var empty = new Dictionary<FoundationUseConsolidationKey, uint>();
        var used = FoundationUniversalUseConsolidationPreview.Next(references, observed, empty, relaxation);
        Assert.Equal(7, used.Count);
        foreach (var row in observed)
        {
            Assert.Equal(FoundationGroundUseConsolidationPreview.NextResidualShare(
                scale, row.Value, naturalCargo, relaxation), used[row.Key]);
            Assert.InRange(used[row.Key], 1U, scale - 1U);
        }
        Assert.Equal(used[river], used[mouth]);
        Assert.Equal(used[river], used[sea]);
        var idle = FoundationUniversalUseConsolidationPreview.Next(references,
            new Dictionary<FoundationUseConsolidationKey, ulong>(), used, relaxation);
        foreach (var row in used)
            Assert.Equal(row.Value + (scale - row.Value + 3U) / 4U, idle.GetValueOrDefault(row.Key, scale));
        // Relative amplitudes apply to the SAME 25% ground reference,
        // not to the full cost as independent 40% and 10% penalties.
        foreach (var key in observed.Keys)
        {
            uint penalty = key.Kind switch
            {
                FoundationUseConsolidationKind.RiverHalfReach => 100_000U,
                FoundationUseConsolidationKind.OpenSeaEdge or FoundationUseConsolidationKind.MouthSeaHalf => 25_000U,
                _ => 250_000U
            };
            Assert.Equal(penalty, FoundationUniversalUseConsolidationPreview.PenaltyMicro(key.Kind, groundPenalty));
            ulong virgin = FoundationUniversalUseConsolidationPreview.Quote(key.Kind, baseCost, groundPenalty, scale);
            ulong familiar = FoundationUniversalUseConsolidationPreview.Quote(key.Kind, baseCost, groundPenalty, used[key]);
            Assert.True(familiar < virgin);
            Assert.Equal(baseCost, FoundationUniversalUseConsolidationPreview.Quote(key.Kind, baseCost, groundPenalty, 0U));
        }
        // Add the independent congestion surcharge computed on the
        // unpenalized free rate; never multiply both penalties together.
        ulong surcharge = FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(
            baseCost, observed[ground], naturalCargo, 1_000_000U) - baseCost;
        ulong memoryQuote = FoundationUniversalUseConsolidationPreview.Quote(ground.Kind, baseCost, groundPenalty, used[ground]);
        ulong combined = checked(memoryQuote + surcharge);
        Assert.Equal(checked(baseCost + (memoryQuote - baseCost) + surcharge), combined);
        Console.WriteLine($"LAB07C finite={finite.Count} memory={observed.Count} sea_load={observed[sea]} mouth_load={observed[mouth]} ground_residual={used[ground]} river_residual={used[river]} sea_residual={used[sea]} idle_sea_residual={idle.GetValueOrDefault(sea, scale)} ground_quote={memoryQuote} congestion_surcharge={surcharge} combined_quote={combined}");
    }

    private static void AuditPhysicalCongestion(IReadOnlyList<FoundationLogisticsResourceLoad> loads)
    {
        // Same resource identities and aggregated loads as LAB-07A.
        // Explicit, synthetic references in half-money-micro/cargo units:
        // not geographical calibration or operating freight.
        const uint relaxation = 4U;
        var sensitivity = new FoundationLogisticsSensitivityReferences(50_000U, 1_000_000U, 500_000U);
        var profiles = loads.Select(row => row.Resource.Kind switch
        {
            FoundationLogisticsResourceKind.GroundCrossing =>
                new FoundationLogisticsResourceProfile(row.Resource, 1_000_000UL, 1_000_000UL,
                    20UL, sensitivity.GroundMicro),
            FoundationLogisticsResourceKind.MaritimeAccess or FoundationLogisticsResourceKind.RiverBankAccess =>
                new FoundationLogisticsResourceProfile(row.Resource, 2_000_000UL, 2_000_000UL,
                    20UL, sensitivity.PortMicro),
            FoundationLogisticsResourceKind.RiverHalfReach =>
                new FoundationLogisticsResourceProfile(row.Resource, 500_000UL, 1_000_000UL,
                    20UL, sensitivity.RiverMicro),
            _ => throw new InvalidOperationException("Unexpected finite resource.")
        }).ToArray();
        var first = FoundationLogisticsResourceCongestionPreview.Next(profiles, loads, relaxation);
        Assert.Equal(loads.Count, first.Count);
        foreach (var quote in first)
        {
            var profile = quote.Profile;
            Assert.Equal(loads.Single(l => l.Resource == profile.Resource).CargoMicro, quote.ObservedCargoMicro);
            Assert.Equal(20UL, quote.EffectiveReferenceCargoMicro);
            Assert.True(quote.ForwardNextSurchargeHalfMicro > 0UL);
            Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                profile.ForwardFreeHalfMicro, 0UL, quote.ObservedCargoMicro, 20UL,
                profile.PrimitiveSensitivityMicro, relaxation), quote.ForwardNextSurchargeHalfMicro);
            Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                profile.ReverseFreeHalfMicro, 0UL, quote.ObservedCargoMicro, 20UL,
                profile.PrimitiveSensitivityMicro, relaxation), quote.ReverseNextSurchargeHalfMicro);
            if (profile.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach)
                Assert.True(quote.ReverseNextSurchargeHalfMicro > quote.ForwardNextSurchargeHalfMicro);
            else
                Assert.Equal(quote.ForwardNextSurchargeHalfMicro, quote.ReverseNextSurchargeHalfMicro);
        }
        var ground = first.Single(q => q.Profile.Resource.Kind == FoundationLogisticsResourceKind.GroundCrossing);
        var river = first.Single(q => q.Profile.Resource.Kind == FoundationLogisticsResourceKind.RiverHalfReach);
        var port = first.Single(q => q.Profile.Resource.Kind == FoundationLogisticsResourceKind.MaritimeAccess);
        var banks = first.Where(q => q.Profile.Resource.Kind == FoundationLogisticsResourceKind.RiverBankAccess)
            .OrderBy(q => q.ObservedCargoMicro).ToArray();
        Assert.Equal(2, banks.Length);
        Assert.True(banks[0].ForwardNextSurchargeHalfMicro < banks[1].ForwardNextSurchargeHalfMicro);
        // Equal load and identical test profile yield equal port response
        // regardless of whether the access is fluvial or maritime.
        var matchedPorts = loads.Select(l => l.Resource == banks[0].Profile.Resource
            ? l with { CargoMicro = port.ObservedCargoMicro } : l).ToArray();
        var matched = FoundationLogisticsResourceCongestionPreview.Next(profiles, matchedPorts, relaxation);
        Assert.Equal(port.ForwardNextSurchargeHalfMicro,
            matched.Single(q => q.Profile.Resource == banks[0].Profile.Resource).ForwardNextSurchargeHalfMicro);
        // Omitted loads represent idle resources, not deleted resources.
        var idle = FoundationLogisticsResourceCongestionPreview.Next(profiles,
            Array.Empty<FoundationLogisticsResourceLoad>(), relaxation, first);
        foreach (var quote in idle)
        {
            var previous = first.Single(q => q.Profile.Resource == quote.Profile.Resource);
            Assert.Equal(0UL, quote.ObservedCargoMicro);
            Assert.True(quote.ForwardNextSurchargeHalfMicro < previous.ForwardNextSurchargeHalfMicro);
            Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
                quote.Profile.ForwardFreeHalfMicro, previous.ForwardNextSurchargeHalfMicro,
                0UL, 20UL, quote.Profile.PrimitiveSensitivityMicro, relaxation),
                quote.ForwardNextSurchargeHalfMicro);
        }
        // One explicit completed-capital counterfactual. Reuse the cost
        // response and the congestion preview's existing universal capacity.
        // Keep the old surcharge in money units, not a new zero history.
        const ulong capital = 300UL, reference = 100UL;
        ulong free = FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            ground.Profile.ForwardFreeHalfMicro, capital, reference);
        var upgraded = ground.Profile with
        {
            ForwardFreeHalfMicro = free, ReverseFreeHalfMicro = free,
            ActivatedCapitalMoneyMicro = capital, ReferenceConstructionMoneyMicro = reference
        };
        var changed = profiles.Select(p => p.Resource == upgraded.Resource ? upgraded : p).ToArray();
        var next = FoundationLogisticsResourceCongestionPreview.Next(changed, loads, relaxation, first);
        var improved = next.Single(q => q.Profile.Resource == upgraded.Resource);
        var fresh = FoundationLogisticsResourceCongestionPreview.Next(changed, loads, relaxation)
            .Single(q => q.Profile.Resource == upgraded.Resource);
        Assert.Equal(500_000UL, free);
        Assert.Equal(40UL, improved.EffectiveReferenceCargoMicro);
        Assert.Equal(ground.ObservedCargoMicro, improved.ObservedCargoMicro);
        Assert.True(improved.ForwardNextSurchargeHalfMicro > fresh.ForwardNextSurchargeHalfMicro);
        Assert.True(improved.ForwardNextRateHalfMicro < ground.ForwardNextRateHalfMicro);
        Assert.Equal(FoundationCapitalSensitiveCongestionPreview.NextSurcharge(
            free, ground.ForwardNextSurchargeHalfMicro, ground.ObservedCargoMicro,
            40UL, upgraded.PrimitiveSensitivityMicro, relaxation, capital, reference),
            improved.ForwardNextSurchargeHalfMicro);
        var unchanged = FoundationLogisticsResourceCongestionPreview.Next(profiles, loads, relaxation, first);
        Assert.Equal(unchanged.Where(q => q.Profile.Resource != upgraded.Resource).ToArray(),
            next.Where(q => q.Profile.Resource != upgraded.Resource).ToArray());
        Assert.Equal(first.ToArray(), FoundationLogisticsResourceCongestionPreview.Next(
            profiles.Reverse(), loads.Reverse(), relaxation).ToArray());
        Console.WriteLine($"LAB07B resources={first.Count} ground_surcharge={ground.ForwardNextSurchargeHalfMicro} river_down={river.ForwardNextSurchargeHalfMicro} river_up={river.ReverseNextSurchargeHalfMicro} port_surcharge={port.ForwardNextSurchargeHalfMicro} idle_ground={idle.Single(q => q.Profile.Resource == upgraded.Resource).ForwardNextSurchargeHalfMicro} upgraded_capacity={improved.EffectiveReferenceCargoMicro} upgraded_rate={improved.ForwardNextRateHalfMicro} retained_surcharge={improved.ForwardNextSurchargeHalfMicro} fresh_surcharge={fresh.ForwardNextSurchargeHalfMicro}");
    }

    private static void AuditAquaticInfrastructure(SuefRetentionIntegratedCandidate surface,
        StrategicTopology topology)
    {
        const long cutoff = 4_000_000;
        // Existing coastal-band policy, explicit test vectors only.
        var operation = new FoundationNaturalTransportSeedingPolicy(
            new(1_000_000UL, 1_000_000UL), new(2_000_000UL, 500_000UL),
            new(100_000UL, ulong.MaxValue), 0UL);
        var money = new FoundationMonetaryConstructionPolicy(100UL, 100UL, 100UL, 0UL);
        var probe = new SuefAquaticInfrastructureProbe(surface, cutoff, operation, money);
        FoundationFineSurfaceKind Surface(StrategicCellId id) => surface.SurfaceAt(id);
        PhysicalTacticalEdgeId Id(StrategicEdgeId id) => new(topology.Parameters, id);
        var river = surface.MaterializedRivers(cutoff).First();
        var edge = topology.Edges[checked((int)river.Residual.Edge.Value - 1)];
        var reading = probe.Inspect(Id(edge.Id));
        Assert.True(reading.IsLandCrossing);
        Assert.False(reading.IsOpenWaterCrossing);
        Assert.Equal(2, reading.PotentialPorts.Count);
        Assert.Equal(2, reading.RiverHalves.Count);
        Assert.Equal(edge.IncidentCellIds.OrderBy(x => x.Value).ToArray(),
            reading.PotentialPorts.Select(p => p.Access.Land).OrderBy(x => x.Value).ToArray());
        Assert.All(reading.PotentialPorts, p =>
        {
            Assert.Equal(FoundationAquaticLocation.River(edge.Id), p.Access.Water);
            Assert.Equal(2_000_000UL, p.EffectiveUnitCostMicro);
            Assert.Equal(500_000UL, p.ReferenceCargoMicro);
            Assert.Null(p.HypotheticalOwner);
        });
        Assert.NotEqual(reading.PotentialPorts[0].Access, reading.PotentialPorts[1].Access);
        Assert.All(reading.RiverHalves, h => Assert.Equal(edge.Id, h.Edge));
        Assert.Equal(edge.IncidentVertexIds.OrderBy(x => x.Value).ToArray(),
            reading.RiverHalves.Select(h => h.Endpoint).OrderBy(x => x.Value).ToArray());
        // Investment quote for one bank does not change the other bank or
        // the transverse road stock. Not a funding or authorization event.
        var hypothetical = reading.PotentialPorts[0] with
        {
            HypotheticalActivatedCapitalMicro = 300UL,
            HypotheticalOwner = new CivilizationId(1UL)
        };
        Assert.Equal(1_000_000UL, hypothetical.EffectiveUnitCostMicro);
        Assert.Equal(2_000_000UL, reading.PotentialPorts[1].EffectiveUnitCostMicro);
        Assert.All(probe.Inspect(Id(edge.Id)).PotentialPorts,
            p => Assert.Equal(0UL, p.HypotheticalActivatedCapitalMicro));

        var coast = topology.Edges.First(e => e.IncidentCellIds.Any(x => Surface(x) == FoundationFineSurfaceKind.Land) &&
            e.IncidentCellIds.Any(x => Surface(x) == FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(x)));
        var coastReading = probe.Inspect(Id(coast.Id));
        var port = Assert.Single(coastReading.PotentialPorts);
        Assert.Equal(coast.IncidentCellIds.Single(x => Surface(x) == FoundationFineSurfaceKind.Land), port.Access.Land);
        Assert.Equal(FoundationAquaticLocation.Sea(coast.IncidentCellIds.Single(x =>
            Surface(x) == FoundationFineSurfaceKind.OpenWater)), port.Access.Water);
        Assert.Equal(reading.PotentialPorts[0].NaturalUnitCostMicro, port.NaturalUnitCostMicro);
        Assert.Equal(reading.PotentialPorts[0].ReferenceConstructionMoneyMicro, port.ReferenceConstructionMoneyMicro);
        Assert.False(coastReading.IsLandCrossing);
        Assert.False(coastReading.IsOpenWaterCrossing);
        Assert.Empty(coastReading.RiverHalves);
        var open = topology.Edges.First(e => e.IncidentCellIds.All(x => Surface(x) == FoundationFineSurfaceKind.OpenWater));
        var openReading = probe.Inspect(Id(open.Id));
        Assert.True(openReading.IsOpenWaterCrossing);
        Assert.False(openReading.IsLandCrossing);
        Assert.Empty(openReading.PotentialPorts);
        Assert.Empty(openReading.RiverHalves);
        var ice = topology.Edges.First(e => e.IncidentCellIds.Any(x => Surface(x) == FoundationFineSurfaceKind.FirmSeaIce));
        var iceReading = probe.Inspect(Id(ice.Id));
        Assert.False(iceReading.IsOpenWaterCrossing);
        Assert.False(iceReading.IsLandCrossing);
        Assert.Empty(iceReading.PotentialPorts);
        Assert.Empty(iceReading.RiverHalves);
        var lake = topology.Edges.FirstOrDefault(e =>
            e.IncidentCellIds.Any(x => surface.IsProposedLake(x) && Surface(x) == FoundationFineSurfaceKind.OpenWater) &&
            e.IncidentCellIds.Any(x => Surface(x) == FoundationFineSurfaceKind.Land));
        if (lake is not null)
        {
            var lakeReading = probe.Inspect(Id(lake.Id));
            var lakePort = Assert.Single(lakeReading.PotentialPorts);
            Assert.Equal(FoundationAquaticLocation.Sea(lake.IncidentCellIds.Single(x => surface.IsProposedLake(x))),
                lakePort.Access.Water);
            Assert.Empty(lakeReading.RiverHalves);
        }
        Assert.Throws<ArgumentException>(() => probe.Inspect(default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SuefAquaticInfrastructureProbe(surface, 0, operation, money));
        Console.WriteLine($"LAB06D river_edge={edge.Id.Value} banks={reading.PotentialPorts.Count} half_reaches={reading.RiverHalves.Count} coast={coast.Id.Value} open_water={open.Id.Value} ice={ice.Id.Value} lake_port_witness={(lake is not null)} port_cost={port.EffectiveUnitCostMicro} hypothetical_bank_cost={hypothetical.EffectiveUnitCostMicro}");
    }

    private static void AuditPhysicalInfrastructure(SuefRetentionIntegratedCandidate surface,
        SuefMovementExplorationCandidate scout, PhysicalTacticalTileId[] crossing)
    {
        Assert.True(crossing.Length >= 3);
        var a = crossing[0];
        var b = crossing[1];
        var c = crossing[2];
        var ledger = new SuefPhysicalInfrastructureCandidate(surface);
        var route = new[] { a, b, c };
        var reverse = route.Reverse().ToArray();
        var loop = new[] { a, b, a, b, c };
        var footprint = ledger.KnownFootprint(scout, route);
        Assert.Collection(footprint, _ => { }, _ => { });
        Assert.Equal(footprint.ToArray(), ledger.KnownFootprint(scout, reverse).ToArray());
        Assert.Equal(footprint.ToArray(), ledger.KnownFootprint(scout, loop).ToArray());
        var ab = Assert.Single(ledger.KnownFootprint(scout, new[] { a, b }));
        var bc = Assert.Single(ledger.KnownFootprint(scout, new[] { b, c }));
        Assert.NotEqual(ab, bc);
        AuditActivatedConstructionProjection(ledger, scout, route, ab, bc);
        SuefMonetaryRoutingAudit.Run(surface, ledger, scout);
        Assert.Equal(0L, ledger.TotalCompletedCapital);
        Assert.Equal(0L, ledger.ExistingFootprintCapital(scout, route));
        var position = scout.Position;
        var known = scout.KnownTiles.ToArray();
        int steps = scout.StepCount;
        long spent = scout.EffortSpent;
        long effort = RouteEffort(scout, route);
        Assert.Equal(ab, ledger.RecordCompletedIncrement(scout, a, b, 100));
        // Same asset reused from the reverse direction, not a second stock.
        Assert.Equal(ab, ledger.RecordCompletedIncrement(scout, b, a, 25));
        Assert.Equal(bc, ledger.RecordCompletedIncrement(scout, b, c, 50));
        Assert.Equal(125L, ledger.CompletedCapitalAt(ab));
        Assert.Equal(50L, ledger.CompletedCapitalAt(bc));
        Assert.Equal(175L, ledger.TotalCompletedCapital);
        Assert.Equal(2, ledger.InvestedEdgeCount);
        Assert.Equal(125L, ledger.ExistingFootprintCapital(scout, new[] { a, b }));
        Assert.Equal(175L, ledger.ExistingFootprintCapital(scout, route));
        Assert.Equal(175L, ledger.ExistingFootprintCapital(scout, reverse));
        Assert.Equal(175L, ledger.ExistingFootprintCapital(scout, loop));
        Assert.Throws<ArgumentOutOfRangeException>(() => ledger.RecordCompletedIncrement(scout, a, b, 0));
        Assert.Throws<ArgumentException>(() => ledger.RecordCompletedIncrement(scout, a, default, 1));
        Assert.Throws<ArgumentException>(() => ledger.KnownFootprint(scout, new[] { a, b, b }));
        Assert.Throws<ArgumentException>(() => ledger.CompletedCapitalAt(default));
        Assert.Throws<OverflowException>(() => ledger.RecordCompletedIncrement(scout, a, b, long.MaxValue));
        Assert.Equal(175L, ledger.TotalCompletedCapital);
        Assert.Equal(125L, ledger.CompletedCapitalAt(ab));
        Assert.Equal(2, ledger.InvestedEdgeCount);
        // Capital ledger alone does not activate a movement benefit.
        Assert.Equal(effort, RouteEffort(scout, route));
        Assert.Equal(position, scout.Position);
        Assert.Equal(known, scout.KnownTiles.ToArray());
        Assert.Equal(steps, scout.StepCount);
        Assert.Equal(spent, scout.EffortSpent);
        Console.WriteLine($"LAB06A physical_assets={ledger.InvestedEdgeCount} capital={ledger.TotalCompletedCapital} reverse_capital={ledger.ExistingFootprintCapital(scout, reverse)} loop_capital={ledger.ExistingFootprintCapital(scout, loop)}");
    }

    private static void AuditActivatedConstructionProjection(
        SuefPhysicalInfrastructureCandidate footprintProvider, SuefMovementExplorationCandidate scout,
        PhysicalTacticalTileId[] route, PhysicalTacticalEdgeId ab, PhysicalTacticalEdgeId bc)
    {
        // Synthetic successive snapshots of the EXISTING runtime project
        // contract, using actual physical crossing IDs from the G48 fixture.
        // This does not execute funding or activation events.
        var investor = new CivilizationId(1UL);
        var quote = FoundationConstructionWorkPolicy.Quote(100UL, 1_000_000UL);
        var funded = new FoundationConstructionProject(1UL, ab, investor,
            quote.FundedMoneyMicro, quote.RequiredEffortMicro, 0UL);
        var partial = quote.Apply(40UL);
        var finished = partial.Progress.Apply(100UL);
        Assert.Equal(60UL, finished.UsedEffortMicro);
        Assert.Equal(40UL, finished.UnusedEffortMicro);
        Assert.True(finished.Progress.IsComplete);
        var completed = funded with { CompletedWorkMicro = finished.Progress.CompletedEffortMicro };
        var activated = completed with { IsActivated = true };

        IReadOnlyDictionary<PhysicalTacticalEdgeId, ulong> Project(
            params FoundationConstructionProject[] projects) =>
            SuefActivatedProjectCapitalProbe.ByFootprint(
                footprintProvider.KnownFootprint(scout, route),
                new FoundationConstructionRuntimeState(projects));
        Assert.Equal(0UL, Project(funded)[ab]);
        Assert.Equal(0UL, Project(funded with { CompletedWorkMicro = partial.Progress.CompletedEffortMicro })[ab]);
        Assert.Equal(0UL, Project(completed)[ab]);
        Assert.Equal(100UL, Project(activated)[ab]);
        var upgrade = new FoundationConstructionProject(2UL, ab, investor, 25UL, 25UL, 25UL, true);
        var second = new FoundationConstructionProject(3UL, bc, investor, 50UL, 50UL, 50UL, true);
        var pending = new FoundationConstructionProject(4UL, ab, investor, 80UL, 80UL, 0UL);
        var snapshot = new FoundationConstructionRuntimeState(new[] { pending, second, upgrade, activated });
        var stock = Project(pending, second, upgrade, activated);
        Assert.Equal(125UL, stock[ab]);
        Assert.Equal(50UL, stock[bc]);
        Assert.Equal(2, stock.Count);
        var reversed = SuefActivatedProjectCapitalProbe.ByFootprint(
            footprintProvider.KnownFootprint(scout, route.Reverse().ToArray()), snapshot);
        Assert.Equal(stock.OrderBy(x => x.Key.FineStrategicEdgeId.Value).ToArray(),
            reversed.OrderBy(x => x.Key.FineStrategicEdgeId.Value).ToArray());
        var repeated = SuefActivatedProjectCapitalProbe.ByFootprint(new[] { ab, bc, ab }, snapshot);
        Assert.Equal(125UL, repeated[ab]);
        Assert.Equal(50UL, repeated[bc]);
        Assert.Equal(0L, footprintProvider.TotalCompletedCapital);
        Assert.Throws<ArgumentException>(() => SuefActivatedProjectCapitalProbe.ByFootprint(
            new[] { ab }, FoundationConstructionRuntimeState.Uninitialized));
        Assert.Throws<ArgumentException>(() => SuefActivatedProjectCapitalProbe.ByFootprint(
            new[] { default(PhysicalTacticalEdgeId) }, snapshot));
        // Use the current capital response without changing it. Explicit
        // reference numbers are a test vector, not geographic calibration.
        const ulong referenceCost = 1_000_000UL, referenceCapital = 100UL;
        ulong before = FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            referenceCost, Project(completed)[ab], referenceCapital);
        ulong after = FoundationInfrastructureCapitalResponse.ProjectUnitCost(
            referenceCost, stock[ab], referenceCapital);
        Assert.Equal(referenceCost, before);
        Assert.Equal(666_666UL, after);
        Assert.Equal(4, snapshot.Projects.Count);
        Assert.False(snapshot.Projects.Single(p => p.Id == 4UL).IsActivated);
        AuditPhysicalRouteFreight(footprintProvider, scout, route, ab, bc, investor, stock);
        Console.WriteLine($"LAB06B activated_ab={stock[ab]} activated_bc={stock[bc]} pending_ab={pending.FundedMoneyMicro} residual_work={finished.UnusedEffortMicro} reference_cost={before} projected_cost={after}");
    }

    private static void AuditPhysicalRouteFreight(
        SuefPhysicalInfrastructureCandidate footprintProvider, SuefMovementExplorationCandidate scout,
        PhysicalTacticalTileId[] route, PhysicalTacticalEdgeId ab, PhysicalTacticalEdgeId bc,
        CivilizationId investor, IReadOnlyDictionary<PhysicalTacticalEdgeId, ulong> activated)
    {
        // Actual LAB crossing IDs, explicit economic test vector. This
        // two-row standalone inventory is NOT deployed to a WorldState.
        // The existing project subtotal is input only to build the fixture;
        // never add it again to the committed transport stock.
        var natural = PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[]
        {
            new PhysicalTransportEdgeRuntimeRecord(ab, PhysicalTransportOwnershipKind.NoInfrastructure,
                null, 1_000_000UL, 1_000_000UL, 0UL, 100UL),
            new PhysicalTransportEdgeRuntimeRecord(bc, PhysicalTransportOwnershipKind.NoInfrastructure,
                null, 2_000_000UL, 500_000UL, 0UL, 100UL)
        });
        var first = natural.RecordMoneyInvestment(investor, ab, activated[ab]);
        var both = first.RecordMoneyInvestment(investor, bc, activated[bc]);
        SuefPhysicalRouteFreightObservation Read(PhysicalTransportInfrastructureRuntimeState inventory,
            IReadOnlyList<PhysicalTacticalTileId> tiles) =>
            SuefPhysicalRouteFreightProbe.Observe(footprintProvider, scout, tiles, inventory);
        var baseline = Read(natural, route);
        var one = Read(first, route);
        var result = Read(both, route);
        Assert.Equal(3_000_000UL, baseline.FreeCostMicro);
        Assert.Equal(500_000UL, baseline.LegacyBottleneckCargoMicro);
        Assert.Equal(500_000UL, baseline.UniversalBottleneckCargoMicro);
        Assert.Equal(2_666_666UL, one.FreeCostMicro);
        Assert.Equal(baseline.LegacyBottleneckCargoMicro, one.LegacyBottleneckCargoMicro);
        Assert.Equal(baseline.UniversalBottleneckCargoMicro, one.UniversalBottleneckCargoMicro);
        Assert.Equal(2_299_659UL, result.FreeCostMicro);
        Assert.Equal(645_284UL, result.LegacyBottleneckCargoMicro);
        Assert.Equal(612_372UL, result.UniversalBottleneckCargoMicro);
        Assert.Equal(2, result.Crossings.Count);
        Assert.Equal(ab, result.Crossings[0]);
        Assert.Equal(bc, result.Crossings[1]);
        var reverse = Read(both, route.Reverse().ToArray());
        Assert.Equal(result.FreeCostMicro, reverse.FreeCostMicro);
        Assert.Equal(result.LegacyBottleneckCargoMicro, reverse.LegacyBottleneckCargoMicro);
        Assert.Equal(result.UniversalBottleneckCargoMicro, reverse.UniversalBottleneckCargoMicro);
        Assert.Equal(result.Crossings.Reverse().ToArray(), reverse.Crossings.ToArray());
        var loop = Read(both, new[] { route[0], route[1], route[0], route[1], route[2] });
        Assert.Equal(result.FreeCostMicro + 2UL * 666_666UL, loop.FreeCostMicro);
        Assert.Equal(4, loop.Crossings.Count);
        Assert.Equal(125UL, both.Edges.Single(e => e.Edge == ab).CommittedInvestmentMoneyMicro!.Value);
        Assert.Equal(50UL, both.Edges.Single(e => e.Edge == bc).CommittedInvestmentMoneyMicro!.Value);
        Assert.Throws<ArgumentException>(() => Read(PhysicalTransportInfrastructureRuntimeState.Uninitialized, route));
        var missing = PhysicalTransportInfrastructureRuntimeState.CreateInitial(new[] { natural.Edges.Single(e => e.Edge == ab) });
        Assert.Throws<ArgumentException>(() => Read(missing, route));
        Assert.Throws<ArgumentException>(() => Read(both, new[] { route[0], route[0] }));
        // LAB08A: identical one-lot economic vector, same actual physical
        // witness. Only already-committed capital differs between arms.
        var item = new CommodityId(1U);
        var other = new CivilizationId(investor.Value == 1UL ? 2UL : 1UL);
        var lot = new FoundationPhysicalSupplyLot(route[0], investor,
            PhysicalWorkerOccupation.Agriculture, item, 1, 1_000_000UL);
        var demand = new[]
        {
            new FoundationPhysicalCommodityDemandLine(route[0], investor, item, 1, 1_000_000UL),
            new FoundationPhysicalCommodityDemandLine(route[^1], investor, item, 1, 8_000_000UL),
            new FoundationPhysicalCommodityDemandLine(route[^1], other, item, 1, 8_000_000UL)
        };
        var cargo = new FoundationCommodityCargoConversionPolicy("suef-lab08a-vector", new[]
        {
            new FoundationCommodityCargoConversion(item, 1_000_000UL)
        });
        var witnesses = new Dictionary<PhysicalTacticalTileId, IReadOnlyList<PhysicalTacticalTileId>>
        {
            [route[^1]] = route
        };
        var naturalMarket = SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
            footprintProvider, scout, natural, lot, demand, witnesses, cargo, 0U);
        var upgradedMarket = SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
            footprintProvider, scout, both, lot, demand, witnesses, cargo, 0U);
        ulong Remote(IReadOnlyList<SuefTerrestrialMarketDelivery> deliveries) =>
            deliveries.Where(d => d.Destination == route[^1]).Aggregate(0UL, (sum, d) => checked(sum + d.GoodsMicro));
        Assert.True(Remote(naturalMarket) > 0UL);
        Assert.True(Remote(upgradedMarket) > Remote(naturalMarket));
        foreach (var market in new[] { naturalMarket, upgradedMarket })
        {
            Assert.Equal(1_000_000UL, market.Aggregate(0UL, (sum,d) => checked(sum+d.GoodsMicro)));
            Assert.Equal(1_000_000UL, market.Aggregate(0UL, (sum,d) => checked(sum+d.CargoMicro)));
            var local = Assert.Single(market, d => d.Destination == route[0]);
            Assert.Equal(0UL, local.FreeFreightRateMicro);
            Assert.Single(local.PhysicalRoute);
            var remote = market.Where(d => d.Destination == route[^1]).ToArray();
            Assert.Equal(2, remote.Length);
            Assert.Equal(remote[0].PriceMicro, remote[1].PriceMicro);
            Assert.Equal(2, remote.Select(d => d.Buyer).Distinct().Count());
            Assert.True(Math.Max(remote[0].GoodsMicro, remote[1].GoodsMicro) -
                Math.Min(remote[0].GoodsMicro, remote[1].GoodsMicro) <= 1UL);
            Assert.All(remote, d => Assert.Equal(route, d.PhysicalRoute.ToArray()));
        }
        Assert.All(upgradedMarket.Where(d => d.Destination == route[^1]),
            d => Assert.Equal(result.FreeCostMicro, d.FreeFreightRateMicro));
        var reversedDemand = SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
            footprintProvider, scout, both, lot, demand.Reverse(), witnesses, cargo, 0U);
        Assert.Equal(upgradedMarket.Select(d => (d.Destination,d.Buyer,d.GoodsMicro,d.PriceMicro)).ToArray(),
            reversedDemand.Select(d => (d.Destination,d.Buyer,d.GoodsMicro,d.PriceMicro)).ToArray());
        var localOnly = SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
            footprintProvider, scout, both, lot, demand,
            new Dictionary<PhysicalTacticalTileId, IReadOnlyList<PhysicalTacticalTileId>>(), cargo, 0U);
        Assert.Equal(1_000_000UL, Assert.Single(localOnly).GoodsMicro);
        Assert.Equal(route[0], localOnly[0].Destination);
        Assert.Throws<ArgumentException>(() => SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
            footprintProvider, scout, both, lot, demand.Concat(new[] { demand[0] }), witnesses, cargo, 0U));
        Assert.Throws<ArgumentException>(() => SuefTerrestrialMarketBoundaryProbe.AllocateWitnessedLot(
            footprintProvider, scout, both, lot, demand,
            new Dictionary<PhysicalTacticalTileId, IReadOnlyList<PhysicalTacticalTileId>>
            { [route[^1]] = route.Reverse().ToArray() }, cargo, 0U));
        Assert.Equal(125UL, both.Edges.Single(e => e.Edge == ab).CommittedInvestmentMoneyMicro!.Value);
        Assert.Equal(50UL, both.Edges.Single(e => e.Edge == bc).CommittedInvestmentMoneyMicro!.Value);
        Console.WriteLine($"LAB08A natural_remote={Remote(naturalMarket)} upgraded_remote={Remote(upgradedMarket)} total_goods=1000000 total_cargo=1000000 same_destination_price=true local_without_witness=true");
        Assert.Equal(0L, footprintProvider.TotalCompletedCapital);
        Console.WriteLine($"LAB06C natural_cost={baseline.FreeCostMicro} one_edge_cost={one.FreeCostMicro} both_cost={result.FreeCostMicro} natural_bottleneck={baseline.LegacyBottleneckCargoMicro} legacy_bottleneck={result.LegacyBottleneckCargoMicro} universal_bottleneck={result.UniversalBottleneckCargoMicro} loop_cost={loop.FreeCostMicro}");
    }

    private static void AuditMixedRegionalSurface(
        SuefRetentionIntegratedCandidate surface, StrategicTopology topology, StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        Func<StrategicCellId, bool> land, Func<StrategicCellId, IReadOnlyList<StrategicCellId>> adjacent)
    {
        PhysicalTacticalTileId Id(StrategicCellId tile) => new(topology.Parameters, tile);
        // Board member count is a diagnostic proxy only: shared memberships
        // are not area weights, and non-land includes lake and frozen water.
        var landCounts = boards.ToDictionary(p => p.Key, p => p.Value.Count(land));
        bool LandMajority(StrategicCellId r) => 2 * landCounts[r] > boards[r].Count;
        bool AquaticMajority(StrategicCellId r) => 2 * landCounts[r] < boards[r].Count;
        var centers = SuefRegionalCenterProbe.BoardCenterTiles(topology, regions, boards);
        int mixed = boards.Count(p => landCounts[p.Key] > 0 && landCounts[p.Key] < p.Value.Count);
        Assert.True(mixed > 0);
        // Positive case: actual land continuity into a predominantly aquatic
        // board whose geometric center itself is water. Search the real map,
        // not a synthetic relabeling. No strategic label enters movement.
        bool connected = false;
        foreach (var region in regions.Cells.Where(r => AquaticMajority(r.Id) &&
            landCounts[r.Id] > 0 && !land(centers[r.Id])))
        {
            var right = boards[region.Id].ToHashSet();
            foreach (var neighbor in region.AdjacentCellIds.Where(LandMajority).OrderBy(r => r.Value))
            {
                var left = boards[neighbor].ToHashSet();
                var union = left.Concat(right).ToHashSet();
                var path = FindPath(left.Except(right).Where(land),
                    tile => right.Contains(tile) && !left.Contains(tile),
                    adjacent, tile => union.Contains(tile) && land(tile));
                if (path.Length == 0) continue;
                var scout = new SuefMovementExplorationCandidate(surface, Id(path[0]));
                foreach (var tile in path.Skip(1))
                    Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(Id(tile)));
                var link = scout.DeriveKnownRegionalConnection(regions, neighbor, region.Id,
                    Id(path[0]), Id(path[^1]));
                Assert.NotNull(link);
                Assert.All(link.PhysicalRoute, tile => Assert.True(land(tile.FineStrategicCellId)));
                Assert.Equal(RouteEffort(scout, link.PhysicalRoute), link.Effort);
                Assert.Null(scout.DeriveKnownRegionalConnection(regions, neighbor, region.Id,
                    Id(path[0]), Id(centers[region.Id])));
                Assert.Throws<ArgumentException>(() =>
                    new SuefMovementExplorationCandidate(surface, Id(centers[region.Id])));
                Console.WriteLine($"LAB05D aquatic_board={region.Id.Value} land_refs={landCounts[region.Id]}/{right.Count} neighbor={neighbor.Value} wet_center={centers[region.Id].Value} land_anchor={path[^1].Value} edges={link.PhysicalRoute.Count - 1} effort={link.Effort}");
                connected = true; break;
            }
            if (connected) break;
        }
        Assert.True(connected, "Expected a terrestrial connection into a mixed aquatic-majority board with wet center.");

        // Negative case: global physical land components, independent of
        // region membership and scout knowledge. Do not confuse lack of
        // exploration or a blocked local corridor with global disconnection.
        var component = new Dictionary<StrategicCellId, StrategicCellId>();
        foreach (var cell in topology.Cells.Where(x => land(x.Id)))
        {
            if (!component.TryAdd(cell.Id, cell.Id)) continue;
            var queue = new Queue<StrategicCellId>();
            queue.Enqueue(cell.Id);
            while (queue.TryDequeue(out var current))
                foreach (var next in adjacent(current))
                    if (land(next) && component.TryAdd(next, cell.Id)) queue.Enqueue(next);
        }
        int disconnectedPairs = 0;
        foreach (var region in regions.Cells.Where(r => LandMajority(r.Id)))
        foreach (var neighbor in region.AdjacentCellIds.Where(r => r.Value > region.Id.Value && LandMajority(r)))
        {
            var left = boards[region.Id].ToHashSet();
            var right = boards[neighbor].ToHashSet();
            var source = left.Except(right).Where(land).OrderBy(x => x.Value).ToArray();
            var target = right.Except(left).Where(land).OrderBy(x => x.Value).ToArray();
            if (source.Length == 0 || target.Length == 0) continue;
            var a = source[0];
            var b = target.FirstOrDefault(x => component[x] != component[a]);
            if (!b.IsValid) continue;
            disconnectedPairs++;
            if (disconnectedPairs != 1) continue;
            // This pair of endpoints has no terrestrial path anywhere,
            // even if every physical tile were known. Other endpoints in
            // the same regions may be connected; do not generalize.
            Assert.Empty(FindPath(new[] { a }, x => x == b, adjacent, land));
            var scout = new SuefMovementExplorationCandidate(surface, Id(a));
            Assert.Empty(scout.PlanKnownRoute(Id(b)));
            Assert.Null(scout.DeriveKnownRegionalConnection(regions, region.Id, neighbor, Id(a), Id(b)));
            Console.WriteLine($"LAB05D disconnected_land_endpoints={a.Value}/{b.Value} land_boards={region.Id.Value}/{neighbor.Value} components={component[a].Value}/{component[b].Value}");
        }
        Console.WriteLine($"LAB05D mixed_boards={mixed} disconnected_land_majority_endpoint_pairs={disconnectedPairs}");
        // Absence of a negative witness in this seed is reported, not
        // treated as validation of the negative scenario.
    }

    private static void AuditRegionalAlternativeComparison(
        SuefRetentionIntegratedCandidate surface, StrategicTopology topology, StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        Func<StrategicCellId, bool> land, Func<StrategicCellId, IReadOnlyList<StrategicCellId>> adjacent)
    {
        // Control: nearest fine-cell centroid to the coarse centroid among
        // the actual board members. No relocation of wet centers onto land.
        var centers = SuefRegionalCenterProbe.BoardCenterTiles(topology, regions, boards);
        // Deterministic outcome-independent sample with distinct regions.
        const int sampleBudget = 6;
        var usedRegions = new HashSet<StrategicCellId>();
        int samples = 0, improvements = 0;
        long centerTotal = 0, multiTotal = 0;
        double centerMs = 0, multiMs = 0;
        long centerBytes = 0, multiBytes = 0;
        int fullCombinations = 0, sameAnchorCombinations = 0;
        foreach (var region in regions.Cells)
        {
            if (usedRegions.Contains(region.Id) || !land(centers[region.Id])) continue;
            bool found = false;
            var neighbors = region.AdjacentCellIds.Where(r => !usedRegions.Contains(r) && land(centers[r]))
                .OrderBy(r => r.Value).ToArray();
            foreach (var left in neighbors)
            {
                foreach (var right in neighbors.Where(r => r.Value > left.Value &&
                    !regions.Cells[checked((int)left.Value - 1)].AdjacentCellIds.Contains(r)))
                {
                    var first = boards[left].ToHashSet();
                    var last = boards[right].ToHashSet();
                    var mid = boards[region.Id].ToHashSet();
                    if (mid.Contains(centers[left]) || mid.Contains(centers[right]) ||
                        first.Contains(centers[region.Id]) || last.Contains(centers[region.Id]))
                        continue;
                    var union = first.Concat(mid).Concat(last).ToHashSet();
                    bool Allowed(StrategicCellId tile) => union.Contains(tile) && land(tile);
                    var p = FindPath(new[] { centers[left] }, x => x == centers[region.Id], adjacent, Allowed);
                    var q = FindPath(new[] { centers[region.Id] }, x => x == centers[right], adjacent, Allowed);
                    var returnPath = FindPath(new[] { centers[right] }, x => x == centers[left], adjacent, Allowed);
                    if (p.Length == 0 || q.Length == 0 || returnPath.Length == 0) continue;
                    var exclusive = mid.Except(first).Except(last).ToHashSet();
                    if (!p.Concat(q).Concat(returnPath).Any(x => x != centers[region.Id] && exclusive.Contains(x)))
                        continue;
                    var result = MeasureRegionalTriple(surface, topology, regions, centers, boards,
                        left, region.Id, right, p, q, returnPath, exclusive, samples);
                    samples++;
                    if (result.MultiEffort < result.CenterEffort) improvements++;
                    centerTotal += result.CenterEffort;
                    multiTotal += result.MultiEffort;
                    centerMs += result.CenterMs;
                    multiMs += result.MultiMs;
                    centerBytes += result.CenterBytes;
                    multiBytes += result.MultiBytes;
                    fullCombinations += result.FullCombinations;
                    sameAnchorCombinations += result.SameAnchorCombinations;
                    usedRegions.UnionWith(new[] { left, region.Id, right });
                    found = true; break;
                }
                if (found) break;
            }
            if (samples >= sampleBudget) break;
        }
        Assert.True(samples > 1, "Expected more than one disjoint connected terrestrial triple.");
        Console.WriteLine(FormattableString.Invariant(
            $"LAB05E summary samples={samples} improved={improvements} center_total={centerTotal} multi_total={multiTotal} center_ms_sum={centerMs:F3} multi_ms_sum={multiMs:F3} center_bytes={centerBytes} multi_bytes={multiBytes} full_combinations={fullCombinations} same_anchor_combinations={sameAnchorCombinations}"));
    }

    private static (long CenterEffort, long MultiEffort, double CenterMs, double MultiMs,
        long CenterBytes, long MultiBytes, int FullCombinations, int SameAnchorCombinations)
        MeasureRegionalTriple(SuefRetentionIntegratedCandidate surface,
        StrategicTopology topology, StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId, StrategicCellId> centers,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        StrategicCellId a, StrategicCellId b, StrategicCellId c,
        StrategicCellId[] ab, StrategicCellId[] bc, StrategicCellId[] ca,
        HashSet<StrategicCellId> middle, int sample)
    {
        PhysicalTacticalTileId Id(StrategicCellId tile) => new(topology.Parameters, tile);
        var scout = new SuefMovementExplorationCandidate(surface, Id(centers[a]));
        // Identical discovery for both arms. Fixture chooses the walk, not
        // the route solver. All three centers are actually visited.
        foreach (var tile in ab.Skip(1).Concat(bc.Skip(1)).Concat(ca.Skip(1)))
            Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(Id(tile)));
        var origin = new SuefRegionalAnchorCandidate(a, Id(centers[a]));
        var destination = new SuefRegionalAnchorCandidate(c, Id(centers[c]));
        var center = new SuefRegionalAnchorCandidate(b, Id(centers[b]));
        var alternatives = ab.Concat(bc).Concat(ca).Where(middle.Contains).Distinct()
            .OrderBy(x => x.Value).Select(x => new SuefRegionalAnchorCandidate(b, Id(x))).ToArray();
        Assert.Contains(center, alternatives);
        Assert.True(alternatives.Length > 1);
        var control = new[] { origin, center, destination };
        var expanded = alternatives.Append(origin).Append(destination).ToArray();
        var before = scout.KnownTiles.ToArray();
        long spent = scout.EffortSpent;
        var position = scout.Position;

        // Measure complete query cost (including geometry and all candidate
        // routing). No wall-clock assertions on shared CI hardware.
        (long Effort, int Links, int ConnectorCalls, double Ms, long Bytes,
            int SameAnchorCalls) Measure(
            SuefRegionalAnchorCandidate[] anchors)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var links = scout.DeriveKnownRegionalConnections(regions, anchors);
            var incoming = links.Where(l => l.FromRegion == a && l.ToRegion == b ||
                l.FromRegion == b && l.ToRegion == a).Select(l =>
                l.FromRegion == a ? l.PhysicalRoute.ToArray() : l.PhysicalRoute.Reverse().ToArray()).ToArray();
            var outgoing = links.Where(l => l.FromRegion == b && l.ToRegion == c ||
                l.FromRegion == c && l.ToRegion == b).Select(l =>
                l.FromRegion == b ? l.PhysicalRoute.ToArray() : l.PhysicalRoute.Reverse().ToArray()).ToArray();
            Assert.NotEmpty(incoming);
            Assert.NotEmpty(outgoing);
            long best = long.MaxValue;
            int calls = 0;
            foreach (var p in incoming)
            foreach (var q in outgoing)
            {
                Assert.Equal(origin.Tile, p[0]);
                Assert.Equal(destination.Tile, q[^1]);
                var connector = scout.PlanKnownAnchorConnector(p[^1], q[0]);
                calls++;
                if (connector.Count == 0) continue;
                Assert.Equal(p[^1], connector[0]);
                Assert.Equal(q[0], connector[^1]);
                var joined = p.Concat(connector.Skip(1)).Concat(q.Skip(1)).ToArray();
                Assert.All(joined, tile => Assert.Contains(tile, before));
                long cost = RouteEffort(scout, joined);
                Assert.Equal(RouteEffort(scout, p) + RouteEffort(scout, connector) +
                    RouteEffort(scout, q), cost);
                best = Math.Min(best, cost);
            }
            sw.Stop();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Assert.NotEqual(long.MaxValue, best);
            // Full shortest-path witnesses to identical middle anchors in
            // the same graph: triangle inequality rules out improvements
            // from switching anchors. This is only a composition audit.
            var outgoingCosts = outgoing.ToDictionary(q => q[0], q => RouteEffort(scout, q));
            Assert.Equal(incoming.Length, outgoingCosts.Count);
            long sameBest = long.MaxValue;
            int sameCalls = 0;
            foreach (var p in incoming)
            {
                Assert.True(outgoingCosts.TryGetValue(p[^1], out long cost));
                sameBest = Math.Min(sameBest, checked(RouteEffort(scout, p) + cost));
                sameCalls++;
            }
            Assert.Equal(best, sameBest);
            return (best, links.Count, calls, sw.Elapsed.TotalMilliseconds, bytes, sameCalls);
        }

        // One warm-up pair for the first fixture only; one observation
        // per triple thereafter. No timing threshold on shared CI hardware.
        if (sample == 0)
        {
            _ = Measure(control);
            _ = Measure(expanded);
        }
        var single = Measure(control);
        var multi = Measure(expanded);
        Assert.Equal(2, single.Links);
        Assert.True(multi.Links > single.Links);
        Assert.True(multi.Effort <= single.Effort);
        var physical = scout.PlanKnownAnchorConnector(origin.Tile, destination.Tile);
        Assert.NotEmpty(physical);
        long lowerBound = RouteEffort(scout, physical);
        Assert.True(lowerBound <= multi.Effort);
        // Same fixture and same board references. Build a known graph once
        // per measured pair and compute two shortest-path trees, one from
        // each fixed endpoint. No repeated geometry or pairwise connectors.
        // Scope is symmetric, static categorical effort only.
        if (sample == 0)
            _ = MeasurePreparedAnchorComparison(scout, topology, boards, origin, center,
                destination, alternatives, before, single.Effort, multi.Effort);
        var prepared = MeasurePreparedAnchorComparison(scout, topology, boards, origin, center,
            destination, alternatives, before, single.Effort, multi.Effort);
        Console.WriteLine(FormattableString.Invariant(
            $"LAB05F sample={sample} known={before.Length} anchors={alternatives.Length} graph_edges={prepared.Edges} searches=2 settled={prepared.Settled} center_effort={single.Effort} multi_effort={multi.Effort} selected_anchor={prepared.Anchor.FineStrategicCellId.Value} prepared_ms={prepared.Ms:F3} prepared_bytes={prepared.Bytes}"));
        Console.WriteLine(FormattableString.Invariant(
            $"LAB05E sample={sample} regions={a.Value}/{b.Value}/{c.Value} known={before.Length} middle_anchors={alternatives.Length} physical={lowerBound} center_effort={single.Effort} multi_effort={multi.Effort} center_links={single.Links} multi_links={multi.Links} center_connectors={single.ConnectorCalls} multi_connectors={multi.ConnectorCalls} same_anchor_combinations={multi.SameAnchorCalls} center_ms={single.Ms:F3} multi_ms={multi.Ms:F3} center_bytes={single.Bytes} multi_bytes={multi.Bytes}"));
        Assert.Equal(before, scout.KnownTiles.ToArray());
        Assert.Equal(spent, scout.EffortSpent);
        Assert.Equal(position, scout.Position);
        return (single.Effort, multi.Effort, single.Ms, multi.Ms, single.Bytes,
            multi.Bytes, multi.ConnectorCalls, multi.SameAnchorCalls);
    }

    private static (int Edges, int Settled, PhysicalTacticalTileId Anchor, double Ms, long Bytes)
        MeasurePreparedAnchorComparison(SuefMovementExplorationCandidate scout,
        StrategicTopology topology,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        SuefRegionalAnchorCandidate origin, SuefRegionalAnchorCandidate center,
        SuefRegionalAnchorCandidate destination, IReadOnlyList<SuefRegionalAnchorCandidate> alternatives,
        IReadOnlyList<PhysicalTacticalTileId> known, long expectedCenter, long expectedMulti)
    {
        // Prepared board references came from the same physical topology.
        // Validate the exact pair-exclusive memberships used by LAB-05A.
        var left = boards[origin.Region].ToHashSet();
        var middle = boards[center.Region].ToHashSet();
        var right = boards[destination.Region].ToHashSet();
        Assert.Contains(origin.Tile.FineStrategicCellId, left);
        Assert.DoesNotContain(origin.Tile.FineStrategicCellId, middle);
        Assert.Contains(destination.Tile.FineStrategicCellId, right);
        Assert.DoesNotContain(destination.Tile.FineStrategicCellId, middle);
        foreach (var anchor in alternatives)
        {
            Assert.Equal(center.Region, anchor.Region);
            Assert.Contains(anchor.Tile.FineStrategicCellId, middle);
            Assert.DoesNotContain(anchor.Tile.FineStrategicCellId, left);
            Assert.DoesNotContain(anchor.Tile.FineStrategicCellId, right);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var nodes = known.ToHashSet();
        var graph = nodes.ToDictionary(tile => tile,
            _ => new List<(PhysicalTacticalTileId To, int Cost)>());
        int edges = 0;
        foreach (var tile in known)
        foreach (var next in topology.Cells[checked((int)tile.FineStrategicCellId.Value - 1)].AdjacentCellIds)
        {
            var id = new PhysicalTacticalTileId(topology.Parameters, next);
            if (!nodes.Contains(id) || next.Value <= tile.FineStrategicCellId.Value) continue;
            var cost = scout.KnownStepEffort(tile, id);
            var reverse = scout.KnownStepEffort(id, tile);
            Assert.Equal(cost, reverse);
            if (!cost.HasValue) continue;
            graph[tile].Add((id, cost.Value));
            graph[id].Add((tile, cost.Value));
            edges++;
        }
        int settled = 0;
        (Dictionary<PhysicalTacticalTileId, long> Distance,
            Dictionary<PhysicalTacticalTileId, PhysicalTacticalTileId> Previous)
            Search(PhysicalTacticalTileId source)
        {
            var distances = new Dictionary<PhysicalTacticalTileId, long> { [source] = 0 };
            var previous = new Dictionary<PhysicalTacticalTileId, PhysicalTacticalTileId> { [source] = source };
            var queue = new PriorityQueue<PhysicalTacticalTileId, (long Effort, ulong Id)>();
            queue.Enqueue(source, (0, source.FineStrategicCellId.Value));
            while (queue.TryDequeue(out var tile, out var priority))
            {
                if (distances[tile] != priority.Effort) continue;
                settled++;
                foreach (var edge in graph[tile].OrderBy(e => e.To.FineStrategicCellId.Value))
                {
                    long effort = checked(priority.Effort + edge.Cost);
                    if (distances.TryGetValue(edge.To, out long old) && old <= effort) continue;
                    distances[edge.To] = effort;
                    previous[edge.To] = tile;
                    queue.Enqueue(edge.To, (effort, edge.To.FineStrategicCellId.Value));
                }
            }
            return (distances, previous);
        }
        var from = Search(origin.Tile);
        var to = Search(destination.Tile);
        long Cost(PhysicalTacticalTileId tile) =>
            checked(from.Distance[tile] + to.Distance[tile]);
        long centerCost = Cost(center.Tile);
        var best = alternatives.Select(a => a.Tile).OrderBy(Cost)
            .ThenBy(t => t.FineStrategicCellId.Value).First();
        long multiCost = Cost(best);
        PhysicalTacticalTileId[] Compose(PhysicalTacticalTileId via)
        {
            var path = new List<PhysicalTacticalTileId> { via };
            while (path[^1] != origin.Tile) path.Add(from.Previous[path[^1]]);
            path.Reverse();
            var at = via;
            while (at != destination.Tile)
            {
                at = to.Previous[at];
                path.Add(at);
            }
            return path.ToArray();
        }
        var centerPath = Compose(center.Tile);
        var multiPath = Compose(best);
        sw.Stop();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        // Assertions on the actual paths, outside timing. Verify both
        // terminal identity and edge-by-edge parity against the reference.
        Assert.Equal(expectedCenter, centerCost);
        Assert.Equal(expectedMulti, multiCost);
        Assert.Equal(origin.Tile, centerPath[0]);
        Assert.Equal(destination.Tile, centerPath[^1]);
        Assert.Contains(center.Tile, centerPath);
        Assert.Equal(origin.Tile, multiPath[0]);
        Assert.Equal(destination.Tile, multiPath[^1]);
        Assert.Contains(best, multiPath);
        Assert.All(centerPath.Concat(multiPath), tile => Assert.Contains(tile, nodes));
        Assert.Equal(centerCost, RouteEffort(scout, centerPath));
        Assert.Equal(multiCost, RouteEffort(scout, multiPath));
        return (edges, settled, best, sw.Elapsed.TotalMilliseconds, bytes);
    }

    private static void AuditMultipleAnchors(SuefMovementExplorationCandidate scout,
        StrategicTopology topology, StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards,
        StrategicCellId from, StrategicCellId to, PhysicalTacticalTileId a,
        PhysicalTacticalTileId b, Func<StrategicCellId, bool> land,
        Func<StrategicCellId, IReadOnlyList<StrategicCellId>> adjacent)
    {
        PhysicalTacticalTileId Id(StrategicCellId c) => new(topology.Parameters, c);
        // Select a second reached anchor without assuming a regional center.
        // Try either side of the actual crossing; keep pair-exclusive anchors.
        var visited = scout.PlanKnownAnchorConnector(a, b);
        Assert.NotEmpty(visited);
        var left = boards[from].ToHashSet();
        var right = boards[to].ToHashSet();
        var union = left.Concat(right).ToHashSet();
        var path = FindPath(new[] { b.FineStrategicCellId },
            c => c != a.FineStrategicCellId && c != b.FineStrategicCellId &&
                left.Contains(c) != right.Contains(c),
            adjacent, c => union.Contains(c) && land(c));
        Assert.NotEmpty(path);
        Assert.True(path.Length > 1);
        var extra = Id(path[^1]);
        var extraRegion = left.Contains(path[^1]) ? from : to;
        var anchors = new[] { new SuefRegionalAnchorCandidate(from, a),
            new SuefRegionalAnchorCandidate(to, b),
            new SuefRegionalAnchorCandidate(extraRegion, extra) };
        // A tile not physically reached must not appear in a regional witness,
        // even if the scout knows it. The selected crossing has only one
        // pair-exclusive endpoint per side along its interior.
        Assert.Empty(scout.PlanKnownAnchorConnector(b, extra));
        Assert.Single(scout.DeriveKnownRegionalConnections(regions, anchors));
        foreach (var c in path.Skip(1))
            Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(Id(c)));
        var known = scout.KnownTiles.ToArray();
        var position = scout.Position;
        var effort = scout.EffortSpent;
        var steps = scout.StepCount;
        var links = scout.DeriveKnownRegionalConnections(regions,
            anchors.Concat(anchors).Append(new(default, extra)).Append(new(extraRegion, default)));
        var replay = scout.DeriveKnownRegionalConnections(regions, anchors.Reverse());
        Assert.Collection(links, _ => { }, _ => { });
        Assert.Equal(links.Select(l => (l.FromRegion, l.ToRegion, l.Effort,
            l.PhysicalRoute[0], l.PhysicalRoute[^1])),
            replay.Select(l => (l.FromRegion, l.ToRegion, l.Effort,
            l.PhysicalRoute[0], l.PhysicalRoute[^1])));
        for (int i = 0; i < links.Count; i++)
        {
            var link = links[i];
            Assert.True(link.FromRegion.Value < link.ToRegion.Value);
            Assert.Equal(link.PhysicalRoute.ToArray(), replay[i].PhysicalRoute.ToArray());
            Assert.All(link.PhysicalRoute, c => Assert.Contains(c, known));
            Assert.Equal(RouteEffort(scout, link.PhysicalRoute), link.Effort);
            var direct = scout.DeriveKnownRegionalConnection(regions, link.FromRegion,
                link.ToRegion, link.PhysicalRoute[0], link.PhysicalRoute[^1]);
            Assert.NotNull(direct);
            Assert.Equal(direct.PhysicalRoute.ToArray(), link.PhysicalRoute.ToArray());
            Assert.Equal(direct.Effort, link.Effort);
        }
        var original = extraRegion == from ? a : b;
        var connector = scout.PlanKnownAnchorConnector(original, extra);
        Assert.Equal(original, connector[0]);
        Assert.Equal(extra, connector[^1]);
        Assert.True(RouteEffort(scout, connector) > 0);
        Assert.Equal(original, Assert.Single(scout.PlanKnownAnchorConnector(original, original)));
        Assert.Empty(scout.PlanKnownAnchorConnector(original, default));
        Assert.Equal(position, scout.Position);
        Assert.Equal(steps, scout.StepCount);
        Assert.Equal(effort, scout.EffortSpent);
        Assert.Equal(known, scout.KnownTiles.ToArray());
        Console.WriteLine($"LAB05B pair={from.Value}/{to.Value} alternate_region={extraRegion.Value} anchors={original.FineStrategicCellId.Value}/{extra.FineStrategicCellId.Value} links={links.Count} connector_effort={RouteEffort(scout, connector)}");
    }

    [Fact]
    public void TerrainAndRiverEffortIsFiniteSymmetricAndIndependentOfRawGeography()
    {
        var kinds = Enum.GetValues<SuefTerrainKind>();
        Assert.Equal(16, kinds.Length);
        Assert.Equal(1, SuefTacticalMovementRules.EntryEffort(SuefTerrainKind.GrasslandPlain));
        Assert.Equal(2, SuefTacticalMovementRules.EntryEffort(SuefTerrainKind.ForestPlain));
        Assert.Equal(3, SuefTacticalMovementRules.EntryEffort(SuefTerrainKind.Wetland));
        Assert.Equal(4, SuefTacticalMovementRules.EntryEffort(SuefTerrainKind.RockyMountain));
        foreach (var a in kinds)
        foreach (var b in kinds)
        {
            int? normal = SuefTacticalMovementRules.StepEffort(a, b, SuefTacticalCrossingKind.Ordinary);
            int? river = SuefTacticalMovementRules.StepEffort(a, b, SuefTacticalCrossingKind.River);
            bool water = a is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater ||
                         b is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater;
            if (water) { Assert.Null(normal); Assert.Null(river); continue; }
            Assert.InRange(normal!.Value, 1, 4);
            Assert.Equal(normal.Value + 1, river!.Value);
            Assert.Equal(normal, SuefTacticalMovementRules.StepEffort(b, a, SuefTacticalCrossingKind.Ordinary));
            Assert.Equal(river, SuefTacticalMovementRules.StepEffort(b, a, SuefTacticalCrossingKind.River));
            Assert.Equal(Math.Max(SuefTacticalMovementRules.EntryEffort(a)!.Value,
                SuefTacticalMovementRules.EntryEffort(b)!.Value), normal.Value);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => SuefTacticalMovementRules.EntryEffort(default));
        Assert.Throws<ArgumentOutOfRangeException>(() => SuefTacticalMovementRules.StepEffort(
            SuefTerrainKind.AridPlain, SuefTerrainKind.AridPlain, (SuefTacticalCrossingKind)255));
    }

    private static long RouteEffort(SuefMovementExplorationCandidate unit,
        IReadOnlyList<PhysicalTacticalTileId> route)
    {
        long total = 0;
        for (int i = 1; i < route.Count; i++)
            total += unit.KnownStepEffort(route[i - 1], route[i])!.Value;
        return total;
    }

    private static void AuditMinimumEffort(SuefMovementExplorationCandidate unit,
        SuefRetentionIntegratedCandidate surface, StrategicTopology topology)
    {
        var known = unit.KnownTiles.ToDictionary(c => c.FineStrategicCellId);
        var rivers = surface.MaterializedRivers(unit.RiverCutoffRaw).Select(r => r.Residual.Edge).ToHashSet();
        var connections = new List<(StrategicCellId A, StrategicCellId B, int Cost)>();
        // Independent oracle: enumerate each known physical edge exactly once.
        // Validate known-crossing semantics even for impassable water.
        foreach (var edge in topology.Edges)
        {
            var a = edge.IncidentCellIds[0];
            var b = edge.IncidentCellIds[1];
            if (!known.ContainsKey(a) || !known.ContainsKey(b)) continue;
            bool visible = edge.IncidentVertexIds.All(v =>
                topology.Vertices[checked((int)v.Value - 1)].IncidentCellIds.All(known.ContainsKey));
            if (!visible)
            {
                Assert.Null(unit.KnownCrossingAt(known[a], known[b]));
                Assert.Null(unit.KnownStepEffort(known[a], known[b]));
                continue;
            }
            var kind = rivers.Contains(edge.Id) ? SuefTacticalCrossingKind.River : SuefTacticalCrossingKind.Ordinary;
            Assert.Equal(kind, unit.KnownCrossingAt(known[a], known[b]));
            var cost = SuefTacticalMovementRules.StepEffort(surface.TerrainAt(a), surface.TerrainAt(b), kind);
            Assert.Equal(cost, unit.KnownStepEffort(known[a], known[b]));
            Assert.Equal(cost, unit.KnownStepEffort(known[b], known[a]));
            if (cost.HasValue) connections.Add((a, b, cost.Value));
        }
        // Bellman relaxation, independent of the production candidate's heap.
        var distance = known.Keys.ToDictionary(c => c, _ => long.MaxValue);
        distance[unit.Position.FineStrategicCellId] = 0;
        for (int round = 0; round < known.Count; round++)
        {
            bool changed = false;
            foreach (var (a, b, cost) in connections)
            {
                if (distance[a] != long.MaxValue && distance[a] + cost < distance[b])
                { distance[b] = distance[a] + cost; changed = true; }
                if (distance[b] != long.MaxValue && distance[b] + cost < distance[a])
                { distance[a] = distance[b] + cost; changed = true; }
            }
            if (!changed) break;
        }
        var before = unit.KnownTiles.ToArray();
        var position = unit.Position;
        long effort = unit.EffortSpent;
        int steps = unit.StepCount;
        foreach (var (id, tile) in known)
        {
            var route = unit.PlanKnownRoute(tile);
            Assert.Equal(route.ToArray(), unit.PlanKnownRoute(tile).ToArray());
            if (distance[id] == long.MaxValue) Assert.Empty(route);
            else
            {
                Assert.NotEmpty(route);
                Assert.Equal(position, route[0]);
                Assert.Equal(tile, route[^1]);
                Assert.All(route, c => Assert.Contains(c.FineStrategicCellId, known.Keys));
                Assert.Equal(distance[id], RouteEffort(unit, route));
            }
        }
        Assert.Equal(before, unit.KnownTiles.ToArray());
        Assert.Equal(position, unit.Position);
        Assert.Equal(effort, unit.EffortSpent);
        Assert.Equal(steps, unit.StepCount);
    }

    private static void AuditRiverCrossing(SuefRetentionIntegratedCandidate surface, StrategicTopology topology)
    {
        const long cutoff = 4_000_000;
        var river = surface.MaterializedRivers(cutoff).First();
        var banks = topology.Edges[checked((int)river.Residual.Edge.Value - 1)].IncidentCellIds;
        var a = new PhysicalTacticalTileId(topology.Parameters, banks[0]);
        var b = new PhysicalTacticalTileId(topology.Parameters, banks[1]);
        var scout = new SuefMovementExplorationCandidate(surface, a, cutoff);
        Assert.Equal(SuefTacticalCrossingKind.River, scout.KnownCrossingAt(a, b));
        int dry = SuefTacticalMovementRules.StepEffort(surface.TerrainAt(banks[0]),
            surface.TerrainAt(banks[1]), SuefTacticalCrossingKind.Ordinary)!.Value;
        Assert.Equal(dry + 1, scout.KnownStepEffort(a, b));
        Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(b));
        Assert.Equal((long)dry + 1, scout.EffortSpent);
        Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(a));
        Assert.Equal(2L * (dry + 1), scout.EffortSpent);
        Assert.Equal(2, scout.StepCount);
        var infrastructure = new SuefPhysicalInfrastructureCandidate(surface);
        var crossing = infrastructure.RecordCompletedIncrement(scout, a, b, 1);
        Assert.Equal(new PhysicalTacticalEdgeId(topology.Parameters, river.Residual.Edge), crossing);
        Assert.Equal(crossing, Assert.Single(infrastructure.KnownFootprint(scout, new[] { b, a })));
        Assert.Equal(1L, infrastructure.TotalCompletedCapital);
        Assert.Equal(dry + 1, scout.KnownStepEffort(a, b));
        AuditMinimumEffort(scout, surface, topology);
        AuditFog(scout, topology, cutoff);
        Assert.Throws<ArgumentException>(() => scout.RenderForReview(4, cutoff + 1));
        // Same physical edge, alternative experimental cutoff: ordinary.
        // The classifier, not discharge magnitude, determines tactical cost.
        var control = new SuefMovementExplorationCandidate(surface, a, long.MaxValue);
        Assert.Equal(SuefTacticalCrossingKind.Ordinary, control.KnownCrossingAt(a, b));
        Assert.Equal(dry, control.KnownStepEffort(a, b));
        Assert.Equal(SuefExplorationStepResult.Moved, control.TryStep(b));
        Assert.Equal((long)dry, control.EffortSpent);
        Console.WriteLine($"LAB04B river={river.Residual.Edge.Value} from={banks[0].Value} to={banks[1].Value} dry_effort={dry} river_effort={dry+1} roundtrip_effort={scout.EffortSpent}");
    }

    private static StrategicCellId[] FindPath(IEnumerable<StrategicCellId> starts,
        Func<StrategicCellId, bool> goal,
        Func<StrategicCellId, IReadOnlyList<StrategicCellId>> adjacent,
        Func<StrategicCellId, bool> allowed)
    {
        var previous = new Dictionary<StrategicCellId, StrategicCellId>();
        var queue = new Queue<StrategicCellId>();
        foreach (var c in starts.OrderBy(c => c.Value))
            if (allowed(c) && previous.TryAdd(c, c)) queue.Enqueue(c);
        while (queue.TryDequeue(out var c))
        {
            if (goal(c))
            {
                var path = new List<StrategicCellId> { c };
                while (previous[c] != c) { c = previous[c]; path.Add(c); }
                path.Reverse();
                return path.ToArray();
            }
            foreach (var next in adjacent(c).OrderBy(c => c.Value))
                if (allowed(next) && previous.TryAdd(next, c)) queue.Enqueue(next);
        }
        return Array.Empty<StrategicCellId>();
    }

    private static void AuditFog(SuefMovementExplorationCandidate scout,
        StrategicTopology topology, long cutoff)
    {
        var svg = scout.RenderForReview(4, cutoff);
        Assert.Equal(svg, scout.RenderForReview(4, cutoff));
        var root = XDocument.Parse(svg).Root!;
        XNamespace ns = root.Name.Namespace;
        var known = scout.KnownTiles.Select(c => c.FineStrategicCellId.Value).ToHashSet();
        foreach (var p in root.Elements(ns + "polygon"))
        {
            ulong id = (ulong)p.Attribute("data-tile-id")!;
            if (known.Contains(id)) Assert.NotNull(p.Attribute("data-terrain"));
            else
            {
                Assert.Null(p.Attribute("data-terrain"));
                Assert.Null(p.Attribute("data-original-terrain"));
                Assert.Null(p.Attribute("data-surface"));
                Assert.Equal("1", (string?)p.Attribute("data-unknown"));
            }
        }
        Assert.All(root.Descendants(ns + "g").Where(g => g.Attribute("data-glyph-tile") != null),
            g => Assert.Contains((ulong)g.Attribute("data-glyph-tile")!, known));
        Assert.All(root.Elements(ns + "line"), line =>
        {
            Assert.Null(line.Attribute("data-flow"));
            Assert.Equal("River", (string?)line.Attribute("data-crossing"));
            var edge = topology.Edges[checked((int)(ulong)line.Attribute("data-river-edge")! - 1)];
            Assert.All(edge.IncidentCellIds, c => Assert.Contains(c.Value, known));
            Assert.All(edge.IncidentVertexIds, v => Assert.All(
                topology.Vertices[checked((int)v.Value - 1)].IncidentCellIds,
                c => Assert.Contains(c.Value, known)));
        });
        Assert.Equal(scout.Position.FineStrategicCellId.Value,
            (ulong)Assert.Single(root.Elements(ns + "circle")).Attribute("data-scout-tile")!);
        using var buffer = new System.IO.MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(buffer, System.IO.Compression.CompressionLevel.Optimal, true))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(svg);
            gzip.Write(bytes, 0, bytes.Length);
        }
        Console.WriteLine($"LAB04A preview_step={scout.StepCount} svg_gzip_base64={Convert.ToBase64String(buffer.ToArray())}");
    }
}
