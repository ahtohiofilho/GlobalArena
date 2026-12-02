using Godot;

namespace GlobalArena.Godot;

/// <summary>Fixed geometry independent of content and selection. The content
/// remains in the existing native scene tree: hiding a view does not destroy
/// its controls or their signals. No authority, commands or selection state.</summary>
internal partial class GaOperationalSlot : Control
{
    private readonly Label _empty;
    private readonly PanelContainer _emptyFrame;
    private readonly VBoxContainer _emptyBody;
    private readonly PanelContainer? _emptyPortrait;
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
        _emptyFrame = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        // Keep the selection card visible even when its entity view is absent.
        // The planet fallback is not a selection card.
        _emptyFrame.AddThemeStyleboxOverride("panel", expand
            ? GaVisualFoundation.HudOperationalCardSurface()
            : GaVisualFoundation.HudObjectSurface());
        AddChild(_emptyFrame);
        _emptyFrame.SetAnchorsAndOffsetsPreset(expand ? LayoutPreset.FullRect : LayoutPreset.TopWide);
        if (!expand) _emptyFrame.OffsetBottom = GaOperationalColumnLayout.EntityCardHeight;
        _emptyBody = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (!expand)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 6);
            _emptyFrame.AddChild(row);
            _emptyPortrait = new PanelContainer { Name = "EmptyPortrait",
                CustomMinimumSize = new Vector2(80, 48),
                SizeFlagsVertical = SizeFlags.ExpandFill,
                MouseFilter = MouseFilterEnum.Ignore };
            _emptyPortrait.AddThemeStyleboxOverride("panel", GaVisualFoundation.HudPortraitSurface());
            row.AddChild(_emptyPortrait);
            row.AddChild(_emptyBody);
        }
        else _emptyFrame.AddChild(_emptyBody);
        _empty.SizeFlagsVertical = SizeFlags.ExpandFill;
        _emptyBody.AddChild(_empty);
    }

    internal void Present(Control? content)
    {
        if (content is not null && content.GetParent() is not null && content.GetParent() != this)
            throw new InvalidOperationException("Mount an operational view explicitly before presenting it.");
        if (ActiveContent is not null && ActiveContent != content) ActiveContent.Hide();
        ActiveContent = content;
        _emptyFrame.Visible = content is null;
        if (content is null) return;
        if (content.GetParent() is null) AddChild(content);
        content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        content.Show();
    }

    internal void AddNeutralActions(params string[] icons)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _emptyBody.AddChild(row);
        foreach (string icon in icons)
        {
            var button = new Button { Disabled = true, FocusMode = FocusModeEnum.None };
            GaHudWidgets.IconButton(button, icon, "No unit selected", 30f);
            row.AddChild(button);
        }
    }

    internal bool IsNeutral => ActiveContent is null && _emptyFrame.Visible;

    internal Rect2 NeutralCardRect => _emptyFrame.GetGlobalRect();
    internal Rect2 NeutralPortraitRect => _emptyPortrait?.GetGlobalRect() ?? default;

    internal void AssertNeutralSelectionShell()
    {
        if (!IsNeutral || !_emptyFrame.IsVisibleInTree() ||
            _emptyPortrait?.IsVisibleInTree() != true ||
            _emptyFrame.GetThemeStylebox("panel") is not StyleBoxFlat frame ||
            frame.BorderWidthLeft <= 0 ||
            _emptyPortrait.GetThemeStylebox("panel") is not StyleBoxFlat portrait ||
            portrait.BorderWidthLeft <= 0 ||
            _emptyPortrait.GetGlobalRect().Size.X < 79f ||
            Math.Abs(_emptyFrame.GetGlobalRect().Size.Y - GaOperationalColumnLayout.EntityCardHeight) > 1f ||
            _emptyBody.GetChildren().OfType<HBoxContainer>()
                .SelectMany(row => row.GetChildren().OfType<Button>())
                .Any(button => !button.Disabled))
            throw new InvalidOperationException("Neutral selection card lost its empty visual shell or enabled an action.");
    }
}

/// <summary>Two stable selection slots and an elastic planet. Fixed heights
/// are logical pixels, calibrated against the current 96px entity body plus
/// outer padding. Small screens retain the minimum height; the surrounding
/// workspace may choose a bounded scrolling fallback at activation.</summary>
internal partial class GaOperationalColumnLayout : VBoxContainer
{
    // Keep the 116px reserved viewport and its overflow fallback. The visible
    // entity card is shorter, based on the normal populated card footprint.
    internal const float EntityCardHeight = 100f;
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
