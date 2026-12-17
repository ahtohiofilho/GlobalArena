namespace GlobalArena.Simulation.Foundation;

// Compact catalogue reading, no Runtime-internal enum dependency in Godot.
internal sealed record SuefPlayerMilitaryType(uint Type,string Name,string Family,ulong PriceMoneyMicro,ulong RequiredIndustryMoneyMicro);
