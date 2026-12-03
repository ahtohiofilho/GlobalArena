using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Shares of one settled maintenance bucket. Exact rational evidence,
/// not integer allocation, payment priority, or physical asset loss.</summary>
internal static class FoundationAssetMaintenance
{
    internal sealed record Contribution(
        CivilizationId Owner, PhysicalTacticalTileId Node, CommodityId Commodity,
        PhysicalWorkerId? Worker, FoundationProductiveTarget? Target,
        PhysicalTacticalEdgeId? Edge, ulong DemandMicro);

    internal sealed record Share(Contribution Asset, ulong Denominator,
        BigInteger MaintainedNumerator, BigInteger UnmetNumerator,
        BigInteger BurdenNumerator);

    // Use the existing integer demand contributions that actually formed
    // the market. Preserve rational shares to avoid an extra rounding bias.
    internal static Share[] Attribute(FoundationRealizedMaintenanceReading market,
        IEnumerable<Contribution> contributions)
    {
        var rows = contributions.ToArray();
        if (rows.Any(r => r.DemandMicro == 0UL ||
            (r.Worker.HasValue ? 1 : 0) + (r.Target.HasValue ? 1 : 0) +
            (r.Edge.HasValue ? 1 : 0) != 1) ||
            rows.Select(r => (r.Worker, r.Target, r.Edge)).Distinct().Count() != rows.Length ||
            rows.Select(r => (r.Owner, r.Node, r.Commodity)).Distinct().Count() > 1 ||
            rows.Aggregate(BigInteger.Zero, (s, r) => s + r.DemandMicro) != market.DemandMicro)
            throw new InvalidOperationException("Invalid maintenance contribution identity or total.");
        if (market.DemandMicro != (BigInteger)market.MaintainedMicro + market.UnmetMicro ||
            market.ReceivedMicro != (BigInteger)market.MaintainedMicro + market.ExcessMicro ||
            market.MaintainedMicro != Math.Min(market.DemandMicro, market.ReceivedMicro) ||
            market.BurdenScaled.Sign < 0 ||
            (market.MaintainedMicro == 0UL && !market.BurdenScaled.IsZero))
            throw new InvalidOperationException("Invalid realized maintenance bucket.");
        return rows.Select(r => new Share(r, market.DemandMicro,
            (BigInteger)r.DemandMicro * market.MaintainedMicro,
            (BigInteger)r.DemandMicro * market.UnmetMicro,
            r.DemandMicro * market.BurdenScaled)).ToArray();
    }

    internal static void Observe(ulong cycle, FoundationSettledLocalEconomics local,
        IEnumerable<Contribution> contributions)
    {
        if (local.CycleOrdinal != cycle)
            throw new InvalidOperationException("Asset maintenance cycle mismatch.");
        var groups = contributions.Where(r => r.DemandMicro > 0UL)
            .GroupBy(r => (r.Owner, r.Node, Item: r.Commodity))
            .ToDictionary(g => g.Key, g => g.ToArray());
        int workers = 0, productive = 0, logistics = 0, shortages = 0;
        foreach (var row in local.Rows)
        {
            var key = (row.Owner, row.Node, Item: row.Commodity.Commodity);
            var r = row.Commodity;
            var market = FoundationRealizedMaintenance.Evaluate(r.DemandMicro,
                r.ReceivedMicro, r.LocalPriceMicro);
            if (!groups.Remove(key, out var assets))
                assets = Array.Empty<Contribution>();
            var shares = Attribute(market, assets);
            BigInteger d = market.DemandMicro;
            if (shares.Aggregate(BigInteger.Zero, (s, a) => s + a.MaintainedNumerator) != d * market.MaintainedMicro ||
                shares.Aggregate(BigInteger.Zero, (s, a) => s + a.UnmetNumerator) != d * market.UnmetMicro ||
                shares.Aggregate(BigInteger.Zero, (s, a) => s + a.BurdenNumerator) != d * market.BurdenScaled ||
                shares.Any(a => a.MaintainedNumerator + a.UnmetNumerator != d * a.Asset.DemandMicro))
                throw new InvalidOperationException("Asset maintenance shares did not conserve the settled bucket.");
            workers += shares.Count(a => a.Asset.Worker.HasValue);
            productive += shares.Count(a => a.Asset.Target.HasValue);
            logistics += shares.Count(a => a.Asset.Edge.HasValue);
            shortages += shares.Count(a => a.UnmetNumerator.Sign > 0);
        }
        if (groups.Count != 0)
            throw new InvalidOperationException("Asset maintenance demand missing from settled local economics.");
        Console.WriteLine($"GA_NEXT_R240D2_ASSETS cycle={cycle} workers={workers} productive={productive} logistics={logistics} shortages={shortages} exact=true");
    }
}
