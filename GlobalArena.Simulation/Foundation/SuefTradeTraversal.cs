using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Presentation-only undirected load on a retained physical traversal.
// Different modes remain distinct; opposite traffic is added, never netted.
internal readonly record struct SuefTradeTraversal(FoundationMixedLocation A,FoundationMixedLocation B,
    FoundationMixedFreightLinkKind Kind)
{
    internal static SuefTradeTraversal Canonical(FoundationMixedLocation a,FoundationMixedLocation b,
        FoundationMixedFreightLinkKind kind)
    {
        bool ordered=(byte)a.Kind<(byte)b.Kind||(a.Kind==b.Kind&&a.Ordinal<b.Ordinal);
        return ordered?new(a,b,kind):new(b,a,kind);
    }
}
internal sealed record SuefTradeLoad(SuefTradeTraversal Traversal,ulong CargoMicro);
