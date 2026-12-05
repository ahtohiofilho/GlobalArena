using Godot;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class Main
{
    // Only actual authorized freight, never injected routes. Root framebuffer.
    private async Task AssertMixedTacticalPixels(FoundationTacticalHumanAiTurnHost host, string directory)
    {
        var map = _tacticalPreview ?? throw new InvalidOperationException("Missing tactical map.");
        var hash = host.StateHash;
        var camera = map.TacticalCameraState;
        var toggle = FindChild("GANextSettledTradeRoutesToggle", true, false) as CheckBox
            ?? throw new InvalidOperationException("Missing actual trade toggle.");
        if (!toggle.ButtonPressed) throw new InvalidOperationException("Trade toggle must start on.");
        Directory.CreateDirectory(directory);
        async Task<Image> Capture(string name)
        {
            for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var image = GetViewport().GetTexture().GetImage();
            if (image is null || image.IsEmpty() || image.SavePng(Path.Combine(directory,name + ".png")) != Error.Ok)
                throw new InvalidOperationException("Mixed tactical framebuffer unavailable.");
            image.Convert(Image.Format.Rgba8);
            return image;
        }
        toggle.ButtonPressed = false;
        var off = await Capture("r244j_tactical_off");
        toggle.ButtonPressed = true;
        var on = await Capture("r244j_tactical_on");
        toggle.ButtonPressed = false;
        var again = await Capture("r244j_tactical_off_again");
        toggle.ButtonPressed = true;
        if (off.GetSize() != on.GetSize() || off.GetSize() != again.GetSize())
            throw new InvalidOperationException("Mixed tactical frame changed extent.");
        byte[] a = off.GetData(), b = on.GetData(), c = again.GetData();
        int black = 0, white = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            bool returned = Math.Abs(a[i]-c[i]) <= 2 && Math.Abs(a[i+1]-c[i+1]) <= 2 && Math.Abs(a[i+2]-c[i+2]) <= 2;
            int delta = Math.Abs(a[i]-b[i]) + Math.Abs(a[i+1]-b[i+1]) + Math.Abs(a[i+2]-b[i+2]);
            if (!returned || delta < 45) continue;
            if (b[i] <= 32 && b[i+1] <= 32 && b[i+2] <= 32) black++;
            if (b[i] >= 220 && b[i+1] >= 220 && b[i+2] >= 220) white++;
        }
        if (black < 4 || white < 4 || host.StateHash != hash || map.TacticalCameraState != camera)
            throw new InvalidOperationException($"Mixed tactical reversible pixels/authority mismatch black={black} white={white}.");
        GD.Print($"GA_NEXT_R244J_TACTICAL_PIXELS_PASS black={black} white={white} root=true reversible=true");
    }
}
