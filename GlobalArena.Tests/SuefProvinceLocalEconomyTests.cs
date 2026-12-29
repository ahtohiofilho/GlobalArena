using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceLocalEconomyTests
{
    private static readonly GoldbergParameters Physical=new(48,0);
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly CommodityId Food=new(3);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(Physical,new StrategicCellId(id));
    private static StrategicCellId Province(PhysicalTacticalTileId tile)
        =>new(tile.FineStrategicCellId.Value<=3UL?1UL:2UL);
    private static SuefProvinceGroundAdmission Scope(CivilizationId owner,ulong[] land,params (ulong,ulong)[] links)
        =>new(owner,land.Select(Tile).ToArray(),links.Select(e=>new SuefProvinceGroundConnection(Tile(e.Item1),Tile(e.Item2))).ToArray());

    private static FoundationPhysicalCommodityMarketInputs Market()
    {
        var demand=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,30UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),A,Food,1,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),B,Food,1,10UL)};
        var physical=new[]{new FoundationPhysicalCommodityMarketDemand(Tile(2),Food,2,40UL),
            new FoundationPhysicalCommodityMarketDemand(Tile(3),Food,1,20UL)};
        return new(demand,physical,new[]{
            new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,75UL)},
            new[]{Food},3,60UL,75UL);
    }

    [Fact]
    public void DisconnectedDomainsCannotMergeThroughAnotherProvinceOrAnotherOwner()
    {
        // A has 1--2 internally, and 2--4--3 through a neighboring region.
        // B knows the direct 2--3 link. B's admission does not grant it to A.
        var a=Scope(A,new ulong[]{1,2,3,4},(1,2),(2,4),(4,3));
        var b=Scope(B,new ulong[]{2,3},(2,3));
        var local=SuefProvinceLocalEconomy.Prepare(1UL,Market(),Province,new[]{a,b});
        var first=local.DomainOf(A,Tile(1));
        Assert.Equal(first,local.DomainOf(A,Tile(2)));
        Assert.NotEqual(first,local.DomainOf(A,Tile(3)));
        Assert.Equal(local.DomainOf(B,Tile(2)),local.DomainOf(B,Tile(3)));
        var domain=local.Domains.Single(d=>d.Key==first);
        Assert.Equal(2,domain.GroundNodes);Assert.Equal(1,domain.InternalLinks);Assert.Equal(1,domain.BorderContacts);
        Assert.Equal(new SuefProvinceLocalQuantity(Food,75UL,30UL),Assert.Single(domain.Quantities));
        var disconnected=local.Domains.Single(d=>d.Key==local.DomainOf(A,Tile(3)));
        Assert.Equal(new SuefProvinceLocalQuantity(Food,0UL,20UL),Assert.Single(disconnected.Quantities));
        var transit=local.Domains.Single(d=>d.Key==local.DomainOf(A,Tile(4)));
        Assert.Empty(transit.Quantities);Assert.Equal(2,transit.BorderContacts);
        Assert.Equal(2,local.Gross.Rows.Count);
        Assert.Equal(75UL,local.Gross.Rows.Single(r=>r.Key.Owner==A).ProducedMicro);
        Assert.Equal(50UL,local.Gross.Rows.Single(r=>r.Key.Owner==A).DemandMicro);
    }

    [Fact]
    public void DomainIdentityAndTotalsAreIndependentOfAdmissionEnumeration()
    {
        var a=Scope(A,new ulong[]{1,2,3,4},(1,2),(2,4),(4,3));
        var b=Scope(B,new ulong[]{2,3},(2,3));
        var first=SuefProvinceLocalEconomy.Prepare(1UL,Market(),Province,new[]{a,b});
        var reverse=a with {Land=a.Land.Reverse().ToArray(),
            Links=a.Links.Reverse().Select(l=>new SuefProvinceGroundConnection(l.B,l.A)).ToArray()};
        var second=SuefProvinceLocalEconomy.Prepare(1UL,Market(),Province,new[]{b,reverse});
        Assert.Equal(first.Gross.Rows.ToArray(),second.Gross.Rows.ToArray());
        Assert.Equal(first.Domains.Select(d=>(d.Key,d.GroundNodes,d.InternalLinks,d.BorderContacts)).ToArray(),
            second.Domains.Select(d=>(d.Key,d.GroundNodes,d.InternalLinks,d.BorderContacts)).ToArray());
        Assert.Equal(first.Domains.SelectMany(d=>d.Quantities).ToArray(),second.Domains.SelectMany(d=>d.Quantities).ToArray());
        foreach(var tile in a.Land)Assert.Equal(first.DomainOf(A,tile),second.DomainOf(A,tile));
    }

    [Fact]
    public void MissingEconomicAdmissionAndInvalidLinksAreRejected()
    {
        var b=Scope(B,new ulong[]{2,3},(2,3));
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceLocalEconomy.Prepare(1UL,Market(),Province,
            new[]{Scope(A,new ulong[]{1,2},(1,2)),b}));
        Assert.Throws<ArgumentException>(()=>SuefProvinceLocalEconomy.Prepare(1UL,Market(),Province,
            new[]{Scope(A,new ulong[]{1,2,3},(1,4)),b}));
        Assert.Throws<ArgumentException>(()=>SuefProvinceLocalEconomy.Prepare(1UL,Market(),Province,
            new[]{Scope(A,new ulong[]{1,2,3},(1,2),(2,1)),b}));
    }

    [Fact]
    public void SparseCorridorsIncludeLocalLegsAndAccumulateSharedPhysicalLoads()
    {
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t.FineStrategicCellId.Value<=3UL?1UL:
            t.FineStrategicCellId.Value<=5UL?2UL:3UL);
        PhysicalTacticalEdgeId Edge(ulong n)=>new(Physical,new StrategicEdgeId(n));
        SuefProvinceGroundCostLink Link(ulong a,ulong b,ulong edge,ulong ab,ulong ba,ulong toll,ulong reference)
            =>new(Tile(a),Tile(b),Edge(edge),ab,ba,toll,reference);
        var links=new[]{
            Link(1,2,1,3,7,1,100),
            Link(2,3,2,1,1,0,100),
            Link(4,5,3,4,5,0,80),
            Link(1,4,4,100,100,0,200),
            Link(2,5,5,2,6,2,40),
            Link(2,6,6,1,1,0,70)};
        var land=Enumerable.Range(1,6).Select(i=>Tile((ulong)i)).ToArray();
        var scopes=new[]{new SuefProvinceGroundCostAdmission(A,land,links),
            new SuefProvinceGroundCostAdmission(B,land,links)};
        var local=SuefProvinceLocalEconomy.Prepare(1UL,Market(),Partition,scopes.Select(s=>
            new SuefProvinceGroundAdmission(s.Owner,s.Land,s.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())));
        var corridors=SuefProvinceGroundCorridors.Prepare(local,scopes,SuefProvinceGroundAnchorPolicy.LowestBorderId);
        var a=local.DomainOf(A,Tile(1));var b=local.DomainOf(A,Tile(4));var c=local.DomainOf(A,Tile(6));
        var ab=new SuefProvinceGroundCorridorKey(a,b);var ba=new SuefProvinceGroundCorridorKey(b,a);
        var ac=new SuefProvinceGroundCorridorKey(a,c);
        var foreign=new SuefProvinceGroundCorridorKey(local.DomainOf(B,Tile(1)),local.DomainOf(B,Tile(4)));
        Assert.Equal(1UL,corridors.SourceCycle);
        Assert.Equal(6,corridors.PhysicalBorderLinks);
        Assert.Equal(12,corridors.LocalSearches);
        Assert.Equal(8,corridors.Quotes.Count);
        Assert.Equal(new SuefProvinceGroundCorridorQuote(ab,10,3,40),corridors.Quotes.Single(q=>q.Key==ab));
        Assert.Equal(new SuefProvinceGroundCorridorQuote(ba,17,3,40),corridors.Quotes.Single(q=>q.Key==ba));
        Assert.DoesNotContain(corridors.Quotes,q=>q.Key.From.Owner!=q.Key.To.Owner);
        var loads=corridors.ReadPhysicalLoads(new[]{new SuefProvinceGroundCorridorUse(ab,10),
            new SuefProvinceGroundCorridorUse(ba,20),new SuefProvinceGroundCorridorUse(ac,30),
            new SuefProvinceGroundCorridorUse(foreign,40)});
        Assert.Equal(100UL,loads[Edge(1)]); // shared by both directions, corridors and owners
        Assert.Equal(70UL,loads[Edge(3)]);Assert.Equal(70UL,loads[Edge(5)]);
        Assert.Equal(30UL,loads[Edge(6)]);
        Assert.False(loads.ContainsKey(Edge(4))); // expensive crossing not used
        Assert.Throws<ArgumentException>(()=>corridors.ReadPhysicalLoads(new[]{new SuefProvinceGroundCorridorUse(ab,0)}));
        var reordered=scopes.Reverse().Select(s=>s with {Land=s.Land.Reverse().ToArray(),
            Links=s.Links.Reverse().ToArray()});
        var repeat=SuefProvinceGroundCorridors.Prepare(local,reordered,SuefProvinceGroundAnchorPolicy.LowestBorderId);
        Assert.Equal(corridors.Quotes.ToArray(),repeat.Quotes.ToArray());
        Assert.Throws<ArgumentException>(()=>SuefProvinceGroundCorridors.Prepare(local,
            new[]{scopes[0] with {Links=links.Skip(1).ToArray()},scopes[1]},SuefProvinceGroundAnchorPolicy.LowestBorderId));
    }

    [Fact]
    public void HighestReferenceDemandMaySelectInteriorAndPreservesTransitFallback()
    {
        // A's tiles 2 and 3 are interior. The largest consumer is 2,
        // with demand split across commodities, including maintenance.
        // B has different demand and its own admitted domain.
        var wood=new CommodityId(1);
        var rows=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,wood,0,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),A,Food,1,35UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),B,Food,1,100UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(rows,
            rows.GroupBy(d=>(d.Tile,d.Commodity)).Select(g=>new FoundationPhysicalCommodityMarketDemand(
                g.Key.Tile,g.Key.Commodity,g.Sum(d=>d.WorkerCount),g.Aggregate(0UL,(sum,d)=>sum+d.DemandMicro))).ToArray(),
            Array.Empty<FoundationPhysicalSupplyLot>(),new[]{Food,wood},3,175UL,0UL);
        StrategicCellId Partition(PhysicalTacticalTileId tile)=>new(tile.FineStrategicCellId.Value<=3UL?1UL:2UL);
        var land=Enumerable.Range(1,5).Select(i=>Tile((ulong)i)).ToArray();
        var links=new[]{
            new SuefProvinceGroundCostLink(Tile(1),Tile(2),new(Physical,new StrategicEdgeId(1UL)),3,7,0,100),
            new SuefProvinceGroundCostLink(Tile(2),Tile(3),new(Physical,new StrategicEdgeId(2UL)),4,5,0,100),
            new SuefProvinceGroundCostLink(Tile(1),Tile(4),new(Physical,new StrategicEdgeId(3UL)),10,12,0,100),
            new SuefProvinceGroundCostLink(Tile(4),Tile(5),new(Physical,new StrategicEdgeId(4UL)),2,2,0,100)};
        var scopes=new[]{new SuefProvinceGroundCostAdmission(A,land,links),new SuefProvinceGroundCostAdmission(B,land,links)};
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,scopes.Select(scope=>
            new SuefProvinceGroundAdmission(scope.Owner,scope.Land,scope.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())));
        var a=local.DomainOf(A,Tile(1));var b=local.DomainOf(B,Tile(1));var transit=local.DomainOf(A,Tile(4));
        Assert.Equal(40UL,local.ReferenceDemandAt(A,Tile(2)));
        var result=SuefProvinceGroundCorridors.Prepare(local,scopes);
        var baseline=SuefProvinceGroundCorridors.Prepare(local,scopes,SuefProvinceGroundAnchorPolicy.LowestBorderId);
        Assert.Equal(Tile(2),result.AnchorOf(a));Assert.Equal(Tile(3),result.AnchorOf(b));
        Assert.Equal(Tile(4),result.AnchorOf(transit));Assert.Equal(Tile(1),baseline.AnchorOf(a));
        Assert.Equal(baseline.LocalSearches,result.LocalSearches);
        Assert.Equal(baseline.Quotes.Count,result.Quotes.Count);
        var ab=new SuefProvinceGroundCorridorKey(a,transit);
        Assert.Equal(new SuefProvinceGroundCorridorQuote(ab,17,0,100),result.Quotes.Single(q=>q.Key==ab));
        Assert.Equal(new SuefProvinceGroundCorridorQuote(ab,10,0,100),baseline.Quotes.Single(q=>q.Key==ab));
        Assert.Equal(10UL,result.ReadPhysicalLoads(new[]{new SuefProvinceGroundCorridorUse(ab,10)})[links[0].Edge]);
        // Equal positive demand breaks ties by lower tile ID, not border status.
        var tied=rows.Select(row=>row.Owner==A&&row.Tile==Tile(3)?row with {DemandMicro=40UL}:row).ToArray();
        var tiedMarket=new FoundationPhysicalCommodityMarketInputs(tied,
            tied.GroupBy(d=>(d.Tile,d.Commodity)).Select(g=>new FoundationPhysicalCommodityMarketDemand(
                g.Key.Tile,g.Key.Commodity,g.Sum(d=>d.WorkerCount),g.Aggregate(0UL,(sum,d)=>sum+d.DemandMicro))).ToArray(),
            Array.Empty<FoundationPhysicalSupplyLot>(),new[]{Food,wood},3,180UL,0UL);
        var tiedLocal=SuefProvinceLocalEconomy.Prepare(1UL,tiedMarket,Partition,scopes.Select(scope=>
            new SuefProvinceGroundAdmission(scope.Owner,scope.Land,scope.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())));
        Assert.Equal(Tile(2),SuefProvinceGroundCorridors.Prepare(tiedLocal,scopes.Reverse()).AnchorOf(a));
    }

    [Fact]
    public void PriorSettledValueOverridesCurrentDemandAndDoesNotReviveAbandonedSites()
    {
        var market=Market();
        var land=Enumerable.Range(1,4).Select(i=>Tile((ulong)i)).ToArray();
        SuefProvinceGroundCostLink Link(ulong a,ulong b,ulong edge)
            =>new(Tile(a),Tile(b),new(Physical,new StrategicEdgeId(edge)),1,1,0,100);
        var links=new[]{Link(1,2,1),Link(2,3,2),Link(1,4,3)};
        var scopes=new[]{new SuefProvinceGroundCostAdmission(A,land,links),new SuefProvinceGroundCostAdmission(B,land,links)};
        var local=SuefProvinceLocalEconomy.Prepare(2UL,market,Province,scopes.Select(scope=>
            new SuefProvinceGroundAdmission(scope.Owner,scope.Land,scope.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())));
        var a=local.DomainOf(A,Tile(1));var b=local.DomainOf(B,Tile(1));var transit=local.DomainOf(A,Tile(4));
        var receipts=new[]{
            new SuefProvinceConsumedValue(A,Tile(2),100),
            new SuefProvinceConsumedValue(A,Tile(3),60),
            new SuefProvinceConsumedValue(A,Tile(3),50),
            new SuefProvinceConsumedValue(A,Tile(1),1000), // no current demand
            new SuefProvinceConsumedValue(B,Tile(3),10000), // not A's receipts, no current B demand
            new SuefProvinceConsumedValue(A,Tile(4),5000)}; // now transit
        var history=SuefProvinceConsumptionHistory.FromSettled(1UL,receipts);
        Assert.Equal(new System.Numerics.BigInteger(110),history.ValueAt(A,Tile(3)));
        var result=SuefProvinceGroundCorridors.Prepare(local,scopes,history:history);
        var control=SuefProvinceGroundCorridors.Prepare(local,scopes,SuefProvinceGroundAnchorPolicy.HighestReferenceDemand);
        Assert.Equal(Tile(3),result.AnchorOf(a));Assert.Equal(Tile(2),control.AnchorOf(a));
        Assert.Equal(Tile(2),result.AnchorOf(b));Assert.Equal(Tile(4),result.AnchorOf(transit));
        Assert.Equal(control.LocalSearches,result.LocalSearches);Assert.Equal(control.Quotes.Count,result.Quotes.Count);
        Assert.Throws<ArgumentException>(()=>SuefProvinceGroundCorridors.Prepare(local,scopes));
        Assert.Throws<ArgumentException>(()=>SuefProvinceGroundCorridors.Prepare(local,scopes,
            history:SuefProvinceConsumptionHistory.FromSettled(2UL,receipts)));
        Assert.Throws<ArgumentException>(()=>SuefProvinceConsumptionHistory.FromSettled(1UL,
            new[]{new SuefProvinceConsumedValue(A,Tile(1),-1)}));
        var repeat=SuefProvinceGroundCorridors.Prepare(local,scopes.Reverse(),
            history:SuefProvinceConsumptionHistory.FromSettled(1UL,receipts.Reverse()));
        Assert.Equal(result.AnchorOf(a),repeat.AnchorOf(a));Assert.Equal(result.Quotes.ToArray(),repeat.Quotes.ToArray());
        var empty=SuefProvinceConsumptionHistory.FromSettled(1UL,Array.Empty<SuefProvinceConsumedValue>());
        Assert.Equal(control.AnchorOf(a),SuefProvinceGroundCorridors.Prepare(local,scopes,history:empty).AnchorOf(a));
        var tied=SuefProvinceConsumptionHistory.FromSettled(1UL,new[]{
            new SuefProvinceConsumedValue(A,Tile(2),100),new SuefProvinceConsumedValue(A,Tile(3),100)});
        Assert.Equal(Tile(2),SuefProvinceGroundCorridors.Prepare(local,scopes,history:tied).AnchorOf(a));
    }

    [Fact]
    public void LocalAccessUsesDirectionalWeightedCostsAndCoversIsolatedEconomicDomains()
    {
        var wood=new CommodityId(1);
        var demand=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,30UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),A,Food,1,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,wood,0,10UL),
            new FoundationPhysicalCommodityDemandLine(Tile(5),A,Food,1,5UL)};
        var lots=new[]{
            new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,75UL),
            new FoundationPhysicalSupplyLot(Tile(3),A,PhysicalWorkerOccupation.Agriculture,Food,1,25UL),
            new FoundationPhysicalSupplyLot(Tile(3),A,PhysicalWorkerOccupation.Forestry,wood,1,10UL),
            new FoundationPhysicalSupplyLot(Tile(6),A,PhysicalWorkerOccupation.Agriculture,Food,1,8UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demand,
            demand.Select(d=>new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            lots,new[]{Food,wood},3,65UL,118UL);
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t.FineStrategicCellId.Value<=3UL?1UL:
            t.FineStrategicCellId.Value==4UL?2UL:3UL);
        SuefProvinceGroundCostLink Link(ulong a,ulong b,ulong edge,ulong ab,ulong ba,ulong toll)
            =>new(Tile(a),Tile(b),new(Physical,new StrategicEdgeId(edge)),ab,ba,toll,100UL);
        var links=new[]{Link(1,2,1,3,7,1),Link(2,3,2,4,8,2),Link(1,4,3,10,12,0),Link(5,6,4,5,9,1)};
        var land=Enumerable.Range(1,7).Select(i=>Tile((ulong)i)).ToArray();
        var cost=new SuefProvinceGroundCostAdmission(A,land,links);
        var scope=new SuefProvinceGroundAdmission(A,land,links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray());
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,new[]{scope});
        var corridors=SuefProvinceGroundCorridors.Prepare(local,new[]{cost});
        var active=local.DomainOf(A,Tile(2));var isolated=local.DomainOf(A,Tile(5));var empty=local.DomainOf(A,Tile(7));
        Assert.Equal(Tile(2),corridors.AnchorOf(active));Assert.Equal(Tile(5),corridors.AnchorOf(isolated));
        Assert.Equal(6,corridors.LocalSearches);
        Assert.Equal(2,corridors.Quotes.Count);
        Assert.DoesNotContain(corridors.Quotes,q=>q.Key.From==isolated||q.Key.To==isolated);
        Assert.DoesNotContain(corridors.AccessQuotes,q=>q.Domain==empty);
        Assert.Equal(new SuefProvinceGroundAccessQuote(active,Food,100,50,425,125,80,40),
            corridors.AccessQuotes.Single(q=>q.Domain==active&&q.Commodity==Food));
        Assert.Equal(new SuefProvinceGroundAccessQuote(active,wood,10,10,80,20,0,0),
            corridors.AccessQuotes.Single(q=>q.Domain==active&&q.Commodity==wood));
        Assert.Equal(new SuefProvinceGroundAccessQuote(isolated,Food,8,5,72,8,0,0),
            corridors.AccessQuotes.Single(q=>q.Domain==isolated&&q.Commodity==Food));
        Assert.Equal(3,corridors.AccessQuotes.Count);
        var reversed=SuefProvinceGroundCorridors.Prepare(local,new[]{cost with {Land=land.Reverse().ToArray(),Links=links.Reverse().ToArray()}});
        Assert.Equal(corridors.AccessQuotes.ToArray(),reversed.AccessQuotes.ToArray());
    }

    [Fact]
    public void TransitBypassesAnchorLoopsWithoutNewSearchesOrInventedEdges()
    {
        // Province B has an economic anchor at 2, off the through route.
        // Ingress 3 and egress 4 connect without visiting that anchor.
        var demand=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(1),A,Food,1,10UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,100UL),
            new FoundationPhysicalCommodityDemandLine(Tile(5),A,Food,1,20UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demand,
            demand.Select(d=>new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            Array.Empty<FoundationPhysicalSupplyLot>(),new[]{Food},3,130UL,0UL);
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t.FineStrategicCellId.Value switch
            {1UL=>1UL,5UL=>3UL,6UL=>4UL,_=>2UL});
        PhysicalTacticalEdgeId Edge(ulong n)=>new(Physical,new StrategicEdgeId(n));
        SuefProvinceGroundCostLink Link(ulong a,ulong b,ulong edge,ulong ab,ulong ba,ulong toll,ulong reference)
            =>new(Tile(a),Tile(b),Edge(edge),ab,ba,toll,reference);
        var links=new[]{Link(1,3,1,5,6,1,100),Link(3,2,2,7,8,2,10),
            Link(3,4,3,3,4,1,80),Link(4,5,4,9,10,3,60),Link(3,6,5,11,12,0,90)};
        var land=Enumerable.Range(1,6).Select(i=>Tile((ulong)i)).ToArray();
        var costs=new SuefProvinceGroundCostAdmission(A,land,links);
        var scope=new SuefProvinceGroundAdmission(A,land,links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray());
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,new[]{scope});
        var graph=SuefProvinceGroundCorridors.Prepare(local,new[]{costs});
        var a=local.DomainOf(A,Tile(1));var b=local.DomainOf(A,Tile(2));
        var c=local.DomainOf(A,Tile(5));var d=local.DomainOf(A,Tile(6));
        var ab=new SuefProvinceGroundCorridorKey(a,b);var ba=new SuefProvinceGroundCorridorKey(b,a);
        var bc=new SuefProvinceGroundCorridorKey(b,c);var cb=new SuefProvinceGroundCorridorKey(c,b);
        var bd=new SuefProvinceGroundCorridorKey(b,d);
        Assert.Equal(Tile(2),graph.AnchorOf(b));
        Assert.Equal(8,graph.LocalSearches);Assert.Equal(6,graph.Quotes.Count);
        Assert.Equal(6,graph.TransitQuotes.Count);
        var turn=new SuefProvinceGroundTransitKey(ab,bc);
        Assert.Equal(new SuefProvinceGroundTransitQuote(turn,new(3,1,80UL),2),
            graph.TransitQuotes.Single(q=>q.Key==turn));
        var samePortal=new SuefProvinceGroundTransitKey(ab,bd);
        Assert.Equal(new SuefProvinceGroundTransitQuote(samePortal,new(0,0,null),2),
            graph.TransitQuotes.Single(q=>q.Key==samePortal));
        var original=graph.ReadPhysicalLoads(new[]{new SuefProvinceGroundCorridorUse(ab,10),new SuefProvinceGroundCorridorUse(bc,10)});
        var journey=graph.ReadJourney(new[]{ab,bc},10UL);
        Assert.Equal(new SuefProvinceGroundLegQuote(17,5,60UL),journey.UnitQuote);
        Assert.Equal(20UL,original[Edge(2)]);Assert.False(journey.Loads.ContainsKey(Edge(2)));
        Assert.Equal(3,journey.Loads.Count);Assert.All(journey.Loads.Values,v=>Assert.Equal(10UL,v));
        var reverse=graph.ReadJourney(new[]{cb,ba},10UL);
        Assert.Equal(new SuefProvinceGroundLegQuote(20,5,60UL),reverse.UnitQuote);
        Assert.False(reverse.Loads.ContainsKey(Edge(2)));
        var single=graph.ReadJourney(new[]{ab},10UL);
        Assert.Equal(new SuefProvinceGroundLegQuote(12,3,10UL),single.UnitQuote);
        Assert.Equal(10UL,single.Loads[Edge(2)]);
        Assert.Throws<ArgumentException>(()=>graph.ReadJourney(new[]{ab,ba},10UL));
        Assert.Throws<ArgumentException>(()=>graph.ReadJourney(new[]{ab,cb},10UL));
        Assert.Throws<ArgumentException>(()=>graph.ReadJourney(new[]{ab,bc},0UL));
        var repeat=SuefProvinceGroundCorridors.Prepare(local,new[]{costs with
            {Land=land.Reverse().ToArray(),Links=links.Reverse().ToArray()}});
        Assert.Equal(graph.TransitQuotes.ToArray(),repeat.TransitQuotes.ToArray());
    }

    [Fact]
    public void SharedMarketsUseActualSellerAdmissionWithoutDuplicatingForeignDemand()
    {
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t.FineStrategicCellId.Value switch
            {1UL=>1UL,6UL=>3UL,7UL=>4UL,_=>2UL});
        var demand=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,30UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),B,Food,1,40UL),
            new FoundationPhysicalCommodityDemandLine(Tile(4),B,Food,1,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(7),A,Food,1,10UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demand,
            demand.Select(d=>new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            new[]{new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,75UL),
                new FoundationPhysicalSupplyLot(Tile(6),B,PhysicalWorkerOccupation.Agriculture,Food,1,75UL)},
            new[]{Food},4,100UL,150UL);
        SuefProvinceGroundCostLink Link(ulong x,ulong y,ulong edge,ulong xy,ulong yx)
            =>new(Tile(x),Tile(y),new(Physical,new StrategicEdgeId(edge)),xy,yx,0UL,100UL);
        var scopes=new[]{
            new SuefProvinceGroundCostAdmission(A,new ulong[]{1,2,3,7}.Select(Tile).ToArray(),
                new[]{Link(1,2,1,10,11),Link(2,3,2,2,3)}),
            new SuefProvinceGroundCostAdmission(B,new ulong[]{2,3,4,6,7}.Select(Tile).ToArray(),
                new[]{Link(2,3,2,2,3),Link(3,4,3,4,5),Link(4,6,4,10,11)})};
        var admissions=scopes.Select(scope=>new SuefProvinceGroundAdmission(scope.Owner,scope.Land,
            scope.Links.Select(l=>new SuefProvinceGroundConnection(l.A,l.B)).ToArray())).ToArray();
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,admissions);
        var shared=SuefProvinceSharedDemand.Prepare(local);
        Assert.Equal(3,shared.Pools.Count);Assert.Equal(4,shared.Members.Count);
        Assert.Equal(100UL,shared.Pools.Aggregate(0UL,(sum,p)=>sum+p.DemandMicro));
        var common=shared.Pools.Single(p=>p.DemandMicro==70UL).Key;
        var restricted=shared.Pools.Single(p=>p.DemandMicro==20UL).Key;
        var isolated=shared.Pools.Single(p=>p.DemandMicro==10UL).Key;
        Assert.Equal(new[]{A,B},shared.Members.Where(m=>m.Pool==common).Select(m=>m.Buyer).ToArray());
        var graph=SuefProvinceGroundCorridors.Prepare(local,scopes,sharedDemand:shared);
        var a=local.DomainOf(A,Tile(2));var b=local.DomainOf(B,Tile(3));
        Assert.Equal(4,shared.AccessDomains); // two shared connected domains and both isolated views
        Assert.Equal(new SuefProvincePoolAccessQuote(common,a,70UL,80,0),
            graph.PoolAccess.Single(q=>q.Pool==common&&q.Domain==a));
        Assert.Equal(new SuefProvincePoolAccessQuote(common,b,70UL,90,0),
            graph.PoolAccess.Single(q=>q.Pool==common&&q.Domain==b));
        Assert.DoesNotContain(graph.PoolAccess,q=>q.Pool==restricted&&q.Domain.Owner==A);
        var foreignOnly=local.DomainOf(B,Tile(7));
        Assert.Empty(local.Domains.Single(d=>d.Key==foreignOnly).Quantities);
        Assert.Equal(Tile(7),graph.AnchorOf(foreignOnly));
        Assert.Contains(graph.PoolAccess,q=>q.Pool==isolated&&q.Domain==foreignOnly);
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,graph.TransitQuotes,
            graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_SHARED_TEST",new[]{new FoundationCommodityCargoConversion(Food,1_000_000UL)});
        var taxes=new Dictionary<CivilizationId,uint>{{A,0U},{B,0U}};
        var result=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,network,cargo,taxes);
        Assert.Equal(2,result.CoarseSearches);Assert.Equal(3,result.AdmittedQuotes);
        Assert.Equal(150UL,result.Market.Receipts.Aggregate(0UL,(sum,s)=>sum+s.GoodsMicro));
        var commonSales=result.Market.Receipts.Where(s=>s.Target==common).ToArray();
        Assert.Equal(2,commonSales.Length);
        Assert.Equal(commonSales[0].PriceMicro,commonSales[1].PriceMicro);
        Assert.Contains(commonSales,s=>s.Source.Domain.Owner==A);
        Assert.Contains(commonSales,s=>s.Source.Domain.Owner==B);
        Assert.All(result.Market.Receipts.Where(s=>s.Target==restricted),s=>Assert.Equal(B,s.Source.Domain.Owner));
        Assert.Contains(result.Market.Receipts,s=>s.Target==restricted);
        Assert.Null(result.Market.Prices.Single(p=>p.Pool==isolated).PriceMicro);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,result.Market,cargo);
        Assert.Equal(150UL,endpoints.Dispatches.Aggregate(0UL,(sum,d)=>sum+d.GoodsMicro));
        Assert.Equal(150UL,endpoints.Receptions.Aggregate(0UL,(sum,d)=>sum+d.GoodsMicro));
        Assert.Contains(endpoints.Receptions,r=>r.Member.Buyer!=result.Market.Receipts[r.ReceiptOrdinal-1].Source.Domain.Owner);
        Assert.DoesNotContain(endpoints.Receptions,r=>r.Member.Pool==isolated);
        var physicalFlow=graph.AuditGroundFlows(result,endpoints);
        Assert.Equal(result.Market.Receipts.Count,physicalFlow.Receipts.Count);
        Assert.Equal(150UL,physicalFlow.Sites.Aggregate(0UL,(sum,x)=>checked(sum+x.OriginCargo)));
        Assert.Equal(150UL,physicalFlow.Sites.Aggregate(0UL,(sum,x)=>checked(sum+x.DestinationCargo)));
        Assert.All(physicalFlow.Sites,x=>Assert.Equal(
            new System.Numerics.BigInteger(x.OriginCargo)+x.IncomingCargo,
            new System.Numerics.BigInteger(x.DestinationCargo)+x.OutgoingCargo));
        Assert.Contains(physicalFlow.Edges,e=>e.Edge.FineStrategicEdgeId.Value==1UL&&e.TotalCargo==75UL);
        Assert.Contains(physicalFlow.Edges,e=>e.Edge.FineStrategicEdgeId.Value==4UL&&e.TotalCargo==75UL);
        Assert.All(physicalFlow.Receipts,x=>
        {
            var r=result.Market.Receipts[x.ReceiptOrdinal-1];
            Assert.Equal(r.GrossScaled-r.TaxScaled,x.NetScaled+x.FreightScaled+x.TollScaled);
        });
        var repeat= SuefProvinceSharedDemand.Prepare(SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,admissions.Reverse()));
        Assert.Equal(shared.Pools.ToArray(),repeat.Pools.ToArray());Assert.Equal(shared.Members.ToArray(),repeat.Members.ToArray());
        Console.WriteLine($"GA_PROVINCE_ECON07C2_SHARED_PASS pools={shared.Pools.Count} members={shared.Members.Count} searches={result.CoarseSearches} quotes={result.AdmittedQuotes} common_price=true foreign_admission=true isolated_unserved=true");
    }

    [Fact]
    public void EndpointQuotasConserveRealLotsAndDemandWithoutCartesianShipmentPairs()
    {
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t.FineStrategicCellId.Value switch
            {1UL or 2UL=>1UL,4UL or 5UL=>2UL,_=>3UL});
        var demands=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(4),A,Food,1,1UL),
            new FoundationPhysicalCommodityDemandLine(Tile(5),A,Food,1,2UL),
            new FoundationPhysicalCommodityDemandLine(Tile(6),A,Food,1,3UL)};
        var lots=new[]{
            new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,4UL),
            new FoundationPhysicalSupplyLot(Tile(2),A,PhysicalWorkerOccupation.Agriculture,Food,1,8UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demands,
            demands.Select(d=>new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            lots,new[]{Food},3,6UL,12UL);
        var admission=Scope(A,new ulong[]{1,2,4,5,6},(1,2),(2,4),(4,5),(5,6));
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,new[]{admission});
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var source=new SuefProvinceSupplyKey(local.DomainOf(A,Tile(1)),Food);
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_ENDPOINT_TEST",
            new[]{new FoundationCommodityCargoConversion(Food,1_500_000UL)});
        var plan=SuefProvinceMarketClearing.Clear(1UL,new[]{new SuefProvinceMarketSupply(source,12UL)},
            shared.Pools,shared.Pools.Select(p=>new SuefProvinceMarketQuote(source,p.Key,0,0)),
            cargo,new Dictionary<CivilizationId,uint>{{A,0U}});
        Assert.Equal(2,plan.Receipts.Count);
        Assert.All(plan.Receipts,r=>Assert.Equal(6UL,r.GoodsMicro));
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan,cargo);
        Assert.Equal(3,endpoints.Dispatches.Count);
        Assert.Equal(3,endpoints.Receptions.Count);
        Assert.Equal(new ulong[]{4UL,8UL},endpoints.Dispatches.GroupBy(d=>d.Lot.Tile)
            .OrderBy(g=>g.Key.FineStrategicCellId.Value).Select(g=>g.Aggregate(0UL,(sum,d)=>sum+d.GoodsMicro)).ToArray());
        Assert.Equal(new ulong[]{2UL,4UL,6UL},endpoints.Receptions.OrderBy(d=>d.Member.Tile.FineStrategicCellId.Value)
            .Select(d=>d.GoodsMicro).ToArray());
        Assert.Equal(18UL,endpoints.Dispatches.Aggregate(0UL,(sum,d)=>sum+d.CargoMicro));
        Assert.Equal(18UL,endpoints.Receptions.Aggregate(0UL,(sum,d)=>sum+d.CargoMicro));
        Assert.All(endpoints.Receptions,d=>Assert.True(d.GoodsMicro>d.Member.DemandMicro));
        Assert.Equal(plan.Receipts.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.GrossScaled),
            endpoints.Receptions.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.GrossScaled));
        var repeat=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan,cargo);
        Assert.Equal(endpoints.Dispatches.ToArray(),repeat.Dispatches.ToArray());
        Assert.Equal(endpoints.Receptions.ToArray(),repeat.Receptions.ToArray());
        Assert.Throws<ArgumentException>(()=>SuefProvinceLocalEndpoints.Prepare(local,shared,market,
            plan with {SourceCycle=2UL},cargo));
        Assert.Throws<ArgumentException>(()=>SuefProvinceLocalEndpoints.Prepare(local,shared,market,
            plan with {Receipts=plan.Receipts.Select(r=>r with {GrossScaled=r.GrossScaled+1}).ToArray()},cargo));
        var balanced=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan,cargo,balanceReceipts:true);
        Assert.Equal(4,balanced.Dispatches.Count);
        foreach(var ordinal in new[]{1,2})
        {
            var slices=balanced.Dispatches.Where(d=>d.ReceiptOrdinal==ordinal)
                .OrderBy(d=>d.Lot.Tile.FineStrategicCellId.Value).ToArray();
            Assert.Equal(new ulong[]{2UL,4UL},slices.Select(d=>d.GoodsMicro).ToArray());
            Assert.Equal(9UL,slices.Aggregate(0UL,(sum,d)=>sum+d.CargoMicro));
        }
        Assert.Equal(endpoints.Receptions.ToArray(),balanced.Receptions.ToArray());
        Assert.Equal(balanced.Dispatches.ToArray(),SuefProvinceLocalEndpoints.Prepare(
            local,shared,market,plan,cargo,balanceReceipts:true).Dispatches.ToArray());
        Console.WriteLine("GA_PROVINCE_ECON07E5_BALANCE_PASS exact_quanta=true group_totals=true receipt_mix=true");
        Console.WriteLine($"GA_PROVINCE_ECON07D1_ENDPOINT_PASS dispatches={endpoints.Dispatches.Count} receptions={endpoints.Receptions.Count} receipts={plan.Receipts.Count} cargo=18 exact=true no_pairwise=true");
    }

    [Fact]
    public void GroundFlowCancelsCompulsoryAnchorBacktrackingButRetainsActualLocalCargo()
    {
        var demands=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(1),A,Food,1,40UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,60UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demands,
            demands.Select(d=>new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            new[]{new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,100UL)},
            new[]{Food},2,100UL,100UL);
        var edge=new PhysicalTacticalEdgeId(Physical,new StrategicEdgeId(1UL));
        var scope=Scope(A,new ulong[]{1,2},(1,2));
        var cost=new SuefProvinceGroundCostAdmission(A,scope.Land,
            new[]{new SuefProvinceGroundCostLink(Tile(1),Tile(2),edge,3,7,2,100,B)});
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Province,new[]{scope});
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var graph=SuefProvinceGroundCorridors.Prepare(local,new[]{cost},sharedDemand:shared);
        Assert.Equal(Tile(2),graph.AnchorOf(local.DomainOf(A,Tile(1))));
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,
            graph.TransitQuotes,graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_FLOW_TEST",
            new[]{new FoundationCommodityCargoConversion(Food,1_000_000UL)});
        IReadOnlyList<SuefProvinceMarketQuote>? original=null;
        var result=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,
            network,cargo,new Dictionary<CivilizationId,uint>{{A,0U}},q=>original=q);
        var quote=Assert.Single(original!);
        Assert.Equal(new System.Numerics.BigInteger(6),quote.PhysicalHalfMicro);
        Assert.Equal(new System.Numerics.BigInteger(3),quote.TariffHalfMicro);
        var netted=graph.ReadNettedLocalQuote(local,shared,quote);
        Assert.Equal(new System.Numerics.BigInteger(2),netted.PhysicalHalfMicro);
        Assert.Equal(new System.Numerics.BigInteger(2),netted.TariffHalfMicro);
        // Exact proportional physical rate is 1.8 and tariff is 1.2.
        // Integer ceiling is intentionally preserved, not free transport.
        Assert.Equal(quote,Assert.Single(original!));
        var compiled=graph.CompileNettedLocalQuotes(local,shared);
        Assert.Equal(netted,Assert.Single(compiled));
        var nettedPlan=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,
            network,cargo,new Dictionary<CivilizationId,uint>{{A,0U}},boundedCapacity:true,nettedLocalQuotes:compiled);
        Assert.Equal(result.CoarseSearches,nettedPlan.CoarseSearches);
        Assert.Equal(result.Market.Prices.ToArray(),nettedPlan.Market.Prices.ToArray());
        var nettedEndpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,nettedPlan.Market,cargo,true);
        var nettedFlow=graph.AuditGroundFlows(nettedPlan,nettedEndpoints);
        Assert.Equal(new SuefProvinceGroundFlowEdge(edge,Tile(1),Tile(2),60UL,0UL),Assert.Single(nettedFlow.Edges));
        Assert.Throws<ArgumentException>(()=>SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,
            network,cargo,new Dictionary<CivilizationId,uint>{{A,0U}},boundedCapacity:true,
            nettedLocalQuotes:new[]{netted with {PhysicalHalfMicro=quote.PhysicalHalfMicro+1}}));
        var receipt=Assert.Single(result.Market.Receipts);
        Assert.Equal(100UL,receipt.GoodsMicro);
        Assert.Empty(Assert.Single(result.ReceiptRoutes).Route.Legs);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,result.Market,cargo);
        var flow=graph.AuditGroundFlows(result,endpoints);
        Assert.Equal(new SuefProvinceGroundFlowEdge(edge,Tile(1),Tile(2),60UL,0UL),Assert.Single(flow.Edges));
        var seller=Assert.Single(flow.SellerTradeLoads);
        Assert.Equal(A,seller.Key);
        Assert.Equal(new SuefTradeLoad(SuefTradeTraversal.Canonical(
            FoundationMixedLocation.Ground(Tile(1).FineStrategicCellId),FoundationMixedLocation.Ground(Tile(2).FineStrategicCellId),
            FoundationMixedFreightLinkKind.Ground),60UL),Assert.Single(seller.Value));
        Assert.False(flow.SellerTradeLoads.ContainsKey(B)); // toll beneficiary is not seller
        Assert.Equal(new FoundationLogisticsResourceLoad(new(FoundationLogisticsResourceKind.GroundCrossing,1UL),60UL),
            Assert.Single(flow.Resources));
        Assert.Empty(flow.AquaticAudits);
        Assert.Equal(new SuefProvinceGroundFlowSite(Tile(1),100UL,40UL,0UL,60UL),flow.Sites[0]);
        Assert.Equal(new SuefProvinceGroundFlowSite(Tile(2),0UL,60UL,60UL,0UL),flow.Sites[1]);
        var audit=Assert.Single(flow.Receipts);
        Assert.Equal(new System.Numerics.BigInteger(80),audit.RemovedCargoEdgeSteps);
        Assert.Equal(new FoundationMixedOwnerToll(B,600000),Assert.Single(flow.OwnerTolls));
        var taxes=new Dictionary<CivilizationId,uint>{{A,0U},{B,0U}};
        var close=SuefProvinceFinancialSettlement.Close(result.Market,endpoints,flow,taxes);
        Assert.Equal(audit.NetScaled,Assert.Single(close.Producers).NetScaled);
        Assert.Equal(audit.NetScaled,close.Treasuries.Single(c=>c.Owner==A).ProducerNetScaled);
        Assert.Equal(audit.TollScaled,close.Treasuries.Single(c=>c.Owner==B).TollIncomeScaled);
        Assert.Equal(receipt.GrossScaled,close.GrossScaled);
        Assert.Equal(close.GrossScaled-close.FreightScaled,close.Treasuries.Aggregate(
            System.Numerics.BigInteger.Zero,(sum,c)=>sum+c.TotalScaled));
        Assert.Equal(new System.Numerics.BigInteger(40)*receipt.PriceMicro*10000,close.Consumption.ValueAt(A,Tile(1)));
        Assert.Equal(new System.Numerics.BigInteger(60)*receipt.PriceMicro*10000,close.Consumption.ValueAt(A,Tile(2)));
        close.Consumption.RequirePrevious(2UL);
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceFinancialSettlement.Close(result.Market,endpoints,
            flow with {OwnerTolls=Array.Empty<FoundationMixedOwnerToll>()},taxes));
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceFinancialSettlement.Close(result.Market,endpoints,
            flow with {Receipts=new[]{audit with {FreightScaled=receipt.GrossScaled+1,NetScaled=-1-audit.TollScaled}}},taxes));
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceFinancialSettlement.Close(
            result.Market with {Supply=result.Market.Supply.Select(b=>b with {ProducedMicro=b.ProducedMicro+1}).ToArray()},
            endpoints,flow,taxes));
        var individual=graph.AuditGroundFlows(result,endpoints,attributeCollection:true);
        var charge=Assert.Single(individual.CollectionCharges!);
        Assert.Equal(audit.FreightScaled,charge.FreightScaled);
        Assert.Equal(audit.TollScaled,charge.TollScaled);
        Assert.Equal(flow.Edges.ToArray(),individual.Edges.ToArray());
        var exactClose=SuefProvinceFinancialSettlement.Close(result.Market,endpoints,individual,taxes);
        Assert.Equal(close.NetScaled,exactClose.NetScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,Assert.Single(exactClose.Producers).SharedCostScaled!.Value);
        Console.WriteLine("GA_PROVINCE_ECON07E6_CANCEL_PASS retained_collection_only=true");
        Console.WriteLine($"GA_PROVINCE_ECON07D4_TOLL_PASS gross={close.GrossScaled} freight={close.FreightScaled} toll={close.TollScaled} beneficiaries=true blocked_invalid=true");
        Assert.Equal(new System.Numerics.BigInteger(900000),audit.FreightScaled);
        Assert.Equal(new System.Numerics.BigInteger(600000),audit.TollScaled);
        Assert.Equal(receipt.GrossScaled-receipt.TaxScaled,audit.NetScaled+audit.FreightScaled+audit.TollScaled);
        Assert.True(audit.FreightScaled<receipt.FreightScaled);
        Assert.Throws<ArgumentException>(()=>graph.AuditGroundFlows(result,endpoints with {SourceCycle=2UL}));
        Assert.Throws<ArgumentException>(()=>graph.AuditGroundFlows(result,endpoints with
            {Receptions=Array.Empty<SuefProvinceReception>()}));
        SuefProvinceAuditEquivalence.Equal(flow,graph.AuditGroundFlows(result,endpoints,freshScratchReference:true));
        SuefProvinceAuditEquivalence.Equal(individual,graph.AuditGroundFlows(result,endpoints,attributeCollection:true,freshScratchReference:true));
        var repeat=graph.AuditGroundFlows(result,endpoints);
        Assert.Equal(flow.Edges.ToArray(),repeat.Edges.ToArray());
        Assert.Equal(flow.Receipts.ToArray(),repeat.Receipts.ToArray());
        Console.WriteLine($"GA_PROVINCE_ECON07D2_CANCEL_PASS cargo={Assert.Single(flow.Edges).TotalCargo} removed={audit.RemovedCargoEdgeSteps} no_extra_search=true");
    }

    [Fact]
    public void FinancialCloseSplitsReconstructedNetAcrossRealLotsAndCreditsTaxAndToll()
    {
        var demands=new[]{new FoundationPhysicalCommodityDemandLine(Tile(3),A,Food,1,100UL)};
        var lots=new[]{
            new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,31UL),
            new FoundationPhysicalSupplyLot(Tile(2),A,PhysicalWorkerOccupation.Agriculture,Food,1,69UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demands,
            demands.Select(d=>new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            lots,new[]{Food},3,100UL,100UL);
        var scope=Scope(A,new ulong[]{1,2,3},(1,3),(2,3));
        var cost=new SuefProvinceGroundCostAdmission(A,scope.Land,new[]{
            new SuefProvinceGroundCostLink(Tile(1),Tile(3),new(Physical,new StrategicEdgeId(1UL)),3,5,2,100,B),
            new SuefProvinceGroundCostLink(Tile(2),Tile(3),new(Physical,new StrategicEdgeId(2UL)),7,9,0,100)});
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,Province,new[]{scope});
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var graph=SuefProvinceGroundCorridors.Prepare(local,new[]{cost},sharedDemand:shared);
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,
            graph.TransitQuotes,graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_FINANCIAL_TEST",
            new[]{new FoundationCommodityCargoConversion(Food,1_000_000UL)});
        var taxes=new Dictionary<CivilizationId,uint>{{A,1000U},{B,0U}};
        var plan=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,network,cargo,taxes);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan.Market,cargo);
        var flow=graph.AuditGroundFlows(plan,endpoints);
        var close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);
        Assert.Equal(2,close.Producers.Count);
        Assert.Equal(new System.Numerics.BigInteger(2880000),close.FreightScaled);
        Assert.Equal(new System.Numerics.BigInteger(310000),close.TollScaled);
        Assert.Equal(new System.Numerics.BigInteger(100000000000L),close.TaxScaled);
        Assert.Equal(new System.Numerics.BigInteger(1000000000000L),close.GrossScaled);
        Assert.Equal(close.NetScaled*31/100,close.Producers[0].NetScaled);
        Assert.Equal(close.NetScaled-close.Producers[0].NetScaled,close.Producers[1].NetScaled);
        Assert.Equal(close.NetScaled+close.TaxScaled,close.Treasuries.Single(t=>t.Owner==A).TotalScaled);
        Assert.Equal(close.TollScaled,close.Treasuries.Single(t=>t.Owner==B).TotalScaled);
        Assert.Equal(close.GrossScaled,close.Consumption.ValueAt(A,Tile(3)));
        Assert.NotEqual(Assert.Single(plan.Market.Receipts).FreightScaled,close.FreightScaled);
        var individual=graph.AuditGroundFlows(plan,endpoints,attributeCollection:true);
        var attributed=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,individual,taxes);
        Assert.Equal(flow.Edges.ToArray(),individual.Edges.ToArray());
        Assert.Equal(flow.Receipts.ToArray(),individual.Receipts.ToArray());
        Assert.Equal(close.Treasuries.ToArray(),attributed.Treasuries.ToArray());
        var near=attributed.Producers.Single(p=>p.Dispatch.Lot.Tile==Tile(1));
        var far=attributed.Producers.Single(p=>p.Dispatch.Lot.Tile==Tile(2));
        Assert.Equal(new System.Numerics.BigInteger(465000),near.CollectionCharge!.FreightScaled);
        Assert.Equal(new System.Numerics.BigInteger(310000),near.CollectionCharge.TollScaled);
        Assert.Equal(new System.Numerics.BigInteger(2415000),far.CollectionCharge!.FreightScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,far.CollectionCharge.TollScaled);
        Assert.Equal(System.Numerics.BigInteger.Zero,near.SharedCostScaled!.Value);
        Assert.Equal(System.Numerics.BigInteger.Zero,far.SharedCostScaled!.Value);
        Assert.True(near.NetScaled*far.Dispatch.GoodsMicro>far.NetScaled*near.Dispatch.GoodsMicro);
        Assert.Equal(near.Dispatch.GrossScaled-near.TaxScaled-775000,near.NetScaled);
        Assert.Equal(far.Dispatch.GrossScaled-far.TaxScaled-2415000,far.NetScaled);
        Assert.Throws<ArgumentException>(()=>SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,
            individual with {CollectionCharges=Array.Empty<SuefProvinceCollectionCharge>()},taxes));
        Console.WriteLine("GA_PROVINCE_ECON07E6_COLLECTION_PASS individual_cost=true treasury_conserved=true");
        Console.WriteLine($"GA_PROVINCE_ECON07D4_SPLIT_PASS producers={close.Producers.Count} treasuries={close.Treasuries.Count} exact=true");
    }

    [Fact]
    public void ActualG48G12PhysicalCalendarPreparesLocalDomainsBeforeGlobalSettlement()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var before=new CanonicalWorldStateHasher().Compute(source.Current);
        var partition=SuefProvincePresenceHistory.Begin(world,source.Current)!;
        Assert.NotNull(partition);
        // No SuefRecomposedFirstPublication.Publish, economic cycle,
        // market allocation or accepted sale is needed to prepare this.
        var calendar=SuefPhysicalCalendar.EvaluateRecomposed(source,Array.Empty<SuefFounderStep>(),
            config.Rules.Time,config.Rules.Settlement.Demand,provider);
        var logistics=calendar.CaptureRecomposedSettlementLogistics(provider.Logistics);
        var local=SuefProvinceLocalEconomy.Prepare(1UL,calendar.Market,partition.ProvinceOf,
            logistics.Land.Values.Select(SuefProvinceGroundAdmission.From));
        Assert.NotEmpty(local.Gross.Rows);Assert.NotEmpty(local.Domains);
        Assert.Equal(calendar.Market.TotalActiveCapacityMicroPerTurn,local.Gross.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
        Assert.Equal(calendar.Market.TotalCommodityDemandMicro,local.Gross.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
        foreach(var (owner,land) in logistics.Land)
        {
            Assert.Equal(land.KnownLand.Count,local.Domains.Where(d=>d.Key.Owner==owner).Sum(d=>d.GroundNodes));
            foreach(var tile in land.KnownLand)Assert.Equal(partition.ProvinceOf(tile),local.DomainOf(owner,tile).Province);
            foreach(var edge in SuefProvinceGroundAdmission.From(land).Links)
            {
                var a=local.DomainOf(owner,edge.A);var b=local.DomainOf(owner,edge.B);
                if(a.Province==b.Province)Assert.Equal(a,b);
            }
        }
        var corridors=SuefProvinceGroundCorridors.Prepare(local,logistics.Land.Values.Select(SuefProvinceGroundCostAdmission.From));
        Assert.Equal(local.Gross.SourceCycle,corridors.SourceCycle);
        Assert.Equal(local.Domains.Sum(d=>d.BorderContacts)/2,corridors.PhysicalBorderLinks);
        Assert.Equal(2*local.Domains.Count(d=>d.BorderContacts>0||d.Quantities.Count>0),corridors.LocalSearches);
        Assert.True(corridors.Quotes.Count<=2*corridors.PhysicalBorderLinks);
        Assert.NotEmpty(corridors.Quotes);
        Assert.All(corridors.Quotes,q=>
        {
            Assert.NotEqual(q.Key.From.Province,q.Key.To.Province);
            Assert.Equal(q.Key.From.Owner,q.Key.To.Owner);
            Assert.True(q.PhysicalHalfMicro>0&&q.BottleneckReferenceCargoMicro>0);
            Assert.NotEmpty(corridors.ReadPhysicalLoads(new[]{new SuefProvinceGroundCorridorUse(q.Key,1UL)}));
        });
        Assert.Equal(local.Gross.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)),
            corridors.AccessQuotes.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
        Assert.Equal(local.Gross.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)),
            corridors.AccessQuotes.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
        Assert.Equal(local.Domains.Sum(d=>d.Quantities.Count),corridors.AccessQuotes.Count);
        Assert.All(corridors.AccessQuotes,q=>
        {
            Assert.True(q.SourcePhysicalWeighted>=0&&q.SourceTariffWeighted>=0&&q.SinkPhysicalWeighted>=0&&q.SinkTariffWeighted>=0);
            if(q.ProducedMicro==0UL)Assert.True(q.SourcePhysicalWeighted.IsZero&&q.SourceTariffWeighted.IsZero);
            if(q.DemandMicro==0UL)Assert.True(q.SinkPhysicalWeighted.IsZero&&q.SinkTariffWeighted.IsZero);
        });
        // A complete detached coarse clearing, BEFORE the native market
        // is executed even once in this fixture. All inputs to Clear are
        // aggregate quotes and opaque domain identifiers.
        var network=SuefProvinceMixedNetwork.Compile(corridors.AnchorDomains,corridors.PassageQuotes,
            corridors.TransitQuotes,corridors.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var domestic=SuefProvinceDomesticMarket.Clear(1UL,corridors.AccessQuotes,network,config.Rules.Cycle.Cargo,
            config.Rules.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints));
        var plan=domestic.Market;
        Assert.NotEmpty(plan.Receipts);
        Assert.Equal(local.Gross.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)),
            plan.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
        Assert.Equal(local.Gross.Rows.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)),
            plan.Prices.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
        ulong sold=plan.Receipts.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
        Assert.Equal(sold,plan.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.SoldMicro)));
        Assert.Equal(sold,plan.Prices.Aggregate(0UL,(sum,r)=>checked(sum+r.ReceivedMicro)));
        Assert.All(plan.Receipts,r=>
        {
            Assert.Equal(r.GrossScaled,r.FreightScaled+r.TollScaled+r.TaxScaled+r.NetScaled);
            Assert.True(r.NetScaled>=0);
        });
        Assert.InRange(domestic.CoarseSearches,1,local.Domains.Count(d=>d.Quantities.Any(q=>q.ProducedMicro>0UL)));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07C1_PASS supplies={plan.Supply.Count} pools={plan.Prices.Count} searches={domestic.CoarseSearches} quotes={domestic.AdmittedQuotes} receipts={plan.Receipts.Count} sold={sold} unsold={plan.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.UnsoldMicro))} conserved=true no_native_market=true unchanged=true");
        var shared= SuefProvinceSharedDemand.Prepare(local);
        var sharedGround=SuefProvinceGroundCorridors.Prepare(local,logistics.Land.Values.Select(SuefProvinceGroundCostAdmission.From),
            sharedDemand:shared);
        var sharedNetwork=SuefProvinceMixedNetwork.Compile(sharedGround.AnchorDomains,sharedGround.PassageQuotes,
            sharedGround.TransitQuotes,sharedGround.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var sharedPlan=SuefProvinceSharedMarket.Clear(1UL,sharedGround.AccessQuotes,shared.Pools,sharedGround.PoolAccess,
            sharedNetwork,config.Rules.Cycle.Cargo,config.Rules.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints));
        Assert.Equal(plan.Prices.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)),
            sharedPlan.Market.Prices.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro)));
        Assert.Equal(plan.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)),
            sharedPlan.Market.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
        Assert.NotEmpty(sharedPlan.Market.Receipts);
        Assert.Equal(sharedPlan.Market.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.SoldMicro)),
            sharedPlan.Market.Prices.Aggregate(0UL,(sum,r)=>checked(sum+r.ReceivedMicro)));
        Assert.All(sharedGround.PoolAccess,q=>Assert.Equal(shared.Pools.Single(p=>p.Key==q.Pool).DemandMicro,q.DemandMicro));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07C2_PASS pools={shared.Pools.Count} members={shared.Members.Count} access_rows={sharedGround.PoolAccess.Count} local_searches={sharedGround.LocalSearches} coarse_searches={sharedPlan.CoarseSearches} receipts={sharedPlan.Market.Receipts.Count} conserved=true unchanged=true");
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,calendar.Market,sharedPlan.Market,config.Rules.Cycle.Cargo);
        Assert.Equal(sharedPlan.Market.Supply.Aggregate(0UL,(sum,r)=>checked(sum+r.SoldMicro)),
            endpoints.Dispatches.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
        Assert.Equal(sharedPlan.Market.Prices.Aggregate(0UL,(sum,r)=>checked(sum+r.ReceivedMicro)),
            endpoints.Receptions.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07D1_PASS dispatches={endpoints.Dispatches.Count} receptions={endpoints.Receptions.Count} receipts={sharedPlan.Market.Receipts.Count} conserved=true no_native_market=true unchanged=true");
        var physicalFlow=sharedGround.AuditGroundFlows(sharedPlan,endpoints);
        Assert.Equal(sharedPlan.Market.Receipts.Count,physicalFlow.Receipts.Count);
        Assert.Equal(sharedPlan.Market.Receipts.Aggregate(0UL,(sum,r)=>checked(sum+r.CargoMicro)),
            physicalFlow.Sites.Aggregate(0UL,(sum,r)=>checked(sum+r.OriginCargo)));
        Assert.Equal(physicalFlow.Sites.Aggregate(0UL,(sum,r)=>checked(sum+r.OriginCargo)),
            physicalFlow.Sites.Aggregate(0UL,(sum,r)=>checked(sum+r.DestinationCargo)));
        Assert.All(physicalFlow.Sites,x=>Assert.Equal(
            new System.Numerics.BigInteger(x.OriginCargo)+x.IncomingCargo,
            new System.Numerics.BigInteger(x.DestinationCargo)+x.OutgoingCargo));
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07D2_PASS edges={physicalFlow.Edges.Count} sites={physicalFlow.Sites.Count} receipts={physicalFlow.Receipts.Count} negative={physicalFlow.Receipts.Count(r=>r.NetScaled.Sign<0)} conserved=true no_new_search=true unchanged=true");
        var financial=SuefProvinceFinancialSettlement.Close(sharedPlan.Market,endpoints,physicalFlow,
            config.Rules.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints));
        Assert.Equal(sharedPlan.Market.Receipts.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.GrossScaled),
            financial.GrossScaled);
        Assert.Equal(financial.GrossScaled-financial.FreightScaled,financial.Treasuries.Aggregate(
            System.Numerics.BigInteger.Zero,(sum,c)=>sum+c.TotalScaled));
        Assert.Equal(financial.NetScaled,financial.Producers.Aggregate(System.Numerics.BigInteger.Zero,(sum,p)=>sum+p.NetScaled));
        foreach(var group in endpoints.Receptions.GroupBy(r=>(r.Member.Buyer,r.Member.Tile)))
            Assert.Equal(group.Aggregate(System.Numerics.BigInteger.Zero,(sum,r)=>sum+r.GrossScaled),
                financial.Consumption.ValueAt(group.Key.Buyer,group.Key.Tile));
        financial.Consumption.RequirePrevious(2UL);
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07D4_PASS producers={financial.Producers.Count} treasuries={financial.Treasuries.Count} gross={financial.GrossScaled} freight={financial.FreightScaled} conserved=true consumption_history=true no_native_market=true unchanged=true");
        var passageByKey=corridors.PassageQuotes.ToDictionary(q=>q.Key);
        Assert.Equal(corridors.Quotes.Count,passageByKey.Count);
        foreach(var q in corridors.Quotes)
        {
            var p=passageByKey[q.Key];
            Assert.Equal(q.PhysicalHalfMicro,p.Departure.PhysicalHalfMicro+p.Border.PhysicalHalfMicro+p.Arrival.PhysicalHalfMicro);
            Assert.Equal(q.TariffHalfMicro,p.Departure.TariffHalfMicro+p.Border.TariffHalfMicro+p.Arrival.TariffHalfMicro);
            var single=corridors.ReadJourney(new[]{q.Key},1UL);
            Assert.Equal(new SuefProvinceGroundLegQuote(q.PhysicalHalfMicro,q.TariffHalfMicro,q.BottleneckReferenceCargoMicro),single.UnitQuote);
        }
        foreach(var t in corridors.TransitQuotes)
        {
            var a=passageByKey[t.Key.Incoming];var b=passageByKey[t.Key.Outgoing];
            Assert.Equal(a.Key.To,b.Key.From);
            Assert.True(t.Local.PhysicalHalfMicro<=a.Arrival.PhysicalHalfMicro+b.Departure.PhysicalHalfMicro);
            Assert.True(t.Local.TariffHalfMicro<=a.Arrival.TariffHalfMicro+b.Departure.TariffHalfMicro);
            var audit=corridors.ReadJourney(new[]{a.Key,b.Key},1UL);
            Assert.Equal(a.Departure.PhysicalHalfMicro+a.Border.PhysicalHalfMicro+t.Local.PhysicalHalfMicro+
                b.Border.PhysicalHalfMicro+b.Arrival.PhysicalHalfMicro,audit.UnitQuote.PhysicalHalfMicro);
            Assert.Equal(a.Departure.TariffHalfMicro+a.Border.TariffHalfMicro+t.Local.TariffHalfMicro+
                b.Border.TariffHalfMicro+b.Arrival.TariffHalfMicro,audit.UnitQuote.TariffHalfMicro);
            var original=corridors.ReadPhysicalLoads(new[]{new SuefProvinceGroundCorridorUse(a.Key,1UL),
                new SuefProvinceGroundCorridorUse(b.Key,1UL)});
            Assert.All(audit.Loads,p=>Assert.True(original.TryGetValue(p.Key,out var load)&&p.Value<=load));
        }
        Console.WriteLine($"GA_PROVINCE_ECON07B6_PASS transit_quotes={corridors.TransitQuotes.Count} shortened={corridors.TransitQuotes.Count(t=>t.RemovedEdges>0)} removed_edges={corridors.TransitQuotes.Sum(t=>t.RemovedEdges)} local_searches={corridors.LocalSearches} no_extra_search=true");
        Console.WriteLine($"GA_PROVINCE_ECON07B5_PASS access_rows={corridors.AccessQuotes.Count} active_isolated={local.Domains.Count(d=>d.BorderContacts==0&&d.Quantities.Count>0)} local_searches={corridors.LocalSearches} conserved=true no_pairwise_search=true");
        Console.WriteLine($"GA_PROVINCE_ECON07B2_PASS border_links={corridors.PhysicalBorderLinks} coarse_arcs={corridors.Quotes.Count} local_searches={corridors.LocalSearches} shared_witness=true pre_settlement=true");
        var previous= SuefProvinceGroundCorridors.Prepare(local,logistics.Land.Values.Select(SuefProvinceGroundCostAdmission.From),
            SuefProvinceGroundAnchorPolicy.LowestBorderId);
        int changed=0,positive=0;
        foreach(var d in local.Domains.Where(d=>d.BorderContacts>0))
        {
            var anchor=corridors.AnchorOf(d.Key);
            var members=logistics.Land[d.Key.Owner].KnownLand.Where(t=>local.DomainOf(d.Key.Owner,t)==d.Key).ToArray();
            ulong max=members.Max(t=>local.ReferenceDemandAt(d.Key.Owner,t));
            Assert.Equal(max,local.ReferenceDemandAt(d.Key.Owner,anchor));
            if(max>0UL)
            {
                positive++;
                Assert.Equal(members.Where(t=>local.ReferenceDemandAt(d.Key.Owner,t)==max)
                    .OrderBy(t=>t.FineStrategicCellId.Value).First(),anchor);
            }
            else Assert.Equal(previous.AnchorOf(d.Key),anchor);
            if(anchor!=previous.AnchorOf(d.Key))changed++;
        }
        Assert.Equal(previous.LocalSearches,corridors.LocalSearches);
        Assert.Equal(previous.Quotes.Count,corridors.Quotes.Count);
        Console.WriteLine($"GA_PROVINCE_ECON07B3_PASS domains={local.Domains.Count(d=>d.BorderContacts>0)} positive={positive} changed={changed} local_searches={corridors.LocalSearches} same_search_bound=true");
        Assert.Equal(0UL,source.Current.Revision);
        Assert.Equal(before,new CanonicalWorldStateHasher().Compute(source.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07B1_PASS provinces={local.Gross.Rows.Select(r=>r.Key.Province).Distinct().Count()} domains={local.Domains.Count} active={local.Domains.Count(d=>d.Quantities.Count>0)} contacts={local.Domains.Sum(d=>d.BorderContacts)} conserved=true pre_settlement=true unchanged=true");
        // Produce exactly one prior native publication as comparison evidence,
        // then prepare the following physical calendar without settling it.
        var accepted=SuefRecomposedFirstPublication.Publish(source,Array.Empty<SuefFounderStep>(),config.Rules.Time,
            provider,config.Rules.Settlement,config.Rules.Cycle);
        var history=SuefProvinceConsumptionHistory.Capture(accepted);
        var priorMarket=accepted.Close.Economic.Result.Market;
        Assert.NotEmpty(priorMarket.Sales);
        foreach(var group in priorMarket.Sales.GroupBy(s=>(s.Buyer,s.Destination)))
            Assert.Equal(group.Aggregate(System.Numerics.BigInteger.Zero,(sum,s)=>sum+s.GrossScaled),
                history.ValueAt(group.Key.Buyer,group.Key.Destination));
        var second=accepted.Fork();
        var next=SuefPhysicalCalendar.EvaluateRecomposed(second,Array.Empty<SuefFounderStep>(),config.Rules.Time,
            config.Rules.Settlement.Demand,provider,accepted);
        var nextLogistics=next.CaptureRecomposedSettlementLogistics(provider.Logistics,accepted);
        var nextLocal=SuefProvinceLocalEconomy.Prepare(2UL,next.Market,accepted.ProvincePresence!.ProvinceOf,
            nextLogistics.Land.Values.Select(SuefProvinceGroundAdmission.From));
        var nextCorridors=SuefProvinceGroundCorridors.Prepare(nextLocal,nextLogistics.Land.Values.Select(SuefProvinceGroundCostAdmission.From),
            history:history);
        int historical=0;
        foreach(var d in nextLocal.Domains.Where(d=>d.BorderContacts>0))
        {
            var candidates=nextLogistics.Land[d.Key.Owner].KnownLand.Where(t=>nextLocal.DomainOf(d.Key.Owner,t)==d.Key&&
                nextLocal.ReferenceDemandAt(d.Key.Owner,t)>0UL&&history.ValueAt(d.Key.Owner,t)>0).ToArray();
            if(candidates.Length==0)continue;
            historical++;
            Assert.Equal(candidates.OrderByDescending(t=>history.ValueAt(d.Key.Owner,t))
                .ThenBy(t=>t.FineStrategicCellId.Value).First(),nextCorridors.AnchorOf(d.Key));
        }
        Assert.True(historical>0);
        Assert.Equal(2*nextLocal.Domains.Count(d=>d.BorderContacts>0||d.Quantities.Count>0),nextCorridors.LocalSearches);
        Assert.Equal(1UL,second.Current.Revision);
        Assert.Equal(accepted.Hash,new CanonicalWorldStateHasher().Compute(second.Current));
        Console.WriteLine($"GA_PROVINCE_ECON07B4_PASS prior={history.SettledCycle} next={nextCorridors.SourceCycle} historical_domains={historical} local_searches={nextCorridors.LocalSearches} gross_reconciled=true pre_settlement=true unchanged=true");
    }

    [Fact]
    public void RefinedCatchmentsPreserveRealProvinceAndZeroDistanceOutletWithoutForcedSale()
    {
        StrategicCellId SameProvince(PhysicalTacticalTileId _)=>new(1UL);
        var demands=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(1),A,Food,1,10UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),A,Food,1,90UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demands,
            new[]{new FoundationPhysicalCommodityMarketDemand(Tile(1),Food,1,10UL),
                new FoundationPhysicalCommodityMarketDemand(Tile(3),Food,1,90UL)},
            new[]{new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,100UL)},
            new[]{Food},2,100UL,100UL);
        var land=new[]{Tile(1),Tile(2),Tile(3)};
        var links=new[]{
            new SuefProvinceGroundCostLink(Tile(1),Tile(2),new(Physical,new StrategicEdgeId(1UL)),1UL,1UL,0UL,100UL),
            new SuefProvinceGroundCostLink(Tile(2),Tile(3),new(Physical,new StrategicEdgeId(2UL)),1UL,1UL,0UL,100UL)};
        var admission=Scope(A,new ulong[]{1,2,3},(1,2),(2,3));
        var coarse=SuefProvinceLocalEconomy.Prepare(1UL,market,SameProvince,new[]{admission});
        var refined=SuefProvinceLocalEconomy.Prepare(1UL,market,SameProvince,new[]{admission},true);
        Assert.Equal(coarse.Gross.Rows.ToArray(),refined.Gross.Rows.ToArray());
        Assert.Equal(2,refined.Domains.Count);
        var a=refined.DomainOf(A,Tile(1));var b=refined.DomainOf(A,Tile(3));
        Assert.NotEqual(a,b);Assert.Equal(a.Province,b.Province);
        Assert.Equal(a,refined.DomainOf(A,Tile(2))); // deterministic tie
        Assert.True(refined.TryEconomicAnchor(a,out var first));Assert.Equal(Tile(1),first);
        Assert.True(refined.TryEconomicAnchor(b,out var last));Assert.Equal(Tile(3),last);
        var reversed=admission with {Land=land.Reverse().ToArray(),Links=admission.Links.Reverse().ToArray()};
        var replay=SuefProvinceLocalEconomy.Prepare(1UL,market,SameProvince,new[]{reversed},true);
        Assert.Equal(refined.Domains.Select(d=>d.Key).ToArray(),replay.Domains.Select(d=>d.Key).ToArray());
        foreach(var tile in land)Assert.Equal(refined.DomainOf(A,tile),replay.DomainOf(A,tile));
        var shared=SuefProvinceSharedDemand.Prepare(refined);
        Assert.Equal(2,shared.Pools.Count);
        var graph=SuefProvinceGroundCorridors.Prepare(refined,new[]{new SuefProvinceGroundCostAdmission(A,land,links)},sharedDemand:shared);
        Assert.Equal(Tile(1),graph.AnchorOf(a));Assert.Equal(Tile(3),graph.AnchorOf(b));
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,graph.TransitQuotes,
            graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>(),allowInternalCrossings:true);
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_SITE_REFINE_TEST",new[]{new FoundationCommodityCargoConversion(Food,1_000_000UL)});
        IReadOnlyList<SuefProvinceMarketQuote>? quotes=null;
        var taxes=new Dictionary<CivilizationId,uint>{{A,0U}};
        var plan=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,network,cargo,taxes,
            q=>quotes=q,boundedCapacity:true,nettedLocalQuotes:graph.CompileNettedLocalQuotes(refined,shared),protectZeroCostCapacity:true);
        var localPool=shared.Members.Single(m=>m.Tile==Tile(1)).Pool;
        var remotePool=shared.Members.Single(m=>m.Tile==Tile(3)).Pool;
        Assert.Equal(System.Numerics.BigInteger.Zero,quotes!.Single(q=>q.Target==localPool).PhysicalHalfMicro);
        Assert.Equal(new System.Numerics.BigInteger(2),quotes!.Single(q=>q.Target==remotePool).PhysicalHalfMicro);
        Assert.Equal(0UL,Assert.Single(plan.Market.Supply).UnsoldMicro);
        Assert.True(plan.Market.Prices.Single(p=>p.Pool==remotePool).ReceivedMicro>0UL);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(refined,shared,market,plan.Market,cargo,true);
        var flow=graph.AuditGroundFlows(plan,endpoints);
        var close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);
        Assert.Equal(close.GrossScaled-close.FreightScaled,close.Treasuries.Aggregate(System.Numerics.BigInteger.Zero,(sum,t)=>sum+t.TotalScaled));
    }

    [Fact]
    public void HybridRegionalQuotesBypassAnchorsAndShareOneGlobalSearchWithoutDuplicatingDemand()
    {
        StrategicCellId Partition(PhysicalTacticalTileId t)=>new(t.FineStrategicCellId.Value<=2UL?1UL:t.FineStrategicCellId.Value-1UL);
        var demand=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(1),A,Food,1,10UL),
            new FoundationPhysicalCommodityDemandLine(Tile(2),A,Food,1,20UL),
            new FoundationPhysicalCommodityDemandLine(Tile(3),A,Food,1,100UL),
            new FoundationPhysicalCommodityDemandLine(Tile(4),A,Food,1,100UL)};
        var market=new FoundationPhysicalCommodityMarketInputs(demand,demand.Select(d=>
            new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,1,d.DemandMicro)).ToArray(),
            new[]{new FoundationPhysicalSupplyLot(Tile(1),A,PhysicalWorkerOccupation.Agriculture,Food,1,100UL),
                new FoundationPhysicalSupplyLot(Tile(2),A,PhysicalWorkerOccupation.Agriculture,Food,1,100UL)},
            new[]{Food},4,230UL,200UL);
        var land=Enumerable.Range(1,4).Select(n=>Tile((ulong)n)).ToArray();
        SuefProvinceGroundCostLink Link(ulong a,ulong b,ulong id,ulong rate)=>new(Tile(a),Tile(b),
            new(Physical,new StrategicEdgeId(id)),rate,rate,0UL,100UL);
        var costs=new[]{new SuefProvinceGroundCostAdmission(A,land,new[]{Link(1,2,1,20),Link(1,3,2,1),Link(3,4,3,1)})};
        var admissions=new[]{Scope(A,new ulong[]{1,2,3,4},(1,2),(1,3),(3,4))};
        var coarse=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,admissions);
        var fine=SuefProvinceLocalEconomy.Prepare(1UL,market,Partition,admissions,true);
        var shared=SuefProvinceSharedDemand.Prepare(fine);
        var graph=SuefProvinceGroundCorridors.Prepare(coarse,costs,sharedDemand:SuefProvinceSharedDemand.Prepare(coarse));
        var domain=coarse.DomainOf(A,Tile(1));
        Assert.Equal(Tile(2),graph.AnchorOf(domain));
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,graph.TransitQuotes,
            graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        StrategicCellId P(ulong n)=>new(n);
        var rings=new Dictionary<StrategicCellId,HashSet<StrategicCellId>>{
            {P(1),new(){P(1),P(2)}},{P(2),new(){P(1),P(2),P(3)}},{P(3),new(){P(2),P(3)}}};
        var cargo=new FoundationCommodityCargoConversionPolicy("GA_HYBRID_TEST",new[]{new FoundationCommodityCargoConversion(Food,1_000_000UL)});
        var taxes=new Dictionary<CivilizationId,uint>{{A,0U}};
        IReadOnlyList<SuefProvinceMarketQuote>? quotes=null;
        var plan=graph.ClearHybrid(coarse,fine,shared,costs,network,rings,cargo,taxes,q=>quotes=q);
        Assert.Equal(1,plan.CoarseSearches);
        Assert.Equal(2,plan.RegionalSearches);
        Assert.Equal(4,shared.Pools.Count);
        Assert.Equal(230UL,shared.Pools.Aggregate(0UL,(sum,p)=>sum+p.DemandMicro));
        Assert.Equal(8,quotes!.Count);
        SuefProvincePricePoolKey Pool(ulong tile)=>shared.Members.Single(m=>m.Tile==Tile(tile)).Pool;
        var origin=new SuefProvinceSupplyKey(fine.DomainOf(A,Tile(1)),Food);
        var first=quotes!.Where(q=>q.Source==origin).ToDictionary(q=>q.Target);
        Assert.Equal(System.Numerics.BigInteger.Zero,first[Pool(1)].PhysicalHalfMicro);
        Assert.Equal(System.Numerics.BigInteger.One,first[Pool(3)].PhysicalHalfMicro);
        Assert.True(first[Pool(4)].PhysicalHalfMicro>2);
        Assert.All(plan.Market.Supply,b=>Assert.Equal(0UL,b.UnsoldMicro));
        var paths=plan.Market.Receipts.Zip(plan.ReceiptRoutes,(receipt,path)=>(receipt,path)).ToArray();
        var regional=Assert.Single(paths,p=>p.receipt.Source==origin&&p.receipt.Target==Pool(3));
        Assert.Equal(Tile(1),Assert.Single(regional.path.DirectGround!).From);
        Assert.Equal(Tile(3),Assert.Single(regional.path.DirectGround!).To);
        var far=Assert.Single(paths,p=>p.receipt.Source==origin&&p.receipt.Target==Pool(4));
        Assert.Null(far.path.DirectGround);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(fine,shared,market,plan.Market,cargo,true);
        var flow=graph.AuditGroundFlows(plan,endpoints);
        var close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,taxes);
        Assert.Equal(close.GrossScaled-close.FreightScaled,close.Treasuries.Aggregate(System.Numerics.BigInteger.Zero,(sum,t)=>sum+t.TotalScaled));
        Assert.Equal(plan.Market.Receipts.ToArray(),graph.ClearHybrid(coarse,fine,shared,costs,network,rings,cargo,taxes).Market.Receipts.ToArray());
        SuefProvinceAuditEquivalence.Equal(flow,graph.AuditGroundFlows(plan,endpoints,freshScratchReference:true));
        // Same prepared paths and exact receipts, alternating the old
        // materialization reference and the compact accumulator.
        long referenceBytes=0,actualBytes=0;
        for(int i=0;i<20;i++)
        {
            SuefProvinceGroundFlowAudit Measure(bool reference)
            {
                long before=GC.GetAllocatedBytesForCurrentThread();
                var result=graph.AuditGroundFlows(plan,endpoints,freshScratchReference:reference);
                long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                if(reference)referenceBytes+=bytes;else actualBytes+=bytes;
                return result;
            }
            var a=Measure(i%2==0);var b=Measure(i%2!=0);
            SuefProvinceAuditEquivalence.Equal(a,b);
            SuefProvinceAuditEquivalence.Equal(flow,a);
        }
        Console.WriteLine($"GA_ECON_PERF03B_FLOW repeats=20 reference_alloc={referenceBytes} actual_alloc={actualBytes} parity=true");
        Console.WriteLine($"GA_PROVINCE_ECON07G4_HYBRID global={plan.CoarseSearches} regional={plan.RegionalSearches} regional_receipts={plan.RegionalReceipts} one_market=true");
    }
}
