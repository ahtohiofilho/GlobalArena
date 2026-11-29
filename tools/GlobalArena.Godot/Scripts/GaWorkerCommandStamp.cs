using Godot;
using GlobalArena.Runtime.PersistentOrders;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

internal sealed record GaWorkerStampState(string Key, bool Pending);

// Passive artwork overlay: same command glyphs as the action strip, no layout
// footprint and no input interception. Pending is gold; committed is neutral.
internal partial class GaWorkerCommandStamp : Control
{
    private GaWorkerStampState? _state;
    internal GaWorkerCommandStamp(float size)
    {
        Name = "GANextCommandStamp";
        Size = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }
    internal void Present(GaWorkerStampState? state)
    {
        _state = state;
        Visible = state is not null;
        QueueRedraw();
    }
    public override void _Draw()
    {
        if (_state is { } state) DrawStamp(this, new Rect2(Vector2.Zero, Size), state);
    }
    internal static void DrawStamp(CanvasItem target, Rect2 rect, GaWorkerStampState state)
    {
        target.DrawRect(rect, new Color("#202426"));
        target.DrawRect(rect, state.Pending ? GaGraphiteTokens.Focus : new Color("#acb2b4"), false, 1f);
        target.DrawTextureRect(GaHudWidgets.Icon(state.Key), rect.Grow(-2f), false,
            state.Pending ? GaGraphiteTokens.Focus : Colors.White);
    }
}

public partial class Main
{
    private IReadOnlyDictionary<ulong, GaWorkerStampState> _ownCommandStamps = new Dictionary<ulong, GaWorkerStampState>();

    private static GaWorkerStampState? ReadWorkerStamp(FoundationWorkerOrderQueue q, FoundationWorkerOrderQueue committed)
    {
        bool pending = !q.Orders.SequenceEqual(committed.Orders) || q.ActiveOrderId != committed.ActiveOrderId ||
            !Equals(q.BaseActivity, committed.BaseActivity);
        var order = q.Orders.FirstOrDefault(o => o.Id == q.ActiveOrderId) ?? q.Orders.FirstOrDefault();
        if (order is not null)
            return new GaWorkerStampState(order.Kind switch
            {
                FoundationWorkerOrderKind.Move => "move",
                FoundationWorkerOrderKind.Build or FoundationWorkerOrderKind.BuildProductive => "build",
                _ => "work"
            }, pending);
        if (pending && committed.Orders.Count > 0) return new GaWorkerStampState("cancel", true);
        if (q.BaseActivity?.Mode == FoundationWorkerBaseMode.Manual) return new GaWorkerStampState("work", pending);
        if (pending) return new GaWorkerStampState("auto", true);
        return null;
    }

    private void RefreshWorkerCommandStamps()
    {
        var host = _tacticalHost;
        var states = new Dictionary<ulong, GaWorkerStampState>();
        if (LayeredWorldDock && host?.PersistentOrdersEnabled == true)
        {
            var committed = host.Snapshot.WorkerOrders.Queues.ToDictionary(q => q.Worker);
            foreach (var q in host.GetHumanPersistentQueues(_humanCivilization))
                if (committed.TryGetValue(q.Worker, out var actual) && ReadWorkerStamp(q, actual) is { } state)
                    states.Add(q.Worker.Value, state);
        }
        _ownCommandStamps = states;
        _dockCommandStamp?.Present(_selectedLocalWorkerId is { } id && states.TryGetValue(id, out var chosen) ? chosen : null);
        _tacticalPreview?.SetCartographicWorkerStamps(states);
    }

    private void OpenTerrainDetailDialog()
    {
        if (_worldTerrainFacts is null || _worldTerrainPotential is null) return;
        if (_terrainDetailDialog is null)
        {
            _terrainDetailDialog = new AcceptDialog { Title = "TERRAIN", Exclusive = true };
            AddChild(_terrainDetailDialog);
        }
        _terrainDetailDialog.DialogText = _worldTerrainFacts.Text + "\n\n" + _worldTerrainPotential.Text;
        _terrainDetailDialog.PopupCentered(new Vector2I(420, 360));
    }
}
