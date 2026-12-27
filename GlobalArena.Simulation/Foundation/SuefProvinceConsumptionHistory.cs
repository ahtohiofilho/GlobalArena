using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Private local settlement evidence, never a global market input.
// Gross delivered value in native scaled money, before seller deductions.
// Deliveries include productive/maintenance consumption, not only households.
internal sealed record SuefProvinceConsumedValue(CivilizationId Owner,PhysicalTacticalTileId Tile,BigInteger GrossScaled);

internal sealed class SuefProvinceConsumptionHistory
{
    internal ulong SettledCycle {get;}
    private readonly IReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId),BigInteger> _valueAt;

    private SuefProvinceConsumptionHistory(ulong cycle,
        Dictionary<(CivilizationId,PhysicalTacticalTileId),BigInteger> valueAt)
    {
        SettledCycle=cycle;
        _valueAt=new System.Collections.ObjectModel.ReadOnlyDictionary<(CivilizationId,PhysicalTacticalTileId),BigInteger>(valueAt);
    }

    // Future provincial local settlement can supply these already-valued
    // receipts directly. No need to retain or recalculate individual prices.
    internal static SuefProvinceConsumptionHistory FromSettled(ulong cycle,
        IEnumerable<SuefProvinceConsumedValue> receipts)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        if(cycle==0UL)throw new ArgumentOutOfRangeException(nameof(cycle));
        var values=new Dictionary<(CivilizationId,PhysicalTacticalTileId),BigInteger>();
        foreach(var row in receipts)
        {
            if(!row.Owner.IsValid||!row.Tile.IsValid||row.GrossScaled.Sign<0)
                throw new ArgumentException("Invalid settled consumption evidence.");
            if(row.GrossScaled.IsZero)continue;
            var key=(row.Owner,row.Tile);
            values[key]=values.GetValueOrDefault(key)+row.GrossScaled;
        }
        return new(cycle,values);
    }

    // Compatibility/test adapter: only the preceding accepted publication,
    // never execute the native market to choose the current turn's anchor.
    internal static SuefProvinceConsumptionHistory Capture(SuefRecomposedFirstPublication accepted)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        if(accepted.Close.Economic.Ordinal!=accepted.State.Revision)
            throw new InvalidOperationException("Require accepted settled cycle.");
        var market=accepted.Close.Economic.Result.Market;
        var result=FromSettled(accepted.State.Revision,
            market.Sales.Select(s=>new SuefProvinceConsumedValue(s.Buyer,s.Destination,s.GrossScaled)));
        if(result._valueAt.Values.Aggregate(BigInteger.Zero,(sum,v)=>sum+v)!=market.GrossScaled)
            throw new InvalidOperationException("Consumption history does not reconcile to delivered gross value.");
        return result;
    }

    internal void RequirePrevious(ulong openingCycle)
    {
        if(openingCycle<=1UL||SettledCycle!=openingCycle-1UL)
            throw new ArgumentException("Require immediately preceding settled consumption.");
    }

    internal BigInteger ValueAt(CivilizationId owner,PhysicalTacticalTileId tile)
        =>_valueAt.GetValueOrDefault((owner,tile));
}
