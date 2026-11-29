using Godot;

namespace GlobalArena.Godot;

public partial class Main
{
    private static readonly Color FundingInsufficientColor = new("#ff7777");

    // Existing feedback label only; no new layout, popup, icon or notification.
    private static void SetFundingFeedback(Label label, string message)
    {
        label.Text = message;
        if (message.Contains("Insufficient", StringComparison.OrdinalIgnoreCase))
            label.AddThemeColorOverride("font_color", FundingInsufficientColor);
        else
            label.RemoveThemeColorOverride("font_color");
    }
}
