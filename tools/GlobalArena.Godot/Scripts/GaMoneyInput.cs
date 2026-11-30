using System;
using System.Globalization;
using System.Linq;
using Godot;

namespace GlobalArena.Godot;

// Shared presentation-only exact money entry; no command submission.
internal static class GaMoneyInput
{
    private const ulong Unit = 1_000_000UL;
    private static readonly int[] Steps = { -100, -10, -1, 1, 10, 100 };

    private const string EditorMarker = "ga_money_editor";

    // Editing syntax is deliberately separate from exact numeric validity:
    // an empty field or a single decimal point is a legitimate partial edit.
    private static bool IsEditSyntax(string value)
    {
        bool point = false;
        foreach (char c in value)
        {
            if (c >= '0' && c <= '9') continue;
            if (c == '.' && !point) { point = true; continue; }
            return false;
        }
        return true;
    }

    internal static void BindEditor(LineEdit field, Action refresh)
    {
        field.SetMeta(EditorMarker, true);
        field.TextChanged += _ =>
        {
            // Native paste/IME and other bulk edits also pass this boundary.
            // Reject the entire malformed amount rather than interpreting
            // e.g. "1e2" as 12 or "-50" as a positive investment.
            if (!IsEditSyntax(field.Text))
            {
                field.Text = "";
                field.CaretColumn = 0;
            }
            refresh();
        };
    }

    // Invoked before global shortcuts. Navigation, editing and clipboard
    // shortcuts remain native; invalid printable keys never reach LineEdit.
    internal static bool RejectPrintableKey(LineEdit field, InputEventKey key)
    {
        if (!field.HasMeta(EditorMarker) || !key.Pressed ||
            key.CtrlPressed || key.MetaPressed || key.AltPressed ||
            key.Unicode < 32U || key.Unicode == 127U) return false;
        if (key.Unicode >= (uint)'0' && key.Unicode <= (uint)'9') return false;
        if (key.Unicode != (uint)'.') return true;
        return field.Text.Contains('.') &&
            (!field.HasSelection() || !field.GetSelectedText().Contains('.'));
    }

    internal static bool TryRead(string? text, out ulong micro)
    {
        micro = 0UL;
        if (string.IsNullOrEmpty(text)) return false;
        ulong whole = 0UL, fraction = 0UL;
        int decimals = 0;
        bool point = false, digit = false;
        foreach (char c in text)
        {
            if (c == '.' && !point) { point = true; continue; }
            if (c < '0' || c > '9') return false;
            digit = true;
            ulong n = (ulong)(c - '0');
            if (point)
            {
                if (++decimals > 6) return false;
                fraction = fraction * 10UL + n;
            }
            else
            {
                if (whole > (ulong.MaxValue / Unit - n) / 10UL) return false;
                whole = whole * 10UL + n;
            }
        }
        if (!digit) return false;
        while (decimals++ < 6) fraction *= 10UL;
        ulong scaled = whole * Unit;
        if (fraction > ulong.MaxValue - scaled) return false;
        micro = scaled + fraction;
        return true;
    }

    internal static string Step(string? text, int delta)
    {
        if (!TryRead(text, out var amount)) amount = 0UL;
        ulong distance = (ulong)Math.Abs(delta) * Unit;
        ulong result = delta < 0 ? (amount < distance ? 0UL : amount - distance) :
            (ulong.MaxValue - amount < distance ? ulong.MaxValue : amount + distance);
        return GaDisplayNumbers.ExactMoneyInput(result);
    }

    internal static HBoxContainer CreateSteps(LineEdit field, Action refresh)
    {
        var row = new HBoxContainer { Name = "GANextMoneySteps", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (int delta in Steps)
        {
            var button = new Button { Text = delta.ToString("+0;-0", CultureInfo.InvariantCulture),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            button.Pressed += () =>
            {
                if (button.Disabled || !field.Editable) return;
                field.Text = Step(field.Text, delta);
                refresh();
            };
            row.AddChild(button);
        }
        return row;
    }

    internal static void RefreshSteps(HBoxContainer? row, LineEdit? field)
    {
        if (row is null || field is null) return;
        row.Visible = field.Visible;
        foreach (var button in row.GetChildren().OfType<Button>())
            button.Disabled = !field.Editable;
    }

    // Drive the actual viewport input path, including Main._Input, native
    // LineEdit editing and the shared TextChanged boundary. The bulk-edit
    // signal simulates a pasted payload without relying on OS clipboard state.
    internal static void ExerciseEditor(LineEdit field, Action refresh)
    {
        if (!field.IsVisibleInTree() || !field.Editable || !field.HasMeta(EditorMarker))
            throw new InvalidOperationException("Money editor is not available for native input.");
        string original = field.Text;
        bool hadFocus = field.HasFocus();
        field.GrabFocus();
        if (field.GetViewport().GuiGetFocusOwner() != field)
            throw new InvalidOperationException("Money editor did not acquire native keyboard focus.");
        void Type(char c)
        {
            using var press = new InputEventKey
            {
                Keycode = (Key)char.ToUpperInvariant(c), Unicode = (uint)c, Pressed = true
            };
            field.GetViewport().PushInput(press, true);
            using var release = new InputEventKey
            {
                Keycode = press.Keycode, Pressed = false
            };
            field.GetViewport().PushInput(release, true);
        }

        field.Text = "12";
        refresh();
        if (!field.HasFocus())
            throw new InvalidOperationException("Refreshing a valid money editor discarded keyboard focus.");
        field.CaretColumn = field.Text.Length;
        foreach (char c in "abcegmpxvnyh,-+")
        {
            Type(c);
            if (field.Text != "12" || !field.HasFocus())
                throw new InvalidOperationException($"Invalid money key '{c}' edited the field or stole focus.");
        }
        Type('.');
        if (field.Text != "12." || !field.HasFocus())
            throw new InvalidOperationException("Decimal input discarded keyboard focus.");
        Type('5');
        if (field.Text != "12.5" || !field.HasFocus())
            throw new InvalidOperationException("Digit input discarded keyboard focus.");
        Type('.');
        Type('0');
        if (field.Text != "12.50" || !field.HasFocus() || !TryRead(field.Text, out var value) || value != 12_500_000UL)
            throw new InvalidOperationException("Native digit/decimal editing lost exact amount.");
        field.SelectAll();
        Type('.');
        Type('7');
        if (field.Text != ".7" || !field.HasFocus() || !TryRead(field.Text, out value) || value != 700_000UL)
            throw new InvalidOperationException("Replacing a selection containing a decimal failed.");
        field.Text = "1e2";
        field.EmitSignal(LineEdit.SignalName.TextChanged, field.Text);
        if (field.Text.Length != 0 || TryRead(field.Text, out _))
            throw new InvalidOperationException("Malformed bulk edit became a different valid amount.");
        field.Text = original;
        refresh();
        if (!hadFocus) field.ReleaseFocus();
    }

    // Real native signals; callers independently verify read-only state.
    internal static void ExerciseSteps(HBoxContainer row, LineEdit field, Action refresh)
    {
        var buttons = row.GetChildren().OfType<Button>().ToArray();
        if (buttons.Length != Steps.Length || !row.IsVisibleInTree() || !field.Editable ||
            buttons.Any(b => b.Disabled))
            throw new InvalidOperationException("Editable money field lacks six live steps.");
        void Check(string input, int index, string expected)
        {
            field.Text = input;
            refresh();
            if (buttons[index].Disabled) throw new InvalidOperationException("Invalid input disabled money step.");
            buttons[index].EmitSignal(Button.SignalName.Pressed);
            if (field.Text != expected)
                throw new InvalidOperationException($"Money step {Steps[index]} for '{input}': {field.Text} != {expected}");
        }
        for (int i = 0; i < Steps.Length; i++)
            Check("", i, Steps[i] < 0 ? "0" : Steps[i].ToString(CultureInfo.InvariantCulture));
        foreach (string invalid in new[] { "abc", "@#$", "2..5", "-50", "1e2", "0.0000001",
            "18446744073709.551616", "9999999999999999999999999999999999999", "1,2", " " })
        {
            Check(invalid, 3, "1");
            Check(invalid, 0, "0");
        }
        Check("2.50", 3, "3.5");
        Check("2.50", 2, "1.5");
        Check("2.50", 1, "0");
        Check("0.123456", 5, "100.123456");
        field.Text = "0";
        refresh();
        foreach (var button in buttons.Skip(3)) button.EmitSignal(Button.SignalName.Pressed);
        if (field.Text != "111") throw new InvalidOperationException("Accumulated money steps lost precision.");
        if (Step("18446744073709.551615", 100) != "18446744073709.551615" ||
            Step("18446744073709.551615", -1) != "18446744073708.551615" ||
            TryRead("0.0000001", out _) || TryRead("abc", out _) ||
            !TryRead("18446744073709.551615", out var max) || max != ulong.MaxValue ||
            !TryRead("0", out var zero) || zero != 0UL)
            throw new InvalidOperationException("Exact money parser or upper bound failed.");
        field.Text = "0.10";
        refresh();
    }
}
