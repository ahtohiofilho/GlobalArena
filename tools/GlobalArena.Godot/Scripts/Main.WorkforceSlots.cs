using Godot;

namespace GlobalArena.Godot;

public partial class Main
{
    // Native buttons keep keyboard navigation, pressed/disabled semantics and
    // existing command callbacks. No shadow worker-selection authority.
    private Container CreateWorkforceSlots(string name)
    {
        Container slots = LayeredWorldDock ? new HFlowContainer() : new VBoxContainer();
        slots.Name = name;
        slots.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (LayeredWorldDock)
        {
            slots.AddThemeConstantOverride("h_separation", 5);
            slots.AddThemeConstantOverride("v_separation", 5);
        }
        return slots;
    }

    private void PresentWorkforceSlot(Button button, ulong workerId, string action, bool selected)
    {
        if (!LayeredWorldDock) return;
        button.TooltipText = button.Text;
        button.Icon = GaEntityArt.WorkerFor(_humanCivilization.Value);
        button.ExpandIcon = true;
        button.IconAlignment = HorizontalAlignment.Left;
        button.Alignment = HorizontalAlignment.Center;
        button.CustomMinimumSize = new Vector2(112, 64);
        button.AddThemeConstantOverride("icon_max_width", 40);
        button.AddThemeFontSizeOverride("font_size", 12);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        GaVisualFoundation.StyleWindowClose(button);
        UpdateWorkforceSlotVisual(button, workerId, action, selected);
    }

    private static string WorkforceSlotDetail(Button button) =>
        string.IsNullOrEmpty(button.TooltipText) ? button.Text : button.TooltipText;

    private void UpdateWorkforceSlotSelection(Button button, ulong workerId, bool selected)
    {
        if (LayeredWorldDock) UpdateWorkforceSlotVisual(button, workerId, selected ? "Remove" : "Add", selected);
    }

    private static void UpdateWorkforceSlotVisual(Button button, ulong workerId, string action, bool selected)
    {
        // Short visible label; full occupation/travel/action retained in tooltip.
        button.Text = $"#{workerId}\n{action}";
        var fill = new Color(selected ? "#3e4035" : "#272e32");
        var rim = new Color(selected ? "#d1b36f" : "#606c72");
        button.AddThemeStyleboxOverride("normal", GaVisualFoundation.HudFlat(fill, rim, 4, 4, 1));
        button.AddThemeStyleboxOverride("pressed", GaVisualFoundation.HudFlat(fill, rim, 4, 4, 1));
    }

    private void RefreshWorkforceHeading(Label? heading, int count)
    {
        if (heading is null) return;
        heading.Text = LayeredWorldDock ? $"WORKFORCE · {count} assigned" : "WORKFORCE";
        heading.TooltipText = "Click workers to add or remove them. Remote workers travel before building. Assigned is not necessarily working yet.";
    }
}
