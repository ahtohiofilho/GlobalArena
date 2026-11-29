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
