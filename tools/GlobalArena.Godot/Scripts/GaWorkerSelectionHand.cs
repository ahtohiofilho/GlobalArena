using Godot;

namespace GlobalArena.Godot;

/// <summary>A bounded hand of actual selected worker IDs. The top card is
/// the most recently selected member. Cards are UI, never simulated units.</summary>
public partial class GaWorkerSelectionHand : Control
{
    internal const int PageSize = 5;
    private ulong[] _visible = Array.Empty<ulong>();
    private Texture2D? _art;
    internal IReadOnlyList<ulong> VisibleIds => _visible;
    internal event Action<ulong, bool>? WorkerPicked;

    public GaWorkerSelectionHand()
    {
        Name = "GANextWorkerSelectionHand";
        CustomMinimumSize = new Vector2(0, 80);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Stop;
        Resized += QueueRedraw;
        TooltipText = "Click a card to isolate the worker; Ctrl+click to remove it.";
    }

    internal void Configure(ulong[] ids, Texture2D art)
    {
        _visible = ids;
        _art = art;
        QueueRedraw();
    }

    internal Rect2 Card(int index)
    {
        float step = _visible.Length <= 1 ? 0 : Math.Clamp((Size.X - 64) / (_visible.Length - 1), 8f, 38f);
        return new Rect2(new Vector2(2 + index * step, 2), new Vector2(60, 74));
    }

    public override void _Draw()
    {
        if (_art is null) return;
        for (int i = 0; i < _visible.Length; i++)
        {
            var rect = Card(i);
            DrawRect(new Rect2(rect.Position + new Vector2(1, 2), rect.Size), new Color("#101417"));
            DrawRect(rect, new Color("#293238"));
            DrawTextureRect(_art, new Rect2(rect.Position + new Vector2(3, 3), new Vector2(54, 54)), false);
            DrawRect(new Rect2(rect.Position + new Vector2(2, 58), new Vector2(56, 14)), new Color("#171d20"));
            DrawString(ThemeDB.FallbackFont, rect.Position + new Vector2(4, 69),
                $"#{_visible[i]}", fontSize: 10, modulate: new Color("#e1e4e6"));
            DrawRect(rect, i == _visible.Length - 1 ? GaGraphiteTokens.Focus : new Color("#737d80"), false, 1f);
        }
    }

    internal ulong? Hit(Vector2 point)
    {
        for (int i = _visible.Length - 1; i >= 0; i--)
            if (Card(i).HasPoint(point)) return _visible[i];
        return null;
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton mouse && mouse.ButtonIndex == MouseButton.Left && mouse.Pressed)
        {
            if (Hit(mouse.Position) is { } id) WorkerPicked?.Invoke(id, mouse.CtrlPressed);
            AcceptEvent();
        }
    }
}
