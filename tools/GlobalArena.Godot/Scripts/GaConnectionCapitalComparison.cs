using Godot;

namespace GlobalArena.Godot;

// Compare installed capital with incremental capital. No separate model,
// no prediction of production, and no action handlers.
internal partial class GaConnectionCapitalComparison : VBoxContainer
{
    private readonly Label _active, _projected;
    private readonly ProgressBar _share;
    internal ulong Existing { get; private set; }
    internal ulong Addition { get; private set; }

    internal GaConnectionCapitalComparison()
    {
        Name = "GANextConnectionCapitalComparison";
        Visible = false;
        var row = new HBoxContainer();
        AddChild(row);
        var icon = GaHudWidgets.MetricIcon("capital");
        icon.CustomMinimumSize = new Vector2(24, 24);
        row.AddChild(icon);
        _active = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _projected = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        row.AddChild(_active);
        row.AddChild(_projected);
        _share = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0, ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 12), MouseFilter = MouseFilterEnum.Ignore };
        var background = new StyleBoxFlat { BgColor = new Color("#c7a363") };
        var fill = new StyleBoxFlat { BgColor = new Color("#85949b") };
        _share.AddThemeStyleboxOverride("background", background);
        _share.AddThemeStyleboxOverride("fill", fill);
        AddChild(_share);
    }

    internal void Present(ulong existing, ulong addition, string phase)
    {
        Existing = existing;
        Addition = addition;
        ulong total = checked(existing + addition);
        _active.Text = "Active " + GaDisplayNumbers.MoneyMicro(existing);
        _projected.Text = phase + " +" + GaDisplayNumbers.MoneyMicro(addition) +
            "\nTotal " + GaDisplayNumbers.MoneyMicro(total);
        _share.Visible = total > 0UL;
        _share.Value = total == 0UL ? 0d : (double)existing / total;
        _share.TooltipText = "Grey: active capital. Gold: incremental capital, not yet active.";
        TooltipText = _share.TooltipText;
    }
}
