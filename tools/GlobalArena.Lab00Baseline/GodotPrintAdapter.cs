// Only the linked QA bootstrap's text logging is redirected. No Godot
// runtime or gameplay behavior is simulated by this adapter.
namespace Godot;
internal static class GD
{
    public static void Print(string message) => System.Console.WriteLine(message);
}
