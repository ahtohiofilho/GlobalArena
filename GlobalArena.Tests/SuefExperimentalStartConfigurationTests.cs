using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefExperimentalStartConfigurationTests
{
    [Theory]
    [InlineData(true,false,false,false,8)]
    [InlineData(false,false,false,false,8)]
    [InlineData(false,true,false,false,20)]
    [InlineData(false,true,true,false,20)]
    [InlineData(false,true,true,true,20)]
    public void LaboratoryCompositionPreservesExplicitProfilesWithoutStartingWorld(
        bool tiny,bool minerals,bool sustainability,bool crop,int itemCount)
    {
        var config=SuefExperimentalStartup.Laboratory(new(tiny,minerals,sustainability,crop));
        Assert.Equal(20261013UL,config.World.Seed);
        Assert.Equal(new GoldbergParameters(48,0),config.World.Physical);
        Assert.Equal(new GoldbergParameters(8,0),config.World.Regional);
        Assert.Equal(35,config.World.LandTargetPercent);
        Assert.Equal(7,config.Roster.Civilizations.Count);
        Assert.Equal(new CivilizationId(1UL),config.Human);
        Assert.Equal(6,config.Ai.Count);
        Assert.Equal(itemCount,config.Rules.Settlement.Demand.Commodities.Count());
        Assert.Equal(minerals?1_250_000UL:(ulong?)null,config.Rules.MineralYieldMicro);
        Assert.Equal(!tiny,config.Rules.Nutrition is not null);
        Assert.Equal(sustainability,config.Rules.InventoryDemand is not null);
        Assert.Equal(sustainability,config.Rules.CapitalLossPolicy is not null);
        Assert.Equal(sustainability,config.Rules.SettleExperimentalMaintenance);
        Assert.Same(config.Rules.Settlement.Cargo,config.Rules.Cycle.Cargo);
    }

    [Theory]
    [InlineData(20261013UL,48,7,8)]
    [InlineData(20261014UL,96,3,16)]
    public void CandidateChoicesComposeWithoutGeneratingWorld(ulong seed,int physical,int count,int regional)
    {
        var config=SuefExperimentalStartup.Candidate(seed,physical,count);
        Assert.Equal(seed,config.World.Seed);
        Assert.Equal(new GoldbergParameters(physical,0),config.World.Physical);
        Assert.Equal(new GoldbergParameters(regional,0),config.World.Regional);
        Assert.Equal(count,config.Roster.Civilizations.Count);
        Assert.Equal(count-1,config.Ai.Count);
        Assert.Equal(20,config.Rules.Settlement.Demand.Commodities.Count());
        Assert.True(config.Rules.SettleExperimentalMaintenance);
        Assert.NotNull(config.Rules.Nutrition);
        Assert.Equal(1_000_000UL,config.Rules.FounderMinimumCropOutputMicro);
        Assert.Equal(0UL,SuefExperimentalStartup.Candidate(seed,physical,count,1U).Rules.FounderMinimumCropOutputMicro);
        Assert.All(config.Ai,r=>Assert.True(r.LocalSurplusGrowth));
        Assert.All(SuefExperimentalStartup.Candidate(seed,physical,count,1U).Ai,r=>Assert.False(r.LocalSurplusGrowth));
        Assert.All(SuefExperimentalStartup.Candidate(seed,physical,count,2U).Ai,r=>Assert.False(r.LocalSurplusGrowth));
        Assert.Null(config.Rules.LocalNutritionAllocationBudget);
        Assert.Null(SuefExperimentalStartup.Candidate(seed,physical,count,3U).Rules.LocalNutritionAllocationBudget);
        var v4=SuefExperimentalStartup.Candidate(seed,physical,count,4U);
        Assert.Equal(100_000L,v4.Rules.LocalNutritionAllocationBudget);
        Assert.All(v4.Ai,r=>{Assert.True(r.LocalSurplusGrowth);Assert.Equal(0,r.MaxMigrationChecks);});
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Candidate(seed,physical,count,5U));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Candidate(seed,24,count));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Candidate(seed,physical,1));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Candidate(seed,physical,8));
    }

    [Fact]
    public void TerritorialCandidateStartsRealPlayerAndUsesExistingBoundedClose()
    {
        var historical=SuefExperimentalStartup.Candidate(20261013UL,48,2,3U);
        Assert.Null(historical.Rules.TerritorialProduction);
        var config=SuefExperimentalStartup.TerritorialCandidate(20261013UL,48,2);
        var game=config.Start();
        var session=game.Session;
        Assert.NotNull(session.CurrentProvider.TerritorialProduction);
        Assert.False(session.CurrentProvider.AutomaticIdleAllocation);
        Assert.False(session.CurrentProvider.AutomaticLocalEvents);
        Assert.Equal(2,session.Current.Workers.Workers.Count);
        var aiOwner=Assert.Single(config.Ai).Owner;
        var scope=Assert.Single(game.Player.CaptureContinuation().ExpansionRoster!.Requests);
        Assert.Equal(aiOwner,scope.Policy.Owner);
        var empty=Array.Empty<SuefFounderStep>();
        var native=session.ForkForDiagnostics().Advance(empty);
        var first=game.Player.AdvanceWithReceipt();
        Assert.Equal(native.Hash,first.Publication.Hash);
        Assert.NotNull(first.ScheduledExpansion);
        Assert.Empty(first.Decisions);
        Assert.Equal(new[]{aiOwner},first.DeferredOwners.ToArray());
        Assert.Same(first.Publication,session.LatestAccepted);
        // With the roster deliberately disabled, the same player can close
        // normally without invoking the unsupported legacy estimator.
        game.Player.ConfigureCollectiveProvincialExpansion(null);
        var expected=session.ForkForDiagnostics().Advance(empty);
        var second=game.Player.AdvanceWithReceipt();
        Assert.Equal(expected.Hash,second.Publication.Hash);
        Assert.Null(second.ScheduledExpansion);
        Assert.Empty(second.Decisions);
        Assert.Equal(new[]{aiOwner},second.DeferredOwners.ToArray());
        Assert.Equal(2,session.Accepted.Count);
    }

    [Fact]
    public void ExplicitWorldAndRosterAreRetainedAndInvalidProfilesRejected()
    {
        var profile=new SuefExperimentalStartProfile(false,true,true,true);
        var defaults=SuefExperimentalStartup.Laboratory(profile);
        var world=defaults.World with {Seed=20261014UL};
        var config=SuefExperimentalStartup.Compose(profile,world,3);
        Assert.Same(world,config.World);
        Assert.Equal(3,config.Roster.Civilizations.Count);
        Assert.Equal(2,config.Ai.Count);
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(profile,world,0));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(new(false,false,true,false),world,3));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(new(true,true,false,false),world,3));
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.Compose(new(false,true,false,true),world,3));
    }

    [Fact]
    public void ContinuationArchiveRoundTripsEveryOrderKindWithoutGeneratingWorld()
    {
        // Synthetic wire fixture, deliberately not an admitted economic plan.
        var physical=new GoldbergParameters(48,0);
        PhysicalTacticalTileId Tile(ulong id)=>new(physical,new StrategicCellId(id));
        PhysicalTacticalEdgeId Edge(ulong id)=>new(physical,new StrategicEdgeId(id));
        var owner=new CivilizationId(1UL);
        var farm=new FoundationProductiveTarget(Tile(3),FoundationProductiveActivity.Agriculture);
        var mineral=Enum.GetValues<FoundationMineralId>().First(m=>(uint)m!=0U);
        var mine=new FoundationProductiveTarget(Tile(4),FoundationProductiveActivity.Mining,mineral);
        var bank=new StrategicCellId(3UL);
        var sample=new SuefPlayerContinuation(new GlobalArena.Simulation.WorldStateHash(59U,new string('A',64)),owner,2UL,
            new[]{new SuefFounderStep(owner,new PhysicalWorkerId(1UL),Tile(1),Tile(2))},
            new[]{new SuefLocalOccupationOrder(owner,new PhysicalWorkerId(2UL),Tile(2),PhysicalWorkerOccupation.Agriculture,new CommodityId(4U))},
            new[]{new SuefProductiveFundingOrder(owner,mine,123UL),new SuefProductiveFundingOrder(owner,farm,456UL)},
            new[]{new SuefPlayerProductiveWork(new PhysicalWorkerId(3UL),farm)},
            new[]{new SuefEdgeFundingOrder(owner,Edge(4),789UL){RiverBank=bank},new SuefEdgeFundingOrder(owner,Edge(3),321UL)},
            new[]{new SuefPlayerGroundWork(new PhysicalWorkerId(4UL),Edge(4),bank),new SuefPlayerGroundWork(new PhysicalWorkerId(5UL),Edge(3))},
            new(true,new[]{new CivilizationId(2UL),new CivilizationId(4UL)}));
        byte[] Encode(SuefPlayerContinuation value)
        {
            using var stream=new MemoryStream();
            SuefPlayerContinuationArchive.Write(stream,physical,value);
            return stream.ToArray();
        }
        SuefPlayerContinuation Decode(byte[] bytes)=>SuefPlayerContinuationArchive.Read(new MemoryStream(bytes),physical);
        var payload=Encode(sample);
        var decoded=Decode(payload);
        Assert.Equal(sample.OpeningHash,decoded.OpeningHash);
        Assert.Equal(sample.Owner,decoded.Owner);
        Assert.Equal(sample.PendingPurchases,decoded.PendingPurchases);
        Assert.Equal(sample.Moves.ToArray(),decoded.Moves.ToArray());
        Assert.Equal(sample.Production.ToArray(),decoded.Production.ToArray());
        Assert.Equal(sample.ProductiveFunding.ToArray(),decoded.ProductiveFunding.ToArray());
        Assert.Equal(sample.ProductiveWork.ToArray(),decoded.ProductiveWork.ToArray());
        Assert.Equal(sample.GroundFunding.ToArray(),decoded.GroundFunding.ToArray());
        Assert.Equal(sample.GroundWork.ToArray(),decoded.GroundWork.ToArray());
        Assert.True(decoded.Ai.HasPriorRequests);
        Assert.Equal(sample.Ai.DeferredOwners.ToArray(),decoded.Ai.DeferredOwners.ToArray());
        Assert.Equal(payload,Encode(decoded));
        Assert.Throws<InvalidDataException>(()=>Decode(payload[..^1]));
        Assert.Throws<InvalidDataException>(()=>Decode(payload.Append((byte)0).ToArray()));
        var corrupt=(byte[])payload.Clone(); corrupt[0]^=1;
        Assert.Throws<InvalidDataException>(()=>Decode(corrupt));
        // Header: magic(8), version(4), M/N(8), hash version+hash(36), owner/purchases(16).
        var oversized=(byte[])payload.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(oversized.AsSpan(72,4),100_001);
        Assert.Throws<InvalidDataException>(()=>Decode(oversized));
        Assert.Throws<InvalidDataException>(()=>SuefPlayerContinuationArchive.Read(new MemoryStream(payload),new GoldbergParameters(96,0)));
    }

    [Fact]
    public void TerritorialRecipeSaveRestoresAcceptedBirthsAndPendingWork()
    {
        var recipe=new SuefCandidateRecipe(20261013UL,48,7,SuefCandidateSaveFile.TerritorialRecipeVersion);
        Assert.Equal(3U,SuefCandidateSaveFile.RecipeVersion);
        var game=SuefCandidateGame.Start(recipe);
        var player=game.Game.Player;
        var session=game.Game.Session;
        Assert.True(session.CurrentProvider.TerritorialProduction!.AllocateNewborns);
        for(int i=0;i<6;i++)player.Advance();
        Assert.True(player.Growth.CanAddOne);
        Assert.True(player.TryBuyWorker());
        var birth=player.AdvanceWithReceipt().Publication;
        var child=Assert.Single(birth.NewbornOccupations,o=>o.Owner==player.Owner);
        var target=player.ProductiveFundingChoices(child.Worker).First(t=>t.Activity==FoundationProductiveActivity.Agriculture);
        player.QueueProductiveFunding(child.Worker,target,10_000UL);
        player.QueueProductiveWork(child.Worker,target);
        var folder=Path.Combine(Path.GetTempPath(),"ga-suef-territorial-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path=Path.Combine(folder,"territorial.gasuef");
            game.Save(path);
            var restored=SuefCandidateGame.Load(path);
            Assert.Equal(recipe,restored.Recipe);
            var restoredPlayer=restored.Game.Player;
            var accepted=restored.Game.Session;
            Assert.Equal(session.Accepted.Select(c=>c.Hash).ToArray(),accepted.Accepted.Select(c=>c.Hash).ToArray());
            Assert.Equal(child,Assert.Single(accepted.LatestAccepted!.NewbornOccupations,o=>o.Owner==player.Owner));
            var before=player.CaptureContinuation();var after=restoredPlayer.CaptureContinuation();
            Assert.Equal(before.OpeningHash,after.OpeningHash);
            Assert.Equal(before.ProductiveFunding.ToArray(),after.ProductiveFunding.ToArray());
            Assert.Equal(before.ProductiveWork.ToArray(),after.ProductiveWork.ToArray());
            Assert.Equal(before.ExpansionRoster!.LastReviewed,after.ExpansionRoster!.LastReviewed);
            Assert.Equal(before.ExpansionRoster.Requests.Select(SuefProvincialExpansionScope.From).ToArray(),
                after.ExpansionRoster.Requests.Select(SuefProvincialExpansionScope.From).ToArray());
            for(int i=0;i<3;i++)
                Assert.Equal(player.AdvanceWithReceipt().Publication.Hash,restoredPlayer.AdvanceWithReceipt().Publication.Hash);
            Assert.True(Assert.Single(accepted.Current.ProductiveInfrastructure.Projects,p=>p.Target==target && p.Investor==player.Owner).IsActivated);
            var damaged=File.ReadAllBytes(path);damaged[40]^=1;
            File.WriteAllBytes(path,damaged);
            Assert.Throws<InvalidDataException>(()=>SuefCandidateGame.Load(path));
        }
        finally {Directory.Delete(folder,recursive:true);}
    }

    [Fact]
    public void HumanProvincialPermissionSharesNativeSchedulerAndSurvivesSave()
    {
        var recipe=new SuefCandidateRecipe(20261013UL,48,2,SuefCandidateSaveFile.TerritorialArrivalRecipeVersion);
        var game=SuefCandidateGame.Start(recipe);
        var session=game.Game.Session;
        var player=game.Game.Player;
        var worker=Assert.Single(player.Snapshot().Workers);
        var foreign=Assert.Single(session.Current.Workers.Workers,w=>w.Owner!=player.Owner);
        var initial=player.CaptureContinuation();
        var province=player.ReadHumanProvinceExpansion(worker.Worker).Province;
        Assert.Equal(SuefProvincialExpansionMode.Manual,player.ReadHumanProvinceExpansion(worker.Worker).Mode);
        Assert.Throws<ArgumentException>(()=>player.SetHumanProvinceExpansion(foreign.Id,SuefProvincialExpansionMode.Bare));
        Assert.Throws<ArgumentException>(()=>player.SetHumanProvinceExpansion(worker.Worker,SuefProvincialExpansionMode.Bare,1UL));
        Assert.Throws<ArgumentException>(()=>player.SetHumanProvinceExpansion(worker.Worker,SuefProvincialExpansionMode.WithInvestments,1UL));
        player.SetHumanProvinceExpansion(worker.Worker,SuefProvincialExpansionMode.Bare);
        var enabled=player.CaptureContinuation();
        Assert.Equal(initial.OpeningHash,enabled.OpeningHash);
        var human=Assert.Single(enabled.ExpansionRoster!.Requests,r=>r.Policy.Owner==player.Owner);
        Assert.Equal(province,human.Policy.Province);
        Assert.Null(human.InvestmentPolicy);
        var oldAi=Assert.Single(initial.ExpansionRoster!.Requests);
        var newAi=Assert.Single(enabled.ExpansionRoster.Requests,r=>r.Policy.Owner!=player.Owner);
        Assert.Equal(oldAi.Policy,newAi.Policy);
        Assert.Equal(oldAi.Permission,newAi.Permission);
        Assert.Equal(oldAi.InvestmentSizes,newAi.InvestmentSizes);
        Assert.Equal(oldAi.InvestmentPolicy!.MaxMoneyMicro,newAi.InvestmentPolicy!.MaxMoneyMicro);
        Assert.Equal(oldAi.InvestmentPolicy.MinimumCashReserveMoneyMicro,newAi.InvestmentPolicy.MinimumCashReserveMoneyMicro);
        Assert.Equal(oldAi.InvestmentPolicy.Provinces.ToArray(),newAi.InvestmentPolicy.Provinces.ToArray());
        // Real native slot, not a second publication or forced winner.
        bool reviewed=false;
        for(int i=0;i<8;i++)
        {
            var receipt=player.AdvanceWithReceipt();
            Assert.Equal(i+1,session.Accepted.Count);
            Assert.DoesNotContain(receipt.Publication.Witness.Funding,o=>o.Investor==player.Owner);
            Assert.DoesNotContain(receipt.Publication.Witness.ProductiveFunding,o=>o.Investor==player.Owner);
            if(receipt.ScheduledExpansion?.Selected==new SuefProvincialExpansionScope(player.Owner,province) &&
                receipt.ScheduledExpansion.Turn.Status==SuefProvincialExpansionTurnStatus.Ranked)
            {reviewed=true;break;}
        }
        Assert.True(reviewed);
        var beforeEdit=player.CaptureContinuation();
        player.SetHumanProvinceExpansion(worker.Worker,SuefProvincialExpansionMode.WithInvestments,200_001UL,100_000UL);
        var intent=player.CaptureContinuation();
        var funded=Assert.Single(intent.ExpansionRoster!.Requests,r=>r.Policy.Owner==player.Owner);
        Assert.Equal(beforeEdit.OpeningHash,intent.OpeningHash);
        Assert.Equal(beforeEdit.ExpansionRoster!.LastReviewed,intent.ExpansionRoster.LastReviewed);
        Assert.Equal(200_001UL,funded.InvestmentPolicy!.MaxMoneyMicro);
        Assert.Equal(100_000UL,funded.InvestmentPolicy.MinimumCashReserveMoneyMicro);
        Assert.Equal(100_000UL,funded.InvestmentSizes!.LogisticsMoneyMicro);
        Assert.Equal(100_001UL,funded.InvestmentSizes.ProductiveMoneyMicro);
        var choice=player.ProductionChoices(worker.Worker).First(c=>c.Commodity!=worker.Commodity);
        player.QueueProduction(worker.Worker,choice.Occupation,choice.Commodity);
        var folder=Path.Combine(Path.GetTempPath(),"ga-province-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path=Path.Combine(folder,"territorial.gasuef");game.Save(path);
            var loaded=SuefCandidateGame.Load(path);
            var resumed=loaded.Game.Player;
            Assert.Equal(player.ReadHumanProvinceExpansion(worker.Worker),resumed.ReadHumanProvinceExpansion(worker.Worker));
            var next=player.AdvanceWithReceipt();
            Assert.Equal(next.Publication.Hash,resumed.AdvanceWithReceipt().Publication.Hash);
            Assert.Contains(next.Publication.Witness.OccupationOrders,o=>o.Worker==worker.Worker && o.Commodity==choice.Commodity);
            Assert.DoesNotContain(next.Publication.Witness.Funding,o=>o.Investor==player.Owner);
            Assert.DoesNotContain(next.Publication.Witness.ProductiveFunding,o=>o.Investor==player.Owner);
            player.SetHumanProvinceExpansion(worker.Worker,SuefProvincialExpansionMode.Manual);
            Assert.Equal(SuefProvincialExpansionMode.Manual,player.ReadHumanProvinceExpansion(worker.Worker).Mode);
            Assert.Null(Assert.Single(player.CaptureContinuation().ExpansionRoster!.Requests,r=>r.Policy.Owner==player.Owner).InvestmentPolicy);
        }
        finally {Directory.Delete(folder,recursive:true);}
    }

    [Fact]
    public void CandidateSaveEnvelopeRejectsCorruptionAndFailedWriteKeepsPreviousFile()
    {
        var recipe=new SuefCandidateRecipe(20261014UL,48,3);
        byte[] replay={1,2,3},intent={4,5,6};
        string folder=Path.Combine(Path.GetTempPath(),"ga-suef-save-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path=Path.Combine(folder,"game.gasuef");
            void Save()=>SuefCandidateSaveFile.WriteAtomic(path,s=>SuefCandidateSaveFile.Write(s,recipe,replay,intent));
            Save();
            var original=File.ReadAllBytes(path);
            var decoded=SuefCandidateSaveFile.Read(new MemoryStream(original));
            Assert.Equal(recipe,decoded.Recipe);
            Assert.Equal(3U,decoded.Recipe.Version);
            using var legacy=new MemoryStream();
            var legacyRecipe=recipe with {Version=1U};
            SuefCandidateSaveFile.Write(legacy,legacyRecipe,replay,intent);
            var legacyBytes=legacy.ToArray();
            var legacyDecoded=SuefCandidateSaveFile.Read(new MemoryStream(legacyBytes));
            Assert.Equal(legacyRecipe,legacyDecoded.Recipe);
            using var legacyRewrite=new MemoryStream();
            SuefCandidateSaveFile.Write(legacyRewrite,legacyDecoded.Recipe,legacyDecoded.Replay,legacyDecoded.Continuation);
            Assert.Equal(legacyBytes,legacyRewrite.ToArray());
            using var v2=new MemoryStream();
            var v2Recipe=recipe with {Version=2U};
            SuefCandidateSaveFile.Write(v2,v2Recipe,replay,intent);
            Assert.Equal(v2Recipe,SuefCandidateSaveFile.Read(new MemoryStream(v2.ToArray())).Recipe);
            using var v4=new MemoryStream();
            var v4Recipe=recipe with {Version=4U};
            SuefCandidateSaveFile.Write(v4,v4Recipe,replay,intent);
            Assert.Equal(v4Recipe,SuefCandidateSaveFile.Read(new MemoryStream(v4.ToArray())).Recipe);
            Assert.Equal(replay,decoded.Replay);
            Assert.Equal(intent,decoded.Continuation);
            Assert.Throws<IOException>(()=>SuefCandidateSaveFile.WriteAtomic(path,s=>
            { s.WriteByte(99);throw new IOException("Simulated incomplete write."); }));
            Assert.Equal(original,File.ReadAllBytes(path));
            Assert.Single(Directory.GetFiles(folder));
            replay[0]=7;Save();
            Assert.Equal(replay,SuefCandidateSaveFile.Read(new MemoryStream(File.ReadAllBytes(path))).Replay);
            Assert.Single(Directory.GetFiles(folder));
            var damaged=(byte[])original.Clone();damaged[40]^=1;
            Assert.Throws<InvalidDataException>(()=>SuefCandidateSaveFile.Read(new MemoryStream(damaged)));
            Assert.Throws<InvalidDataException>(()=>SuefCandidateSaveFile.Read(new MemoryStream(original[..^1])));
            Assert.Throws<InvalidDataException>(()=>SuefCandidateSaveFile.Read(new MemoryStream(original.Append((byte)0).ToArray())));
            var wrongVersion=(byte[])original.Clone();wrongVersion[12]^=1;
            Assert.Throws<InvalidDataException>(()=>SuefCandidateSaveFile.Read(new MemoryStream(wrongVersion)));
        }
        finally { Directory.Delete(folder,recursive:true); }
    }
}
