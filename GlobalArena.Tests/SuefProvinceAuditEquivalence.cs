using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

internal static class SuefProvinceAuditEquivalence
{
    internal static void Equal(SuefProvinceGroundFlowAudit expected,SuefProvinceGroundFlowAudit actual)
    {
        Assert.Equal(expected.SourceCycle,actual.SourceCycle);
        Assert.Equal(expected.Edges.ToArray(),actual.Edges.ToArray());
        Assert.Equal(expected.Sites.ToArray(),actual.Sites.ToArray());
        Assert.Equal(expected.Receipts.ToArray(),actual.Receipts.ToArray());
        Assert.Equal(expected.Resources.ToArray(),actual.Resources.ToArray());
        Assert.Equal(expected.OwnerTolls.ToArray(),actual.OwnerTolls.ToArray());
        Assert.Equal(expected.SellerFootprints.Keys.OrderBy(o=>o.Value).ToArray(),
            actual.SellerFootprints.Keys.OrderBy(o=>o.Value).ToArray());
        foreach(var (owner,locations) in expected.SellerFootprints)
            Assert.Equal(locations.ToArray(),actual.SellerFootprints[owner].ToArray());
        Assert.Equal(expected.SellerTradeLoads.Keys.OrderBy(o=>o.Value).ToArray(),
            actual.SellerTradeLoads.Keys.OrderBy(o=>o.Value).ToArray());
        foreach(var (owner,loads) in expected.SellerTradeLoads)
            Assert.Equal(loads.ToArray(),actual.SellerTradeLoads[owner].ToArray());
        Assert.Equal(expected.CollectionCharges is null,actual.CollectionCharges is null);
        if(expected.CollectionCharges is not null)
            Assert.Equal(expected.CollectionCharges.ToArray(),actual.CollectionCharges!.ToArray());
        Assert.Equal(expected.AquaticAudits.Count,actual.AquaticAudits.Count);
        foreach(var (a,b) in expected.AquaticAudits.Zip(actual.AquaticAudits))
        {
            Assert.Equal(a.Seller,b.Seller);
            Assert.Equal(a.CargoUnitCode,b.CargoUnitCode);
            Assert.Equal(a.DeliveredCargoMicro,b.DeliveredCargoMicro);
            Assert.Equal(a.TraversalCargoMicro,b.TraversalCargoMicro);
            Assert.Equal(a.PhysicalFreightScaled,b.PhysicalFreightScaled);
            Assert.Equal(a.ExternalTollsScaled,b.ExternalTollsScaled);
            Assert.Equal(a.Loads.ToArray(),b.Loads.ToArray());
            Assert.Equal(a.OwnerTolls.ToArray(),b.OwnerTolls.ToArray());
            Assert.Equal(a.CoastalScaleCargoMicro,b.CoastalScaleCargoMicro);
            Assert.Equal(a.CoastalScaleLoads.ToArray(),b.CoastalScaleLoads.ToArray());
            Assert.Equal(a.Deliveries.Count,b.Deliveries.Count);
            foreach(var (x,y) in a.Deliveries.Zip(b.Deliveries))
            {
                Assert.Equal(x.Steps.ToArray(),y.Steps.ToArray());
                Assert.Equal(x.CoastalScales.ToArray(),y.CoastalScales.ToArray());
                Assert.Equal(x,y with {Steps=x.Steps,CoastalScales=x.CoastalScales});
            }
        }
    }
}
