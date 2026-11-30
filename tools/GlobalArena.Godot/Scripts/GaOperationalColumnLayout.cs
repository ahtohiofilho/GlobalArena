using Godot;

namespace GlobalArena.Godot;

/// <summary>Fixed geometry independent of content and selection. The content
/// remains in the existing native scene tree: hiding a view does not destroy
/// its controls or their signals. No authority, commands or selection state.</summary>
internal partial class GaOperationalSlot : Control
{
    private readonly Label _empty;
    internal Control? ActiveContent { get; private set; }

    internal GaOperationalSlot(string name, string emptyText, float minimumHeight, bool expand)
    {
        Name = name;
        CustomMinimumSize = new Vector2(0, minimumHeight);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = expand ? SizeFlags.ExpandFill : SizeFlags.Fill;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        _empty = new Label
        {
            Text = emptyText, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _empty.AddThemeColorOverride("font_color", GaGraphiteTokens.SecondaryText);
        AddChild(_empty);
        _empty.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    internal void Present(Control? content)
    {
        if (content is not null && content.GetParent() is not null && content.GetParent() != this)
            throw new InvalidOperationException("Mount an operational view explicitly before presenting it.");
        if (ActiveContent is not null && ActiveContent != content) ActiveContent.Hide();
        ActiveContent = content;
        _empty.Visible = content is null;
        if (content is null) return;
        if (content.GetParent() is null) AddChild(content);
        content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        content.Show();
    }

    internal bool IsNeutral => ActiveContent is null && _empty.Visible;
}

/// <summary>Two stable selection slots and an elastic planet. Fixed heights
/// are logical pixels, calibrated against the current 96px entity body plus
/// outer padding. Small screens retain the minimum height; the surrounding
/// workspace may choose a bounded scrolling fallback at activation.</summary>
internal partial class GaOperationalColumnLayout : VBoxContainer
{
    internal const float SelectionHeight = 116f;
    internal const float PlanetMinimumHeight = 112f;
    internal const int SlotGap = 6;
    internal GaOperationalSlot Unit { get; }
    internal GaOperationalSlot Context { get; }
    internal GaOperationalSlot Planet { get; }

    internal GaOperationalColumnLayout()
    {
        Name = "GANextStableOperationalColumn";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", SlotGap);
        Unit = new("GANextFixedUnit", "No unit selected", SelectionHeight, false);
        Context = new("GANextFixedContext", "No selection", SelectionHeight, false);
        Planet = new("GANextElasticPlanet", "Planet unavailable", PlanetMinimumHeight, true);
        AddChild(Unit);
        AddChild(Context);
        AddChild(Planet);
    }
}
