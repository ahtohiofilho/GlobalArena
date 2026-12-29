namespace GlobalArena.Simulation.Foundation;

// Explicit immutable candidate quote, bound once to the provider.
// No gameplay default, no arbitrary value in the worker command.
internal sealed record SuefLaborCultivationPolicy(ulong NominalCapitalMicro,ulong RequiredWorkMicro);
