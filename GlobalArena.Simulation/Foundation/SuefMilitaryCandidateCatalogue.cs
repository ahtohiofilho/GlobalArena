using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Stable candidate identities, not a technology tree or final balance.
// Roles must differ through the four tactical attributes, target mask,
// detector capability and the existing economic basket.
internal enum SuefMilitaryCandidateType : uint
{
    Infantry=1, Mounted=2, Artillery=3, Mechanized=4,
    AirDefense=5, SurfaceWarship=6, Escort=7, Submarine=8,
    Fighter=9, Reconnaissance=10
}

internal static class SuefMilitaryCandidateCatalogue
{
    // Relative abstract transport burden, not tonnes, maintenance or
    // ship draft. Infantry is the reference load. Values are provisional.
    internal static ulong TransportLoad(SuefMilitaryCandidateType type)=>type switch
    {
        SuefMilitaryCandidateType.Infantry=>1_000_000UL,
        SuefMilitaryCandidateType.Mounted=>2_000_000UL,
        SuefMilitaryCandidateType.Artillery=>3_000_000UL,
        SuefMilitaryCandidateType.Mechanized=>4_000_000UL,
        SuefMilitaryCandidateType.AirDefense=>3_000_000UL,
        SuefMilitaryCandidateType.SurfaceWarship=>8_000_000UL,
        SuefMilitaryCandidateType.Escort=>5_000_000UL,
        SuefMilitaryCandidateType.Submarine=>5_000_000UL,
        SuefMilitaryCandidateType.Fighter=>2_000_000UL,
        SuefMilitaryCandidateType.Reconnaissance=>1_000_000UL,
        _=>throw new ArgumentOutOfRangeException(nameof(type))
    };

    internal static SuefMilitaryUnitPolicy Create(bool physicalGroundEffort=false,bool differentiatedTransportLoad=false,bool groundOperatingClock=false)
    {
        const SuefMilitaryDomain land=SuefMilitaryDomain.Land,sea=SuefMilitaryDomain.SurfaceNaval,
            air=SuefMilitaryDomain.Air,sub=SuefMilitaryDomain.Submarine;
        SuefMilitaryUnitNeed Need(uint item,ulong amount,SuefMilitaryNeedUse use)
            =>new(new CommodityId(item),amount){CausalUse=use};
        SuefMilitaryUnitNeed Material(FoundationMineralId item,ulong amount)
            =>new(FoundationMineralCommodityCatalog.CommodityFor(item),amount){CausalUse=SuefMilitaryNeedUse.PhysicalMaintenance};
        SuefMilitaryUnitNeed Fuel(ulong amount)
            =>new(FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.PetroleumGas),amount)
                {CausalUse=SuefMilitaryNeedUse.OperationalInput};
        // Six interchangeable crops use the current per-good market basket;
        // equal small claims are provisional, not individual rations.
        SuefMilitaryUnitNeed[] Food(ulong amount)=>Enumerable.Range(3,6)
            .Select(i=>Need((uint)i,amount,SuefMilitaryNeedUse.HumanNutrition)).ToArray();
        SuefMilitaryUnitNeed[] Basket(ulong food,params SuefMilitaryUnitNeed[] material)
            =>Food(food).Concat(material).ToArray();
        SuefMilitaryUnitDefinition Type(SuefMilitaryCandidateType id,SuefIndustrialFamily family,
            ulong price,ulong capital,SuefMilitaryDomain domain,SuefMilitaryDomain mask,
            uint attack,uint protection,uint range,uint mobility,params SuefMilitaryUnitNeed[] needs)
            =>new((uint)id,family,price,capital,needs,
                new SuefMilitaryTacticalProfile(domain,mask,attack,protection,range,mobility),
                differentiatedTransportLoad?TransportLoad(id):1_000_000UL);
        return new SuefMilitaryUnitPolicy(new[]{
            Type(SuefMilitaryCandidateType.Infantry,SuefIndustrialFamily.Infantry,
                250_000UL,250_000UL,land,land,10,10,1,5,Basket(80_000UL,Need(1,50_000UL,SuefMilitaryNeedUse.PhysicalMaintenance))),
            Type(SuefMilitaryCandidateType.Mounted,SuefIndustrialFamily.Infantry,
                500_000UL,500_000UL,land,land,12,8,1,10,Basket(120_000UL,Need(1,50_000UL,SuefMilitaryNeedUse.PhysicalMaintenance))),
            Type(SuefMilitaryCandidateType.Artillery,SuefIndustrialFamily.HeavyLand,
                750_000UL,750_000UL,land,land,24,8,2,5,Basket(60_000UL,Material(FoundationMineralId.Iron,120_000UL))),
            Type(SuefMilitaryCandidateType.Mechanized,SuefIndustrialFamily.HeavyLand,
                1_500_000UL,1_500_000UL,land,land,18,22,1,8,Basket(40_000UL,
                    Material(FoundationMineralId.Iron,150_000UL),Fuel(180_000UL))),
            Type(SuefMilitaryCandidateType.AirDefense,SuefIndustrialFamily.HeavyLand,
                1_000_000UL,1_000_000UL,land,air,20,12,1,5,Basket(40_000UL,
                    Material(FoundationMineralId.Iron,100_000UL),Material(FoundationMineralId.Copper,50_000UL))),
            Type(SuefMilitaryCandidateType.SurfaceWarship,SuefIndustrialFamily.Naval,
                1_500_000UL,1_500_000UL,sea,sea,24,20,1,3,Basket(60_000UL,
                    Material(FoundationMineralId.Iron,180_000UL),Fuel(150_000UL))),
            Type(SuefMilitaryCandidateType.Escort,SuefIndustrialFamily.Naval,
                1_250_000UL,1_250_000UL,sea,sea|sub|air,14,16,1,4,Basket(40_000UL,
                    Material(FoundationMineralId.Iron,120_000UL),Fuel(120_000UL))),
            Type(SuefMilitaryCandidateType.Submarine,SuefIndustrialFamily.Naval,
                1_500_000UL,1_500_000UL,sub,sea|sub,22,12,1,3,Basket(30_000UL,
                    Material(FoundationMineralId.Iron,150_000UL),Fuel(120_000UL))),
            Type(SuefMilitaryCandidateType.Fighter,SuefIndustrialFamily.Aeronautics,
                1_500_000UL,1_500_000UL,air,air|land|sea,20,14,1,8,Basket(20_000UL,
                    Material(FoundationMineralId.Aluminum,100_000UL),Fuel(180_000UL))),
            Type(SuefMilitaryCandidateType.Reconnaissance,SuefIndustrialFamily.Aeronautics,
                750_000UL,750_000UL,air,SuefMilitaryDomain.None,0,8,0,10,Basket(20_000UL,
                    Material(FoundationMineralId.Aluminum,60_000UL),Fuel(100_000UL)))
        },new SuefCapitalDegradationResponse.Inertia(1UL,10UL),groundEffortUnitsPerTurn:5U,
            combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),
                useRuntimeDiplomacy:true,infrastructureDamageMicro:250_000U),
            groundCapacity:WarfareRuntimeState.UnboundedFriendlyCapacity,simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,
            environment:new SuefMilitaryEnvironmentPolicy(physicalGroundEffort?Array.Empty<SuefTerrainProtection>():new[]{
                new SuefTerrainProtection(SuefTerrainKind.ForestPlain,1_250_000U),
                new SuefTerrainProtection(SuefTerrainKind.ForestHill,1_500_000U),
                new SuefTerrainProtection(SuefTerrainKind.RockyMountain,1_750_000U),
                new SuefTerrainProtection(SuefTerrainKind.FrozenMountain,1_750_000U)},1_000_000UL,0U,continuousGroundCapital:true,physicalGroundEffort:physicalGroundEffort,physicalCover:physicalGroundEffort),
            advanceAfterVictory:true,coastalTransport:new SuefMilitaryCoastalTransportPolicy(100_000UL,250_000U),
            persistentEmbarkation:true,surfaceNavalEnabled:true,submarineEnabled:true,airEnabled:true,
            detection:new SuefMilitaryDetectionPolicy(new[]{(uint)SuefMilitaryCandidateType.Escort,
                (uint)SuefMilitaryCandidateType.Submarine,(uint)SuefMilitaryCandidateType.Reconnaissance}),
            militaryExploration:true,supply:SuefMilitarySupplyPolicy.Native(lastLegWork:true,settleSeaFreight:true,sharedSeaHistory:true,temporalSupply:true),
            retainTemporaryTransport:true,multiStepGround:true,temporalGroundContacts:true,temporalFixedDomains:true,unifiedTemporalMovement:true,singleCombatTarget:true,persistentConquest:true,captureWorkers:true,captureIndustry:true,captureProductive:true,captureGenerators:true,captureEdges:true,territorialTitles:true,hostileBorderAccess:true,sharedIndustrialThroughput:true,groundOperatingClock:groundOperatingClock);
    }
}
