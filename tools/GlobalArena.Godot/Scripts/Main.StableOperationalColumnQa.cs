using Godot;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class Main
{
    // Native Container sorting, not a pure arithmetic mock. Run alongside
    // the existing full dock/command smoke until the atomic layout cutover.
    private async Task ExerciseStableOperationalColumn(FoundationTacticalHumanAiTurnHost host)
    {
        var hash = host.StateHash;
        var camera = _tacticalPreview!.TacticalCameraState;
        var queues = host.GetHumanPersistentQueues(_humanCivilization).ToArray();
        var funding = host.GetHumanPersistentFunding(_humanCivilization).ToArray();
        var layout = new GaOperationalColumnLayout { Position = new Vector2(0, 0) };
        AddChild(layout);
        var unit = new Label { Text = "Worker" };
        var group = new Label { Text = "Selected workers", CustomMinimumSize = new Vector2(0, 180) };
        var terrain = new Label { Text = "Terrain" };
        var connection = new Label { Text = "Connection", CustomMinimumSize = new Vector2(0, 170) };
        var productive = new Label { Text = "Productive infrastructure" };
        var globe = new Control { Name = "PlanetSurface" };
        try
        {
            layout.Planet.Present(globe);
            foreach (float height in new[] { 480f, 640f, 960f })
            {
                layout.Unit.Present(null);
                layout.Context.Present(null);
                layout.Size = new Vector2(300, height);
                for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var u = layout.Unit.GetRect();
                var c = layout.Context.GetRect();
                var p = layout.Planet.GetRect();
                if (!layout.Unit.IsNeutral || !layout.Context.IsNeutral ||
                    !layout.Unit.IsVisibleInTree() || !layout.Context.IsVisibleInTree() ||
                    Math.Abs(u.Size.Y - GaOperationalColumnLayout.SelectionHeight) > 1f ||
                    Math.Abs(c.Size.Y - GaOperationalColumnLayout.SelectionHeight) > 1f ||
                    Math.Abs(p.End.Y - height) > 1f ||
                    Math.Abs(c.Position.Y - u.End.Y - GaOperationalColumnLayout.SlotGap) > 1f ||
                    Math.Abs(p.Position.Y - c.End.Y - GaOperationalColumnLayout.SlotGap) > 1f ||
                    Math.Abs(globe.Size.Y - p.Size.Y) > 1f)
                    throw new InvalidOperationException("Stable operational column does not fill its native budget.");
                foreach (var views in new (Control Actor, Control Target)[] { (unit, terrain), (group, connection), (unit, productive) })
                {
                    layout.Unit.Present(views.Actor);
                    layout.Context.Present(views.Target);
                    for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (layout.Unit.GetRect() != u || layout.Context.GetRect() != c ||
                        layout.Planet.GetRect() != p || !views.Actor.IsVisibleInTree() || !views.Target.IsVisibleInTree() ||
                        layout.Unit.IsNeutral || layout.Context.IsNeutral ||
                        !layout.Unit.ClipContents || !layout.Context.ClipContents)
                        throw new InvalidOperationException("Selection content changed fixed operational geometry.");
                }
                layout.Unit.Present(null);
                layout.Context.Present(null);
                for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (unit.IsVisibleInTree() || group.IsVisibleInTree() || terrain.IsVisibleInTree() ||
                    connection.IsVisibleInTree() || productive.IsVisibleInTree() ||
                    !layout.Unit.IsNeutral || !layout.Context.IsNeutral ||
                    layout.Unit.GetRect() != u || layout.Context.GetRect() != c || layout.Planet.GetRect() != p)
                    throw new InvalidOperationException("Clearing a selection leaked old content or moved the planet.");
            }
        }
        finally { layout.Free(); }
        if (host.StateHash != hash || _tacticalPreview.TacticalCameraState != camera ||
            !SameAssignmentQueues(host.GetHumanPersistentQueues(_humanCivilization), queues) ||
            !host.GetHumanPersistentFunding(_humanCivilization).SequenceEqual(funding))
            throw new InvalidOperationException("Native slot exercise mutated authority or private plans.");
        GD.Print("GA_NEXT_R2372J1A_FIXED_SLOTS_PASS native=true neutral=true switch_stable=true planet_fill=true read_only=true");
    }
}
