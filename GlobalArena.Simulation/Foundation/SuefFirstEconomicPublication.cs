using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using GlobalArena.Runtime;
using Session = GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>First canonical monetary snapshot. Independently reconstruct
/// the entire witness before publishing exact cash once; repeated replay
/// from the same opening returns the same snapshot, not another credit.
/// This is a laboratory snapshot, not a persisted save journal.</summary>
internal sealed class SuefFirstEconomicPublication
{
    internal WorldState State { get; }
    internal WorldStateHash Hash { get; }
    internal SuefTimedCloseWitness Witness { get; }
    internal SuefEconomicCycle Economic { get; }
    private SuefFirstEconomicPublication(WorldState state,SuefTimedCloseWitness witness,SuefEconomicCycle economic)
    {
        State=state; Witness=witness; Economic=economic; Hash=new CanonicalWorldStateHasher().Compute(state);
    }

    internal static SuefFirstEconomicPublication Publish(Session session,SuefTimedCloseWitness expected)
    {
        var verified=SuefTimedEconomicClose.ReplayAndVerify(session,expected);
        return PublishVerified(verified);
    }

    internal static SuefFirstEconomicPublication PublishVerified(SuefTimedEconomicClose verified)
    {
        var result=verified.Economic.Result;
        var credits=result.Accounting.Accounts.ToDictionary(a=>a.Civilization,
            a=>a.SellerNetScaled+a.RevenueTaxScaled+a.TollIncomeScaled);
        if (credits.Values.Any(c=>c.Sign<0) ||
            credits.Values.Aggregate(BigInteger.Zero,(sum,c)=>sum+c)!=result.Market.TreasuryCreditScaled)
            throw new InvalidOperationException("Verified credits do not reconcile.");
        var ending=verified.Physical.Ending;
        var code=verified.Economic.Policy.Cargo.CargoUnitCode;
        var digest=EvidenceDigest(verified.Witness,verified.EffectiveProvider);
        var state=verified.Economic.Ordinal==1UL
            ? ending.PublishVerifiedSuefFirstClose(code,credits,digest)
            : ending.PublishVerifiedSuefNextClose(verified.Economic.Ordinal,code,credits,digest);
        if(verified.EffectiveProvider.PurchasedGrowth is { } growth)
            state=state.PublishVerifiedSuefGrowth(ending,verified.EffectiveProvider.Geography,growth.InitialMoneyMicro,
                verified.Witness.GrowthReservations.ToDictionary(r=>r.Owner,r=>r.MoneyMicro),
                verified.Witness.GrowthReservations.ToDictionary(r=>r.Owner,r=>(IReadOnlyList<PhysicalWorkerId>)
                    Array.AsReadOnly(r.Parents.Select(p=>p.Worker).ToArray())));
        return new(state,verified.Witness,verified.Economic);
    }

    // Deterministic evidence commitment; no policy object identity or
    // arbitrary hash code. The verified witness is retained in memory.
    // This is not a signature or a complete persisted policy manifest.
    private static string EvidenceDigest(SuefTimedCloseWitness witness,SuefBoundNaturalLogistics effectiveProvider)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("GA-SUEF-CLOSE-V12");
        writer.Write(witness.Beginning.ToString()); writer.Write(witness.Ending.ToString());
        writer.Write(witness.ScheduleDigest); writer.Write(witness.TimePolicy.EffortUnitsPerTurn);
        writer.Write(witness.CyclePolicy.Cargo.CargoUnitCode);
        // Commit both the resulting agreement policy (even if no route uses
        // it) and the accepted ordered changes to the canonical close.
        writer.Write(SuefEconomicReplayArchive.PolicyDigest(witness.TimePolicy,effectiveProvider,
            witness.Settlement,witness.CyclePolicy));
        writer.Write(witness.ServiceOrders.Count);
        foreach(var order in witness.ServiceOrders)
        { writer.Write((byte)order.Kind); writer.Write(order.Owner.Value); writer.Write(order.Seller.Value);
          writer.Write(order.TariffMicroPerWholeCargoUnit); }
        writer.Write(witness.ActivityOrders.Count);
        foreach(var order in witness.ActivityOrders)
        { writer.Write(order.Owner.Value); writer.Write(order.Worker.Value);
          writer.Write(order.Node.FineStrategicCellId.Value); writer.Write((uint)order.Activity); }
        writer.Write(witness.ProductiveFunding.Count);
        foreach(var order in witness.ProductiveFunding)
        { writer.Write(order.Investor.Value); writer.Write(order.Target.Node.FineStrategicCellId.Value);
          writer.Write((uint)order.Target.Activity); writer.Write((uint)(order.Target.Mineral??0)); writer.Write(order.MoneyMicro); }
        writer.Write(witness.ProductiveConstruction.Count);
        foreach(var assignment in witness.ProductiveConstruction)
        { writer.Write(assignment.Worker.Value); writer.Write(assignment.ProjectId); }
        writer.Write(witness.OccupationOrders.Count);
        foreach(var order in witness.OccupationOrders)
        { writer.Write(order.Owner.Value); writer.Write(order.Worker.Value); writer.Write(order.Node.FineStrategicCellId.Value);
          writer.Write((uint)order.Occupation); writer.Write(order.Commodity.Value); }
        writer.Write(witness.AutomaticMigrationCommands.Count);
        foreach(var step in witness.AutomaticMigrationCommands)
        { writer.Write(step.Owner.Value); writer.Write(step.Worker.Value); writer.Write(step.Origin.FineStrategicCellId.Value); writer.Write(step.Target.FineStrategicCellId.Value); }
        writer.Write(witness.GrowthOrders.Count);
        foreach(var order in witness.GrowthOrders) { writer.Write(order.Owner.Value); writer.Write(order.Quantity); }
        writer.Write(witness.GrowthReservations.Count);
        foreach(var reservation in witness.GrowthReservations)
        {
            writer.Write(reservation.Owner.Value); writer.Write(reservation.PreviousPurchases);
            var bytes=reservation.MoneyMicro.ToByteArray(); writer.Write(bytes.Length); writer.Write(bytes);
            writer.Write(reservation.Parents.Count);
            foreach(var parent in reservation.Parents)
            { writer.Write(parent.Worker.Value); writer.Write(parent.Node.FineStrategicCellId.Value); }
        }
        writer.Write(witness.ReassessActive);
        writer.Write(witness.LocalEventNodes.Count);
        foreach(var node in witness.LocalEventNodes) writer.Write(node.FineStrategicCellId.Value);
        writer.Write(witness.MarketEventNodes.Count);
        foreach(var node in witness.MarketEventNodes) writer.Write(node.FineStrategicCellId.Value);
        writer.Write(witness.LogisticsEventNodes.Count);
        foreach(var node in witness.LogisticsEventNodes) writer.Write(node.FineStrategicCellId.Value);
        writer.Write(witness.ClosedWork.Count);
        foreach(var work in witness.ClosedWork)
        {
            writer.Write(work.Owner.Value); writer.Write(work.Node.FineStrategicCellId.Value);
            writer.Write(work.StartMicro); writer.Write(work.DurationMicro);
        }
        writer.Write(witness.AdmittedTerminals.Count);
        foreach(var terminal in witness.AdmittedTerminals)
        {
            writer.Write(terminal.Seller.Value); writer.Write(terminal.Access.Land.Value);
            writer.Write((uint)terminal.Access.Water.Kind); writer.Write(terminal.Access.Water.Ordinal);
        }
        void Money(BigInteger n) { var bytes=n.ToByteArray(); writer.Write(bytes.Length); writer.Write(bytes); }
        writer.Write(witness.Lines.Count);
        foreach(var row in witness.Lines)
        {
            writer.Write(row.DeliveryOrdinal); writer.Write(row.Seller.Value); writer.Write(row.Buyer.Value);
            writer.Write(row.SourceTile.FineStrategicCellId.Value); writer.Write(row.BuyerTile.FineStrategicCellId.Value);
            writer.Write(row.Commodity.Value); writer.Write(row.GoodsMicro); writer.Write(row.MarketPriceMicroPerWholeGood);
            Money(row.GrossScaled); Money(row.PhysicalFreightScaled); Money(row.ExternalTollsScaled);
            Money(row.SellerTaxScaled); Money(row.SellerNetScaled);
        }
        var history=witness.History;
        writer.Write(history.SeaReference);
        var surcharges=history.ReadSurcharges();
        writer.Write(surcharges.Count);
        foreach(var row in surcharges.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {
            writer.Write((byte)row.Key.Kind); writer.Write(row.Key.Primary); writer.Write(row.Key.Secondary);
            writer.Write(row.Value.Forward); writer.Write(row.Value.Reverse);
        }
        var residuals=history.ReadResiduals();
        writer.Write(residuals.Count);
        foreach(var row in residuals.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary))
        {
            writer.Write((byte)row.Key.Kind); writer.Write(row.Key.Primary); writer.Write(row.Key.Secondary);
            writer.Write(row.Value); writer.Write(history.References[row.Key]);
        }
        writer.Write(history.Profiles.Count);
        foreach(var p in history.Profiles)
        {
            writer.Write((byte)p.Resource.Kind); writer.Write(p.Resource.Primary); writer.Write(p.Resource.Secondary);
            writer.Write(p.ForwardFreeHalfMicro); writer.Write(p.ReverseFreeHalfMicro);
            writer.Write(p.NaturalReferenceCargoMicro); writer.Write(p.PrimitiveSensitivityMicro);
            writer.Write(p.ActivatedCapitalMoneyMicro); writer.Write(p.ReferenceConstructionMoneyMicro.HasValue);
            if(p.ReferenceConstructionMoneyMicro.HasValue) writer.Write(p.ReferenceConstructionMoneyMicro.Value);
        }
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
