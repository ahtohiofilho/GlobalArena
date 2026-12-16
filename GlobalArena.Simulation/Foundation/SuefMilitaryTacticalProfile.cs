namespace GlobalArena.Simulation.Foundation;

// One physical map. Domains describe units, not separate world graphs.
// Target masks are independent of a unit's own domain.
[Flags]
internal enum SuefMilitaryDomain : byte
{
    None=0, Land=1, SurfaceNaval=2, Air=4, Submarine=8,
    All=Land|SurfaceNaval|Air|Submarine
}

internal enum SuefMilitaryOccupancyBand : byte
{
    Surface, Air, Submerged
}

internal sealed class SuefMilitaryTacticalProfile
{
    internal SuefMilitaryDomain Domain {get;}
    internal SuefMilitaryDomain EngageableDomains {get;}
    internal uint Attack {get;}
    internal uint Protection {get;}
    internal uint Range {get;}
    internal uint Mobility {get;}

    // Fixed integer reference units; no canonical values or distance
    // conversion here. Zero attack/range/mobility can describe noncombat
    // or stationary units. Protection is positive. Integrity belongs to
    // runtime state, not this immutable type-level contract.
    internal SuefMilitaryTacticalProfile(SuefMilitaryDomain domain,SuefMilitaryDomain engageableDomains,
        uint attack,uint protection,uint range,uint mobility)
    {
        if(domain is not (SuefMilitaryDomain.Land or SuefMilitaryDomain.SurfaceNaval or
            SuefMilitaryDomain.Air or SuefMilitaryDomain.Submarine))
            throw new ArgumentException("Require exactly one physical domain.",nameof(domain));
        if((engageableDomains & ~SuefMilitaryDomain.All)!=0)
            throw new ArgumentException("Unknown target domain.",nameof(engageableDomains));
        if(protection==0U || (attack==0U && (engageableDomains!=SuefMilitaryDomain.None || range!=0U)) ||
            (attack>0U && (engageableDomains==SuefMilitaryDomain.None || range==0U)))
            throw new ArgumentException("Require coherent offensive capabilities and positive protection.");
        Domain=domain;EngageableDomains=engageableDomains;
        Attack=attack;Protection=protection;Range=range;Mobility=mobility;
    }

    internal SuefMilitaryOccupancyBand OccupancyBand=>Domain switch
    {
        SuefMilitaryDomain.Land or SuefMilitaryDomain.SurfaceNaval=>SuefMilitaryOccupancyBand.Surface,
        SuefMilitaryDomain.Air=>SuefMilitaryOccupancyBand.Air,
        SuefMilitaryDomain.Submarine=>SuefMilitaryOccupancyBand.Submerged,
        _=>throw new InvalidOperationException("Unknown physical domain.")
    };

    // Only active ground presence can confer land control. This property
    // describes eligibility, not actual occupation or diplomatic authority.
    internal bool CanControlLand=>Domain==SuefMilitaryDomain.Land;

    // A domain gate only: detection, hostility, distance, terrain, order,
    // operational state and actual damage are validated by later stages.
    internal bool CanTargetDomain(SuefMilitaryTacticalProfile target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return (EngageableDomains & target.Domain)!=0;
    }
}
